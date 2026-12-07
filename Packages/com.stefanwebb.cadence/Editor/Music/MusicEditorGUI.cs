// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Shared drawing helpers for the music inspectors.</summary>
    internal static class MusicEditorGUI
    {
        private static GUIStyle s_cell;
        private static GUIStyle s_header;

        private static GUIStyle Cell => s_cell ?? (s_cell = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, wordWrap = true, clipping = TextClipping.Clip });

        private static GUIStyle Header => s_header ?? (s_header = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip });

        /// <summary>Short text for a timing.</summary>
        public static string Short(MusicTiming t)
        {
            switch (t)
            {
                case MusicTiming.Immediate: return "now";
                case MusicTiming.NextBeat: return "beat";
                case MusicTiming.NextBar: return "bar";
                case MusicTiming.NextDecisionPoint: return "DP";
                default: return "end";
            }
        }

        /// <summary>Draws a from × to matrix of resolved transition rules (rows = from, columns = to).</summary>
        public static void TransitionMatrix(IList<string> names, TransitionTable table, ICollection<string> bridges)
        {
            if (names.Count == 0) return;
            var visible = new List<string>();
            foreach (var n in names) if (bridges == null || !bridges.Contains(n)) visible.Add(n);
            const float head = 90f;
            var cellW = Mathf.Clamp((EditorGUIUtility.currentViewWidth - head - 40) / Math.Max(1, visible.Count), 46f, 110f);
            const float cellH = 30f;
            var rect = GUILayoutUtility.GetRect(head + cellW * visible.Count, cellH * (visible.Count + 1) - 12);
            var y = rect.y;
            GUI.Label(new Rect(rect.x, y, head, 18), "from ↓  to →", EditorStyles.miniLabel);
            for (var c = 0; c < visible.Count; c++) GUI.Label(new Rect(rect.x + head + c * cellW, y, cellW, 18), visible[c], Header);
            y += 18;
            for (var r = 0; r < visible.Count; r++)
            {
                GUI.Label(new Rect(rect.x, y, head, cellH), visible[r], EditorStyles.miniBoldLabel);
                for (var c = 0; c < visible.Count; c++)
                {
                    var cell = new Rect(rect.x + head + c * cellW + 1, y + 1, cellW - 2, cellH - 2);
                    if (r == c)
                    {
                        EditorGUI.DrawRect(cell, new Color(0.2f, 0.2f, 0.2f, 0.5f));
                        continue;
                    }
                    var rule = table.Resolve(visible[r], visible[c]);
                    var specific = rule != table.Default;
                    EditorGUI.DrawRect(cell, specific ? new Color(0.25f, 0.45f, 0.3f, 0.45f) : new Color(0.3f, 0.3f, 0.3f, 0.3f));
                    var text = Short(rule.Timing) + (string.IsNullOrEmpty(rule.Bridge) ? "" : "\nvia " + rule.Bridge);
                    GUI.Label(cell, new GUIContent(text, rule.ToString()), Cell);
                }
                y += cellH;
            }
            EditorGUILayout.LabelField("Green = explicit rule, grey = default. Hover a cell for details.", EditorStyles.miniLabel);
        }

        /// <summary>A layers × states volume grid. Returns true if a value changed (already applied to the definitions).</summary>
        public static bool StateLayerGrid(UnityEngine.Object undoTarget, List<MusicLayerDefinition> layers, List<MusicStateDefinition> states)
        {
            if (layers.Count == 0 || states.Count == 0) return false;
            var changed = false;
            const float head = 100f;
            var cellW = Mathf.Clamp((EditorGUIUtility.currentViewWidth - head - 40) / Math.Max(1, layers.Count), 44f, 90f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("state ↓  layer →", EditorStyles.miniLabel, GUILayout.Width(head));
                foreach (var l in layers) GUILayout.Label(l?.name ?? "", Header, GUILayout.Width(cellW));
            }
            foreach (var s in states)
            {
                if (s == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    var label = s.name + (s.additive ? " (+)" : "") + $"  p{s.priority}";
                    GUILayout.Label(new GUIContent(label, $"priority {s.priority}, fade {s.fadeTime} {s.fadeUnit}" + (string.IsNullOrEmpty(s.song) ? "" : ", song " + s.song)), EditorStyles.miniBoldLabel, GUILayout.Width(head));
                    foreach (var l in layers)
                    {
                        if (l == null) continue;
                        var entry = s.Find(l.name);
                        var listed = entry != null;
                        var value = listed ? entry.volume : s.additive ? float.NaN : s.defaultLayerVolume;
                        var text = float.IsNaN(value) ? "" : value.ToString("0.##");
                        GUI.color = listed ? Color.white : new Color(1, 1, 1, 0.45f);
                        var newText = EditorGUILayout.DelayedTextField(text, GUILayout.Width(cellW));
                        GUI.color = Color.white;
                        if (newText == text) continue;
                        Undo.RecordObject(undoTarget, "Edit State Layer Volume");
                        if (string.IsNullOrWhiteSpace(newText)) s.layers.RemoveAll(x => x != null && string.Equals(x.layer, l.name, StringComparison.OrdinalIgnoreCase));
                        else if (float.TryParse(newText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                        {
                            if (entry == null) s.layers.Add(entry = new LayerVolumeDefinition { layer = l.name });
                            entry.volume = Mathf.Clamp01(v);
                        }
                        EditorUtility.SetDirty(undoTarget);
                        changed = true;
                    }
                }
            }
            EditorGUILayout.LabelField("Faded values are not listed by the state (inherited for additive (+) states, else the default). Clear a cell to unlist.", EditorStyles.wordWrappedMiniLabel);
            return changed;
        }

        /// <summary>Live status box for a music player in play mode.</summary>
        public static void LiveStatus(IMusicPlayer player, MonoBehaviour target, MusicDebugInfo info)
        {
            if (!Application.isPlaying || player == null) return;
            player.GetDebugInfo(info);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Live", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Cue / segment", info.Cue ?? "—");
                EditorGUILayout.LabelField("State", info.State ?? "—");
                if (info.PendingCue != null) EditorGUILayout.LabelField("Pending", $"{info.PendingCue} ({info.PendingWhen})");
                if (player.TryGetMusicPosition(out var p)) EditorGUILayout.LabelField("Position", $"{p.Bar + 1}:{p.Beat + 1}  {p.Bpm:0.#} BPM");
                foreach (var l in info.Layers)
                {
                    var r = EditorGUILayout.GetControlRect();
                    EditorGUI.ProgressBar(r, Mathf.Clamp01(l.Volume), $"{l.Name}  {l.Volume:0.00}");
                }
                if (GUILayout.Button("Open Music Debugger")) MusicDebuggerWindow.Open(target);
            }
        }
    }
}
