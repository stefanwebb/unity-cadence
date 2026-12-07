// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="StemMusicSet"/>: a segment table (tempo, meter, musical length, stems and their
    /// lengths) with alignment checks, the transitions matrix, then the regular fields.
    /// </summary>
    [CustomEditor(typeof(StemMusicSet))]
    public sealed class StemMusicSetEditor : UnityEditor.Editor
    {
        private static bool s_showTable = true;
        private static bool s_showMatrix = true;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var set = (StemMusicSet)target;
            s_showTable = EditorGUILayout.Foldout(s_showTable, "Segments", true);
            if (s_showTable)
            {
                var problems = new List<string>();
                foreach (var s in set.Segments)
                {
                    if (s == null) continue;
                    var seg = s.ToSegment();
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUILayout.LabelField($"{s.name}", $"{s.bpm:0.##} BPM  {s.beatsPerBar}/{s.beatUnit}  {s.lengthBars:0.##} bars = {seg.LengthSeconds:0.00} s" +
                                                                (s.loop ? "  (loops)" : string.IsNullOrEmpty(s.next) ? "  (ends)" : "  → " + s.next), EditorStyles.miniBoldLabel);
                        var needed = s.leadInSeconds + seg.LengthSeconds;
                        double first = -1;
                        foreach (var st in s.stems)
                        {
                            if (st == null) continue;
                            var len = st.clip != null ? st.clip.length : 0f;
                            EditorGUILayout.LabelField("  " + st.layer, st.clip != null ? $"{st.clip.name}  {len:0.00} s  {st.clip.frequency} Hz" : "(no clip)", EditorStyles.miniLabel);
                            if (st.clip == null) continue;
                            if (len + 0.01 < needed) problems.Add($"{s.name}/{st.layer}: clip ({len:0.00} s) is shorter than lead-in + musical length ({needed:0.00} s).");
                            if (first < 0) first = len;
                            else if (System.Math.Abs(first - len) > 0.02) problems.Add($"{s.name}/{st.layer}: stems of one segment should have equal lengths (time-aligned).");
                        }
                    }
                }
                if (problems.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Warning);
            }

            s_showMatrix = EditorGUILayout.Foldout(s_showMatrix, "Transitions matrix", true);
            if (s_showMatrix)
            {
                var names = new List<string>();
                foreach (var s in set.Segments) if (s != null) names.Add(s.name);
                var bridges = new HashSet<string>();
                foreach (var t in set.Transitions) if (t != null && !string.IsNullOrEmpty(t.bridge)) bridges.Add(t.bridge);
                MusicEditorGUI.TransitionMatrix(names, TransitionDefinition.BuildTable(set.Transitions, set.DefaultTransition), bridges);
            }

            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }
}
