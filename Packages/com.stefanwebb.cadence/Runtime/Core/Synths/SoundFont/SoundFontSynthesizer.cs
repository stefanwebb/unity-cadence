// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>Sample interpolation quality used by <see cref="SoundFontSynthesizer"/>.</summary>
    public enum SampleInterpolation
    {
        /// <summary>Nearest sample (cheapest, gritty "lo-fi" sound).</summary>
        None = 0,
        /// <summary>Linear interpolation between neighbouring samples.</summary>
        Linear = 1,
        /// <summary>4-point, 3rd-order Hermite interpolation (default; best quality).</summary>
        Hermite = 2,
    }

    /// <summary>
    /// A real-time SoundFont 2 sampler with General MIDI / GS bank handling: layered key/velocity zones,
    /// DAHDSR volume and modulation envelopes, two LFOs, a resonant low-pass filter, SF2 default and custom
    /// modulators, exclusive classes, voice stealing and reverb/chorus send buses.
    /// <para>
    /// Banks: pass one or more <see cref="SoundFontFile"/>s; presets are searched in order, so a small bank
    /// can override programs of a larger GM bank that follows it. Program lookup follows GS conventions:
    /// bank select MSB picks the bank (latched at the next program change), the percussion channel (10, or
    /// any channel switched to a drum part by GS SysEx) uses bank 128 with the program choosing the kit,
    /// and missing presets fall back to bank 0, then to any bank, then to the first preset. Drum keys are also
    /// resolved per key: a percussion key the chosen kit has no zone for plays the kit of the next bank that has one
    /// (so a small custom kit over a GM bank only replaces the keys it defines).
    /// </para>
    /// <para>
    /// Real-time safety: no allocations or locks in <see cref="SynthesizerBase.Render"/> or MIDI handling.
    /// Voices are processed one at a time in blocks with control-rate (32-sample) parameter updates.
    /// </para>
    /// </summary>
    /// <example>
    /// <code>
    /// var synth = new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared);
    /// synth.Initialize(48000);
    /// synth.ProcessMidiMessage(MidiMessage.ProgramChange(0, 40)); // violin
    /// synth.ProcessMidiMessage(MidiMessage.NoteOn(0, 64, 100));
    /// synth.Render(left, right); // adds into the buffers
    /// </code>
    /// </example>
    public sealed partial class SoundFontSynthesizer : SynthesizerBase
    {
        /// <summary>Default maximum number of simultaneously sounding voices.</summary>
        public const int DefaultPolyphony = 128;

        private const int MaxBlock = 256;
        private const int ControlBlock = 32;

        private static readonly float[] ConcaveTable = new float[128];
        private static readonly float[] ConvexTable = new float[128];

        private readonly CompiledSoundFont[] _banks;
        private readonly SoundFontFile[] _files;
        private readonly Voice[] _voices;
        private readonly int _polyphony;

        private readonly float[] _mixL = new float[MaxBlock], _mixR = new float[MaxBlock];
        private readonly float[] _revL = new float[MaxBlock], _revR = new float[MaxBlock];
        private readonly float[] _choL = new float[MaxBlock], _choR = new float[MaxBlock];
        private readonly float[] _tmp = new float[ControlBlock];

        private readonly CompiledPreset[] _channelPreset = new CompiledPreset[ChannelCount];
        private readonly CompiledSoundFont[] _channelBankFile = new CompiledSoundFont[ChannelCount];
        private readonly int[] _channelBank = new int[ChannelCount];
        private readonly bool[] _channelResolved = new bool[ChannelCount];
        private readonly bool[] _channelIsDrum = new bool[ChannelCount];
        private readonly bool[] _channelResolvedPercussion = new bool[ChannelCount];
        private readonly bool[] _channelDirty = new bool[ChannelCount];
        private readonly byte[][] _polyPressure = new byte[ChannelCount][];

        private Reverb _reverb;
        private Chorus _chorus;
        private int _noteCounter;
        private bool _anyDirty;
        private float _fcSmoothing = 0.2f;
        private bool _reverbFed, _chorusFed;
        private int _reverbIdle, _chorusIdle, _reverbTailSamples = int.MaxValue / 2;

        private float _reverbLevel = 0.6f, _reverbRoom = 0.65f, _reverbDamping = 0.45f, _reverbWidth = 1f;
        private float _chorusLevel = 1.2f, _chorusRate = 0.5f, _chorusDepth = 3f;

        static SoundFontSynthesizer()
        {
            for (var v = 0; v < 128; v++)
            {
                if (v == 127) ConcaveTable[v] = 1f;
                else
                {
                    var r = (127.0 - v) / 127.0;
                    ConcaveTable[v] = (float)Math.Min(1.0, -(20.0 / 96.0) * Math.Log10(r * r));
                }
            }
            for (var v = 0; v < 128; v++) ConvexTable[v] = 1f - ConcaveTable[127 - v];
        }

        /// <summary>Creates a sampler for one bank.</summary>
        /// <param name="soundFont">The bank to play (shared, never modified).</param>
        /// <param name="polyphony">Maximum simultaneous voices (default 128).</param>
        public SoundFontSynthesizer(SoundFontFile soundFont, int polyphony = DefaultPolyphony)
            : this(new[] { soundFont ?? throw new ArgumentNullException(nameof(soundFont)) }, polyphony) { }

        /// <summary>
        /// Creates a sampler that searches several banks in order (e.g. a custom bank layered over a GM bank).
        /// Builds each bank's shared playback data if that has not happened yet (main thread recommended).
        /// </summary>
        public SoundFontSynthesizer(IReadOnlyList<SoundFontFile> soundFonts, int polyphony = DefaultPolyphony)
        {
            if (soundFonts == null || soundFonts.Count == 0) throw new ArgumentException("At least one SoundFont is required.", nameof(soundFonts));
            if (polyphony < 1) throw new ArgumentOutOfRangeException(nameof(polyphony));
            _files = new SoundFontFile[soundFonts.Count];
            _banks = new CompiledSoundFont[soundFonts.Count];
            for (var i = 0; i < soundFonts.Count; i++)
            {
                _files[i] = soundFonts[i] ?? throw new ArgumentException("SoundFont list contains null.", nameof(soundFonts));
                _banks[i] = soundFonts[i].GetCompiled();
            }
            _polyphony = polyphony;
            // A small reserve lets stolen voices fade out quickly instead of being cut (no clicks).
            _voices = new Voice[polyphony + Math.Max(8, polyphony / 8)];
            for (var i = 0; i < _voices.Length; i++) _voices[i] = new Voice(this);
            for (var c = 0; c < ChannelCount; c++) _polyPressure[c] = new byte[128];
        }

        /// <inheritdoc />
        public override string Name => "SoundFont Sampler";

        /// <summary>The banks this synth plays, in search order.</summary>
        public IReadOnlyList<SoundFontFile> SoundFonts => _files;

        /// <summary>Maximum number of simultaneously sounding voices.</summary>
        public int Polyphony => _polyphony;

        /// <summary>Sample interpolation quality. May be changed at any time.</summary>
        public SampleInterpolation Interpolation { get; set; } = SampleInterpolation.Hermite;

        /// <summary>Linear gain applied to every voice before the effects (headroom for dense mixes). Default 0.7.</summary>
        public float Gain { get; set; } = 0.7f;

        /// <summary>
        /// Scale applied to each zone's static initialAttenuation generator. Default 0.4, matching the EMU
        /// hardware most SoundFonts were voiced on (and other popular players); 1.0 is the literal spec value.
        /// Modulator contributions (velocity, CC7, CC11) are never scaled.
        /// </summary>
        public float AttenuationScale { get; set; } = 0.4f;

        /// <summary>
        /// Enables Cadence's extra default modulators for the GS/XG sound controllers: CC71 resonance,
        /// CC74 brightness, CC73 attack and CC72 release (all neutral at 64). Default true.
        /// </summary>
        public bool UseSoundControllers { get; set; } = true;

        /// <summary>Output level of the reverb bus (0 disables reverb processing). Default 0.6.</summary>
        public float ReverbLevel
        {
            get => _reverbLevel;
            set { _reverbLevel = Math.Max(0f, value); if (_reverb != null) _reverb.WetLevel = _reverbLevel; }
        }

        /// <summary>Reverb room size 0..1 (tail length). Default 0.65.</summary>
        public float ReverbRoomSize
        {
            get => _reverbRoom;
            set { _reverbRoom = DspMath.Clamp01(value); if (_reverb != null) _reverb.RoomSize = _reverbRoom; UpdateReverbTail(); }
        }

        /// <summary>Reverb high-frequency damping 0..1. Default 0.45.</summary>
        public float ReverbDamping
        {
            get => _reverbDamping;
            set { _reverbDamping = DspMath.Clamp01(value); if (_reverb != null) _reverb.Damping = _reverbDamping; }
        }

        /// <summary>Reverb stereo width 0..1. Default 1.</summary>
        public float ReverbWidth
        {
            get => _reverbWidth;
            set { _reverbWidth = DspMath.Clamp01(value); if (_reverb != null) _reverb.Width = _reverbWidth; }
        }

        /// <summary>Output level of the chorus bus (0 disables chorus processing). Default 1.2.</summary>
        public float ChorusLevel
        {
            get => _chorusLevel;
            set { _chorusLevel = Math.Max(0f, value); if (_chorus != null) _chorus.WetLevel = _chorusLevel; }
        }

        /// <summary>Chorus LFO rate in Hz. Default 0.5.</summary>
        public float ChorusRateHz
        {
            get => _chorusRate;
            set { _chorusRate = Math.Max(0.01f, value); if (_chorus != null) _chorus.RateHz = _chorusRate; }
        }

        /// <summary>Chorus modulation depth in milliseconds. Default 3.</summary>
        public float ChorusDepthMs
        {
            get => _chorusDepth;
            set { _chorusDepth = Math.Max(0f, value); if (_chorus != null) _chorus.DepthMs = _chorusDepth; }
        }

        /// <inheritdoc />
        public override int ActiveVoiceCount
        {
            get
            {
                var n = 0;
                for (var i = 0; i < _voices.Length; i++) if (_voices[i].Active) n++;
                return n;
            }
        }

        /// <summary>Name of the preset a channel currently plays ("" if none), for UIs and debugging. Main or audio thread.</summary>
        public string GetChannelPresetName(int channel)
        {
            if ((uint)channel >= ChannelCount) return "";
            var p = ResolveChannel(channel);
            return p?.Preset.Name ?? "";
        }

        // ---- SynthesizerBase -------------------------------------------------------------------------

        /// <inheritdoc />
        protected override void OnInitialize(int sampleRate)
        {
            // One-pole smoothing of the filter cutoff per control block (~3 ms time constant).
            _fcSmoothing = 1f - (float)Math.Exp(-ControlBlock / (0.003 * sampleRate));
            _reverb = new Reverb(sampleRate)
            {
                RoomSize = _reverbRoom, Damping = _reverbDamping, Width = _reverbWidth, WetLevel = _reverbLevel,
            };
            UpdateReverbTail();
            _chorus = new Chorus(sampleRate)
            {
                RateHz = _chorusRate, DepthMs = _chorusDepth, DelayMs = 14f, Feedback = 0.15f, WetLevel = _chorusLevel,
            };
        }

        /// <inheritdoc />
        protected override void OnReset()
        {
            for (var i = 0; i < _voices.Length; i++) _voices[i].Active = false;
            for (var c = 0; c < ChannelCount; c++)
            {
                Channels[c].IsPercussion = c == 9;
                _channelBank[c] = 0;
                _channelResolved[c] = false;
                _channelDirty[c] = false;
                Array.Clear(_polyPressure[c], 0, 128);
            }
            _anyDirty = false;
            _reverb?.Clear();
            _chorus?.Clear();
        }

        /// <inheritdoc />
        protected override void OnProgramChange(int channel, int program)
        {
            _channelBank[channel] = Channels[channel].BankMsb;
            _channelResolved[channel] = false;
        }

        /// <inheritdoc />
        protected override void OnControlChange(int channel, int controller, int value) => MarkDirty(channel);

        /// <inheritdoc />
        protected override void OnPitchChanged(int channel) => MarkDirty(channel);

        /// <inheritdoc />
        protected override void OnChannelPressure(int channel, int pressure) => MarkDirty(channel);

        /// <inheritdoc />
        protected override void OnPolyPressure(int channel, int note, int pressure)
        {
            _polyPressure[channel][note & 127] = (byte)pressure;
            MarkDirty(channel);
        }

        /// <inheritdoc />
        protected override void OnSysEx(ReadOnlySpan<byte> data)
        {
            // GS "Use for rhythm part": F0 41 dev 42 12 40 1x 15 vv sum F7 (x = part: 0 → ch10, 1–9 → ch1–9, A–F → ch11–16).
            if (data.Length >= 11 && data[1] == 0x41 && data[3] == 0x42 && data[4] == 0x12 && data[5] == 0x40
                && (data[6] & 0xF0) == 0x10 && data[7] == 0x15)
            {
                var part = data[6] & 0x0F;
                var ch = part == 0 ? 9 : part <= 9 ? part - 1 : part;
                Channels[ch].IsPercussion = data[8] != 0;
                _channelResolved[ch] = false;
            }
        }

        private void MarkDirty(int channel)
        {
            _channelDirty[channel] = true;
            _anyDirty = true;
        }

        /// <inheritdoc />
        protected override void OnNoteOn(int channel, int note, int velocity)
        {
            var preset = ResolveChannel(channel);
            if (preset == null) return;
            var bank = _channelBankFile[channel];
            // Per-key drum fallback: a kit key the chosen bank has no zone for plays the next bank's kit.
            if (_channelIsDrum[channel] && _banks.Length > 1 && !HasKeyZone(preset, note))
                FindDrumKeyFallback(channel, note, bank, ref preset, ref bank);
            var noteId = ++_noteCounter;
            var regions = preset.Regions;
            for (var i = 0; i < regions.Length; i++)
            {
                var r = regions[i];
                if (note < r.KeyLo || note > r.KeyHi || velocity < r.VelLo || velocity > r.VelHi || !r.Playable) continue;
                if (r.ExclusiveClass != 0) KillExclusive(channel, r.ExclusiveClass, noteId);
                var v = AllocateVoice();
                v.Start(r, bank.Data, channel, note, velocity, noteId);
            }
        }

        /// <inheritdoc />
        protected override void OnNoteOff(int channel, int note, int velocity)
        {
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (v.Active && !v.Released && v.Channel == channel && v.Key == note) v.Release(false);
            }
        }

        /// <inheritdoc />
        protected override void OnAllSoundOff(int channel)
        {
            for (var i = 0; i < _voices.Length; i++)
                if (_voices[i].Channel == channel) _voices[i].Active = false;
        }

        /// <inheritdoc />
        protected override void OnAllNotesOff(int channel)
        {
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (v.Active && !v.Released && v.Channel == channel) v.Release(false);
            }
        }

        private void KillExclusive(int channel, int exclusiveClass, int noteId)
        {
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (v.Active && v.Channel == channel && v.ExclusiveClass == exclusiveClass && v.NoteId != noteId) v.Release(true);
            }
        }

        private Voice AllocateVoice()
        {
            Voice free = null, victim = null;
            var sounding = 0;
            var victimScore = float.MaxValue;
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (!v.Active)
                {
                    if (free == null) free = v;
                    continue;
                }
                if (v.Killed) continue; // already fading out
                sounding++;
                // Prefer released, then quiet, then old voices.
                var score = v.Loudness * (v.Released ? 0.1f : 1f) * (1f + (v.NoteId - _noteCounter) * 1e-6f);
                if (score < victimScore) { victimScore = score; victim = v; }
            }
            if (sounding >= _polyphony && victim != null)
            {
                if (free == null) return victim; // reserve exhausted: hard steal
                victim.Release(true);
            }
            if (free != null) return free;
            // Everything is fading: reuse the quietest fading voice.
            Voice quietest = _voices[0];
            for (var i = 1; i < _voices.Length; i++) if (_voices[i].Loudness < quietest.Loudness) quietest = _voices[i];
            return quietest;
        }

        // ---- Preset resolution -------------------------------------------------------------------------

        private CompiledPreset ResolveChannel(int channel)
        {
            var ch = Channels[channel];
            if (_channelResolved[channel] && _channelResolvedPercussion[channel] == ch.IsPercussion) return _channelPreset[channel];
            var bankMsb = _channelBank[channel];
            var percussion = ch.IsPercussion || bankMsb == 120; // GM2 rhythm bank
            CompiledPreset found = null;
            CompiledSoundFont foundIn = null;
            var program = ch.Program & 127;

            if (percussion)
            {
                if (!TryFind(128, program, ref found, ref foundIn) && !TryFind(128, 0, ref found, ref foundIn))
                {
                    for (var b = 0; b < _banks.Length && found == null; b++)
                        if (_banks[b].FirstPercussion != null) { found = _banks[b].FirstPercussion; foundIn = _banks[b]; }
                }
            }
            else
            {
                var bank = bankMsb == 121 ? 0 : bankMsb; // GM2 melodic bank maps to the capital tones
                if (!TryFind(bank, program, ref found, ref foundIn) && !TryFind(0, program, ref found, ref foundIn))
                {
                    for (var b = 0; b < _banks.Length && found == null; b++)
                    {
                        var p = _banks[b].FindAnyBank(program);
                        if (p != null) { found = p; foundIn = _banks[b]; }
                    }
                    if (found == null) TryFind(0, 0, ref found, ref foundIn);
                    for (var b = 0; b < _banks.Length && found == null; b++)
                        if (_banks[b].FirstMelodic != null) { found = _banks[b].FirstMelodic; foundIn = _banks[b]; }
                }
            }
            _channelPreset[channel] = found;
            _channelBankFile[channel] = foundIn;
            _channelIsDrum[channel] = percussion;
            _channelResolved[channel] = true;
            _channelResolvedPercussion[channel] = ch.IsPercussion;
            return found;
        }

        private static bool HasKeyZone(CompiledPreset preset, int note)
        {
            var regions = preset.Regions;
            for (var i = 0; i < regions.Length; i++)
                if (note >= regions[i].KeyLo && note <= regions[i].KeyHi && regions[i].Playable) return true;
            return false;
        }

        /// <summary>
        /// For a percussion key the channel's kit leaves empty: the kit of the first other bank (in bank order) that
        /// has a zone for the key (its kit for the same program, else its standard kit, else its first kit).
        /// Allocation-free (dictionary lookups only).
        /// </summary>
        private void FindDrumKeyFallback(int channel, int note, CompiledSoundFont current, ref CompiledPreset preset, ref CompiledSoundFont bank)
        {
            var program = Channels[channel].Program & 127;
            for (var b = 0; b < _banks.Length; b++)
            {
                var sf = _banks[b];
                if (sf == current) continue;
                var p = sf.Find(128, program) ?? sf.Find(128, 0) ?? sf.FirstPercussion;
                if (p == null || !HasKeyZone(p, note)) continue;
                preset = p;
                bank = sf;
                return;
            }
        }

        private bool TryFind(int bank, int program, ref CompiledPreset found, ref CompiledSoundFont foundIn)
        {
            for (var b = 0; b < _banks.Length; b++)
            {
                var p = _banks[b].Find(bank, program);
                if (p == null) continue;
                found = p;
                foundIn = _banks[b];
                return true;
            }
            return false;
        }

        // ---- Rendering --------------------------------------------------------------------------------

        /// <inheritdoc />
        protected override void RenderVoices(Span<float> left, Span<float> right)
        {
            var total = left.Length;
            var offset = 0;
            while (offset < total)
            {
                var n = Math.Min(MaxBlock, total - offset);
                RenderBlock(n);
                var l = left.Slice(offset, n);
                var r = right.Slice(offset, n);
                for (var i = 0; i < n; i++)
                {
                    l[i] += _mixL[i];
                    r[i] += _mixR[i];
                }
                offset += n;
            }
        }

        private void RenderBlock(int n)
        {
            Array.Clear(_mixL, 0, n);
            Array.Clear(_mixR, 0, n);
            var reverbOn = _reverbLevel > 0f && _reverb != null;
            var chorusOn = _chorusLevel > 0f && _chorus != null;
            if (reverbOn) { Array.Clear(_revL, 0, n); Array.Clear(_revR, 0, n); }
            if (chorusOn) { Array.Clear(_choL, 0, n); Array.Clear(_choR, 0, n); }

            if (_anyDirty)
            {
                for (var i = 0; i < _voices.Length; i++)
                {
                    var v = _voices[i];
                    if (v.Active && _channelDirty[v.Channel]) v.UpdateModulators();
                }
                for (var c = 0; c < ChannelCount; c++) _channelDirty[c] = false;
                _anyDirty = false;
            }

            var interpolation = Interpolation;
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (v.Active) v.Render(n, interpolation, reverbOn, chorusOn);
            }

            // Effects are skipped once their input has been silent for longer than their tails (idle CPU saving).
            if (reverbOn)
            {
                _reverbIdle = _reverbFed ? 0 : _reverbIdle + n;
                if (_reverbIdle < _reverbTailSamples)
                    _reverb.Process(new ReadOnlySpan<float>(_revL, 0, n), new ReadOnlySpan<float>(_revR, 0, n), new Span<float>(_mixL, 0, n), new Span<float>(_mixR, 0, n));
            }
            if (chorusOn)
            {
                _chorusIdle = _chorusFed ? 0 : _chorusIdle + n;
                if (_chorusIdle < SampleRate / 3)
                    _chorus.Process(new ReadOnlySpan<float>(_choL, 0, n), new ReadOnlySpan<float>(_choR, 0, n), new Span<float>(_mixL, 0, n), new Span<float>(_mixR, 0, n));
            }
            _reverbFed = false;
            _chorusFed = false;
        }

        /// <summary>Samples until the reverb tail falls below −80 dB (from the Freeverb comb feedback and longest comb).</summary>
        private void UpdateReverbTail()
        {
            var feedback = 0.7 + _reverbRoom * 0.28;
            var passes = Math.Log(1e-4) / Math.Log(feedback);
            var seconds = passes * 1640.0 / 44100.0 + 0.5;
            _reverbTailSamples = (int)Math.Min(int.MaxValue / 2, seconds * Math.Max(1, SampleRate));
        }

        // ---- Modulator sources --------------------------------------------------------------------------

        private float SourceValue(ModSourceKind kind, byte index, ModulatorCurve curve, bool bipolar, bool negative, Voice v)
        {
            var ch = Channels[v.Channel];
            int value;
            var fourteenBit = false;
            switch (kind)
            {
                case ModSourceKind.None: return 1f;
                case ModSourceKind.Controller: value = ch.Controllers[index]; break;
                case ModSourceKind.Velocity: value = v.ModVelocity; break;
                case ModSourceKind.Key: value = v.ModKey; break;
                case ModSourceKind.PolyPressure: value = _polyPressure[v.Channel][v.Key]; break;
                case ModSourceKind.ChannelPressure: value = ch.ChannelPressure; break;
                case ModSourceKind.PitchWheel: value = ch.PitchBend; fourteenBit = true; break;
                case ModSourceKind.PitchWheelSensitivity:
                {
                    // Semitones normalized by 127 so that the default 12700-cent amount yields range × 100 cents.
                    var x = ch.PitchBendRange / 127f;
                    if (negative) x = 1f - x;
                    return bipolar ? 2f * x - 1f : x;
                }
                default: return 0f;
            }

            float lin;
            int index7;
            if (fourteenBit)
            {
                if (negative) value = 16383 - value;
                lin = value / 16384f;
                index7 = value >> 7;
            }
            else
            {
                if (value > 127) value = 127;
                if (negative) value = 127 - value;
                lin = value / 128f;
                index7 = value;
            }

            if (!bipolar)
            {
                switch (curve)
                {
                    case ModulatorCurve.Concave: return ConcaveTable[index7];
                    case ModulatorCurve.Convex: return ConvexTable[index7];
                    case ModulatorCurve.Switch: return lin >= 0.5f ? 1f : 0f;
                    default: return lin;
                }
            }

            var u = 2f * lin - 1f;
            switch (curve)
            {
                case ModulatorCurve.Concave:
                case ModulatorCurve.Convex:
                {
                    var table = curve == ModulatorCurve.Concave ? ConcaveTable : ConvexTable;
                    var a = Math.Abs(u);
                    var y = table[(int)(a * 127f + 0.5f)];
                    return u < 0 ? -y : y;
                }
                case ModulatorCurve.Switch: return u >= 0f ? 1f : -1f;
                default: return u;
            }
        }

        private static float TimecentsToSeconds(float tc) => (float)Math.Pow(2.0, tc / 1200.0);

        private static float AbsCentsToHz(float cents) => (float)(8.17579891564 * Math.Pow(2.0, cents / 1200.0));
    }
}
