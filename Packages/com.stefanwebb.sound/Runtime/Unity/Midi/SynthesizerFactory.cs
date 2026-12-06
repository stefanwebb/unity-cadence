// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Sound.Synthesis;
using UnityEngine;

namespace StefanWebb.Sound
{
    /// <summary>Creates synthesizers from assets with a safe fallback, for MIDI hosting components.</summary>
    internal static class SynthesizerFactory
    {
        /// <summary>
        /// Creates (but does not initialize) the asset's synthesizer. Falls back to a
        /// <see cref="SineSynthesizer"/> if the asset is null or throws, logging why.
        /// </summary>
        public static ISynthesizer Create(SynthesizerAsset asset, UnityEngine.Object context)
        {
            if (asset == null) return new SineSynthesizer();
            try
            {
                var synth = asset.CreateSynthesizer();
                if (synth != null) return synth;
                Debug.LogWarning($"[Sonority] {asset.name} returned no synthesizer; using the Sine synth.", context);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Sonority] Could not create a synthesizer from {asset.name}: {ex.Message}. Using the Sine synth.", context);
                Debug.LogException(ex, context);
            }
            return new SineSynthesizer();
        }
    }
}
