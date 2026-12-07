// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Munt
{
    /// <summary>Return codes of libmt32emu's C interface (<c>mt32emu_return_code</c>).</summary>
    public enum MuntReturnCode
    {
        /// <summary>Operation completed normally.</summary>
        Ok = 0,
        /// <summary>A control ROM image was identified and added.</summary>
        AddedControlRom = 1,
        /// <summary>A PCM ROM image was identified and added.</summary>
        AddedPcmRom = 2,
        /// <summary>One half of a split control ROM was added; the other half is still needed.</summary>
        AddedPartialControlRom = 3,
        /// <summary>One half of a split PCM ROM was added; the other half is still needed.</summary>
        AddedPartialPcmRom = 4,
        /// <summary>The data is not a ROM image libmt32emu knows (checked by SHA-1).</summary>
        RomNotIdentified = -1,
        /// <summary>The file does not exist.</summary>
        FileNotFound = -2,
        /// <summary>The file could not be read.</summary>
        FileNotLoaded = -3,
        /// <summary>The synth cannot open because the control or PCM ROM is missing.</summary>
        MissingRoms = -4,
        /// <summary>The synth is not open.</summary>
        NotOpened = -5,
        /// <summary>The MIDI event queue is full.</summary>
        QueueFull = -6,
        /// <summary>The two halves of a split ROM do not belong together.</summary>
        RomsNotPairable = -7,
        /// <summary>The machine ID is unknown.</summary>
        MachineNotIdentified = -8,
        /// <summary>An unspecified error occurred.</summary>
        Failed = -100,
    }

    /// <summary>How libmt32emu emulates the analogue output stage of the hardware (<c>mt32emu_analog_output_mode</c>).</summary>
    public enum MuntAnalogOutputMode
    {
        /// <summary>Only the digital path: the samples at the DAC input. Cheapest.</summary>
        DigitalOnly = 0,
        /// <summary>Coarse emulation of the output low-pass filter; high frequencies are boosted.</summary>
        Coarse = 1,
        /// <summary>Finer emulation of the output filter, at 48 kHz, including the audible mirror spectra above 16 kHz.</summary>
        Accurate = 2,
        /// <summary>Like <see cref="Accurate"/> but 2× oversampled (96 kHz) internally.</summary>
        Oversampled = 3,
    }

    /// <summary>Quality of libmt32emu's built-in sample-rate converter (<c>mt32emu_samplerate_conversion_quality</c>).</summary>
    public enum MuntSampleRateConversionQuality
    {
        /// <summary>Fastest, lowest quality.</summary>
        Fastest = 0,
        /// <summary>Fast.</summary>
        Fast = 1,
        /// <summary>Good quality; the usual choice.</summary>
        Good = 2,
        /// <summary>Best quality, most CPU.</summary>
        Best = 3,
    }

    /// <summary>libmt32emu's wave generator and renderer (<c>mt32emu_renderer_type</c>).</summary>
    public enum MuntRendererType
    {
        /// <summary>16-bit integer renderer with the bit-accurate LA32 model. Maximum emulation accuracy.</summary>
        Bit16s = 0,
        /// <summary>Float renderer with a simplified wave generator. Less noise, slightly less authentic.</summary>
        Float = 1,
    }

    /// <summary>State of a <see cref="MuntSynthesizer"/>.</summary>
    public enum MuntStatus
    {
        /// <summary><see cref="MuntSynthesizer.Initialize"/> has not been called yet.</summary>
        NotInitialized,
        /// <summary>The emulator is open and rendering.</summary>
        Ready,
        /// <summary>The native libmt32emu library could not be loaded (not built, wrong architecture, or too old).</summary>
        LibraryMissing,
        /// <summary>A ROM path is empty, or the file does not exist or cannot be read.</summary>
        RomMissing,
        /// <summary>A ROM file was read but libmt32emu did not accept it as a control or PCM ROM.</summary>
        RomInvalid,
        /// <summary>The ROMs were accepted but the emulator failed to open.</summary>
        OpenFailed,
        /// <summary>The synthesizer has been disposed.</summary>
        Disposed,
    }
}
