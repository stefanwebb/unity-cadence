// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Synthesis;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>Creates a <see cref="SineSynthesizer"/>: a dependency-free fallback synth.</summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/Sine (Test)", fileName = "Sine Synth", order = 100)]
    public sealed class SineSynthesizerAsset : SynthesizerAsset
    {
        [Range(1, 128)] public int polyphony = 32;
        [Range(0f, 2f)] public float volume = 1f;

        public override ISynthesizer CreateSynthesizer() => new SineSynthesizer(polyphony) { MasterVolume = volume };
    }
}
