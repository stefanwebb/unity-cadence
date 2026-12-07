// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Imports .syx files as <see cref="SysExAsset"/>.</summary>
    [ScriptedImporter(1, "syx")]
    public sealed class SysExImporter : ScriptedImporter
    {
        /// <summary>
        /// Reads the whole <c>.syx</c> file into a <see cref="SysExAsset"/> (named after the file) and makes it the
        /// main object of the import. The bytes are stored as they are; split them into F0…F7 messages with
        /// <see cref="SysExAsset.GetMessages"/>.
        /// </summary>
        /// <param name="ctx">The import context Unity passes in.</param>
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
