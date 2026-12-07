// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>One time-aligned audio stem of a segment, assigned to a layer.</summary>
    [Serializable]
    public sealed class StemClipDefinition
    {
        /// <summary>Layer name (as in the <see cref="MusicStateProfile"/>).</summary>
        public string layer = "base";

        /// <summary>The audio. All stems of a segment must start at the same musical moment.</summary>
        public AudioClip clip;
    }

    /// <summary>A horizontal piece of pre-rendered music (intro, loop, transition, outro) made of stems.</summary>
    [Serializable]
    public sealed class StemSegmentDefinition
    {
        /// <summary>Segment name.</summary>
        public string name = "Loop";

        /// <summary>The stems (one per layer; layers without a stem are silent in this segment).</summary>
        public List<StemClipDefinition> stems = new List<StemClipDefinition>();

        /// <summary>Tempo in beats per minute.</summary>
        [Min(1f)] public float bpm = 120f;

        /// <summary>Beats per bar.</summary>
        [Min(1)] public int beatsPerBar = 4;

        /// <summary>Beat unit (time-signature denominator).</summary>
        [Min(1)] public int beatUnit = 4;

        /// <summary>Musical length in bars (the loop length; the audio may be longer by its tail).</summary>
        [Tooltip("Musical length in bars (loop length). Audio beyond it is the tail and overlaps what follows.")]
        [Min(0.25f)] public float lengthBars = 8f;

        /// <summary>Audio before the first downbeat (pickup).</summary>
        [Tooltip("Seconds of audio before the first downbeat (pickup / anacrusis).")]
        [Min(0f)] public float leadInSeconds;

        /// <summary>Audio after the musical end.</summary>
        [Tooltip("Seconds of audio after the musical end (reverb ring-out).")]
        [Min(0f)] public float tailSeconds;

        /// <summary>Loop the segment.</summary>
        public bool loop = true;

        /// <summary>For non-looping segments: the segment that follows.</summary>
        [Tooltip("For a non-looping segment: what follows when it ends.")]
        public string next;

        /// <summary>Zero-based bars where transitions may start.</summary>
        [Tooltip("Zero-based bars where Next Decision Point transitions may start. Empty = every N bars (below).")]
        public List<int> decisionBars = new List<int>();

        /// <summary>A decision point every N bars when the list is empty (0 = every bar).</summary>
        [Min(0)] public int decisionEveryBars = 4;

        /// <summary>The clip of a layer, or null.</summary>
        public AudioClip GetClip(string layer)
        {
            if (stems == null) return null;
            foreach (var s in stems) if (s != null && string.Equals(s.layer, layer, StringComparison.OrdinalIgnoreCase)) return s.clip;
            return null;
        }

        /// <summary>Converts to a <see cref="MusicSegment"/>.</summary>
        public MusicSegment ToSegment() => new MusicSegment(string.IsNullOrEmpty(name) ? "Segment" : name, bpm, beatsPerBar, lengthBars, beatUnit)
        {
            LeadInSeconds = leadInSeconds,
            TailSeconds = tailSeconds,
            Loop = loop,
            Next = string.IsNullOrEmpty(next) ? null : next,
            DecisionBars = decisionBars != null ? decisionBars.ToArray() : Array.Empty<int>(),
            DecisionEveryBars = decisionEveryBars,
        };
    }

    /// <summary>
    /// Pre-rendered music for a <see cref="StemMusicPlayer"/>: horizontal segments, each made of time-aligned
    /// stems assigned to layers, with tempo/meter metadata and a transitions table between segments
    /// (timing, bridge segment, crossfade or sample-accurate hard cut).
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Music/Stem Music Set", fileName = "New Stem Music Set", order = 1203)]
    public sealed class StemMusicSet : ScriptableObject
    {
        [Tooltip("The segments.")]
        [SerializeField] private List<StemSegmentDefinition> segments = new List<StemSegmentDefinition>();

        [Tooltip("Segment played first (first segment if empty).")]
        [SerializeField] private string initialSegment;

        [Tooltip("Transition rules between segments (from/to are segment names; bridge = a segment).")]
        [SerializeField] private List<TransitionDefinition> transitions = new List<TransitionDefinition>();

        [Tooltip("Used when no rule matches.")]
        [SerializeField] private TransitionDefinition defaultTransition = new TransitionDefinition { timing = MusicTiming.NextBar };

        /// <summary>Segments.</summary>
        public List<StemSegmentDefinition> Segments => segments;

        /// <summary>Transition rows.</summary>
        public List<TransitionDefinition> Transitions => transitions;

        /// <summary>Default transition.</summary>
        public TransitionDefinition DefaultTransition
        {
            get => defaultTransition ?? (defaultTransition = new TransitionDefinition { timing = MusicTiming.NextBar });
            set => defaultTransition = value;
        }

        /// <summary>The first segment.</summary>
        public string InitialSegment
        {
            get => !string.IsNullOrEmpty(initialSegment) ? initialSegment : segments.Count > 0 ? segments[0].name : null;
            set => initialSegment = value;
        }

        /// <summary>Every layer name used by a stem.</summary>
        public void GetLayers(List<string> layers)
        {
            layers.Clear();
            foreach (var s in segments)
            {
                if (s?.stems == null) continue;
                foreach (var st in s.stems)
                    if (st != null && !string.IsNullOrEmpty(st.layer) && !layers.Exists(l => string.Equals(l, st.layer, StringComparison.OrdinalIgnoreCase)))
                        layers.Add(st.layer);
            }
        }

        /// <summary>Creates a scheduler for the segments and transitions.</summary>
        public SegmentScheduler CreateScheduler()
        {
            var segs = new List<MusicSegment>();
            foreach (var s in segments) if (s != null) segs.Add(s.ToSegment());
            return new SegmentScheduler(segs, TransitionDefinition.BuildTable(transitions, DefaultTransition));
        }
    }
}
