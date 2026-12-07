// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="MidiPlayer"/>: settings grouped with events folded away, an edit-mode
    /// preview, and in Play mode transport controls, a seekable position bar and a 16-channel strip
    /// (mute, solo, volume, activity light, program name).
    /// </summary>
    [CustomEditor(typeof(MidiPlayer))]
    public sealed class MidiPlayerEditor : UnityEditor.Editor
    {
        private static readonly string[] EventProperties = { "onMarker", "onCuePoint", "onLyric", "onBeat", "onBar", "onLooped", "onFinished" };
        private static bool _showEvents, _showChannels = true, _showAllChannels;

        private readonly MidiActivitySnapshot _snapshot = new MidiActivitySnapshot();
        private readonly int[] _lastTotals = new int[16];
        private readonly double[] _flashUntil = new double[16];
        private GUIStyle _miniButton;

        /// <inheritdoc/>
        public override bool RequiresConstantRepaint() => Application.isPlaying || MidiPreview.IsActive;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var player = (MidiPlayer)target;

            var it = serializedObject.GetIterator();
            var enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                if (it.propertyPath == "m_Script" || Array.IndexOf(EventProperties, it.propertyPath) >= 0) continue;
                EditorGUILayout.PropertyField(it, true);
                if (it.propertyPath == "song") DrawSongSummary(it.objectReferenceValue as MidiFileAsset);
            }

            _showEvents = EditorGUILayout.Foldout(_showEvents, "Events", true);
            if (_showEvents)
            {
                foreach (var p in EventProperties)
                {
                    var prop = serializedObject.FindProperty(p);
                    if (prop != null) EditorGUILayout.PropertyField(prop);
                }
            }
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            if (!Application.isPlaying)
            {
                var song = serializedObject.FindProperty("song").objectReferenceValue as MidiFileAsset;
                var synth = serializedObject.FindProperty("synthesizer").objectReferenceValue as SynthesizerAsset;
                if (song != null && song.Sequence != null) MidiPreviewGUI.Draw(song, synth, false);
                return;
            }

            var engine = player.Engine;
            if (engine == null)
            {
                EditorGUILayout.HelpBox("The player is disabled.", MessageType.Info);
                return;
            }
            DrawTransport(player, engine);
            DrawChannels(player, engine);
        }

        private static void DrawSongSummary(MidiFileAsset song)
        {
            if (song == null) return;
            var seq = song.Sequence;
            var text = seq == null
                ? "Invalid MIDI file: " + song.ParseError
                : $"{MidiFileSummary.FormatTime(seq.DurationSeconds)} · {seq.BarCount} bars · {seq.TempoMap.InitialBpm:0.#} BPM · {seq.NoteCount} notes"
                  + (seq.HasLoopPoints ? " · loop points" : "");
            EditorGUILayout.LabelField(" ", text, EditorStyles.miniLabel);
        }

        private void DrawTransport(MidiPlayer player, MidiPlaybackEngine engine)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var seq = player.CurrentSequence;
                var state = player.State;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (state == SequencerState.Playing)
                    {
                        if (GUILayout.Button("❚❚ Pause")) player.Pause();
                    }
                    else if (GUILayout.Button("▶ Play")) player.Play();
                    if (GUILayout.Button("■ Stop")) player.Stop();
                    if (GUILayout.Button("Panic", GUILayout.Width(60))) engine.Panic();
                }

                if (seq == null)
                {
                    EditorGUILayout.LabelField("No song loaded.");
                    return;
                }

                var duration = (float)seq.DurationSeconds;
                var pos = (float)player.PositionSeconds;
                EditorGUI.BeginChangeCheck();
                var newPos = EditorGUILayout.Slider(pos, 0f, Mathf.Max(0.01f, duration));
                if (EditorGUI.EndChangeCheck()) player.Seek(newPos);

                var tick = player.PositionTicks;
                var bpm = seq.TempoMap.BpmAt(tick) * player.TempoScale;
                EditorGUILayout.LabelField(
                    $"{state}   bar {player.MusicalPosition}   {MidiFileSummary.FormatTime(pos)} / {MidiFileSummary.FormatTime(duration)}",
                    EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    $"{bpm:0.#} BPM   {seq.TempoMap.TimeSignatureAt(tick)}   loops {player.LoopsCompleted}   voices {engine.Activity.VoiceCount}   peak {Mathf.Max(engine.Activity.PeakLeft, engine.Activity.PeakRight):0.00}",
                    EditorStyles.miniLabel);
            }
        }

        private void DrawChannels(MidiPlayer player, MidiPlaybackEngine engine)
        {
            _showChannels = EditorGUILayout.Foldout(_showChannels, "Channels", true);
            if (!_showChannels) return;
            if (_miniButton == null) _miniButton = new GUIStyle(EditorStyles.miniButton) { fixedWidth = 22, padding = new RectOffset(0, 0, 0, 0) };

            engine.Activity.CopyTo(_snapshot);
            var used = player.CurrentSequence?.ChannelMask ?? 0xFFFF;
            var now = EditorApplication.timeSinceStartup;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                _showAllChannels = EditorGUILayout.ToggleLeft("Show unused channels", _showAllChannels, EditorStyles.miniLabel);
                for (var c = 0; c < 16; c++)
                {
                    if (_snapshot.NoteOnTotals[c] != _lastTotals[c])
                    {
                        _lastTotals[c] = _snapshot.NoteOnTotals[c];
                        _flashUntil[c] = now + 0.08;
                    }
                    if (!_showAllChannels && (used & (1 << c)) == 0) continue;

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label((c + 1).ToString(), GUILayout.Width(18));

                        var light = GUILayoutUtility.GetRect(12, 12, GUILayout.Width(12), GUILayout.Height(14));
                        light.y += 2;
                        light.height = 10;
                        var level = Mathf.Clamp01(_snapshot.Levels[c] * 1.5f);
                        if (now < _flashUntil[c]) level = 1f;
                        var lit = new Color(0.25f, 0.95f, 0.35f);
                        var off = EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.6f, 0.6f, 0.6f);
                        EditorGUI.DrawRect(light, Color.Lerp(off, lit, level));

                        var muted = player.IsChannelMuted(c);
                        var nm = GUILayout.Toggle(muted, "M", _miniButton);
                        if (nm != muted) player.SetChannelMute(c, nm);
                        var solo = player.IsChannelSoloed(c);
                        var ns = GUILayout.Toggle(solo, "S", _miniButton);
                        if (ns != solo) player.SetChannelSolo(c, ns);

                        var vol = player.GetChannelVolume(c);
                        var nv = GUILayout.HorizontalSlider(vol, 0f, 1f, GUILayout.Width(60));
                        if (Math.Abs(nv - vol) > 0.001f) player.SetChannelVolume(c, nv);

                        var program = c == GeneralMidi.PercussionChannel
                            ? "Drums"
                            : GeneralMidi.GetProgramName(_snapshot.Programs[c]);
                        var notes = _snapshot.NoteCounts[c];
                        GUILayout.Label(notes > 0 ? $"{program}  ({notes})" : program, EditorStyles.miniLabel);
                    }
                }
            }
        }
    }
}
