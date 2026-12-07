// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>A layer of a <see cref="MusicStateProfile"/>.</summary>
    [Serializable]
    public sealed class MusicLayerDefinition
    {
        /// <summary>Layer name (e.g. "base", "percussion", "strings", "danger").</summary>
        public string name = "layer";

        /// <summary>Mix balance applied on top of states and parameters.</summary>
        [Tooltip("Mix balance multiplier applied after states and parameters.")]
        [Range(0f, 1f)] public float volume = 1f;
    }

    /// <summary>A layer volume inside a state.</summary>
    [Serializable]
    public sealed class LayerVolumeDefinition
    {
        /// <summary>Layer name.</summary>
        public string layer = "layer";

        /// <summary>Target volume.</summary>
        [Range(0f, 1f)] public float volume = 1f;
    }

    /// <summary>A music state (serializable form of <see cref="MusicState"/>).</summary>
    [Serializable]
    public sealed class MusicStateDefinition
    {
        /// <summary>State name (e.g. "Explore", "Battle").</summary>
        public string name = "State";

        /// <summary>Higher-priority active states override lower ones.</summary>
        [Tooltip("Higher-priority active states override lower ones (e.g. Battle 10 over EnemyNear 5).")]
        public int priority;

        /// <summary>Only override the listed layers.</summary>
        [Tooltip("Only override the listed layers; others come from the state below (e.g. a Night overlay).")]
        public bool additive;

        /// <summary>Volume of unlisted layers (full states only).</summary>
        [Tooltip("Volume of layers this state does not list (full states only).")]
        [Range(0f, 1f)] public float defaultLayerVolume;

        /// <summary>Layer targets.</summary>
        public List<LayerVolumeDefinition> layers = new List<LayerVolumeDefinition>();

        /// <summary>Fade length.</summary>
        [Tooltip("How long layers take to reach this state's volumes.")]
        [Min(0f)] public float fadeTime = 2f;

        /// <summary>Unit of the fade length.</summary>
        public MusicTimeUnit fadeUnit = MusicTimeUnit.Seconds;

        /// <summary>Tempo multiplier (0 = inherit).</summary>
        [Tooltip("Tempo multiplier while this state applies (0 = inherit; MIDI only).")]
        [Min(0f)] public float tempoScale;

        /// <summary>Whether transpose applies.</summary>
        [Tooltip("Apply the transposition below (MIDI only).")]
        public bool overrideTranspose;

        /// <summary>Transposition in semitones.</summary>
        [Range(-12, 12)] public int transpose;

        /// <summary>Song (MIDI) or segment (stems) for this state; empty = inherit.</summary>
        [Tooltip("Song id (layered MIDI) or segment name (stems) while this state applies; empty = inherit.")]
        public string song;

        /// <summary>When a song switch happens (layered MIDI; stems use the set's transitions table).</summary>
        [Tooltip("When the song switch happens (layered MIDI). Stem players use their transitions table.")]
        public MusicTiming songTiming = MusicTiming.NextBar;

        /// <summary>Where the new song starts (layered MIDI).</summary>
        public PositionMapping songMapping = PositionMapping.KeepPosition;

        /// <summary>Entry marker for <see cref="PositionMapping.Start"/>.</summary>
        public string entryMarker;

        /// <summary>The layer volume this state lists for <paramref name="layer"/>, or null.</summary>
        public LayerVolumeDefinition Find(string layer)
        {
            if (layers == null) return null;
            foreach (var l in layers) if (l != null && string.Equals(l.layer, layer, StringComparison.OrdinalIgnoreCase)) return l;
            return null;
        }

        /// <summary>Converts to a <see cref="MusicState"/>.</summary>
        public MusicState ToState()
        {
            var s = new MusicState(string.IsNullOrEmpty(name) ? "State" : name, priority)
            {
                Additive = additive,
                DefaultLayerVolume = defaultLayerVolume,
                FadeTime = fadeTime,
                FadeUnit = fadeUnit,
                TempoScale = tempoScale,
                OverrideTranspose = overrideTranspose,
                Transpose = transpose,
                Song = string.IsNullOrEmpty(song) ? null : song,
                SongTiming = songTiming,
                SongMapping = songMapping,
                EntryMarker = string.IsNullOrEmpty(entryMarker) ? null : entryMarker,
            };
            if (layers != null) foreach (var l in layers) if (l != null && !string.IsNullOrEmpty(l.layer)) s.SetLayer(l.layer, l.volume);
            return s;
        }
    }

    /// <summary>A continuous game parameter.</summary>
    [Serializable]
    public sealed class MusicParameterDefinition
    {
        /// <summary>Name (e.g. "danger", "speed").</summary>
        public string name = "parameter";

        /// <summary>Initial value.</summary>
        public float defaultValue;

        /// <summary>Minimum (for sliders).</summary>
        public float min;

        /// <summary>Maximum (for sliders).</summary>
        public float max = 1f;
    }

    /// <summary>Parameter → layer volume through a curve.</summary>
    [Serializable]
    public sealed class MusicParameterMappingDefinition
    {
        /// <summary>Parameter name.</summary>
        public string parameter = "parameter";

        /// <summary>Layer name.</summary>
        public string layer = "layer";

        /// <summary>Parameter value (x) → volume (y).</summary>
        [Tooltip("x = parameter value, y = layer volume (0–1).")]
        public AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        /// <summary>How the curve combines with the state's volume.</summary>
        public ParameterBlend blend = ParameterBlend.Max;

        /// <summary>Converts to a <see cref="MusicParameterMapping"/> (the curve is evaluated on the main thread).</summary>
        public MusicParameterMapping ToMapping()
        {
            var c = curve ?? AnimationCurve.Linear(0f, 0f, 1f, 1f);
            return new MusicParameterMapping(parameter, layer, new MusicCurve(c.Evaluate), blend);
        }
    }
}
