// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Munt
{
    /// <summary>
    /// Configuration for a <see cref="MuntSynthesizer"/>. Read once, in <see cref="MuntSynthesizer.Initialize"/>;
    /// later changes to this object have no effect on a synth that is already initialized.
    /// </summary>
    public sealed class MuntSettings
    {
        /// <summary>Absolute path of the control ROM image (e.g. MT32_CONTROL.ROM).</summary>
        public string ControlRomPath = "";

        /// <summary>Absolute path of the PCM ROM image (e.g. MT32_PCM.ROM).</summary>
        public string PcmRomPath = "";

        /// <summary>Analogue output stage emulation. Default <see cref="MuntAnalogOutputMode.Accurate"/>.</summary>
        public MuntAnalogOutputMode AnalogOutputMode = MuntAnalogOutputMode.Accurate;

        /// <summary>Wave generator. Default <see cref="MuntRendererType.Bit16s"/> (bit-accurate).</summary>
        public MuntRendererType RendererType = MuntRendererType.Bit16s;

        /// <summary>Quality of the resampler that converts to the host's output rate.</summary>
        public MuntSampleRateConversionQuality SampleRateConversionQuality = MuntSampleRateConversionQuality.Good;

        /// <summary>Maximum simultaneous partials (the hardware has 32). 8–256.</summary>
        public int PartialCount = 32;

        /// <summary>Whether the wet reverb output is enabled.</summary>
        public bool ReverbEnabled = true;

        /// <summary>Gain of the dry output channels (1 = the hardware's level).</summary>
        public float OutputGain = 1f;

        /// <summary>Gain of the wet reverb channels (1 = the hardware's level).</summary>
        public float ReverbOutputGain = 1f;

        /// <summary>Linear gain Cadence applies after the emulator (<see cref="MuntSynthesizer.MasterVolume"/>).</summary>
        public float MasterVolume = 1f;

        /// <summary>
        /// Deliver MIDI through libmt32emu's event queue (default) rather than its immediate-play functions. Both play
        /// at the same position, but the queue waits while the emulator finishes aborting a stolen poly and guarantees
        /// zero-length notes still sound, as the hardware does; the immediate functions drop events in those cases.
        /// </summary>
        public bool UseMidiQueue = true;

        /// <summary>
        /// Complete SysEx messages (F0 … F7) sent, in order, when the synth opens and after every
        /// <see cref="MuntSynthesizer.Reset"/>: a game's custom timbres, patches, rhythm setup and display text.
        /// </summary>
        public byte[][] StartupSysEx;
    }
}
