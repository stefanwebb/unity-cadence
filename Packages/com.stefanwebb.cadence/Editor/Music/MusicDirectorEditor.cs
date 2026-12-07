// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="MusicDirector"/>: the regular fields plus the active player's live status in play mode.</summary>
    [CustomEditor(typeof(MusicDirector))]
    public sealed class MusicDirectorEditor : UnityEditor.Editor
    {
        private readonly MusicDebugInfo _info = new MusicDebugInfo();

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var d = (MusicDirector)target;
            if (!Application.isPlaying) return;
            var active = d.ActivePlayer;
            EditorGUILayout.LabelField("Active player", active != null ? active.PlayerName : "none");
            if (active is MonoBehaviour mb) MusicEditorGUI.LiveStatus(active, mb, _info);
            Repaint();
        }
    }
}
