// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Threading;
using System.Threading.Tasks;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Edit-mode preview of MIDI songs: renders the song offline on a worker thread through a
    /// <see cref="SynthesizerAsset"/> (the built-in General MIDI SoundFont synth if none is chosen, like
    /// <see cref="MidiPlayer"/>), turns the result into an
    /// <see cref="AudioClip"/> and plays it on a hidden GameObject. One preview plays at a time.
    /// </summary>
    internal static class MidiPreview
    {
        private const string SynthPrefKey = "Cadence.MidiPreview.Synth";
        private const string MaxSecondsPrefKey = "Cadence.MidiPreview.MaxSeconds";

        private static MidiFileAsset _asset;
        private static Task<OfflineRenderResult> _task;
        private static volatile bool _cancel;
        private static double _progress;
        private static AudioClip _clip;
        private static GameObject _host;
        private static AudioSource _source;
        private static MidiFileAsset _clipAsset;
        private static byte[] _clipBytes;
        private static SynthesizerAsset _clipSynth;
        private static bool _hooked;
        private static string _error;

        /// <summary>The synthesizer used for previews (remembered per user). Null = the built-in General MIDI SoundFont synth.</summary>
        public static SynthesizerAsset PreviewSynth
        {
            get
            {
                var guid = EditorPrefs.GetString(SynthPrefKey, "");
                if (string.IsNullOrEmpty(guid)) return null;
                var path = AssetDatabase.GUIDToAssetPath(guid);
                return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SynthesizerAsset>(path);
            }
            set
            {
                var path = value != null ? AssetDatabase.GetAssetPath(value) : null;
                EditorPrefs.SetString(SynthPrefKey, string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path));
            }
        }

        /// <summary>Longest rendered preview in seconds (remembered per user). Default 180.</summary>
        public static float MaxSeconds
        {
            get => EditorPrefs.GetFloat(MaxSecondsPrefKey, 180f);
            set => EditorPrefs.SetFloat(MaxSecondsPrefKey, Mathf.Clamp(value, 5f, 1200f));
        }

        public static bool IsRendering(MidiFileAsset asset) => _task != null && _asset == asset;

        public static bool IsPlaying(MidiFileAsset asset) => _asset == asset && _source != null && _source.isPlaying;

        public static double RenderProgress => _progress;

        /// <summary>True while anything is rendering or playing (inspectors repaint continuously then).</summary>
        public static bool IsActive => _task != null || (_source != null && _source.isPlaying);

        public static float PlaybackTime => _source != null ? _source.time : 0f;

        public static float ClipLength => _clip != null ? _clip.length : 0f;

        public static string LastError => _error;

        /// <summary>Renders (or reuses the last render) and plays the song.</summary>
        public static void Play(MidiFileAsset asset, SynthesizerAsset synthAsset = null)
        {
            if (asset == null) return;
            Stop();
            Hook();
            _error = null;
            synthAsset = synthAsset != null ? synthAsset : PreviewSynth;
            _asset = asset;

            if (_clip != null && _clipAsset == asset && ReferenceEquals(_clipBytes, asset.Bytes) && _clipSynth == synthAsset)
            {
                StartPlayback();
                return;
            }

            var seq = asset.Sequence;
            if (seq == null)
            {
                _error = asset.ParseError;
                _asset = null;
                return;
            }

            ISynthesizer synth = null; // null = the default GM synth, created on the worker (its bank may still need generating)
            try
            {
                if (synthAsset != null) synth = synthAsset.CreateSynthesizer();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                synth = null;
            }

            var options = new OfflineRenderOptions
            {
                SampleRate = Math.Max(22050, AudioSettings.outputSampleRate),
                MaxSeconds = MaxSeconds,
                TailSeconds = 2.5,
                Progress = p =>
                {
                    _progress = p;
                    return !_cancel;
                },
            };
            _cancel = false;
            _progress = 0;
            _clipSynth = synthAsset;
            _clipAsset = asset;
            _clipBytes = asset.Bytes;
            _task = Task.Run(() => MidiOfflineRenderer.Render(seq, synth ?? new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared), options));
        }

        /// <summary>Stops playback and cancels rendering.</summary>
        public static void Stop()
        {
            if (_task != null) _cancel = true;
            if (_source != null) _source.Stop();
            _asset = null;
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
            EditorApplication.playModeStateChanged += _ => Cleanup();
        }

        private static void Update()
        {
            if (_task == null || !_task.IsCompleted) return;
            var task = _task;
            _task = null;
            if (task.IsFaulted)
            {
                _error = task.Exception?.GetBaseException().Message;
                Debug.LogException(task.Exception?.GetBaseException());
                _asset = null;
                return;
            }
            var result = task.Result;
            if (result.Cancelled || _asset == null)
            {
                _clipBytes = null;
                return;
            }
            if (_clip != null) UnityEngine.Object.DestroyImmediate(_clip);
            _clip = AudioClip.Create($"{_asset.name} (preview)", Math.Max(1, result.Frames), 2, result.SampleRate, false);
            _clip.hideFlags = HideFlags.HideAndDontSave;
            if (result.Frames > 0) _clip.SetData(result.ToInterleaved(), 0);
            StartPlayback();
        }

        private static void StartPlayback()
        {
            if (_host == null)
            {
                _host = EditorUtility.CreateGameObjectWithHideFlags("Cadence MIDI Preview", HideFlags.HideAndDontSave, typeof(AudioSource));
                _source = _host.GetComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
            }
            _source.clip = _clip;
            _source.Play();
        }

        private static void Cleanup()
        {
            _cancel = true;
            _task = null;
            _asset = null;
            if (_host != null) UnityEngine.Object.DestroyImmediate(_host);
            if (_clip != null) UnityEngine.Object.DestroyImmediate(_clip);
            _host = null;
            _source = null;
            _clip = null;
            _clipBytes = null;
        }
    }

    /// <summary>The Preview row drawn in MIDI inspectors.</summary>
    internal static class MidiPreviewGUI
    {
        public static void Draw(MidiFileAsset asset, SynthesizerAsset synthOverride = null, bool showSynthField = true)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
                if (showSynthField)
                {
                    EditorGUI.BeginChangeCheck();
                    var synth = (SynthesizerAsset)EditorGUILayout.ObjectField(
                        new GUIContent("Synthesizer", "Synthesizer used to render previews (empty = the built-in General MIDI SoundFont synth)."),
                        MidiPreview.PreviewSynth, typeof(SynthesizerAsset), false);
                    if (EditorGUI.EndChangeCheck()) MidiPreview.PreviewSynth = synth;
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (MidiPreview.IsRendering(asset))
                    {
                        var r = EditorGUILayout.GetControlRect();
                        EditorGUI.ProgressBar(r, (float)MidiPreview.RenderProgress, $"Rendering… {MidiPreview.RenderProgress * 100:0}%");
                        if (GUILayout.Button("Cancel", GUILayout.Width(70))) MidiPreview.Stop();
                    }
                    else if (MidiPreview.IsPlaying(asset))
                    {
                        var r = EditorGUILayout.GetControlRect();
                        var len = Mathf.Max(0.01f, MidiPreview.ClipLength);
                        EditorGUI.ProgressBar(r, MidiPreview.PlaybackTime / len,
                            $"{MidiFileSummary.FormatTime(MidiPreview.PlaybackTime)} / {MidiFileSummary.FormatTime(len)}");
                        if (GUILayout.Button("■ Stop", GUILayout.Width(70))) MidiPreview.Stop();
                    }
                    else
                    {
                        if (GUILayout.Button(new GUIContent("▶ Preview", "Render the song offline and play it in the editor.")))
                            MidiPreview.Play(asset, synthOverride);
                    }
                }
                using (new EditorGUI.DisabledScope(MidiPreview.IsRendering(asset)))
                {
                    EditorGUI.BeginChangeCheck();
                    var max = EditorGUILayout.DelayedFloatField(
                        new GUIContent("Max Length (s)", "Longest preview that is rendered, in seconds (5–1200; remembered per user)."),
                        MidiPreview.MaxSeconds);
                    if (EditorGUI.EndChangeCheck()) MidiPreview.MaxSeconds = max;
                }
                if (!string.IsNullOrEmpty(MidiPreview.LastError)) EditorGUILayout.HelpBox(MidiPreview.LastError, MessageType.Error);
                if (asset.DurationSeconds > MidiPreview.MaxSeconds)
                    EditorGUILayout.LabelField($"Only the first {MidiFileSummary.FormatTime(MidiPreview.MaxSeconds)} is previewed.", EditorStyles.miniLabel);
            }
        }
    }
}
