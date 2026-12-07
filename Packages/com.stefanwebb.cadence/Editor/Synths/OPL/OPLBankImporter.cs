// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using StefanWebb.Cadence.Synths.OPL;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Imports OPL instrument banks (<c>.op2</c> DMX/GENMIDI, <c>.wopl</c>, <c>.ibk</c>, <c>.sbi</c>)
    /// as <see cref="OPLBankAsset"/>s for the <see cref="OPLSynthesizerAsset"/>.
    /// </summary>
    [ScriptedImporter(1, new[] { "op2", "wopl", "ibk", "sbi" })]
    public sealed class OPLBankImporter : ScriptedImporter
    {
        /// <inheritdoc/>
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var asset = ScriptableObject.CreateInstance<OPLBankAsset>();
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            try
            {
                var bytes = File.ReadAllBytes(ctx.assetPath);
                var format = OPLBankFile.Detect(bytes, ctx.assetPath);
                var bank = OPLBankFile.Load(bytes, ctx.assetPath);
                asset.SetBank(bank, format);
            }
            catch (Exception e)
            {
                ctx.LogImportError($"Could not read OPL bank '{ctx.assetPath}': {e.Message}");
                asset.SetBank(new OPLBank(), OPLBankFormat.Unknown);
            }
            ctx.AddObjectToAsset("bank", asset);
            ctx.SetMainObject(asset);
        }
    }
}
