// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Threading;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Munt
{
    /// <summary>
    /// An <see cref="ISynthesizer"/> backed by Munt's libmt32emu: a ROM-based, hardware-accurate emulation of the
    /// MT-32 family (MT-32 old and new, CM-32L, LAPC-I, depending on the ROMs supplied).
    /// <para>
    /// Unlike Cadence's own synths this does not derive from <see cref="SynthesizerBase"/>: the emulated hardware
    /// handles sustain, RPNs, controller resets and SysEx itself, exactly as the original firmware did, so raw MIDI is
    /// forwarded unchanged. Only <see cref="MasterVolume"/> is applied on the Cadence side.
    /// </para>
    /// <para>
    /// If the native library or the ROMs are missing, <see cref="Initialize"/> does not throw: the synth renders
    /// silence and <see cref="Status"/> / <see cref="LastError"/> say why.
    /// </para>
    /// <para>
    /// Threading: as for every <see cref="ISynthesizer"/>, MIDI, <see cref="Reset"/> and <see cref="Render"/> come from
    /// one (audio) thread and are allocation- and lock-free. <see cref="Initialize"/> and <see cref="Dispose"/> run on
    /// the main thread. The read-only status properties (<see cref="DisplayText"/>, <see cref="ActiveVoiceCount"/>,
    /// <see cref="ActivePartMask"/>, ...) and the gain/reverb setters are safe from any thread.
    /// </para>
    /// </summary>
    public sealed unsafe class MuntSynthesizer : ISynthesizer, IDisposable
    {
        /// <summary>Frames rendered per native call; longer host blocks are rendered in several chunks.</summary>
        public const int BlockFrames = 1024;

        private const int GuardIdle = 0, GuardBusy = 1, GuardClosed = 2;
        private const int SysExStorageBytes = 32768;

        // F0 41 10 16 12 7F 00 00 00 cs F7: a DT1 write to address 7F 00 00, which resets the whole unit.
        private static readonly byte[] ResetSysEx = SysEx.RolandDataSet(0x10, 0x16, 0x7F0000, new byte[] { 0x00 });

        // A well-formed SysEx for the non-commercial manufacturer ID, which the emulator ignores (used to bind entry points).
        private static readonly byte[] IgnoredSysEx = { 0xF0, 0x7D, 0x00, 0xF7 };

        private readonly MuntSettings _settings;
        private readonly byte[][] _startupSysEx;
        private readonly bool _useQueue;

        private MuntContextHandle _handle;
        private IntPtr _ctx;
        private int _guard = GuardClosed;
        private bool _disposed;

        private float[] _buffer;
        private byte[] _partialStates = new byte[1];
        private readonly byte[] _lcdWork = new byte[MuntNative.DisplayBufferSize + 3];
        private readonly byte[] _lcdShared = new byte[MuntNative.DisplayBufferSize + 3];
        private bool _hasDisplay;
        private int _pollInterval, _pollCountdown;

        // Published by the audio thread.
        private int _lcdSeq;
        private int _activePartials;
        private int _partMask;
        private int _midiLed;

        // Read side of the LCD (any thread).
        private sealed class LcdSnapshot
        {
            public readonly int Seq;
            public readonly string Text;
            public LcdSnapshot(int seq, string text) { Seq = seq; Text = text; }
        }
        private LcdSnapshot _lcdSnapshot;

        // Parameters changed from other threads, applied at the start of the next Render.
        private float _outputGain, _reverbOutputGain;
        private int _reverbEnabled;
        private int _paramsDirty;

        private volatile string _lastError;
        private volatile string _libraryVersion;

        /// <summary>Creates an uninitialized synthesizer; nothing native happens until <see cref="Initialize"/>.</summary>
        /// <param name="settings">ROM paths and emulation settings (copied where it matters; later edits are ignored).</param>
        public MuntSynthesizer(MuntSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _useQueue = settings.UseMidiQueue;
            _outputGain = settings.OutputGain;
            _reverbOutputGain = settings.ReverbOutputGain;
            _reverbEnabled = settings.ReverbEnabled ? 1 : 0;
            MasterVolume = settings.MasterVolume;

            var startup = new List<byte[]>();
            if (settings.StartupSysEx != null)
                foreach (var m in settings.StartupSysEx)
                    if (m != null && m.Length >= 2 && m[0] == 0xF0 && m[m.Length - 1] == 0xF7)
                        startup.Add((byte[])m.Clone());
            _startupSysEx = startup.ToArray();
        }

        // ---- ISynthesizer ---------------------------------------------------------------------------------------

        /// <inheritdoc />
        public string Name => "MT-32 (Munt)";

        /// <inheritdoc />
        public int SampleRate { get; private set; }

        /// <inheritdoc />
        public float MasterVolume { get; set; } = 1f;

        /// <summary>Number of partials currently sounding (the MT-32's unit of polyphony), updated after every render.</summary>
        public int ActiveVoiceCount => Volatile.Read(ref _activePartials);

        // ---- Status ---------------------------------------------------------------------------------------------

        /// <summary>Whether the emulator is open and rendering, or why not.</summary>
        public MuntStatus Status { get; private set; }

        /// <summary>A readable description of the last problem, or null. May hold a warning while <see cref="Status"/> is Ready.</summary>
        public string LastError => _lastError;

        /// <summary>The libmt32emu return code of the step that failed in <see cref="Initialize"/> (Ok if none did).</summary>
        public MuntReturnCode LastReturnCode { get; private set; }

        /// <summary>True when <see cref="Status"/> is <see cref="MuntStatus.Ready"/>.</summary>
        public bool IsReady => Status == MuntStatus.Ready;

        /// <summary>The loaded libmt32emu version ("MAJOR.MINOR.PATCH"), or null if it could not be loaded.</summary>
        public string LibraryVersion => _libraryVersion;

        /// <summary>The ROMs the emulator identified and loaded.</summary>
        public MuntRomInfo RomInfo { get; private set; }

        /// <summary>Maximum simultaneous partials of the open emulator.</summary>
        public int PartialCount { get; private set; }

        /// <summary>The sample rate libmt32emu reports it produces; equals <see cref="SampleRate"/> when resampling works.</summary>
        public int NativeOutputSampleRate { get; private set; }

        /// <summary>True if the library provides the LCD API (libmt32emu 2.6+), so <see cref="DisplayText"/> is live.</summary>
        public bool IsDisplaySupported => _hasDisplay;

        /// <summary>
        /// The 20-character LCD text of the emulated unit (power-up message, master volume / part status, SysEx
        /// messages, checksum errors), refreshed several times a second while rendering. Empty if unsupported.
        /// Safe to read from any thread; allocates only when the text changed.
        /// </summary>
        public string DisplayText
        {
            get
            {
                for (var attempt = 0; attempt < 4; attempt++)
                {
                    var s1 = Volatile.Read(ref _lcdSeq);
                    if ((s1 & 1) != 0) { Thread.SpinWait(20); continue; }
                    var snap = Volatile.Read(ref _lcdSnapshot);
                    if (snap != null && snap.Seq == s1) return snap.Text;
                    var copy = new byte[_lcdShared.Length];
                    Buffer.BlockCopy(_lcdShared, 0, copy, 0, copy.Length);
                    Thread.MemoryBarrier();
                    if (Volatile.Read(ref _lcdSeq) != s1) continue;
                    var text = DecodeLcd(copy);
                    Volatile.Write(ref _lcdSnapshot, new LcdSnapshot(s1, text));
                    return text;
                }
                return Volatile.Read(ref _lcdSnapshot)?.Text ?? string.Empty;
            }
        }

        /// <summary>Whether the MIDI MESSAGE LED is lit (libmt32emu 2.6+).</summary>
        public bool MidiMessageLed => Volatile.Read(ref _midiLed) != 0;

        /// <summary>Bit set of parts with sounding notes: bit 0 = part 1 … bit 7 = part 8, bit 8 = rhythm.</summary>
        public int ActivePartMask => Volatile.Read(ref _partMask);

        // ---- Live parameters ------------------------------------------------------------------------------------

        /// <summary>Gain of the dry output channels (1 = hardware level). Applied at the next render; any thread.</summary>
        public float OutputGain
        {
            get => Volatile.Read(ref _outputGain);
            set { Volatile.Write(ref _outputGain, Math.Max(0f, value)); Interlocked.Exchange(ref _paramsDirty, 1); }
        }

        /// <summary>Gain of the wet reverb channels (1 = hardware level). Applied at the next render; any thread.</summary>
        public float ReverbOutputGain
        {
            get => Volatile.Read(ref _reverbOutputGain);
            set { Volatile.Write(ref _reverbOutputGain, Math.Max(0f, value)); Interlocked.Exchange(ref _paramsDirty, 1); }
        }

        /// <summary>Whether the wet reverb output is enabled. Applied at the next render; any thread.</summary>
        public bool ReverbEnabled
        {
            get => Volatile.Read(ref _reverbEnabled) != 0;
            set { Volatile.Write(ref _reverbEnabled, value ? 1 : 0); Interlocked.Exchange(ref _paramsDirty, 1); }
        }

        // ---- Lifecycle ------------------------------------------------------------------------------------------

        /// <summary>
        /// Loads the library and the ROMs and opens the emulator at <paramref name="sampleRate"/>. Main thread only.
        /// Never throws for a missing library or ROM: check <see cref="Status"/> afterwards. Calling it again re-opens
        /// the emulator from scratch.
        /// </summary>
        public void Initialize(int sampleRate)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            CloseContext();
            SampleRate = sampleRate;
            if (_disposed) { Status = MuntStatus.Disposed; return; }

            LastReturnCode = MuntReturnCode.Ok;
            RomInfo = default;
            PartialCount = 0;
            NativeOutputSampleRate = 0;

            if (!MuntLibrary.TryGetVersion(out var version, out var error))
            {
                Fail(MuntStatus.LibraryMissing, error, MuntReturnCode.Failed);
                return;
            }
            _libraryVersion = version;

            if (!MuntLibrary.TryReadRom(_settings.ControlRomPath, out var controlRom, out var status, out error))
            {
                Fail(status, "Control ROM: " + error, MuntReturnCode.FileNotFound);
                return;
            }
            if (!MuntLibrary.TryReadRom(_settings.PcmRomPath, out var pcmRom, out status, out error))
            {
                Fail(status, "PCM ROM: " + error, MuntReturnCode.FileNotFound);
                return;
            }

            MuntContextHandle handle = null;
            try
            {
                var ctx = MuntNative.mt32emu_create_context(IntPtr.Zero, IntPtr.Zero);
                if (ctx == IntPtr.Zero)
                {
                    Fail(MuntStatus.OpenFailed, "libmt32emu could not create an emulation context.", MuntReturnCode.Failed);
                    return;
                }
                handle = new MuntContextHandle(ctx);

                var rcControl = AddRom(ctx, controlRom);
                var rcPcm = AddRom(ctx, pcmRom);
                var info = default(MuntNative.RomInfo);
                MuntNative.mt32emu_get_rom_info(ctx, &info);
                RomInfo = MuntRomInfo.FromNative(info);
                if (!RomInfo.HasControlRom || !RomInfo.HasPcmRom)
                {
                    var rc = rcControl < 0 ? rcControl : rcPcm < 0 ? rcPcm : MuntReturnCode.MissingRoms;
                    handle.Dispose();
                    Fail(MuntStatus.RomInvalid, DescribeRomProblem(rcControl, rcPcm), rc);
                    return;
                }

                MuntNative.mt32emu_set_partial_count(ctx, (uint)Math.Max(8, Math.Min(256, _settings.PartialCount)));
                MuntNative.mt32emu_set_analog_output_mode(ctx, _settings.AnalogOutputMode);
                MuntNative.mt32emu_select_renderer_type(ctx, _settings.RendererType);
                MuntNative.mt32emu_set_stereo_output_samplerate(ctx, sampleRate);
                MuntNative.mt32emu_set_samplerate_conversion_quality(ctx, _settings.SampleRateConversionQuality);

                var openRc = MuntNative.mt32emu_open_synth(ctx);
                if (openRc != MuntReturnCode.Ok)
                {
                    handle.Dispose();
                    Fail(MuntStatus.OpenFailed, "libmt32emu could not open the emulator: " + MuntLibrary.Describe(openRc), openRc);
                    return;
                }

                // Cadence already delivers MIDI at the right sample, so don't emulate a MIDI cable's delay on top.
                MuntNative.mt32emu_set_midi_delay_mode(ctx, MuntNative.MidiDelayImmediate);
                TryOptional(() => MuntNative.mt32emu_configure_midi_event_queue_sysex_storage(ctx, SysExStorageBytes));
                TryOptional(() => MuntNative.mt32emu_preallocate_reverb_memory(ctx, MuntNative.True));
                ApplyParameters(ctx);

                PartialCount = (int)MuntNative.mt32emu_get_partial_count(ctx);
                NativeOutputSampleRate = (int)MuntNative.mt32emu_get_actual_stereo_output_samplerate(ctx);
                _partialStates = new byte[Math.Max(1, (PartialCount + 3) / 4)];
                _buffer = new float[BlockFrames * 2];
                _pollInterval = Math.Max(256, sampleRate / 50);
                _pollCountdown = 0;

                WarmUp(ctx);
                foreach (var m in _startupSysEx) PlaySysExNow(ctx, m);

                _handle = handle;
                _ctx = ctx;
                Status = MuntStatus.Ready;
                _lastError = NativeOutputSampleRate != sampleRate
                    ? $"libmt32emu renders at {NativeOutputSampleRate} Hz instead of {sampleRate} Hz; it was probably built without its internal resampler, so pitch will be wrong."
                    : null;
                Volatile.Write(ref _guard, GuardIdle);
            }
            catch (Exception ex) when (MuntLibrary.IsLoadError(ex))
            {
                handle?.Dispose();
                Fail(MuntStatus.LibraryMissing, MuntLibrary.DescribeLoadError(ex), MuntReturnCode.Failed);
            }
        }

        /// <summary>Closes the emulator and frees the native context. Safe to call more than once; main thread.</summary>
        public void Dispose()
        {
            CloseContext();
            _disposed = true;
            Status = MuntStatus.Disposed;
        }

        /// <summary>
        /// Silences everything and returns the emulated unit to its power-on state (a Roland "reset all parameters"
        /// SysEx, which also discards uploaded timbres), then re-sends <see cref="MuntSettings.StartupSysEx"/>.
        /// Audio thread; allocation-free.
        /// </summary>
        public void Reset()
        {
            if (Interlocked.CompareExchange(ref _guard, GuardBusy, GuardIdle) != GuardIdle) return;
            var ctx = _ctx;
            MuntNative.mt32emu_flush_midi_queue(ctx);
            PlaySysExNow(ctx, ResetSysEx);
            for (var i = 0; i < _startupSysEx.Length; i++) PlaySysExNow(ctx, _startupSysEx[i]);
            Volatile.Write(ref _guard, GuardIdle);
        }

        // ---- MIDI -----------------------------------------------------------------------------------------------

        /// <summary>Forwards a channel message to the emulator unchanged. Audio thread; allocation-free.</summary>
        public void ProcessMidiMessage(MidiMessage message)
        {
            if (message.Status < 0x80 || message.Status >= 0xF0) return;
            if (Interlocked.CompareExchange(ref _guard, GuardBusy, GuardIdle) != GuardIdle) return;
            var ctx = _ctx;
            var packed = (uint)(message.Status | (message.Data1 << 8) | (message.Data2 << 16));
            if (!_useQueue || MuntNative.mt32emu_play_msg(ctx, packed) != MuntReturnCode.Ok)
                MuntNative.mt32emu_play_msg_now(ctx, packed);
            Volatile.Write(ref _guard, GuardIdle);
        }

        /// <summary>Forwards a complete SysEx message (F0 … F7) to the emulator. Audio thread; allocation-free.</summary>
        public void ProcessSysEx(ReadOnlySpan<byte> data)
        {
            if (data.Length < 2 || data[0] != 0xF0) return;
            if (Interlocked.CompareExchange(ref _guard, GuardBusy, GuardIdle) != GuardIdle) return;
            var ctx = _ctx;
            fixed (byte* p = data)
            {
                if (!_useQueue || MuntNative.mt32emu_play_sysex(ctx, p, (uint)data.Length) != MuntReturnCode.Ok)
                    MuntNative.mt32emu_play_sysex_now(ctx, p, (uint)data.Length);
            }
            Volatile.Write(ref _guard, GuardIdle);
        }

        // ---- Rendering ------------------------------------------------------------------------------------------

        /// <summary>
        /// Renders <c>left.Length</c> frames and adds them, scaled by <see cref="MasterVolume"/>, into the buffers.
        /// Adds nothing (silence) when the emulator is not ready. Audio thread; allocation-free.
        /// </summary>
        public void Render(Span<float> left, Span<float> right)
        {
            var n = Math.Min(left.Length, right.Length);
            if (n == 0) return;
            if (Interlocked.CompareExchange(ref _guard, GuardBusy, GuardIdle) != GuardIdle) return;
            var ctx = _ctx;

            if (Volatile.Read(ref _paramsDirty) != 0 && Interlocked.Exchange(ref _paramsDirty, 0) != 0)
                ApplyParameters(ctx);

            var g = MasterVolume;
            fixed (float* buf = _buffer)
            {
                var done = 0;
                while (done < n)
                {
                    var chunk = Math.Min(n - done, BlockFrames);
                    MuntNative.mt32emu_render_float(ctx, buf, (uint)chunk);
                    for (int i = 0, j = 0; i < chunk; i++, j += 2)
                    {
                        left[done + i] += buf[j] * g;
                        right[done + i] += buf[j + 1] * g;
                    }
                    done += chunk;
                }
            }

            _pollCountdown -= n;
            if (_pollCountdown <= 0)
            {
                _pollCountdown = _pollInterval;
                PollState(ctx);
            }
            Volatile.Write(ref _guard, GuardIdle);
        }

        // ---- Internals ------------------------------------------------------------------------------------------

        private void PollState(IntPtr ctx)
        {
            fixed (byte* states = _partialStates)
                MuntNative.mt32emu_get_partial_states(ctx, states);
            var active = 0;
            for (var i = 0; i < _partialStates.Length; i++)
            {
                int b = _partialStates[i];
                if ((b & 0x03) != 0) active++;
                if ((b & 0x0C) != 0) active++;
                if ((b & 0x30) != 0) active++;
                if ((b & 0xC0) != 0) active++;
            }
            Volatile.Write(ref _activePartials, active);
            Volatile.Write(ref _partMask, (int)MuntNative.mt32emu_get_part_states(ctx));

            if (!_hasDisplay) return;
            int led;
            fixed (byte* lcd = _lcdWork)
                led = MuntNative.mt32emu_get_display_state(ctx, lcd, MuntNative.False);
            Volatile.Write(ref _midiLed, led);

            var changed = false;
            for (var i = 0; i < _lcdWork.Length; i++)
                if (_lcdWork[i] != _lcdShared[i]) { changed = true; break; }
            if (!changed) return;
            Interlocked.Increment(ref _lcdSeq); // odd: writing
            Buffer.BlockCopy(_lcdWork, 0, _lcdShared, 0, _lcdWork.Length);
            Interlocked.Increment(ref _lcdSeq); // even: stable
        }

        private void ApplyParameters(IntPtr ctx)
        {
            MuntNative.mt32emu_set_reverb_enabled(ctx, Volatile.Read(ref _reverbEnabled) != 0 ? MuntNative.True : MuntNative.False);
            MuntNative.mt32emu_set_output_gain(ctx, Volatile.Read(ref _outputGain));
            MuntNative.mt32emu_set_reverb_output_gain(ctx, Volatile.Read(ref _reverbOutputGain));
        }

        /// <summary>
        /// Calls every function the audio thread uses once, on the main thread, so the runtime binds (and, if the
        /// library lacks one, fails on) them here rather than inside the first <see cref="Render"/>.
        /// </summary>
        private void WarmUp(IntPtr ctx)
        {
            MuntNative.mt32emu_play_msg_now(ctx, 0xFE);
            MuntNative.mt32emu_play_msg(ctx, 0xFE);
            fixed (byte* p = IgnoredSysEx)
            {
                MuntNative.mt32emu_play_sysex_now(ctx, p, (uint)IgnoredSysEx.Length);
                MuntNative.mt32emu_play_sysex(ctx, p, (uint)IgnoredSysEx.Length);
            }
            MuntNative.mt32emu_flush_midi_queue(ctx);
            fixed (float* buf = _buffer)
                MuntNative.mt32emu_render_float(ctx, buf, 16);
            try
            {
                fixed (byte* lcd = _lcdWork)
                    MuntNative.mt32emu_get_display_state(ctx, lcd, MuntNative.False);
                _hasDisplay = true;
            }
            catch (EntryPointNotFoundException)
            {
                _hasDisplay = false;
            }
            Array.Clear(_lcdWork, 0, _lcdWork.Length);
            PollState(ctx);
        }

        private static void TryOptional(Action call)
        {
            try { call(); }
            catch (EntryPointNotFoundException) { /* Older library: the feature is simply unavailable. */ }
        }

        private static MuntReturnCode AddRom(IntPtr ctx, byte[] data)
        {
            fixed (byte* p = data)
                return MuntNative.mt32emu_add_rom_data(ctx, p, (UIntPtr)data.Length, IntPtr.Zero);
        }

        private static void PlaySysExNow(IntPtr ctx, byte[] message)
        {
            fixed (byte* p = message)
                MuntNative.mt32emu_play_sysex_now(ctx, p, (uint)message.Length);
        }

        private string DescribeRomProblem(MuntReturnCode rcControl, MuntReturnCode rcPcm)
        {
            if (rcControl < 0) return $"Control ROM ({_settings.ControlRomPath}): {MuntLibrary.Describe(rcControl)}";
            if (rcPcm < 0) return $"PCM ROM ({_settings.PcmRomPath}): {MuntLibrary.Describe(rcPcm)}";
            if (rcControl == MuntReturnCode.AddedPartialControlRom || rcPcm == MuntReturnCode.AddedPartialControlRom)
                return MuntLibrary.Describe(MuntReturnCode.AddedPartialControlRom);
            if (rcControl == MuntReturnCode.AddedPartialPcmRom || rcPcm == MuntReturnCode.AddedPartialPcmRom)
                return MuntLibrary.Describe(MuntReturnCode.AddedPartialPcmRom);
            if (!RomInfo.HasControlRom) return "No control ROM was found: both files are PCM ROMs.";
            return "No PCM ROM was found: both files are control ROMs.";
        }

        private void Fail(MuntStatus status, string error, MuntReturnCode code)
        {
            Status = status;
            _lastError = error;
            LastReturnCode = code;
        }

        private void CloseContext()
        {
            var spin = new SpinWait();
            while (Interlocked.CompareExchange(ref _guard, GuardClosed, GuardIdle) == GuardBusy) spin.SpinOnce();
            _ctx = IntPtr.Zero;
            _handle?.Dispose();
            _handle = null;
            Volatile.Write(ref _activePartials, 0);
            Volatile.Write(ref _partMask, 0);
            Volatile.Write(ref _midiLed, 0);
        }

        private static string DecodeLcd(byte[] bytes)
        {
            var len = 0;
            while (len < bytes.Length && bytes[len] != 0) len++;
            var chars = new char[len];
            for (var i = 0; i < len; i++)
            {
                var b = bytes[i];
                chars[i] = b >= 0x20 && b < 0x7F ? (char)b : ' ';
            }
            return new string(chars);
        }
    }
}
