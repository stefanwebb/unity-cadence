// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>Imports .syx files as <see cref="SysExAsset"/>.</summary>
    [ScriptedImporter(1, "syx")]
    public sealed class SysExImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var asset = ScriptableObject.CreateInstance<SysExAsset>();
            asset.SetBytes(File.ReadAllBytes(ctx.assetPath));
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            ctx.AddObjectToAsset("sysex", asset);
            ctx.SetMainObject(asset);
        }
    }
}
