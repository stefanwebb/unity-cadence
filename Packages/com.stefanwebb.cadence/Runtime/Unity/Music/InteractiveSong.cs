// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// An iMUSE-style interactive piece: a set of MIDI cues (location themes, variations, bridges), named parts,
    /// hooks, a transitions table (from cue → to cue: when, via which bridge, where to enter) and named commands.
    /// Played by an <see cref="InteractiveMusicPlayer"/>.
    /// <para>Decision points, hooks and actions can be written as Marker meta events inside the MIDI files or added
    /// per cue here (see <see cref="MarkerScript"/> for the syntax, e.g. <c>"A decision"</c>,
    /// <c>"b2 decision hook:suspicious keep jump:s2"</c>, <c>"end goto:Market"</c>).</para>
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Music/Interactive Song", fileName = "New Interactive Song", order = 1201)]
    public sealed class InteractiveSong : ScriptableObject
    {
        [Tooltip("The cues (MIDI files) of this piece.")]
        [SerializeField] private List<InteractiveCueDefinition> cues = new List<InteractiveCueDefinition>();

        [Tooltip("Cue played by Play() when none is given.")]
        [SerializeField] private string initialCue;

        [Tooltip("Named parts (channels) for marker scripts and SetPartEnabled(name, ...).")]
        [SerializeField] private List<MusicPartDefinition> parts = new List<MusicPartDefinition>();

        [Tooltip("Hooks the music responds to (documentation for designers and the debugger).")]
        [SerializeField] private List<MusicHookDefinition> hooks = new List<MusicHookDefinition>();

        [Tooltip("Transition rules. The most specific match wins: exact pair, then * → to, then from → *, then the default.")]
        [SerializeField] private List<TransitionDefinition> transitions = new List<TransitionDefinition>();

        [Tooltip("Used when no rule matches.")]
        [SerializeField] private TransitionDefinition defaultTransition = new TransitionDefinition();

        [Tooltip("Named commands for Trigger(id): when a condition is met in the music, run actions.")]
        [SerializeField] private List<MusicCommandDefinition> commands = new List<MusicCommandDefinition>();

        /// <summary>The cues.</summary>
        public List<InteractiveCueDefinition> Cues => cues;

        /// <summary>The cue played first.</summary>
        public string InitialCue
        {
            get => !string.IsNullOrEmpty(initialCue) ? initialCue : cues.Count > 0 ? cues[0].name : null;
            set => initialCue = value;
        }

        /// <summary>Named parts.</summary>
        public List<MusicPartDefinition> Parts => parts;

        /// <summary>Documented hooks.</summary>
        public List<MusicHookDefinition> Hooks => hooks;

        /// <summary>Transition rows.</summary>
        public List<TransitionDefinition> Transitions => transitions;

        /// <summary>The default transition.</summary>
        public TransitionDefinition DefaultTransition
        {
            get => defaultTransition ?? (defaultTransition = new TransitionDefinition());
            set => defaultTransition = value;
        }

        /// <summary>Named commands.</summary>
        public List<MusicCommandDefinition> Commands => commands;

        /// <summary>The channel mask of a named part (case-insensitive), or −1.</summary>
        public int ResolvePart(string partName)
        {
            if (parts == null || string.IsNullOrEmpty(partName)) return -1;
            foreach (var p in parts)
                if (p != null && string.Equals(p.name, partName, StringComparison.OrdinalIgnoreCase)) return p.Mask;
            return -1;
        }

        /// <summary>A cue definition by name, or null.</summary>
        public InteractiveCueDefinition FindCue(string cueName)
        {
            foreach (var c in cues) if (c != null && string.Equals(c.name, cueName, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        /// <summary>
        /// Compiles every cue (main thread). Problems (missing files, marker script errors) are added to
        /// <paramref name="warnings"/> if given.
        /// </summary>
        public List<InteractiveCue> BuildCues(MusicHookTable hookTable, List<string> warnings = null)
        {
            var result = new List<InteractiveCue>();
            foreach (var def in cues)
            {
                var cue = BuildCue(def, hookTable, warnings);
                if (cue != null) result.Add(cue);
            }
            return result;
        }

        /// <summary>Compiles one cue definition, or returns null (with a warning) if it has no valid MIDI file.</summary>
        public InteractiveCue BuildCue(InteractiveCueDefinition def, MusicHookTable hookTable, List<string> warnings = null)
        {
            if (def == null) return null;
            var seq = def.song != null ? def.song.Sequence : null;
            if (seq == null)
            {
                warnings?.Add($"Cue '{def.name}': no valid MIDI file.");
                return null;
            }
            var extra = new List<CueMarker>();
            if (def.markers != null)
                foreach (var m in def.markers)
                    if (m != null && !string.IsNullOrWhiteSpace(m.script)) extra.Add(CueMarker.AtBar(seq, m.bar, m.beat, m.script));
            var cue = new InteractiveCue(def.name, seq, hookTable, extra.Count > 0 ? extra : null, ResolvePart)
            {
                Loop = def.loop && !def.isBridge,
                IsBridge = def.isBridge,
                NextCue = string.IsNullOrEmpty(def.nextCue) ? null : def.nextCue,
                EntryMarker = string.IsNullOrEmpty(def.entryMarker) ? null : def.entryMarker,
            };
            if (warnings != null) foreach (var w in cue.Warnings) warnings.Add($"Cue '{def.name}': {w}");
            return cue;
        }

        /// <summary>Builds the transitions table.</summary>
        public TransitionTable BuildTransitions() => TransitionDefinition.BuildTable(transitions, defaultTransition);

        /// <summary>The command with this id compiled for the engine, or null. <paramref name="error"/> describes script problems.</summary>
        public MusicCommand BuildCommand(string id, out string error)
        {
            error = null;
            foreach (var c in commands)
            {
                if (c == null || !string.Equals(c.id, id, StringComparison.OrdinalIgnoreCase)) continue;
                var cmd = MusicCommand.Parse(c.id, c.when, string.IsNullOrEmpty(c.marker) ? null : c.marker, c.actions, ResolvePart, out error);
                cmd.Repeat = c.repeat;
                return cmd;
            }
            error = $"No command '{id}'.";
            return null;
        }
    }
}
