// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="SoundBus"/>: volume with dB readout, live controls in Play mode, ducking rules and hierarchy path.</summary>
    [CustomEditor(typeof(SoundBus))]
    public sealed class SoundBusEditor : UnityEditor.Editor
    {
        private void OnEnable() => EditorApplication.update += Tick;
        private void OnDisable() => EditorApplication.update -= Tick;
        private void Tick() { if (Application.isPlaying) Repaint(); }

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var bus = (SoundBus)target;
            serializedObject.Update();

            EditorGUILayout.LabelField("Path", BusPath(bus), EditorStyles.miniLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("parent"));
            var parent = serializedObject.FindProperty("parent").objectReferenceValue as SoundBus;
            if (parent != null && parent.IsSelfOrDescendantOf(bus))
                EditorGUILayout.HelpBox("The parent chain loops back to this bus.", MessageType.Error);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(Application.isPlaying ? "Defaults" : "Volume", EditorStyles.boldLabel);
            var vol = serializedObject.FindProperty("volume");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(vol, new GUIContent("Volume"));
                GUILayout.Label(DbText(vol.floatValue), EditorStyles.miniLabel, GUILayout.Width(56f));
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("mute"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("solo"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("mixerGroup"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("persistVolume"));
            if (bus.persistVolume)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(serializedObject.FindProperty("persistenceKey"), new GUIContent("Key", "Empty = " + "Cadence.Bus." + bus.name));
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("ducking"), new GUIContent("Ducking (while this bus plays, duck…)"), true);
            serializedObject.ApplyModifiedProperties();

            if (Application.isPlaying)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Live (not saved to the asset)", EditorStyles.boldLabel);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var v = EditorGUILayout.Slider("Volume", bus.Volume, 0f, 1f);
                        if (!Mathf.Approximately(v, bus.Volume)) bus.Volume = v;
                        GUILayout.Label(DbText(bus.Volume), EditorStyles.miniLabel, GUILayout.Width(56f));
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var mute = GUILayout.Toggle(bus.Mute, "Mute", EditorStyles.miniButtonLeft);
                        if (mute != bus.Mute) bus.Mute = mute;
                        var solo = GUILayout.Toggle(bus.Solo, "Solo", EditorStyles.miniButtonRight);
                        if (solo != bus.Solo) bus.Solo = solo;
                    }
                    Meter("Effective", bus.EffectiveVolume);
                    EditorGUILayout.LabelField("Ducking", bus.CurrentDuckDb < -0.05f ? bus.CurrentDuckDb.ToString("0.0") + " dB" : "—");
                    EditorGUILayout.LabelField("Active voices", bus.ActiveVoiceCount + (bus.IsActive ? "  (active)" : ""));
                    if (bus.persistVolume && GUILayout.Button("Reset Saved Volume")) bus.ResetToDefaults();
                }
            }
        }

        private static void Meter(string label, float value)
        {
            var r = EditorGUILayout.GetControlRect();
            r = EditorGUI.PrefixLabel(r, new GUIContent(label));
            EditorGUI.ProgressBar(r, Mathf.Clamp01(value), DbText(value));
        }

        internal static string DbText(float linear) => linear <= 0.0001f ? "−∞ dB" : SoundMath.LinearToDb(linear).ToString("0.0") + " dB";

        internal static string BusPath(SoundBus bus)
        {
            var s = bus.name;
            var b = bus.Parent;
            for (var i = 0; b != null && i < 16; i++, b = b.Parent) s = b.name + " ▸ " + s;
            return s;
        }
    }
}
