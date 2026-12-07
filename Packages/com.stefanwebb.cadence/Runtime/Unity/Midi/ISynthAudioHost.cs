// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A component that renders a synthesizer into an AudioSource that plays a constant carrier clip
    /// (<see cref="MidiPlayer"/>, <see cref="SynthesizerSource"/>). Because the carrier always "plays",
    /// <see cref="AudioSource.isPlaying"/> says nothing about whether there is sound; <see cref="SoundBusRouting"/>
    /// asks <see cref="IsProducingSound"/> instead.
    /// </summary>
    internal interface ISynthAudioHost
    {
        /// <summary>The AudioSource the synth renders into.</summary>
        AudioSource HostSource { get; }

        /// <summary>The component's own bus (applied by the component itself), or null.</summary>
        SoundBus Bus { get; }

        /// <summary>True while a song plays, voices are active or the output is audible.</summary>
        bool IsProducingSound { get; }
    }
}
