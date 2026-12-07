// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>One candidate sound of a <see cref="SoundEvent"/>: an AudioClip or a procedural <see cref="SfxrClipAsset"/>.</summary>
    [Serializable]
    public sealed class SoundEventEntry
    {
        /// <summary>The clip to play (takes precedence over <see cref="sfxr"/>).</summary>
        [Tooltip("The clip to play.")]
        public AudioClip clip;

        /// <summary>A procedural clip, used when <see cref="clip"/> is empty.</summary>
        [Tooltip("A procedural Sfxr clip, used when Clip is empty.")]
        public SfxrClipAsset sfxr;

        /// <summary>Relative selection weight; 0 disables the entry.</summary>
        [Tooltip("Relative chance of being picked (0 = disabled).")]
        [Min(0f)] public float weight = 1f;

        /// <summary>Per-entry volume multiplier.</summary>
        [Tooltip("Per-entry volume multiplier.")]
        [Range(0f, 2f)] public float volume = 1f;

        /// <summary>Per-entry pitch offset in semitones.</summary>
        [Tooltip("Per-entry pitch offset in semitones.")]
        [Range(-24f, 24f)] public float semitones;

        /// <summary>The playable clip: <see cref="clip"/>, else the generated <see cref="sfxr"/> clip, else null.</summary>
        public AudioClip Resolve()
        {
            if (clip != null) return clip;
            return sfxr != null ? sfxr.Clip : null;
        }

        /// <summary>True if the entry has a clip or sfxr source.</summary>
        public bool HasSource => clip != null || sfxr != null;
    }
}
