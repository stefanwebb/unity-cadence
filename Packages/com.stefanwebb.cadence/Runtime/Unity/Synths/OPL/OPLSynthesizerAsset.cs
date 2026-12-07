// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.OPL;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Creates an <see cref="OPLSynthesizer"/>: a General MIDI synth in the style of an AdLib (OPL2)
    /// or Sound Blaster (OPL3) FM card. Uses the built-in "Cadence FM-AdLib GM" bank unless a bank
    /// asset (imported from .op2/.wopl/.ibk/.sbi) is assigned.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/OPL FM (AdLib)", fileName = "OPL FM Synth", order = 120)]
    public sealed class OPLSynthesizerAsset : SynthesizerAsset
    {
        /// <summary>Instrument bank; null uses the built-in bank.</summary>
        [Tooltip("Instrument bank. Leave empty to use the built-in Cadence FM-AdLib GM bank.")]
        public OPLBankAsset bank;

        /// <summary>OPL2 or OPL3.</summary>
        [Tooltip("OPL2 (AdLib: 9 channels, 4 waveforms, mono) or OPL3 (Sound Blaster 16: 18 channels, 8 waveforms, 4-op, stereo).")]
        public OPLChipMode chipMode = OPLChipMode.OPL3;

        /// <summary>Authentic (native rate + resampling) or clean rendering.</summary>
        [Tooltip("Authentic runs the chip at its native 49716 Hz with quantised pitch and resamples; Clean renders directly at the output rate.")]
        public OPLRenderMode renderMode = OPLRenderMode.Authentic;

        /// <summary>Channel budget.</summary>
        [Tooltip("Channel budget: the real chip's 9/18 channels (with voice stealing), a custom count, or unlimited.")]
        public OPLChannelBudget voiceBudget = OPLChannelBudget.Authentic;

        /// <summary>Two-operator channels when the budget is Custom.</summary>
        [Tooltip("Two-operator channels when the budget is Custom.")]
        [Range(1, 128)] public int customChannels = 18;

        /// <summary>Pan mode.</summary>
        [Tooltip("Hardware: OPL3 left/right/both routing. Smooth: equal-power MIDI pan. Mono: no panning. OPL2 is always mono.")]
        public OPLPanMode panMode = OPLPanMode.Smooth;

        /// <summary>Take the LFO depth flags from the bank.</summary>
        [Tooltip("Take deep tremolo/vibrato from the bank (WOPL banks store it); otherwise use the two toggles below.")]
        public bool useBankLfoDepth = true;

        /// <summary>Deep tremolo (4.8 dB instead of 1 dB).</summary>
        [Tooltip("Deep tremolo: 4.8 dB instead of 1 dB.")]
        public bool deepTremolo = true;

        /// <summary>Deep vibrato (14 cents instead of 7).</summary>
        [Tooltip("Deep vibrato: 14 cents instead of 7 cents.")]
        public bool deepVibrato = true;

        /// <summary>Velocity sensitivity 0..1.</summary>
        [Tooltip("How strongly MIDI velocity attenuates the carriers.")]
        [Range(0f, 1f)] public float velocitySensitivity = 1f;

        /// <summary>Vibrato depth in cents at full modulation wheel.</summary>
        [Tooltip("Vibrato depth in cents at full modulation wheel.")]
        [Range(0f, 200f)] public float modWheelVibratoCents = 50f;

        /// <summary>Output gain.</summary>
        [Tooltip("Output gain of the synthesizer.")]
        [Range(0f, 2f)] public float masterVolume = 1f;

        /// <summary>The engine settings described by this asset.</summary>
        public OPLSynthesizerSettings CreateSettings() => new OPLSynthesizerSettings
        {
            ChipMode = chipMode,
            RenderMode = renderMode,
            Budget = voiceBudget,
            CustomChannels = customChannels,
            PanMode = panMode,
            UseBankLfoDepth = useBankLfoDepth,
            DeepTremolo = deepTremolo,
            DeepVibrato = deepVibrato,
            VelocitySensitivity = velocitySensitivity,
            ModWheelVibratoCents = modWheelVibratoCents,
        };

        /// <inheritdoc/>
        public override ISynthesizer CreateSynthesizer() =>
            new OPLSynthesizer(CreateSettings(), bank != null ? bank.CreateRuntimeBank() : null) { MasterVolume = masterVolume };
    }
}
