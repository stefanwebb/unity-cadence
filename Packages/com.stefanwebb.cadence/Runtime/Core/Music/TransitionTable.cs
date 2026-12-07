// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// How to get from one cue (or segment) to another: when, optionally through a composed bridge, and where
    /// the destination starts. <c>"*"</c> (or empty) as <see cref="From"/>/<see cref="To"/> matches any cue.
    /// </summary>
    [Serializable]
    public sealed class TransitionRule
    {
        /// <summary>Wildcard matching any cue.</summary>
        public const string Any = "*";

        /// <summary>Source cue name, or "*".</summary>
        public string From = Any;

        /// <summary>Destination cue name, or "*".</summary>
        public string To = Any;

        /// <summary>When the change happens.</summary>
        public MusicTiming Timing = MusicTiming.NextDecisionPoint;

        /// <summary>With <see cref="MusicTiming.NextDecisionPoint"/>: only decision points of this group (null = any).</summary>
        public string DecisionGroup;

        /// <summary>A bridge cue/segment played between source and destination (null = none).</summary>
        public string Bridge;

        /// <summary>Marker label (MIDI) where the destination starts; null = its default entry.</summary>
        public string EntryMarker;

        /// <summary>Where the destination starts relative to the source position.</summary>
        public PositionMapping Mapping = PositionMapping.Start;

        /// <summary>For audio segments: crossfade length in seconds (0 = hard cut at the boundary).</summary>
        public float CrossfadeSeconds;

        /// <summary>Creates a rule.</summary>
        public TransitionRule() { }

        /// <summary>Creates a rule from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public TransitionRule(string from, string to, MusicTiming timing, string bridge = null, string entryMarker = null)
        {
            From = from;
            To = to;
            Timing = timing;
            Bridge = bridge;
            EntryMarker = entryMarker;
        }

        /// <summary>How specifically this rule matches (3 = both names, 2 = destination, 1 = source, 0 = wildcard, −1 = no match).</summary>
        public int Match(string from, string to)
        {
            var fromAny = IsAny(From);
            var toAny = IsAny(To);
            if (!fromAny && !string.Equals(From, from, StringComparison.OrdinalIgnoreCase)) return -1;
            if (!toAny && !string.Equals(To, to, StringComparison.OrdinalIgnoreCase)) return -1;
            return (fromAny ? 0 : 1) + (toAny ? 0 : 2);
        }

        private static bool IsAny(string s) => string.IsNullOrEmpty(s) || s == Any;

        /// <summary>A copy.</summary>
        public TransitionRule Clone() => (TransitionRule)MemberwiseClone();

        /// <inheritdoc/>
        public override string ToString() =>
            $"{(string.IsNullOrEmpty(From) ? Any : From)} → {(string.IsNullOrEmpty(To) ? Any : To)}: {Timing}" +
            (string.IsNullOrEmpty(Bridge) ? "" : " via " + Bridge) + (string.IsNullOrEmpty(EntryMarker) ? "" : " @" + EntryMarker);
    }

    /// <summary>
    /// The transitions table: picks the rule for a (from, to) pair. The most specific rule wins: exact pair,
    /// then any → to, then from → any, then any → any; among equally specific rules the first one wins. If no
    /// rule matches, <see cref="Default"/> is used.
    /// </summary>
    public sealed class TransitionTable
    {
        /// <summary>The rules, in priority order for equally specific matches.</summary>
        public readonly List<TransitionRule> Rules = new List<TransitionRule>();

        /// <summary>Used when no rule matches (default: next decision point, no bridge).</summary>
        public TransitionRule Default = new TransitionRule();

        /// <summary>Adds a rule (chainable).</summary>
        public TransitionTable Add(TransitionRule rule)
        {
            if (rule != null) Rules.Add(rule);
            return this;
        }

        /// <summary>Adds a rule (chainable).</summary>
        public TransitionTable Add(string from, string to, MusicTiming timing, string bridge = null, string entryMarker = null) =>
            Add(new TransitionRule(from, to, timing, bridge, entryMarker));

        /// <summary>The rule for going from <paramref name="from"/> to <paramref name="to"/> (never null).</summary>
        public TransitionRule Resolve(string from, string to)
        {
            TransitionRule best = null;
            var bestScore = -1;
            for (var i = 0; i < Rules.Count; i++)
            {
                var r = Rules[i];
                if (r == null) continue;
                var s = r.Match(from, to);
                if (s > bestScore)
                {
                    bestScore = s;
                    best = r;
                }
            }
            return best ?? Default ?? new TransitionRule();
        }
    }
}
