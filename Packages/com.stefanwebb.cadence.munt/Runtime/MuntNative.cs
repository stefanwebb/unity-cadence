// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Runtime.InteropServices;

namespace StefanWebb.Cadence.Munt
{
    /// <summary>
    /// P/Invoke declarations for the parts of libmt32emu's C interface (<c>c_interface.h</c>, libmt32emu 2.5 or later)
    /// that the add-on uses. The library is loaded dynamically by name ("mt32emu": <c>mt32emu.dll</c>,
    /// <c>libmt32emu.dylib</c>, <c>libmt32emu.so</c>), so it stays a separately replaceable component as the LGPL
    /// requires.
    /// <para>
    /// Every call can throw <see cref="DllNotFoundException"/> (library missing) or <see cref="EntryPointNotFoundException"/>
    /// (library older than the function). Callers probe on the main thread and never call an unprobed function from
    /// the audio thread.
    /// </para>
    /// </summary>
    internal static unsafe class MuntNative
    {
        /// <summary>Library name passed to <see cref="DllImportAttribute"/>.</summary>
        public const string Lib = "mt32emu";

        private const CallingConvention Cc = CallingConvention.Cdecl;

        /// <summary><c>MT32EMU_BOOL_FALSE</c>.</summary>
        public const int False = 0;

        /// <summary><c>MT32EMU_BOOL_TRUE</c>.</summary>
        public const int True = 1;

        /// <summary><c>MT32EMU_MIDI_DELAY_MODE_IMMEDIATE</c>: no emulated MIDI cable delay.</summary>
        public const int MidiDelayImmediate = 0;

        /// <summary>Size of the buffer <see cref="mt32emu_get_display_state"/> writes (20 characters + NUL).</summary>
        public const int DisplayBufferSize = 21;

        /// <summary><c>mt32emu_rom_info</c>: six C strings owned by the library (static data), any of which may be null.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct RomInfo
        {
            /// <summary>Control ROM identifier, e.g. "ctrl_mt32_1_07".</summary>
            public IntPtr ControlRomId;
            /// <summary>Human-readable control ROM description.</summary>
            public IntPtr ControlRomDescription;
            /// <summary>Control ROM SHA-1 as 40 hex digits.</summary>
            public IntPtr ControlRomSha1Digest;
            /// <summary>PCM ROM identifier, e.g. "pcm_mt32".</summary>
            public IntPtr PcmRomId;
            /// <summary>Human-readable PCM ROM description.</summary>
            public IntPtr PcmRomDescription;
            /// <summary>PCM ROM SHA-1 as 40 hex digits.</summary>
            public IntPtr PcmRomSha1Digest;
        }

        // ---- Context-independent ------------------------------------------------------------------------------

        /// <summary>Library version as "MAJOR.MINOR.PATCH" (static string).</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern IntPtr mt32emu_get_library_version_string();

        /// <summary>Library version as 0x00MMmmpp.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern uint mt32emu_get_library_version_int();

        /// <summary>Identifies a ROM image in memory by SHA-1. <paramref name="machineId"/> may be null (any machine). Since 2.5.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_identify_rom_data(RomInfo* romInfo, byte* data, UIntPtr dataSize, byte* machineId);

        /// <summary>Loads a file and identifies the ROM image it contains. Path is passed to the C runtime as-is. Since 2.5.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_identify_rom_file(RomInfo* romInfo, byte* fileName, byte* machineId);

        // ---- Context lifetime and configuration ---------------------------------------------------------------

        /// <summary>
        /// Creates an emulation context. The report handler is a union of interface pointers passed by value, i.e. a
        /// single pointer; <see cref="IntPtr.Zero"/> installs the library's default (silent) handler.
        /// </summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern IntPtr mt32emu_create_context(IntPtr reportHandler, IntPtr instanceData);

        /// <summary>Closes the synth (if open) and destroys the context.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_free_context(IntPtr context);

        /// <summary>Identifies and adds a ROM image from memory (the data is copied). <paramref name="sha1Digest"/> may be null.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_add_rom_data(IntPtr context, byte* data, UIntPtr dataSize, IntPtr sha1Digest);

        /// <summary>Identifies and adds a ROM image from a file. Path is passed to the C runtime as-is.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_add_rom_file(IntPtr context, byte* fileName);

        /// <summary>Describes the ROMs added to the context; fields are null for ROMs not added yet.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_get_rom_info(IntPtr context, RomInfo* romInfo);

