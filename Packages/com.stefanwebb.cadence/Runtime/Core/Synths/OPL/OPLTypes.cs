// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>The eight operator waveforms (0–3 exist on OPL2, all eight on OPL3).</summary>
    public enum OPLWaveform
    {
        /// <summary>Full sine.</summary>
        Sine = 0,
        /// <summary>Positive half of a sine, silent second half.</summary>
        HalfSine = 1,
        /// <summary>Absolute (rectified) sine.</summary>
        AbsSine = 2,
        /// <summary>Rising quarters of an absolute sine ("pulse sine").</summary>
        QuarterSine = 3,
        /// <summary>OPL3: a double-speed sine during the first half, silence in the second.</summary>
        AlternatingSine = 4,
        /// <summary>OPL3: a double-speed absolute sine during the first half ("camel sine").</summary>
        CamelSine = 5,
        /// <summary>OPL3: square wave.</summary>
        Square = 6,
        /// <summary>OPL3: logarithmic sawtooth (exponentially decaying ramps, "derived square").</summary>
        LogSaw = 7,
    }

    /// <summary>Which chip generation to emulate.</summary>
    public enum OPLChipMode
    {
        /// <summary>YM3812 (AdLib / Sound Blaster): 9 two-operator channels, waveforms 0–3, mono.</summary>
        OPL2 = 0,
        /// <summary>YMF262 (Sound Blaster Pro 2 / 16): 18 channels, 4-operator modes, 8 waveforms, stereo.</summary>
        OPL3 = 1,
    }

    /// <summary>How the FM engine produces samples at the output rate.</summary>
    public enum OPLRenderMode
    {
        /// <summary>
        /// Runs the engine at the chip's native ≈49716 Hz with 10-bit F-number pitch quantisation and
        /// 16-bit output clipping, then resamples linearly to the output rate (gritty, authentic).
        /// </summary>
        Authentic = 0,
        /// <summary>Runs the engine directly at the output rate with exact pitch and no output clipping.</summary>
        Clean = 1,
    }

    /// <summary>How MIDI pan (CC 10) maps to the stereo output.</summary>
    public enum OPLPanMode
    {
        /// <summary>OPL3 hardware panning: each voice goes left, right or both (pan &lt; 43 left, &gt; 84 right).</summary>
        Hardware = 0,
        /// <summary>Smooth equal-power panning from the MIDI pan position (not possible on the real chip).</summary>
        Smooth = 1,
        /// <summary>Mono: every voice on both sides (what an OPL2 does).</summary>
        Mono = 2,
    }

    /// <summary>How many chip channels the MIDI synthesizer may use at once.</summary>
    public enum OPLChannelBudget
    {
        /// <summary>The real chip's channel count: 9 (OPL2) or 18 (OPL3). Four-op voices use two channels.</summary>
        Authentic = 0,
        /// <summary>A custom number of two-operator channels.</summary>
        Custom = 1,
        /// <summary>As many channels as needed (up to an internal pool of 128 voices).</summary>
        Unlimited = 2,
    }

    /// <summary>Voice structure of an <see cref="OPLInstrument"/>.</summary>
    public enum OPLInstrumentKind
    {
        /// <summary>One two-operator voice (operators 0 and 1).</summary>
        TwoOp = 0,
        /// <summary>One OPL3 four-operator voice (operators 0–3, connection from both connection bits).</summary>
        FourOp = 1,
        /// <summary>Two layered two-operator voices ("pseudo 4-op" / DMX double voice), optionally detuned.</summary>
        DoubleVoice = 2,
    }

    /// <summary>Envelope generator stage of an operator.</summary>
    public enum OPLEnvelopeStage : byte
    {
        /// <summary>Silent / finished.</summary>
        Off = 0,
        /// <summary>Exponential attack towards 0 dB.</summary>
        Attack = 1,
        /// <summary>Linear (in dB) decay towards the sustain level.</summary>
        Decay = 2,
        /// <summary>Holding at the sustain level (sustaining type) or decaying at the release rate (percussive type).</summary>
        Sustain = 3,
        /// <summary>Key released: decaying at the release rate.</summary>
        Release = 4,
    }
}
