// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="SynthesizerSource"/>: in Play mode, voice count, output peak and test notes.</summary>
    [CustomEditor(typeof(SynthesizerSource))]
    public sealed class SynthesizerSourceEditor : UnityEditor.Editor
    {
        private static int _channel, _program;
        private bool _chordHeld;

        /// <inheritdoc/>
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (!Application.isPlaying) return;
            var src = (SynthesizerSource)target;
            EditorGUILayout.Space();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (!src.IsReady)
                {
                    EditorGUILayout.LabelField("Not running.");
                    return;
                }
                var a = src.Activity;
                EditorGUILayout.LabelField($"{src.SynthesizerInstance?.Name} @ {src.SampleRate} Hz   voices {a.VoiceCount}   peak {Mathf.Max(a.PeakLeft, a.PeakRight):0.00}");
                _channel = EditorGUILayout.IntSlider("Test channel", _channel + 1, 1, 16) - 1;
                using (new EditorGUILayout.HorizontalScope())
                {
                    _program = EditorGUILayout.IntSlider("Program", _program, 0, 127);
                    if (GUILayout.Button("Set", GUILayout.Width(40))) src.ProgramChange(_channel, _program);
                }
                EditorGUILayout.LabelField(" ", StefanWebb.Cadence.Midi.GeneralMidi.GetProgramName(_program), EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(_chordHeld ? "Release chord" : "Play C major chord"))
                    {
                        foreach (var n in new[] { 60, 64, 67 })
                        {
                            if (_chordHeld) src.NoteOff(_channel, n); else src.NoteOn(_channel, n, 100);
                        }
                        _chordHeld = !_chordHeld;
                    }
                    if (GUILayout.Button("All notes off", GUILayout.Width(100)))
                    {
                        src.AllNotesOff();
                        _chordHeld = false;
                    }
                }
            }
        }
    }
}
