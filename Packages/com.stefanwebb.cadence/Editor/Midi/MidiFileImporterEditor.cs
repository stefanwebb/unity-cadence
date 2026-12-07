// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEditor.AssetImporters;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for imported MIDI files: song information, tracks, markers, loop points and preview.</summary>
    [CustomEditor(typeof(MidiFileImporter))]
    public sealed class MidiFileImporterEditor : ScriptedImporterEditor
    {
        /// <inheritdoc/>
        public override bool showImportedObject => false;

        /// <inheritdoc/>
        protected override bool needsApplyRevert => false;

        /// <inheritdoc/>
        public override bool RequiresConstantRepaint() => MidiPreview.IsActive;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            MidiFileInfoGUI.Draw(assetTarget as MidiFileAsset);
        }
    }
}
