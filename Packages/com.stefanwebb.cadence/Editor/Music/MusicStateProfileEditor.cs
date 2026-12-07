// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="MusicStateProfile"/>: a states × layers volume table (editable), a parameter
    /// preview and validation, above the regular fields.
    /// </summary>
    [CustomEditor(typeof(MusicStateProfile))]
    public sealed class MusicStateProfileEditor : UnityEditor.Editor
    {
        private static bool s_showTable = true;
        private static bool s_showPreview;
        private readonly Dictionary<string, float> _preview = new Dictionary<string, float>();
        private string _previewState;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var p = (MusicStateProfile)target;
            s_showTable = EditorGUILayout.Foldout(s_showTable, "States × layers", true);
            if (s_showTable) MusicEditorGUI.StateLayerGrid(p, p.Layers, p.States);

            var problems = Validate(p);
            if (problems.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Warning);

            s_showPreview = EditorGUILayout.Foldout(s_showPreview, "Preview the mix", true);
            if (s_showPreview) DrawPreview(p);

            EditorGUILayout.Space();
            DrawDefaultInspector();
        }

        private void DrawPreview(MusicStateProfile p)
        {
            var names = new List<string>();
            foreach (var s in p.States) if (s != null) names.Add(s.name);
            if (names.Count == 0) return;
            var idx = Mathf.Max(0, names.IndexOf(_previewState ?? p.InitialState));
            idx = EditorGUILayout.Popup("State", idx, names.ToArray());
            _previewState = names[idx];
            foreach (var par in p.Parameters)
            {
                if (par == null) continue;
                if (!_preview.TryGetValue(par.name, out var v)) v = par.defaultValue;
                _preview[par.name] = EditorGUILayout.Slider(par.name, v, par.min, par.max > par.min ? par.max : par.min + 1);
            }
            var sm = p.CreateStateMachine();
            sm.SetState(_previewState);
            foreach (var kv in _preview) sm.SetParameter(kv.Key, kv.Value);
            sm.SnapToTargets();
            for (var i = 0; i < sm.Layers.Count; i++)
                EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), sm.GetLayerVolume(i), $"{sm.Layers[i].Name}  {sm.GetLayerVolume(i):0.00}");
            var st = sm.CurrentState;
            if (st != null && !string.IsNullOrEmpty(sm.Song)) EditorGUILayout.LabelField("Song", sm.Song);
        }

        private static List<string> Validate(MusicStateProfile p)
        {
            var list = new List<string>();
            var layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in p.Layers)
                if (l != null && !layers.Add(l.name)) list.Add($"Duplicate layer '{l.name}'.");
            var states = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in p.States)
            {
                if (s == null) continue;
                if (!states.Add(s.name)) list.Add($"Duplicate state '{s.name}'.");
                foreach (var lv in s.layers)
                    if (lv != null && !layers.Contains(lv.layer)) list.Add($"State '{s.name}' sets unknown layer '{lv.layer}'.");
            }
            foreach (var m in p.Mappings)
                if (m != null && !layers.Contains(m.layer)) list.Add($"Mapping '{m.parameter}' targets unknown layer '{m.layer}'.");
            if (!string.IsNullOrEmpty(p.InitialState) && !states.Contains(p.InitialState)) list.Add($"Initial state '{p.InitialState}' does not exist.");
            return list;
        }
    }
}
