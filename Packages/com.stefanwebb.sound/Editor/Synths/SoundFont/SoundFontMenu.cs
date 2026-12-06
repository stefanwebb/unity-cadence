// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.IO;
using StefanWebb.Sound.Synths.SoundFont;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>Menu items for SoundFont workflows.</summary>
    public static class SoundFontMenu
    {
        /// <summary>
        /// Writes the procedural "Sonority GM" bank as an .sf2 file into the selected Project folder, where the
        /// importer turns it into a <see cref="SoundFontAsset"/> you can assign, inspect or edit externally.
        /// </summary>
        [MenuItem("Assets/Create/Sonority/General MIDI SoundFont (.sf2)", priority = 200)]
        public static void CreateGeneralMidiSoundFont()
        {
            var folder = SelectedFolder();
            var path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + ProceduralGeneralMidiBank.BankName + ".sf2");
            try
            {
                EditorUtility.DisplayProgressBar("Sonority", "Generating the General MIDI SoundFont…", 0.3f);
                var bytes = SoundFontWriter.Write(ProceduralGeneralMidiBank.Shared);
                EditorUtility.DisplayProgressBar("Sonority", "Writing " + path, 0.8f);
                File.WriteAllBytes(path, bytes);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            AssetDatabase.ImportAsset(path);
            var asset = AssetDatabase.LoadAssetAtPath<SoundFontAsset>(path);
            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }
            Debug.Log($"[Sonority] Created {path}");
        }

        private static string SelectedFolder()
        {
            foreach (var obj in Selection.GetFiltered<Object>(SelectionMode.Assets))
            {
                var p = AssetDatabase.GetAssetPath(obj);
                if (string.IsNullOrEmpty(p)) continue;
                if (AssetDatabase.IsValidFolder(p)) return p;
                var dir = Path.GetDirectoryName(p)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(dir) && AssetDatabase.IsValidFolder(dir)) return dir;
            }
            return "Assets";
        }
    }
}
