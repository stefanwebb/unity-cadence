// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.IO;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="MidiFileAsset"/>s that were not imported from a .mid file (e.g. created
    /// from a <c>MidiBuilder</c> and saved as .asset): the same information and preview, plus export.
    /// </summary>
    [CustomEditor(typeof(MidiFileAsset))]
    public sealed class MidiFileAssetEditor : UnityEditor.Editor
    {
        /// <inheritdoc/>
        public override bool RequiresConstantRepaint() => MidiPreview.IsActive;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var asset = (MidiFileAsset)target;
            MidiFileInfoGUI.Draw(asset);
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(asset.Bytes == null || asset.Bytes.Length == 0))
            {
                if (GUILayout.Button("Export as .mid…"))
                {
                    var path = EditorUtility.SaveFilePanel("Export MIDI file", "", asset.name + ".mid", "mid");
                    if (!string.IsNullOrEmpty(path)) File.WriteAllBytes(path, asset.Bytes);
                }
            }
        }
    }
}
