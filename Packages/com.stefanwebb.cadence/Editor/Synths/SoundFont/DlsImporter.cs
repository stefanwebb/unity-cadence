// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Imports Downloadable Sounds collections (.dls, DLS Level 1/2) as <see cref="SoundFontAsset"/>s: the
    /// collection is converted to the SoundFont model with <see cref="DlsReader"/> and stored as .sf2 data, so it
    /// plays in the SoundFont sampler like any other bank.
    /// </summary>
    [ScriptedImporter(1, "dls")]
    public sealed class DlsImporter : ScriptedImporter
    {
        /// <inheritdoc />
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var asset = ScriptableObject.CreateInstance<SoundFontAsset>();
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            try
            {
                var reader = new DlsReader();
                var sf = reader.Parse(File.ReadAllBytes(ctx.assetPath));
                if (string.IsNullOrEmpty(sf.Info.Name) || sf.Info.Name == "DLS Collection") sf.Info.Name = asset.name;
                for (var i = 0; i < reader.Warnings.Count && i < 20; i++) ctx.LogImportWarning($"{asset.name}: {reader.Warnings[i]}");
                asset.SetBytes(SoundFontWriter.Write(sf));
            }
            catch (Exception e)
            {
                ctx.LogImportError($"'{ctx.assetPath}' could not be converted from DLS: {e.Message}");
            }
            ctx.AddObjectToAsset("soundfont", asset);
            ctx.SetMainObject(asset);
        }
    }
}
