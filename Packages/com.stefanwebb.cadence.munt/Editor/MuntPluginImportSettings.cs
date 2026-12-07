// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;

namespace StefanWebb.Cadence.Munt.Editor
{
    /// <summary>
    /// Gives a freshly built libmt32emu the right plugin platform settings the first time Unity imports it, based on
    /// the folder the build script copied it to: <c>Plugins/macOS</c> (Editor + macOS player, any CPU),
    /// <c>Plugins/Windows/x86_64</c> (Editor + Windows 64-bit player) or <c>Plugins/Linux/x86_64</c> (Editor + Linux
    /// player). Each library is configured once (marked in the importer's user data); settings you change by hand
    /// afterwards are left alone.
    /// </summary>
    public sealed class MuntPluginImportSettings : AssetPostprocessor
    {
        private const string PluginRoot = "Packages/com.stefanwebb.cadence.munt/Plugins/";
        private const string Marker = "cadence-munt-platforms-v1";
        // Also matches libraries configured before the product rename, so they are not reconfigured.
        private const string MarkerSuffix = "munt-platforms-v1";

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported)
            {
                if (!path.StartsWith(PluginRoot)) continue;
                if (!(AssetImporter.GetAtPath(path) is PluginImporter plugin) || !plugin.isNativePlugin) continue;
                if (plugin.userData != null && plugin.userData.Contains(MarkerSuffix)) continue;

                var sub = path.Substring(PluginRoot.Length);
                if (sub.StartsWith("macOS/"))
                    Configure(plugin, "OSX", "AnyCPU", BuildTarget.StandaloneOSX);
                else if (sub.StartsWith("Windows/x86_64/"))
                    Configure(plugin, "Windows", "x86_64", BuildTarget.StandaloneWindows64);
                else if (sub.StartsWith("Linux/x86_64/"))
                    Configure(plugin, "Linux", "x86_64", BuildTarget.StandaloneLinux64);
            }
        }

        private static void Configure(PluginImporter plugin, string editorOs, string cpu, BuildTarget player)
        {
            plugin.SetCompatibleWithAnyPlatform(false);
            plugin.SetCompatibleWithEditor(true);
            plugin.SetEditorData("OS", editorOs);
            plugin.SetEditorData("CPU", cpu);
            plugin.SetCompatibleWithPlatform(player, true);
            plugin.SetPlatformData(player, "CPU", cpu);
            plugin.userData = Marker;
            plugin.SaveAndReimport();
        }
    }
}
