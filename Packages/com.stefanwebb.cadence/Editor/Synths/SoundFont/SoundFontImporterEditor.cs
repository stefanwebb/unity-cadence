// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEditor.AssetImporters;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for imported .sf2 files: bank info, statistics and the preset list.</summary>
    [CustomEditor(typeof(SoundFontImporter))]
    public sealed class SoundFontImporterEditor : ScriptedImporterEditor
    {
        private readonly SoundFontInspectorGUI _gui = new SoundFontInspectorGUI();

        /// <inheritdoc />
        protected override bool needsApplyRevert => false;

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            if (assetTarget is SoundFontAsset asset) _gui.Draw(asset);
            else EditorGUILayout.HelpBox("The SoundFont has not been imported yet.", MessageType.Info);
            ApplyRevertGUI();
        }

        /// <inheritdoc />
        public override void OnDisable()
        {
            SoundFontPreviewPlayer.Stop();
            base.OnDisable();
        }
    }
}
