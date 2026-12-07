// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="InteractiveSong"/>: the usual fields plus a validation report, a per-cue overview
    /// of decision points, hooks and actions (from the MIDI files and the asset), the hook list and the
    /// transitions matrix.
    /// </summary>
    [CustomEditor(typeof(InteractiveSong))]
    public sealed class InteractiveSongEditor : UnityEditor.Editor
    {
        private static bool s_showSyntax;
        private static bool s_showMarkers = true;
        private static bool s_showMatrix = true;
        private readonly Dictionary<string, bool> _cueFold = new Dictionary<string, bool>();
        private List<InteractiveCue> _cues;
        private readonly List<string> _warnings = new List<string>();
        private MusicHookTable _hooks;
        private int _hash;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var song = (InteractiveSong)target;
            s_showSyntax = EditorGUILayout.Foldout(s_showSyntax, "Marker syntax", true);
            if (s_showSyntax)
            {
                EditorGUILayout.HelpBox(
                    "Marker text (in the MIDI file or added below): whitespace-separated tokens.\n" +
                    "  LABEL                 first bare word = the marker's label\n" +
                    "  decision[:GROUP]      a decision point (transitions happen here)\n" +
                    "  hook:ID[=N] [keep]    run the actions only if hook ID is armed (or == N)\n" +
                    "  jump:LABEL            jump to a marker\n" +
                    "  cue:NAME / goto:NAME  switch cue now / request cue via the transitions table\n" +
                    "  enable:P  disable:P   parts on/off (P = all, 3, 3,4, 0-5 or a part name)\n" +
                    "  volume:P=V[/D]        fade parts (D beats; 2s seconds; 1bar bars)\n" +
                    "  transpose:P=±N        transpose parts (transpose:song=N for everything)\n" +
                    "  program:P=N           change instrument (-1 = song's)\n" +
                    "  sethook:ID=N  tempo:X  notify:TEXT  stop\n" +
                    "Example: \"m2 decision hook:suspicious keep jump:s2\"", MessageType.None);
            }

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            var changed = EditorGUI.EndChangeCheck();
            serializedObject.ApplyModifiedProperties();

            var hash = ComputeHash(song);
            if (_cues == null || changed || hash != _hash) Compile(song, hash);

            EditorGUILayout.Space();
            if (_warnings.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", _warnings), MessageType.Warning);
            else if (_cues.Count > 0) EditorGUILayout.HelpBox($"{_cues.Count} cues compiled, no problems.", MessageType.Info);

            s_showMarkers = EditorGUILayout.Foldout(s_showMarkers, "Cue overview (decision points, hooks, actions)", true);
            if (s_showMarkers)
            {
                foreach (var cue in _cues)
                {
                    _cueFold.TryGetValue(cue.Name, out var open);
                    var seq = cue.Sequence;
                    var title = $"{cue.Name}{(cue.IsBridge ? " (bridge)" : "")} — {seq.BarCount} bars, {seq.TempoMap.InitialBpm:0.#} BPM, {cue.DecisionPoints.Count} decision points";
                    open = EditorGUILayout.Foldout(open, title, true);
                    _cueFold[cue.Name] = open;
                    if (!open) continue;
                    EditorGUI.indentLevel++;
                    foreach (var m in cue.Markers)
                    {
                        var s = m.Script;
                        if (!s.IsInteractive && !s.IsLoopMarker && s.Label == null) continue;
                        var pos = seq.TempoMap.TicksToMusicalPosition(m.Tick);
                        var kind = s.IsLoopMarker ? "loop" : s.IsDecisionPoint ? "DP" + (s.DecisionGroup != null ? ":" + s.DecisionGroup : "") : "";
                        var hook = s.HasHook ? $"if {s.HookName}{(s.HookValue == MarkerScript.AnyValue ? "" : "=" + s.HookValue)}{(s.KeepHook ? " (keep)" : "")}: " : "";
                        var actions = s.Actions.Length > 0 ? string.Join(" ", s.Actions) : "";
                        EditorGUILayout.LabelField($"{pos.Bar + 1}.{pos.Beat + 1}", $"{s.Label ?? ""}  {kind}  {hook}{actions}", EditorStyles.miniLabel);
                    }
                    EditorGUI.indentLevel--;
                }
            }

            if (_hooks != null && _hooks.Count > 0)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Hooks used", EditorStyles.boldLabel);
                var names = new List<string>();
                _hooks.GetNames(names);
                EditorGUILayout.LabelField(string.Join(", ", names), EditorStyles.wordWrappedLabel);
            }

            EditorGUILayout.Space();
            s_showMatrix = EditorGUILayout.Foldout(s_showMatrix, "Transitions matrix", true);
            if (s_showMatrix)
            {
                var names = new List<string>();
                var bridges = new HashSet<string>();
                foreach (var c in song.Cues)
                {
                    if (c == null) continue;
                    names.Add(c.name);
                    if (c.isBridge) bridges.Add(c.name);
                }
                MusicEditorGUI.TransitionMatrix(names, song.BuildTransitions(), bridges);
            }
        }

        private static int ComputeHash(InteractiveSong song)
        {
            var h = song.Cues.Count;
            foreach (var c in song.Cues)
            {
                if (c == null) continue;
                h = h * 31 + (c.song != null ? c.song.GetHashCode() : 0);
                h = h * 31 + (c.markers?.Count ?? 0);
            }
            return h;
        }

        private void Compile(InteractiveSong song, int hash)
        {
            _hash = hash;
            _warnings.Clear();
            _hooks = new MusicHookTable();
            _cues = song.BuildCues(_hooks, _warnings);
            var names = new HashSet<string>();
            foreach (var c in song.Cues)
                if (c != null && !names.Add(c.name)) _warnings.Add($"Duplicate cue name '{c.name}'.");
            foreach (var t in song.Transitions)
            {
                if (t == null) continue;
                if (!string.IsNullOrEmpty(t.bridge) && song.FindCue(t.bridge) == null) _warnings.Add($"Transition {t.from} → {t.to}: bridge '{t.bridge}' is not a cue.");
                if (t.from != "*" && !string.IsNullOrEmpty(t.from) && song.FindCue(t.from) == null) _warnings.Add($"Transition from unknown cue '{t.from}'.");
                if (t.to != "*" && !string.IsNullOrEmpty(t.to) && song.FindCue(t.to) == null) _warnings.Add($"Transition to unknown cue '{t.to}'.");
            }
            foreach (var cmd in song.Commands)
            {
                if (cmd == null) continue;
                song.BuildCommand(cmd.id, out var err);
                if (err != null) _warnings.Add($"Command '{cmd.id}': {err}");
            }
        }
    }
}