        /// <summary>Maximum simultaneous partials; takes effect at the next open.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_partial_count(IntPtr context, uint partialCount);

        /// <summary>Analogue output emulation mode; takes effect at the next open.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_analog_output_mode(IntPtr context, MuntAnalogOutputMode mode);

        /// <summary>Output sample rate for the built-in resampler (0 = the mode's native rate); takes effect at the next open.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_stereo_output_samplerate(IntPtr context, double sampleRate);

        /// <summary>Resampler quality; takes effect at the next open.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_samplerate_conversion_quality(IntPtr context, MuntSampleRateConversionQuality quality);

        /// <summary>Wave generator / renderer type; takes effect at the next open.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_select_renderer_type(IntPtr context, MuntRendererType rendererType);

        /// <summary>Opens the synth with the ROMs added. Returns <see cref="MuntReturnCode.Ok"/> on success.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_open_synth(IntPtr context);

        /// <summary>Closes the synth; added ROMs stay in the context.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_close_synth(IntPtr context);

        /// <summary>Whether the synth is open (mt32emu_boolean).</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern int mt32emu_is_open(IntPtr context);

        /// <summary>The sample rate <see cref="mt32emu_render_float"/> actually produces.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern uint mt32emu_get_actual_stereo_output_samplerate(IntPtr context);

        /// <summary>Emulated MIDI interface delay mode (0 = immediate).</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_midi_delay_mode(IntPtr context, int mode);

        /// <summary>Preallocates SysEx storage for the MIDI queue so queued SysEx never allocates while rendering.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_configure_midi_event_queue_sysex_storage(IntPtr context, uint storageBufferSize);

        /// <summary>Keeps every reverb mode's buffers allocated so switching modes never allocates while rendering.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_preallocate_reverb_memory(IntPtr context, int enabled);

        // ---- MIDI -------------------------------------------------------------------------------------------

        /// <summary>Processes every queued MIDI event immediately.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_flush_midi_queue(IntPtr context);

        /// <summary>Queues a short message (status | data1 &lt;&lt; 8 | data2 &lt;&lt; 16) at the current render position.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_play_msg(IntPtr context, uint message);

        /// <summary>Queues a complete SysEx message (F0 … F7) at the current render position.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern MuntReturnCode mt32emu_play_sysex(IntPtr context, byte* sysex, uint length);

        /// <summary>Plays a short message immediately, bypassing the queue (ignored while a poly is being aborted).</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_play_msg_now(IntPtr context, uint message);

        /// <summary>Plays a complete SysEx message (F0 … F7) immediately, bypassing the queue.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_play_sysex_now(IntPtr context, byte* sysex, uint length);

        // ---- Output -----------------------------------------------------------------------------------------

        /// <summary>Enables or disables the wet reverb output.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_reverb_enabled(IntPtr context, int enabled);

        /// <summary>Gain of the dry (non-reverb) output channels.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_output_gain(IntPtr context, float gain);

        /// <summary>Gain of the wet reverb output channels.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_set_reverb_output_gain(IntPtr context, float gain);

        /// <summary>Renders <paramref name="frames"/> interleaved stereo float frames into <paramref name="stream"/>.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_render_float(IntPtr context, float* stream, uint frames);

        // ---- State ------------------------------------------------------------------------------------------

        /// <summary>Maximum simultaneous partials of the open synth.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern uint mt32emu_get_partial_count(IntPtr context);

        /// <summary>Bit set of parts (bit 0 = part 1 … bit 8 = rhythm) with at least one non-releasing partial.</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern uint mt32emu_get_part_states(IntPtr context);

        /// <summary>Partial states, 2 bits each, 4 per byte from the least significant bits (0 = inactive).</summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern void mt32emu_get_partial_states(IntPtr context, byte* partialStates);

        /// <summary>
        /// Writes the emulated LCD text (NUL-terminated, buffer of at least <see cref="DisplayBufferSize"/> bytes) and
        /// returns whether the MIDI MESSAGE LED is lit. Since 2.6.
        /// </summary>
        [DllImport(Lib, CallingConvention = Cc)]
        public static extern int mt32emu_get_display_state(IntPtr context, byte* targetBuffer, int narrowLcd);

        /// <summary>Converts a NUL-terminated ASCII/UTF-8 C string owned by the library to a managed string (null for null).</summary>
        public static string ToManaged(IntPtr cString) => cString == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(cString);
    }
}
