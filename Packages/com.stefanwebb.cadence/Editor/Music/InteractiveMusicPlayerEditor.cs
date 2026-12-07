// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="InteractiveMusicPlayer"/>: the regular fields, compile warnings and live status in play mode.</summary>
    [CustomEditor(typeof(InteractiveMusicPlayer))]
    public sealed class InteractiveMusicPlayerEditor : UnityEditor.Editor
    {
        private readonly MusicDebugInfo _info = new MusicDebugInfo();

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var p = (InteractiveMusicPlayer)target;
            var midi = p.GetComponent<MidiPlayer>();
            if (midi != null && midi.Song != null)
                EditorGUILayout.HelpBox("The MIDI Player's own Song is ignored; the Interactive Music Player chooses the cues. Clear it to avoid confusion.", MessageType.Info);
            if (!Application.isPlaying) return;
            if (p.Warnings.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", p.Warnings), MessageType.Warning);
            MusicEditorGUI.LiveStatus(p, p, _info);
            Repaint();
        }
    }
}
