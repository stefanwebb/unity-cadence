// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="StemMusicPlayer"/>: the regular fields plus live status in play mode.</summary>
    [CustomEditor(typeof(StemMusicPlayer))]
    public sealed class StemMusicPlayerEditor : UnityEditor.Editor
    {
        private readonly MusicDebugInfo _info = new MusicDebugInfo();

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var p = (StemMusicPlayer)target;
            if (!Application.isPlaying) return;
            MusicEditorGUI.LiveStatus(p, p, _info);
            Repaint();
        }
    }
}
