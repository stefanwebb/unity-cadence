// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="SoundEvent"/>: Play/Stop preview (Edit mode: hidden AudioSource honouring random
    /// selection, volume, pitch and delay; Play mode: through the SoundManager), a clip list with weights and
    /// probabilities and drag-and-drop, grouped settings, and configuration warnings.
    /// </summary>
    [CustomEditor(typeof(SoundEvent))]
    [CanEditMultipleObjects]
    public sealed class SoundEventEditor : UnityEditor.Editor
    {
        private ReorderableList _list;
        private SerializedProperty _entries, _mode, _volume, _pitch, _semitones, _delay, _loop, _fadeIn, _fadeOut;
        private SerializedProperty _priority, _maxInstances, _steal, _cooldown;
        private SerializedProperty _spatialMode, _spatialBlend, _minDist, _maxDist, _rolloff, _customRolloff, _doppler, _spread, _pan, _reverbMix;
        private SerializedProperty _bus, _mixer, _ignorePause;
        private static bool s_playback = true, s_volume = true, s_limits = true, s_spatial = true, s_routing = true;
        private string _lastPlayed;
        private SoundHandle _playHandle;
        private readonly List<string> _warnings = new List<string>();

        private void OnEnable()
        {
            _entries = serializedObject.FindProperty("entries");
            _mode = serializedObject.FindProperty("playbackMode");
            _volume = serializedObject.FindProperty("volume");
            _pitch = serializedObject.FindProperty("pitch");
            _semitones = serializedObject.FindProperty("semitones");
            _delay = serializedObject.FindProperty("delay");
            _loop = serializedObject.FindProperty("loop");
            _fadeIn = serializedObject.FindProperty("fadeIn");
            _fadeOut = serializedObject.FindProperty("fadeOut");
            _priority = serializedObject.FindProperty("priority");
            _maxInstances = serializedObject.FindProperty("maxInstances");
            _steal = serializedObject.FindProperty("stealPolicy");
            _cooldown = serializedObject.FindProperty("cooldown");
            _spatialMode = serializedObject.FindProperty("spatialMode");
            _spatialBlend = serializedObject.FindProperty("spatialBlend");
            _minDist = serializedObject.FindProperty("minDistance");
            _maxDist = serializedObject.FindProperty("maxDistance");
            _rolloff = serializedObject.FindProperty("rolloff");
            _customRolloff = serializedObject.FindProperty("customRolloff");
            _doppler = serializedObject.FindProperty("dopplerLevel");
            _spread = serializedObject.FindProperty("spread");
            _pan = serializedObject.FindProperty("stereoPan");
            _reverbMix = serializedObject.FindProperty("reverbZoneMix");
            _bus = serializedObject.FindProperty("bus");
            _mixer = serializedObject.FindProperty("mixerGroup");
            _ignorePause = serializedObject.FindProperty("ignoreListenerPause");

            _list = new ReorderableList(serializedObject, _entries, true, true, true, true)
            {
                drawHeaderCallback = DrawHeader,
                drawElementCallback = DrawElement,
                elementHeight = EditorGUIUtility.singleLineHeight * 2f + 8f,
                onAddCallback = l =>
                {
                    var i = _entries.arraySize;
                    _entries.arraySize++;
                    var e = _entries.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("clip").objectReferenceValue = null;
                    e.FindPropertyRelative("sfxr").objectReferenceValue = null;
                    e.FindPropertyRelative("weight").floatValue = 1f;
                    e.FindPropertyRelative("volume").floatValue = 1f;
                    e.FindPropertyRelative("semitones").floatValue = 0f;
                    l.index = i;
                },
            };
            EditorApplication.update += RepaintWhilePlaying;
        }

        private void OnDisable()
        {
            EditorApplication.update -= RepaintWhilePlaying;
            if (EditorAudioPreview.IsPlayingFor(target)) EditorAudioPreview.Stop();
        }

        private void RepaintWhilePlaying()
        {
            if (EditorAudioPreview.IsPlayingFor(target) || _playHandle.IsValid) Repaint();
        }

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPreviewBar();
            DrawWarnings();

            EditorGUILayout.Space(4f);
            _list.DoLayoutList();
            HandleDragAndDrop(GUILayoutUtility.GetLastRect());
            EditorGUILayout.PropertyField(_mode);

            s_playback = Section("Playback", s_playback);
            if (s_playback)
            {
                EditorGUILayout.PropertyField(_loop);
                EditorGUILayout.PropertyField(_delay);
                EditorGUILayout.PropertyField(_fadeIn);
                EditorGUILayout.PropertyField(_fadeOut);
            }

            s_volume = Section("Volume & Pitch", s_volume);
            if (s_volume)
            {
                EditorGUILayout.PropertyField(_volume);
                EditorGUILayout.PropertyField(_pitch);
                EditorGUILayout.PropertyField(_semitones);
            }

            s_limits = Section("Limits", s_limits);
            if (s_limits)
            {
                EditorGUILayout.PropertyField(_priority);
                EditorGUILayout.PropertyField(_maxInstances, new GUIContent("Max Instances", "0 = unlimited"));
                using (new EditorGUI.DisabledScope(_maxInstances.intValue == 0 && !_maxInstances.hasMultipleDifferentValues))
                    EditorGUILayout.PropertyField(_steal, new GUIContent("When Limit Reached"));
                EditorGUILayout.PropertyField(_cooldown);
            }

            s_spatial = Section("Spatial", s_spatial);
            if (s_spatial)
            {
                EditorGUILayout.PropertyField(_spatialMode, new GUIContent("Mode"));
                if (_spatialMode.enumValueIndex == (int)SoundSpatialMode.ThreeD || _spatialMode.hasMultipleDifferentValues)
                {
                    EditorGUILayout.PropertyField(_spatialBlend);
                    EditorGUILayout.PropertyField(_minDist);
                    EditorGUILayout.PropertyField(_maxDist);
                    EditorGUILayout.PropertyField(_rolloff);
                    if (_rolloff.enumValueIndex == (int)AudioRolloffMode.Custom)
                        EditorGUILayout.PropertyField(_customRolloff);
                    EditorGUILayout.PropertyField(_doppler);
                    EditorGUILayout.PropertyField(_spread);
                }
                else EditorGUILayout.PropertyField(_pan);
                EditorGUILayout.PropertyField(_reverbMix);
            }

            s_routing = Section("Routing", s_routing);
            if (s_routing)
            {
                EditorGUILayout.PropertyField(_bus);
                EditorGUILayout.PropertyField(_mixer);
                EditorGUILayout.PropertyField(_ignorePause);
            }

            serializedObject.ApplyModifiedProperties();

            if (Application.isPlaying && !serializedObject.isEditingMultipleObjects)
            {
                var evt = (SoundEvent)target;
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Runtime", $"{evt.ActiveInstances} playing", EditorStyles.helpBox);
            }
        }

        private static bool Section(string title, bool open)
        {
            EditorGUILayout.Space(6f);
            return EditorGUILayout.BeginFoldoutHeaderGroup(open, title) & EndGroup();
        }

        private static bool EndGroup()
        {
            EditorGUILayout.EndFoldoutHeaderGroup();
            return true;
        }

        // ---- Preview -------------------------------------------------------------------------------

        private void DrawPreviewBar()
        {
            if (serializedObject.isEditingMultipleObjects) return;
            var evt = (SoundEvent)target;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                var playing = EditorAudioPreview.IsPlayingFor(target) || _playHandle.IsPlaying;
                var bg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.45f, 0.85f, 0.6f);
                if (GUILayout.Button(new GUIContent(" Play", EditorGUIUtility.IconContent("PlayButton").image, "Play a random variation"), GUILayout.Height(26f), GUILayout.Width(80f)))
                    PlayPreview(evt, -1);
                GUI.backgroundColor = new Color(0.95f, 0.55f, 0.5f);
                using (new EditorGUI.DisabledScope(!playing))
                    if (GUILayout.Button(new GUIContent(" Stop", EditorGUIUtility.IconContent("PauseButton").image), GUILayout.Height(26f), GUILayout.Width(80f)))
                        StopPreview();
                GUI.backgroundColor = bg;
                GUILayout.Space(6f);
                using (new EditorGUILayout.VerticalScope())
                {
                    GUILayout.Label(playing ? "Playing: " + _lastPlayed : _lastPlayed != null ? "Last: " + _lastPlayed : "Preview",
                        EditorStyles.miniBoldLabel);
                    var mode = Application.isPlaying ? "Play mode: plays through the SoundManager" : "Edit mode: 2D preview";
                    GUILayout.Label(mode, EditorStyles.miniLabel);
                }
            }
        }

        private void PlayPreview(SoundEvent evt, int entryIndex)
        {
            StopPreview();
            if (Application.isPlaying)
            {
                if (SoundManager.Instance == null) return;
                if (entryIndex >= 0)
                {
                    var c = evt.entries[entryIndex].Resolve();
                    _playHandle = SoundManager.Instance.PlayClip2D(c, evt.bus, evt.SampleVolume() * evt.entries[entryIndex].volume, evt.SamplePitch());
                    _lastPlayed = c != null ? c.name : null;
                }
                else
                {
                    var listener = SoundListenerTracker.Transform;
                    _playHandle = listener != null && evt.Is3D ? evt.Play(listener.position + listener.forward * 2f) : evt.Play();
                    _lastPlayed = evt.name;
                }
                return;
            }

            SoundEventEntry entry;
            AudioClip clip;
            if (entryIndex >= 0)
            {
                entry = evt.entries[entryIndex];
                clip = entry.Resolve();
            }
            else if (!evt.TrySelect(out entry, out clip)) return;
            if (clip == null) return;
            var pitch = evt.SamplePitch() * (entry != null && entry.semitones != 0f ? SoundMath.SemitonesToRatio(entry.semitones) : 1f);
            var volume = evt.SampleVolume() * (entry != null ? entry.volume : 1f);
            EditorAudioPreview.Play(clip, volume, pitch, evt.loop, entryIndex >= 0 ? 0f : evt.SampleDelay(), evt.Is3D ? 0f : evt.stereoPan, target);
            _lastPlayed = $"{clip.name}   vol {volume:0.00}  pitch {pitch:0.00}";
        }

        private void StopPreview()
        {
            if (EditorAudioPreview.IsPlayingFor(target)) EditorAudioPreview.Stop();
            if (_playHandle.IsValid) _playHandle.Stop();
            _playHandle = SoundHandle.None;
        }

        // ---- Warnings -------------------------------------------------------------------------------

        private void DrawWarnings()
        {
            if (serializedObject.isEditingMultipleObjects) return;
            var evt = (SoundEvent)target;
            _warnings.Clear();
            var playable = 0;
            var stereo = false;
            var totalWeight = 0f;
            for (var i = 0; i < evt.entries.Count; i++)
            {
                var e = evt.entries[i];
                if (e == null || !e.HasSource) { _warnings.Add($"Entry {i} has no clip or Sfxr source."); continue; }
                if (e.weight <= 0f) continue;
                playable++;
                totalWeight += e.weight;
                if (e.clip != null && e.clip.channels > 1) stereo = true;
            }
            if (evt.entries.Count == 0) _warnings.Add("Add at least one clip (drag AudioClips onto the list).");
            else if (playable == 0) _warnings.Add("No entry can play (all weights are 0 or sources are missing).");
            if (evt.Is3D && stereo)
                _warnings.Add("This is a 3D event with stereo clips. Unity doesn't spatialize stereo channels properly; enable 'Force To Mono' in the clips' import settings.");
            if (evt.loop && evt.maxInstances == 0)
                _warnings.Add("Looping event without an instance limit: every Play starts another loop. Consider Max Instances = 1.");
            if (evt.volume.y <= 0f) _warnings.Add("Volume is 0.");
            if (evt.playbackMode == SoundPlaybackMode.RandomNoRepeat && playable == 1 && evt.entries.Count > 1)
                _warnings.Add("Random No Repeat needs at least two playable entries.");
            foreach (var w in _warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
        }

        // ---- Clip list ------------------------------------------------------------------------------

        private void DrawHeader(Rect r)
        {
            EditorGUI.LabelField(r, "Clips", EditorStyles.boldLabel);
            var hint = new Rect(r.xMax - 180f, r.y, 180f, r.height);
            EditorGUI.LabelField(hint, "Drop AudioClips here", new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight });
        }

        private void DrawElement(Rect r, int index, bool active, bool focused)
        {
            var e = _entries.GetArrayElementAtIndex(index);
            var clip = e.FindPropertyRelative("clip");
            var sfxr = e.FindPropertyRelative("sfxr");
            var weight = e.FindPropertyRelative("weight");
            var vol = e.FindPropertyRelative("volume");
            var semi = e.FindPropertyRelative("semitones");
            var h = EditorGUIUtility.singleLineHeight;
            r.y += 3f;

            var line = new Rect(r.x, r.y, r.width, h);
            const float playW = 26f, pctW = 44f, wW = 46f;
            var srcW = line.width - playW - pctW - wW - 12f;
            var clipRect = new Rect(line.x, line.y, srcW * 0.6f, h);
            var sfxrRect = new Rect(clipRect.xMax + 3f, line.y, srcW * 0.4f - 3f, h);
            var wRect = new Rect(sfxrRect.xMax + 4f, line.y, wW, h);
            var pctRect = new Rect(wRect.xMax + 2f, line.y, pctW, h);
            var playRect = new Rect(pctRect.xMax + 2f, line.y, playW, h);

            EditorGUI.PropertyField(clipRect, clip, GUIContent.none);
            using (new EditorGUI.DisabledScope(clip.objectReferenceValue != null))
                EditorGUI.PropertyField(sfxrRect, sfxr, GUIContent.none);
            var oldW = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 14f;
            EditorGUI.PropertyField(wRect, weight, new GUIContent("W", "Weight (relative chance; 0 = disabled)"));
            EditorGUIUtility.labelWidth = oldW;

            var evt = (SoundEvent)target;
            var total = 0f;
            foreach (var x in evt.entries) if (x != null && x.HasSource && x.weight > 0f) total += x.weight;
            var mine = index < evt.entries.Count && evt.entries[index] != null && evt.entries[index].HasSource ? Mathf.Max(0f, evt.entries[index].weight) : 0f;
            var pct = total > 0f ? mine / total * 100f : 0f;
            var showPct = evt.playbackMode == SoundPlaybackMode.Random || evt.playbackMode == SoundPlaybackMode.RandomNoRepeat;
            EditorGUI.LabelField(pctRect, showPct ? pct.ToString("0") + "%" : "", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(clip.objectReferenceValue == null && sfxr.objectReferenceValue == null))
                if (GUI.Button(playRect, EditorGUIUtility.IconContent("PlayButton"), EditorStyles.miniButton))
                    PlayPreview(evt, index);

            var line2 = new Rect(r.x, r.y + h + 2f, r.width, h);
            EditorGUIUtility.labelWidth = 50f;
            EditorGUI.PropertyField(new Rect(line2.x, line2.y, line2.width * 0.5f - 4f, h), vol, new GUIContent("Volume"));
            EditorGUIUtility.labelWidth = 64f;
            EditorGUI.PropertyField(new Rect(line2.x + line2.width * 0.5f + 4f, line2.y, line2.width * 0.5f - 4f, h), semi, new GUIContent("Semitones"));
            EditorGUIUtility.labelWidth = oldW;
        }

        private void HandleDragAndDrop(Rect area)
        {
            var e = Event.current;
            if (!area.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform)) return;
            var any = false;
            foreach (var o in DragAndDrop.objectReferences) if (o is AudioClip || o is SfxrClipAsset) any = true;
            if (!any) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                foreach (var o in DragAndDrop.objectReferences)
                {
                    if (!(o is AudioClip) && !(o is SfxrClipAsset)) continue;
                    var i = _entries.arraySize;
                    _entries.arraySize++;
                    var el = _entries.GetArrayElementAtIndex(i);
                    el.FindPropertyRelative("clip").objectReferenceValue = o as AudioClip;
                    el.FindPropertyRelative("sfxr").objectReferenceValue = o as SfxrClipAsset;
                    el.FindPropertyRelative("weight").floatValue = 1f;
                    el.FindPropertyRelative("volume").floatValue = 1f;
                    el.FindPropertyRelative("semitones").floatValue = 0f;
                }
                serializedObject.ApplyModifiedProperties();
            }
            e.Use();
        }
    }
}
