// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="LayeredMusicPlayer"/>: the regular fields plus live status in play mode.</summary>
    [CustomEditor(typeof(LayeredMusicPlayer))]
    public sealed class LayeredMusicPlayerEditor : UnityEditor.Editor
    {
        private readonly MusicDebugInfo _info = new MusicDebugInfo();

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var p = (LayeredMusicPlayer)target;
            if (p.Profile != null)
            {
                foreach (var l in p.Profile.Layers)
                {
                    if (l == null) continue;
                    var mapped = false;
                    foreach (var lc in p.LayerChannels) if (lc != null && string.Equals(lc.layer, l.name, System.StringComparison.OrdinalIgnoreCase) && lc.channels.Count > 0) mapped = true;
                    if (!mapped) EditorGUILayout.HelpBox($"Layer '{l.name}' has no MIDI channels assigned.", MessageType.Warning);
                }
            }
            if (!Application.isPlaying) return;
            MusicEditorGUI.LiveStatus(p, p, _info);
            Repaint();
        }
    }
}
