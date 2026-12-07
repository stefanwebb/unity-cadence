// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Synthesis;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A project asset that configures and creates a synthesizer (a SoundFont sampler, a DX7-compatible FM synth, an LA-like synth...).
    /// MIDI players and music systems reference one of these, and call <see cref="CreateSynthesizer"/>
    /// once per playback instance. The returned synth is NOT yet initialized; the host calls
    /// <see cref="ISynthesizer.Initialize"/> with the output sample rate.
    /// <para>Called on the main thread. Implementations may load and parse data here.</para>
    /// </summary>
    public abstract class SynthesizerAsset : ScriptableObject
    {
        /// <summary>Creates a new, uninitialized synthesizer configured from this asset.</summary>
        public abstract ISynthesizer CreateSynthesizer();
    }
}
