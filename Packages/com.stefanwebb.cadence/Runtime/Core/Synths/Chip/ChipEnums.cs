// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>The kind of sound channel an instrument plays on, in the style of 8-bit console sound chips.</summary>
    public enum ChipWaveform
    {
        /// <summary>A rectangular pulse wave with a selectable duty cycle (NES / Game Boy pulse channels).</summary>
        Pulse = 0,

        /// <summary>A 32-step, 4-bit stepped triangle wave (NES triangle channel).</summary>
        Triangle = 1,

        /// <summary>Pseudo-random noise from a 15-bit linear-feedback shift register, long or short ("metallic") mode.</summary>
        Noise = 2,

        /// <summary>A user-defined 32-step × 4-bit wavetable (Game Boy wave channel style).</summary>
        Wavetable = 3,
    }

    /// <summary>Pulse-wave duty cycle (the fraction of each period the wave is high).</summary>
    public enum ChipDuty
    {
        /// <summary>12.5% duty: thin, nasal.</summary>
        Eighth = 0,

        /// <summary>25% duty: the classic bright lead.</summary>
        Quarter = 1,

        /// <summary>50% duty: a square wave, hollow and round.</summary>
        Half = 2,

        /// <summary>75% duty: sounds like 25% (inverted), but mixes differently.</summary>
        ThreeQuarters = 3,
    }

    /// <summary>How the chip synthesizer renders and mixes its voices.</summary>
    public enum ChipOutputMode
    {
        /// <summary>
        /// Raw point-sampled oscillators (aliasing included), 4-bit volume steps, hardware-style pitch
        /// quantisation, an optional NES-style non-linear mixer and optional per-channel-type voice limits.
        /// </summary>
        Authentic = 0,

        /// <summary>Band-limited (polyBLEP/polyBLAMP) oscillators, smooth volume, linear mixing, unlimited polyphony.</summary>
        Clean = 1,
    }

    /// <summary>Output filter chain modelled on the analogue output stage of a console.</summary>
    public enum ChipOutputFilter
    {
        /// <summary>Only a gentle DC blocker.</summary>
        None = 0,

        /// <summary>NES front-loader: high-pass 90 Hz, high-pass 440 Hz, low-pass 14 kHz (thin, bright).</summary>
        Nes = 1,

        /// <summary>Famicom: high-pass 37 Hz, low-pass 14 kHz (fuller bass than the NES).</summary>
        Famicom = 2,

        /// <summary>A small handheld speaker: high-pass 150 Hz, low-pass 7 kHz (tinny and soft).</summary>
        Handheld = 3,
    }
}
