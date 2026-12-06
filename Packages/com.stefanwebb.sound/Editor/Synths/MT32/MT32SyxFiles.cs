// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using System.IO;
using StefanWebb.Sound.Synths.MT32;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>Editor helpers for writing MT-32 SysEx (.syx) files into the project.</summary>
    internal static class MT32SyxFiles
    {
        /// <summary>
        /// Asks for a path inside the project, writes the messages as a .syx file, imports it and
        /// returns the imported <see cref="SysExAsset"/> (null if cancelled).
        /// </summary>
        public static SysExAsset SaveToProject(IEnumerable<byte[]> messages, string title, string defaultName)
        {
            var path = EditorUtility.SaveFilePanelInProject(title, defaultName, "syx",
                "Choose where to save the MT-32 SysEx file. It can be added to an MT-32 synthesizer's Startup SysEx list.");
            if (string.IsNullOrEmpty(path)) return null;
            var bytes = MT32SysEx.Concat(messages);
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var asset = AssetDatabase.LoadAssetAtPath<SysExAsset>(path);
            Debug.Log($"[Sonority] Wrote {bytes.Length} bytes of MT-32 SysEx to {path}");
            return asset;
        }

        /// <summary>
        /// A synthesizer with the asset's settings and start-up SysEx applied (the running instance in
        /// Play mode if there is one, otherwise a temporary instance). <paramref name="temporary"/> is
        /// true for the latter.
        /// </summary>
        public static MT32Synthesizer GetOrCreateInstance(MT32SynthesizerAsset asset, out bool temporary)
        {
            if (asset != null && Application.isPlaying && asset.TryGetRunningInstance(out var running))
            {
                temporary = false;
                return running;
            }
            var s = asset != null ? asset.CreateMT32() : new MT32Synthesizer();
            s.Initialize(32000);
            if (asset != null) asset.ClearInstanceTracking();
            temporary = true;
            return s;
        }
    }
}
