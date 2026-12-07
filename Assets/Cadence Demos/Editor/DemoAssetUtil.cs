// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;

namespace Cadence.Demos.Editor
{
    /// <summary>Helpers for creating demo assets idempotently (stable GUIDs across rebuilds) and setting serialized fields.</summary>
    internal static class DemoAssetUtil
    {
        public const string Root = "Assets/Cadence Demos";
        public const string Gen = Root + "/Generated";

        public static string GenPath(string sub, string file)
        {
            var dir = Gen + "/" + sub;
            EnsureFolder(dir);
            return dir + "/" + file;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>Saves <paramref name="fresh"/> at <paramref name="path"/>, overwriting an existing asset in place (keeps its GUID).</summary>
        public static T Save<T>(T fresh, string path) where T : UnityEngine.Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                var name = existing.name;
                EditorUtility.CopySerialized(fresh, existing);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                if (fresh != existing && !AssetDatabase.Contains(fresh)) UnityEngine.Object.DestroyImmediate(fresh);
                return existing;
            }
            fresh.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(fresh, path);
            return fresh;
        }

        /// <summary>Writes a mono 16-bit WAV (only if the content changed) and returns the imported clip.</summary>
        public static AudioClip Wav(string name, float[] samples, bool streaming = false)
        {
            var path = GenPath("Audio", name + ".wav");
            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                WavFile.Write(ms, samples, 1, DemoClipSynth.Rate);
                bytes = ms.ToArray();
            }
            var full = Path.GetFullPath(path);
            if (!File.Exists(full) || !SameBytes(File.ReadAllBytes(full), bytes))
            {
                File.WriteAllBytes(full, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                var s = importer.defaultSampleSettings;
                var want = streaming ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                if (s.loadType != want || s.compressionFormat != AudioCompressionFormat.Vorbis)
                {
                    s.loadType = want;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.7f;
                    importer.defaultSampleSettings = s;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>An sfxr clip asset from a preset and seed, optionally tweaked.</summary>
        public static SfxrClipAsset Sfxr(string name, SfxrPreset preset, int seed, Action<SfxrParams> tweak = null)
        {
            var a = ScriptableObject.CreateInstance<SfxrClipAsset>();
            a.parameters = SfxrPresets.Create(preset, seed);
            tweak?.Invoke(a.parameters);
            a.parameters.Validate();
            a.generateOnLoad = true;
            return Save(a, GenPath("Sfxr", name + ".asset"));
        }

        /// <summary>A sound event with entries (clips or sfxr assets) and a configure callback.</summary>
        public static SoundEvent Event(string name, IEnumerable<UnityEngine.Object> sources, Action<SoundEvent> configure = null)
        {
            var e = ScriptableObject.CreateInstance<SoundEvent>();
            foreach (var o in sources)
                e.entries.Add(new SoundEventEntry { clip = o as AudioClip, sfxr = o as SfxrClipAsset, weight = 1f });
            configure?.Invoke(e);
            return Save(e, GenPath("Sound Events", name + ".asset"));
        }

        /// <summary>Sets a serialized field by name (int, float, bool, string, enum, object reference, vectors, colour).</summary>
        public static void Set(UnityEngine.Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) throw new ArgumentException("No serialized field '" + field + "' on " + target.GetType().Name);
            Assign(p, value);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Assign(SerializedProperty p, object value)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: p.intValue = Convert.ToInt32(value); break;
                case SerializedPropertyType.Float: p.floatValue = Convert.ToSingle(value); break;
                case SerializedPropertyType.Boolean: p.boolValue = (bool)value; break;
                case SerializedPropertyType.String: p.stringValue = (string)value; break;
                case SerializedPropertyType.Enum: p.intValue = Convert.ToInt32(value); break;
                case SerializedPropertyType.ObjectReference: p.objectReferenceValue = (UnityEngine.Object)value; break;
                case SerializedPropertyType.Vector2: p.vector2Value = (Vector2)value; break;
                case SerializedPropertyType.Vector3: p.vector3Value = (Vector3)value; break;
                case SerializedPropertyType.Color: p.colorValue = (Color)value; break;
                case SerializedPropertyType.LayerMask: p.intValue = Convert.ToInt32(value); break;
                case SerializedPropertyType.Generic when p.isArray && value is System.Collections.IList list:
                    p.arraySize = list.Count;
                    for (var i = 0; i < list.Count; i++) Assign(p.GetArrayElementAtIndex(i), list[i]);
                    break;
                default: throw new ArgumentException("Unsupported field type " + p.propertyType + " for " + p.propertyPath);
            }
        }
    }
}
