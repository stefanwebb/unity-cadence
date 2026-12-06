// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using System.IO;
using StefanWebb.Sound.Sfxr;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>Asset-creation menu items for the sound-effects system.</summary>
    public static class SfxAssetMenus
    {
        /// <summary>Creates Master, Music, SFX, UI, Voice and Ambience buses (Voice ducks Music) in the selected folder.</summary>
        [MenuItem("Assets/Create/Sonority/Bus Hierarchy (Master, Music, SFX, UI, Voice, Ambience)", priority = 1101)]
        public static void CreateBusHierarchy()
        {
            var folder = SelectedFolder();
            var sub = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(folder, "Sound Buses"));

            var master = CreateBus(sub, "Master", null);
            var music = CreateBus(sub, "Music", master);
            var sfx = CreateBus(sub, "SFX", master);
            var ui = CreateBus(sub, "UI", master);
            var voice = CreateBus(sub, "Voice", master);
            var ambience = CreateBus(sub, "Ambience", master);
            foreach (var b in new[] { master, music, sfx, ui, voice, ambience }) b.persistVolume = true;
            voice.DuckingRules.Add(new DuckingRule { target = music, duckDb = -9f, attack = 0.15f, hold = 0.3f, release = 0.8f });
            voice.DuckingRules.Add(new DuckingRule { target = ambience, duckDb = -6f, attack = 0.15f, hold = 0.3f, release = 0.8f });
            foreach (var b in new[] { master, music, sfx, ui, voice, ambience }) EditorUtility.SetDirty(b);
            AssetDatabase.SaveAssets();
            Selection.activeObject = master;
            EditorGUIUtility.PingObject(master);
        }

        private static SoundBus CreateBus(string folder, string name, SoundBus parent)
        {
            var b = ScriptableObject.CreateInstance<SoundBus>();
            b.Parent = parent;
            AssetDatabase.CreateAsset(b, $"{folder}/{name}.asset");
            return b;
        }

        /// <summary>Creates one Sound Event containing every selected AudioClip / Sfxr Clip.</summary>
        [MenuItem("Assets/Create/Sonority/Sound Event From Selected Clips", priority = 1100)]
        public static void CreateEventFromClips()
        {
            var sources = new List<Object>();
            foreach (var o in Selection.objects) if (o is AudioClip || o is SfxrClipAsset) sources.Add(o);
            if (sources.Count == 0) return;
            var first = AssetDatabase.GetAssetPath(sources[0]);
            var path = AssetDatabase.GenerateUniqueAssetPath(Path.GetDirectoryName(first)?.Replace('\\', '/') + "/" + CommonName(sources) + ".asset");
            var evt = ScriptableObject.CreateInstance<SoundEvent>();
            var anyStereo = false;
            foreach (var o in sources)
            {
                evt.entries.Add(new SoundEventEntry { clip = o as AudioClip, sfxr = o as SfxrClipAsset, weight = 1f });
                if (o is AudioClip c && c.channels > 1) anyStereo = true;
            }
            if (sources.Count > 1) evt.pitch = new Vector2(0.96f, 1.04f);
            if (anyStereo) evt.spatialMode = SoundSpatialMode.TwoD;
            AssetDatabase.CreateAsset(evt, path);
            AssetDatabase.SaveAssets();
            Selection.activeObject = evt;
        }

        [MenuItem("Assets/Create/Sonority/Sound Event From Selected Clips", true)]
        private static bool ValidateCreateEventFromClips()
        {
            foreach (var o in Selection.objects) if (o is AudioClip || o is SfxrClipAsset) return true;
            return false;
        }

        /// <summary>Creates an Sfxr Clip with a random preset variation.</summary>
        [MenuItem("Assets/Create/Sonority/Sfxr Clip (Random Preset)", priority = 1103)]
        public static void CreateRandomSfxr()
        {
            var preset = (SfxrPreset)Random.Range(0, SfxrPresets.Count); // int max is exclusive
            var asset = ScriptableObject.CreateInstance<SfxrClipAsset>();
            asset.parameters = SfxrPresets.Create(preset, Random.Range(0, int.MaxValue));
            var path = AssetDatabase.GenerateUniqueAssetPath(SelectedFolder() + "/" + SfxrPresets.DisplayName(preset).Replace(" / ", " ") + ".asset");
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
        }

        private static string CommonName(List<Object> objs)
        {
            var n = objs[0].name;
            if (objs.Count == 1) return n;
            var len = n.Length;
            foreach (var o in objs)
            {
                var m = o.name;
                var i = 0;
                while (i < len && i < m.Length && m[i] == n[i]) i++;
                len = i;
            }
            var common = n.Substring(0, len).TrimEnd(' ', '_', '-', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            return string.IsNullOrEmpty(common) ? "New Sound Event" : common;
        }

        private static string SelectedFolder()
        {
            var path = "Assets";
            foreach (var o in Selection.GetFiltered<Object>(SelectionMode.Assets))
            {
                var p = AssetDatabase.GetAssetPath(o);
                if (string.IsNullOrEmpty(p)) continue;
                path = AssetDatabase.IsValidFolder(p) ? p : Path.GetDirectoryName(p)?.Replace('\\', '/');
                break;
            }
            return path;
        }
    }
}
