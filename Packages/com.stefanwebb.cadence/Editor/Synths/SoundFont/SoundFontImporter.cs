// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Imports SoundFont 2 banks (.sf2) as <see cref="SoundFontAsset"/>. The file is validated on import:
    /// structural errors are reported as import errors (the asset is still created so references survive a
    /// fix), recoverable problems as warnings.
    /// </summary>
    [ScriptedImporter(1, "sf2")]
    public sealed class SoundFontImporter : ScriptedImporter
    {
        /// <inheritdoc />
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var bytes = File.ReadAllBytes(ctx.assetPath);
            var asset = ScriptableObject.CreateInstance<SoundFontAsset>();
            asset.SetBytes(bytes);
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);

            try
            {
                var reader = new SoundFontReader();
                reader.Parse(bytes);
                for (var i = 0; i < reader.Warnings.Count && i < 20; i++) ctx.LogImportWarning($"{asset.name}: {reader.Warnings[i]}");
                if (reader.Warnings.Count > 20) ctx.LogImportWarning($"{asset.name}: {reader.Warnings.Count - 20} more warnings.");
            }
            catch (Exception e)
            {
                ctx.LogImportError($"'{ctx.assetPath}' is not a valid SoundFont 2 file: {e.Message}");
            }

            ctx.AddObjectToAsset("soundfont", asset);
            ctx.SetMainObject(asset);
        }
    }
}
