// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.IO;
using StefanWebb.Cadence.Midi;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Imports Standard MIDI Files (.mid, .midi, .kar) and RIFF MIDI (.rmi) as <see cref="MidiFileAsset"/>.
    /// The raw bytes are stored unchanged; parse problems the reader recovered from are reported as
    /// import warnings, unreadable files as errors.
    /// </summary>
    [ScriptedImporter(1, new[] { "mid", "midi", "rmi", "kar" })]
    public sealed class MidiFileImporter : ScriptedImporter
    {
        /// <inheritdoc/>
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var bytes = File.ReadAllBytes(ctx.assetPath);
            var asset = ScriptableObject.CreateInstance<MidiFileAsset>();
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            asset.SetBytes(bytes);

            if (MidiFile.TryRead(bytes, out var file, out var error))
            {
                foreach (var w in file.Warnings) ctx.LogImportWarning($"{ctx.assetPath}: {w}");
            }
            else ctx.LogImportError($"{ctx.assetPath} is not a valid MIDI file: {error}");

            var icon = EditorGUIUtility.IconContent("AudioClip Icon").image as Texture2D;
            ctx.AddObjectToAsset("midi", asset, icon);
            ctx.SetMainObject(asset);
        }
    }
}
