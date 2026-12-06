// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;

namespace StefanWebb.Sound
{
    /// <summary>
    /// Routes a range of MIDI channels of a <see cref="MidiPlayer"/> to a different synthesizer, e.g.
    /// channels 1–8 to an MT-32-style synth and channel 10 to a SoundFont. Channel numbers here are
    /// <b>one-based</b> (1–16) as shown in the Inspector.
    /// </summary>
    [Serializable]
    public sealed class ChannelSynthOverride
    {
        [Tooltip("First channel (1–16) sent to this synthesizer.")]
        [Range(1, 16)] public int firstChannel = 1;

        [Tooltip("Last channel (1–16) sent to this synthesizer.")]
        [Range(1, 16)] public int lastChannel = 1;

        [Tooltip("The synthesizer for these channels. Several overrides using the same asset share one instance.")]
        public SynthesizerAsset synthesizer;

        [Tooltip("Shift the channel number on the way to this synth (e.g. +1 to play song channel 1 on synth channel 2).")]
        [Range(-15, 15)] public int channelOffset;

        [Tooltip("Also keep sending these channels to the default synthesizer (layering).")]
        public bool layerWithDefault;

        /// <summary>Creates an override.</summary>
        public ChannelSynthOverride() { }

        /// <summary>Creates an override for one-based channels <paramref name="first"/>–<paramref name="last"/>.</summary>
        public ChannelSynthOverride(int first, int last, SynthesizerAsset synth)
        {
            firstChannel = first;
            lastChannel = last;
            synthesizer = synth;
        }
    }
}
