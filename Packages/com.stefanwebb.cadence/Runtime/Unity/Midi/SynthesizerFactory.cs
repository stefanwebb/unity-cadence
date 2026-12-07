// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>Creates synthesizers from assets with a safe fallback, for MIDI hosting components.</summary>
    internal static class SynthesizerFactory
    {
        /// <summary>
        /// Creates (but does not initialize) the asset's synthesizer. With no asset, or if the asset fails, the
        /// default General MIDI synth is used (<see cref="CreateDefault"/>), logging why in the failure case.
        /// </summary>
        public static ISynthesizer Create(SynthesizerAsset asset, UnityEngine.Object context)
        {
            if (asset == null) return CreateDefault(context);
            try
            {
                var synth = asset.CreateSynthesizer();
                if (synth != null) return synth;
                Debug.LogWarning($"[Cadence] {asset.name} returned no synthesizer; using the built-in General MIDI synth.", context);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Cadence] Could not create a synthesizer from {asset.name}: {ex.Message}. Using the built-in General MIDI synth.", context);
                Debug.LogException(ex, context);
            }
            return CreateDefault(context);
        }

        /// <summary>
        /// The synth used when none is assigned: a <see cref="SoundFontSynthesizer"/> playing the built-in procedural
        /// "Cadence GM" bank, so any General MIDI song plays real instruments with no setup. The bank is generated once
        /// per session (about a second of CPU): the first call blocks until it is ready unless
        /// <see cref="SoundFontSynthesizerAsset.PreloadProceduralBankAsync"/> ran earlier (e.g. during a loading screen).
        /// Falls back to a <see cref="SineSynthesizer"/> only if the bank cannot be created.
        /// </summary>
        public static ISynthesizer CreateDefault(UnityEngine.Object context = null)
        {
            try
            {
                return new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Cadence] Could not create the built-in General MIDI synth ({ex.Message}); using the Sine synth.", context);
                return new SineSynthesizer();
            }
        }
    }
}
