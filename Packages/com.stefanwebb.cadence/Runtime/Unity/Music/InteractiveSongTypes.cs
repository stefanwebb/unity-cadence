// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>One cue of an <see cref="InteractiveSong"/>: a MIDI file plus extra markers and settings.</summary>
    [Serializable]
    public sealed class InteractiveCueDefinition
    {
        /// <summary>Cue name (unique within the song; used by transitions, <c>cue:</c>/<c>goto:</c> actions and the game).</summary>
        [Tooltip("Unique name of the cue (used by transitions, cue:/goto: actions and RequestCue).")]
        public string name = "Cue";

        /// <summary>The music.</summary>
        [Tooltip("The MIDI file. Markers inside it can carry decision points, hooks and actions (see the marker syntax).")]
        public MidiFileAsset song;

        /// <summary>Loop the cue.</summary>
        [Tooltip("Loop the cue (its loopStart/loopEnd markers, or the whole song).")]
        public bool loop = true;

        /// <summary>Bridges play once between two cues and continue into the destination.</summary>
        [Tooltip("A short connecting piece used by transitions: plays once, then continues into the destination.")]
        public bool isBridge;

        /// <summary>For non-looping cues: the cue that follows.</summary>
        [Tooltip("For a non-looping cue: the cue that follows when it ends (e.g. Intro → Main).")]
        public string nextCue;

        /// <summary>Marker label where the cue starts by default.</summary>
        [Tooltip("Label of the marker where the cue starts (empty = the beginning).")]
        public string entryMarker;

        /// <summary>Markers added by the asset (no need to edit the MIDI file).</summary>
        [Tooltip("Extra markers (decision points, hooks, actions) added without editing the MIDI file.")]
        public List<CueMarkerDefinition> markers = new List<CueMarkerDefinition>();
    }

    /// <summary>A marker added to a cue from the asset.</summary>
    [Serializable]
    public sealed class CueMarkerDefinition
    {
        /// <summary>Zero-based bar.</summary>
        [Tooltip("Zero-based bar.")]
        [Min(0)] public int bar;

        /// <summary>Zero-based beat in the bar.</summary>
        [Tooltip("Zero-based beat within the bar.")]
        [Min(0)] public int beat;

        /// <summary>Marker script, e.g. "A decision" or "x hook:combat jump:battle".</summary>
        [Tooltip("Marker script, e.g. \"A decision\", \"x hook:combat jump:battle\", \"end decision goto:Market\".")]
        public string script = "decision";
    }

    /// <summary>A named part (MIDI channel) usable in marker scripts and the API.</summary>
    [Serializable]
    public sealed class MusicPartDefinition
    {
        /// <summary>Part name, e.g. "strings".</summary>
        public string name = "part";

        /// <summary>Zero-based MIDI channels of the part.</summary>
        [Tooltip("Zero-based MIDI channels (0–15; 9 = GM drums).")]
        public List<int> channels = new List<int> { 0 };

        /// <summary>The channel bit mask.</summary>
        public int Mask
        {
            get
            {
                var m = 0;
                if (channels != null) foreach (var c in channels) if (c >= 0 && c < 16) m |= 1 << c;
                return m;
            }
        }
    }

    /// <summary>A row of the transitions table (serializable form of <see cref="TransitionRule"/>).</summary>
    [Serializable]
    public sealed class TransitionDefinition
    {
        /// <summary>Source cue/segment, or "*".</summary>
        [Tooltip("Source cue or segment name, or * for any.")]
        public string from = "*";

        /// <summary>Destination cue/segment, or "*".</summary>
        [Tooltip("Destination cue or segment name, or * for any.")]
        public string to = "*";

        /// <summary>When the change happens.</summary>
        [Tooltip("When the change happens.")]
        public MusicTiming timing = MusicTiming.NextDecisionPoint;

        /// <summary>Only decision points of this group (empty = any).</summary>
        [Tooltip("With Next Decision Point: only decision points of this group (decision:GROUP). Empty = any.")]
        public string decisionGroup;

        /// <summary>Bridge cue/segment played in between (empty = none).</summary>
        [Tooltip("A bridge cue/segment played in between (empty = none).")]
        public string bridge;

        /// <summary>Entry marker in the destination (MIDI).</summary>
        [Tooltip("MIDI: marker label where the destination starts (empty = its default entry).")]
        public string entryMarker;

        /// <summary>Where the destination starts.</summary>
        [Tooltip("Where the destination starts relative to the current position.")]
        public PositionMapping mapping = PositionMapping.Start;

        /// <summary>Audio segments: crossfade seconds (0 = hard cut).</summary>
        [Tooltip("Audio segments: crossfade length in seconds (0 = sample-accurate hard cut).")]
        [Min(0)] public float crossfadeSeconds;

        /// <summary>Converts to a <see cref="TransitionRule"/>.</summary>
        public TransitionRule ToRule() => new TransitionRule
        {
            From = string.IsNullOrEmpty(from) ? TransitionRule.Any : from,
            To = string.IsNullOrEmpty(to) ? TransitionRule.Any : to,
            Timing = timing,
            DecisionGroup = string.IsNullOrEmpty(decisionGroup) ? null : decisionGroup,
            Bridge = string.IsNullOrEmpty(bridge) ? null : bridge,
            EntryMarker = string.IsNullOrEmpty(entryMarker) ? null : entryMarker,
            Mapping = mapping,
            CrossfadeSeconds = crossfadeSeconds,
        };

        /// <summary>Builds a table from rows and a default row.</summary>
        public static TransitionTable BuildTable(IEnumerable<TransitionDefinition> rows, TransitionDefinition fallback)
        {
            var t = new TransitionTable();
            if (fallback != null) t.Default = fallback.ToRule();
            if (rows != null) foreach (var r in rows) if (r != null) t.Add(r.ToRule());
            return t;
        }
    }

    /// <summary>A named command for the interactive command queue ("when X plays, do Y").</summary>
    [Serializable]
    public sealed class MusicCommandDefinition
    {
        /// <summary>Command id used with <see cref="InteractiveMusicPlayer.Trigger"/>.</summary>
        [Tooltip("Id used with Trigger(id).")]
        public string id = "command";

        /// <summary>When the actions run.</summary>
        [Tooltip("When the actions run once triggered.")]
        public MusicCommandCondition when = MusicCommandCondition.NextBar;

        /// <summary>Marker label (Marker condition) or decision group (DecisionPoint condition).</summary>
        [Tooltip("Marker label (Marker) or decision group (Decision Point; empty = any).")]
        public string marker;

        /// <summary>Actions in marker syntax, e.g. "cue:Market volume:strings=0/2".</summary>
        [Tooltip("Actions in marker syntax, e.g. \"cue:Market\", \"volume:strings=0/2\", \"enable:5 transpose:all=2\".")]
        public string actions = "";

        /// <summary>Stay queued after running.</summary>
        [Tooltip("Stay queued after running (otherwise it runs once per Trigger).")]
        public bool repeat;
    }

    /// <summary>Documentation of a hook the music responds to (shown in the inspector and debugger).</summary>
    [Serializable]
    public sealed class MusicHookDefinition
    {
        /// <summary>Hook id.</summary>
        public string name = "hook";

        /// <summary>What it does / when the game should set it.</summary>
        [TextArea(1, 3)] public string description;
    }
}
