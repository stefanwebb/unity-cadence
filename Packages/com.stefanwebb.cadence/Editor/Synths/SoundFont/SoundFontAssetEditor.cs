// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="SoundFontAsset"/>s (imported banks shown as sub-assets, or banks created in code).</summary>
    [CustomEditor(typeof(SoundFontAsset))]
    public sealed class SoundFontAssetEditor : UnityEditor.Editor
    {
        private readonly SoundFontInspectorGUI _gui = new SoundFontInspectorGUI();

        /// <inheritdoc />
        public override void OnInspectorGUI() => _gui.Draw((SoundFontAsset)target);

        private void OnDisable() => SoundFontPreviewPlayer.Stop();
    }
}
