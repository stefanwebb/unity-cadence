// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using System.IO;
using StefanWebb.Cadence.Synths.LA;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Editor helpers for writing LA (MT-32-format) SysEx (.syx) files into the project.</summary>
    internal static class LASyxFiles
    {
        /// <summary>
        /// Asks for a path inside the project, writes the messages as a .syx file, imports it and
        /// returns the imported <see cref="SysExAsset"/> (null if cancelled).
        /// </summary>
        public static SysExAsset SaveToProject(IEnumerable<byte[]> messages, string title, string defaultName)
        {
            var path = EditorUtility.SaveFilePanelInProject(title, defaultName, "syx",
                "Choose where to save the SysEx file. It can be added to an LA-like synthesizer's Startup SysEx list.");
            if (string.IsNullOrEmpty(path)) return null;
            var bytes = LASysEx.Concat(messages);
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var asset = AssetDatabase.LoadAssetAtPath<SysExAsset>(path);
            Debug.Log($"[Cadence] Wrote {bytes.Length} bytes of LA SysEx to {path}");
            return asset;
        }

        /// <summary>
        /// A synthesizer with the asset's settings and start-up SysEx applied (the running instance in
        /// Play mode if there is one, otherwise a temporary instance). <paramref name="temporary"/> is
        /// true for the latter.
        /// </summary>
        public static LASynthesizer GetOrCreateInstance(LASynthesizerAsset asset, out bool temporary)
        {
            if (asset != null && Application.isPlaying && asset.TryGetRunningInstance(out var running))
            {
                temporary = false;
                return running;
            }
            var s = asset != null ? asset.CreateLA() : new LASynthesizer();
            s.Initialize(32000);
            if (asset != null) asset.ClearInstanceTracking();
            temporary = true;
            return s;
        }
    }
}
