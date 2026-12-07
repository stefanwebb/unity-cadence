// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>
    /// A programmable-sound-generator (PSG) chiptune synthesizer in the style of 8-bit consoles: pulse
    /// (12.5/25/50/75% duty), 4-bit stepped triangle, 15-bit LFSR noise and 32×4-bit wavetable channels,
    /// driven by MIDI through tracker-style instruments with volume, arpeggio, pitch and duty macros.
    /// <para>
    /// <see cref="ChipOutputMode.Authentic"/> renders raw, aliasing oscillators with 4-bit volume steps,
    /// hardware pitch quantisation, an optional NES-style non-linear mixer, console output filters and
    /// optional per-channel-type voice limits (e.g. 2 pulse + 1 triangle + 1 noise + 1 wave).
    /// <see cref="ChipOutputMode.Clean"/> uses band-limited polyBLEP oscillators and unlimited polyphony
    /// (up to the voice pool size).
    /// </para>
    /// <para>
    /// Program selection: with <see cref="UseGmProgramMap"/> (default) and bank MSB 0, MIDI programs go
    /// through the set's GM program map so any General MIDI file plays sensibly. With bank MSB ≥ 1 (CC 0)
    /// or <see cref="UseGmProgramMap"/> off, the program number selects instrument N of the set directly.
    /// Percussion channels (MIDI channel 10) play the set's drum kit.
    /// </para>
    /// </summary>
    public sealed class ChipSynthesizer : SynthesizerBase
    {
        private const int Chunk = 256;
        private const float Sqrt2 = 1.41421356f;
        private const float CleanPulseScale = 0.2f;
        private const float CleanTriangleScale = 0.26f;
        private const float CleanNoiseScale = 0.16f;
        private const float CleanWaveScale = 0.2f;
        private const float NonLinearScale = 1.7f;
        private const float LinearScale = 2.2f;
        private const int DrumMaxTicks = 240;

        private sealed class Voice
        {
            public bool Active, Released, FadeActive, Dying, IsDrum;
            public int Channel, Key, Velocity, ExclusiveClass;
            public float PlayNote, PanOffset, KeyGain;
            public long Order;
            public ChipInstrument Inst;
            public ChipWaveform Type;
            public ChipMacroCursor Vol, Arp, Pitch, Duty;
            public int PitchAccum, TickCount;
            public double SamplesToTick;
            public float Fade, FadeStep;

            // Per-tick results
            public float TickSemis, Level, LevelTarget;
            public int Level15, DutyIndex;
            public bool ShortNoise;

            // Oscillator state
            public double Phase, NoiseAcc;
            public ChipLfsr Lfsr;
            public float Smoothed, VibPhase;
            public readonly float[] Wave = new float[ChipInstrument.WavetableLength];
            public readonly byte[] WaveRaw = new byte[ChipInstrument.WavetableLength];
        }

        private struct HighPass1
        {
            private float _a, _x1, _y1;
            public void Set(float sampleRate, float hz)
            {
                var rc = 1.0 / (2.0 * Math.PI * hz);
                var dt = 1.0 / sampleRate;
                _a = (float)(rc / (rc + dt));
            }
            public float Process(float x)
            {
                var y = _a * (_y1 + x - _x1);
                _x1 = x;
                _y1 = Math.Abs(y) < 1e-20f ? 0f : y;
                return y;
            }
            public void Reset() { _x1 = 0f; _y1 = 0f; }
        }

        private struct FilterChain
        {
            public HighPass1 Hp1, Hp2;
            public OnePole Lp;
            public DcBlocker Dc;
            public bool UseHp1, UseHp2, UseLp;
            public float Process(float x)
            {
                if (UseHp1) x = Hp1.Process(x);
                if (UseHp2) x = Hp2.Process(x);
                if (UseLp) x = Lp.Process(x);
                x = Dc.Process(x, 0.9995f);
                return x;
            }
            public void Reset() { Hp1.Reset(); Hp2.Reset(); Lp.Value = 0f; Dc.Reset(); }
        }

        private readonly Voice[] _voices;
        private ChipInstrumentSet _set;
        private readonly int[] _drumIndex = new int[128];
        private readonly float[] _pL = new float[Chunk], _pR = new float[Chunk];
        private readonly float[] _tL = new float[Chunk], _tR = new float[Chunk];
        private readonly float[] _nL = new float[Chunk], _nR = new float[Chunk];
        private FilterChain _filterL, _filterR;
        private bool _filterDirty = true;
        private ChipOutputFilter _filter = ChipOutputFilter.Famicom;
        private long _order;
        private double _samplesPerTick = 800;
        private float _tickRate = 60f;
        private float _smoothCoef = 0.01f;

        /// <summary>Creates a chip synth playing <paramref name="instruments"/> (null = the built-in "Cadence Chip" set).</summary>
        /// <param name="instruments">The instrument set. It is used as is (not copied); pass a clone if you will keep editing it.</param>
        /// <param name="maxVoices">Size of the voice pool (the polyphony ceiling in clean mode).</param>
        public ChipSynthesizer(ChipInstrumentSet instruments = null, int maxVoices = 64)
        {
            _voices = new Voice[Math.Max(1, maxVoices)];
            for (var i = 0; i < _voices.Length; i++) _voices[i] = new Voice();
            SetInstrumentSet(instruments ?? ChipBuiltInBank.Create());
        }

        /// <inheritdoc />
        public override string Name => "Chiptune PSG";

        /// <summary>Rendering mode. Can be changed at any time; affects new samples immediately.</summary>
        public ChipOutputMode OutputMode { get; set; } = ChipOutputMode.Authentic;

        /// <summary>Console output filter chain applied to the final mix (both modes). Default <see cref="ChipOutputFilter.Famicom"/>.</summary>
        public ChipOutputFilter OutputFilter
        {
            get => _filter;
            set { _filter = value; _filterDirty = true; }
        }

        /// <summary>Authentic mode: mix through the NES APU's non-linear DAC curves instead of a linear sum.</summary>
        public bool NonLinearMixer { get; set; } = true;

        /// <summary>Authentic mode: quantise pitches to what the hardware timers can produce.</summary>
        public bool QuantizePitch { get; set; } = true;

        /// <summary>Authentic mode: enforce <see cref="VoiceLimits"/> per channel type (oldest voice of the type is stolen).</summary>
        public bool LimitVoices { get; set; }

        /// <summary>Per-channel-type voice limits used when <see cref="LimitVoices"/> is on in authentic mode.</summary>
        public ChipVoiceLimits VoiceLimits { get; set; } = new ChipVoiceLimits();

        /// <summary>When true (default) programs on bank 0 go through the set's GM program map; otherwise program N = instrument N.</summary>
        public bool UseGmProgramMap { get; set; } = true;

        /// <summary>Peak depth in cents of the mod-wheel vibrato at wheel position 127.</summary>
        public float ModWheelVibratoCents { get; set; } = 50f;

        /// <summary>Macro tick rate in Hz (60 = NTSC frame rate, 50 = PAL).</summary>
        public float MacroTickRate
        {
            get => _tickRate;
            set
            {
                _tickRate = Math.Max(1f, Math.Min(1000f, value));
                if (SampleRate > 0) _samplesPerTick = SampleRate / (double)_tickRate;
            }
        }

        /// <summary>The instrument set being played.</summary>
        public ChipInstrumentSet InstrumentSet => _set;

        /// <summary>Size of the voice pool.</summary>
        public int MaxVoices => _voices.Length;

        /// <inheritdoc />
        public override int ActiveVoiceCount
        {
            get { var c = 0; foreach (var v in _voices) if (v.Active) c++; return c; }
        }

        /// <summary>Number of active voices of one channel type (for meters and tests).</summary>
        public int ActiveVoicesOfType(ChipWaveform type)
        {
            var c = 0;
            foreach (var v in _voices) if (v.Active && !v.Dying && v.Type == type) c++;
            return c;
        }

        /// <summary>
        /// Replaces the instrument set (sanitised in place). Not real-time safe: call before
        /// <see cref="ISynthesizer.Initialize"/> or from the thread that renders, between blocks.
        /// Sounding voices finish with their old instruments.
        /// </summary>
        public void SetInstrumentSet(ChipInstrumentSet instruments)
        {
            var set = instruments ?? ChipBuiltInBank.Create();
            set.Sanitize();
            _set = set;
            RefreshDrumMap();
        }

        /// <summary>Rebuilds the percussion key lookup after editing <see cref="ChipDrumKit.Keys"/> of the current set.</summary>
        public void RefreshDrumMap()
        {
            for (var i = 0; i < 128; i++) _drumIndex[i] = -1;
            var keys = _set.DrumKit.Keys;
            for (var i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                if (k != null && k.Key >= 0 && k.Key < 128) _drumIndex[k.Key] = i;
            }
        }

        /// <inheritdoc />
        protected override void OnInitialize(int sampleRate)
        {
            _samplesPerTick = sampleRate / (double)_tickRate;
            _smoothCoef = 1f - (float)Math.Exp(-1.0 / (0.0015 * sampleRate));
            _filterDirty = true;
        }

        /// <inheritdoc />
        protected override void OnReset()
        {
            foreach (var v in _voices) { v.Active = false; v.Dying = false; }
            _filterL.Reset();
            _filterR.Reset();
        }

        private void ConfigureFilters()
        {
            _filterDirty = false;
            float hp1 = 0f, hp2 = 0f, lp = 0f;
            switch (_filter)
            {
                case ChipOutputFilter.Nes: hp1 = 90f; hp2 = 440f; lp = 14000f; break;
                case ChipOutputFilter.Famicom: hp1 = 37f; lp = 14000f; break;
                case ChipOutputFilter.Handheld: hp1 = 150f; lp = 7000f; break;
            }
            ConfigureChain(ref _filterL, hp1, hp2, lp);
            ConfigureChain(ref _filterR, hp1, hp2, lp);
        }

        private void ConfigureChain(ref FilterChain f, float hp1, float hp2, float lp)
        {
            var sr = SampleRate;
            f.UseHp1 = hp1 > 0f; if (f.UseHp1) f.Hp1.Set(sr, hp1);
            f.UseHp2 = hp2 > 0f; if (f.UseHp2) f.Hp2.Set(sr, hp2);
            f.UseLp = lp > 0f && lp < sr * 0.45f; if (f.UseLp) f.Lp.SetCutoff(sr, lp);
        }

        // ---- MIDI ---------------------------------------------------------------------------

        /// <inheritdoc />
        protected override void OnNoteOn(int channel, int note, int velocity)
        {
            var ch = Channels[channel];
            if (ch.IsPercussion)
            {
                var ki = _drumIndex[note];
                if (ki < 0) return;
                var key = _set.DrumKit.Keys[ki];
                var excl = ExclusiveClass(note);
                // Choke the same key and its exclusive group (e.g. closed hat cuts open hat).
                foreach (var v in _voices)
                {
                    if (!v.Active || !v.IsDrum || v.Channel != channel) continue;
                    if (v.Key == note || (excl != 0 && v.ExclusiveClass == excl)) Silence(v);
                }
                StartDrumLayer(channel, note, velocity, key.Sound, key.Note, key, excl);
                if (key.Layer >= 0) StartDrumLayer(channel, note, velocity, key.Layer, key.LayerNote, key, excl);
                return;
            }

            var useMap = UseGmProgramMap && ch.BankMsb == 0;
            var inst = _set.GetInstrument(ch.Program, useMap);
            if (inst == null) return;
            var voice = Allocate(inst.Waveform);
            if (voice == null) return;
            Start(voice, channel, note, velocity, inst, note, false, 0f, 1f, 0);
        }

        private void StartDrumLayer(int channel, int key, int velocity, int sound, int note, ChipDrumKey map, int excl)
        {
            var sounds = _set.DrumKit.Sounds;
            if (sound < 0 || sound >= sounds.Count) return;
            var inst = sounds[sound];
            var voice = Allocate(inst.Waveform);
            if (voice == null) return;
            Start(voice, channel, key, velocity, inst, note, true, map.Pan, map.Gain, excl);
        }

        private static int ExclusiveClass(int key)
        {
            switch (key)
            {
                case 42: case 44: case 46: return 1; // hi-hats
                case 71: case 72: return 2;          // whistles
                case 73: case 74: return 3;          // guiro
                case 78: case 79: return 4;          // cuica
                case 80: case 81: return 5;          // triangle
                default: return 0;
            }
        }

        private void Start(Voice v, int channel, int key, int velocity, ChipInstrument inst, float playNote, bool drum, float pan, float gain, int excl)
        {
            v.Active = true;
            v.Released = false;
            v.FadeActive = false;
            v.Dying = false;
            v.IsDrum = drum;
            v.Channel = channel;
            v.Key = key;
            v.Velocity = velocity;
            v.ExclusiveClass = excl;
            v.PlayNote = playNote;
            v.PanOffset = pan;
            v.KeyGain = gain;
            v.Order = ++_order;
            v.Inst = inst;
            v.Type = inst.Waveform;
            v.Vol.Restart(); v.Arp.Restart(); v.Pitch.Restart(); v.Duty.Restart();
            v.PitchAccum = 0;
            v.TickCount = 0;
            v.SamplesToTick = 0;
            v.Fade = 1f;
            v.FadeStep = 0f;
            v.Phase = 0;
            v.NoiseAcc = 0;
            v.Lfsr = ChipLfsr.PowerOn;
            v.Smoothed = 0f;
            v.VibPhase = 0f;
            v.Level = 0f;
            v.LevelTarget = 0f;
            v.Level15 = 0;

            // Prepare the wavetable (bipolar, DC-free for clean mode; raw 4-bit for authentic).
            var w = inst.Wavetable;
            float mean = 0f;
            for (var i = 0; i < v.Wave.Length; i++)
            {
                var raw = w != null && i < w.Length ? w[i] : 8;
                if (raw < 0) raw = 0; else if (raw > 15) raw = 15;
                v.WaveRaw[i] = (byte)raw;
                v.Wave[i] = (raw - 7.5f) / 7.5f;
                mean += v.Wave[i];
            }
            mean /= v.Wave.Length;
            for (var i = 0; i < v.Wave.Length; i++) v.Wave[i] -= mean;
        }

        /// <inheritdoc />
        protected override void OnNoteOff(int channel, int note, int velocity)
        {
            foreach (var v in _voices)
            {
                if (!v.Active || v.Released || v.IsDrum || v.Channel != channel || v.Key != note) continue;
                Release(v);
            }
        }

        private static void Release(Voice v)
        {
            v.Released = true;
            var inst = v.Inst;
            v.Vol.Release(inst.VolumeMacro);
            v.Arp.Release(inst.ArpeggioMacro);
            v.Pitch.Release(inst.PitchMacro);
            v.Duty.Release(inst.DutyMacro);
        }

        /// <inheritdoc />
        protected override void OnAllSoundOff(int channel)
        {
            foreach (var v in _voices) if (v.Channel == channel) { v.Active = false; v.Dying = false; }
        }

        /// <inheritdoc />
        protected override void OnAllNotesOff(int channel)
        {
            foreach (var v in _voices) if (v.Active && v.Channel == channel && !v.Released && !v.IsDrum) Release(v);
        }

        private void Silence(Voice v)
        {
            if (OutputMode == ChipOutputMode.Clean) { v.Dying = true; v.LevelTarget = 0f; }
            else v.Active = false;
        }

        private Voice Allocate(ChipWaveform type)
        {
            if (OutputMode == ChipOutputMode.Authentic && LimitVoices && VoiceLimits != null)
            {
                var limit = VoiceLimits.For(type);
                if (limit <= 0) return null;
                var count = 0;
                Voice oldest = null, oldestReleased = null;
                foreach (var v in _voices)
                {
                    if (!v.Active || v.Dying || v.Type != type) continue;
                    count++;
                    if (oldest == null || v.Order < oldest.Order) oldest = v;
                    if (v.Released && (oldestReleased == null || v.Order < oldestReleased.Order)) oldestReleased = v;
                }
                if (count >= limit) return oldestReleased ?? oldest;
            }

            Voice dying = null, released = null, any = null;
            foreach (var v in _voices)
            {
                if (!v.Active) return v;
                if (v.Dying && (dying == null || v.Order < dying.Order)) dying = v;
                if (v.Released && (released == null || v.Order < released.Order)) released = v;
                if (any == null || v.Order < any.Order) any = v;
            }
            return dying ?? released ?? any;
        }

        // ---- Rendering ----------------------------------------------------------------------

        /// <inheritdoc />
        protected override void RenderVoices(Span<float> left, Span<float> right)
        {
            if (_filterDirty) ConfigureFilters();
            var total = left.Length;
            for (var offset = 0; offset < total; offset += Chunk)
            {
                var n = Math.Min(Chunk, total - offset);
                Array.Clear(_pL, 0, n); Array.Clear(_pR, 0, n);
                Array.Clear(_tL, 0, n); Array.Clear(_tR, 0, n);
                Array.Clear(_nL, 0, n); Array.Clear(_nR, 0, n);

                foreach (var v in _voices) if (v.Active) RenderVoice(v, n);

                var authentic = OutputMode == ChipOutputMode.Authentic;
                var nonLinear = authentic && NonLinearMixer;
                for (var i = 0; i < n; i++)
                {
                    float l, r;
                    if (!authentic) { l = _pL[i]; r = _pR[i]; }
                    else if (nonLinear)
                    {
                        l = Nes(_pL[i], _tL[i], _nL[i]) * NonLinearScale;
                        r = Nes(_pR[i], _tR[i], _nR[i]) * NonLinearScale;
                    }
                    else
                    {
                        l = (0.00752f * _pL[i] + 0.00851f * _tL[i] + 0.00494f * _nL[i]) * LinearScale;
                        r = (0.00752f * _pR[i] + 0.00851f * _tR[i] + 0.00494f * _nR[i]) * LinearScale;
                    }
                    left[offset + i] += _filterL.Process(l);
                    right[offset + i] += _filterR.Process(r);
                }
            }
        }

        private static float Nes(float pulse, float tri, float noise)
        {
            var p = pulse > 1e-6f ? 95.88f / (8128f / pulse + 100f) : 0f;
            var d = tri / 8227f + noise / 12241f;
            var t = d > 1e-9f ? 159.79f / (1f / d + 100f) : 0f;
            return p + t;
        }

        private void RenderVoice(Voice v, int count)
        {
            var offset = 0;
            while (count > 0 && v.Active)
            {
                if (v.SamplesToTick <= 0)
                {
                    Tick(v);
                    if (!v.Active) return;
                    v.SamplesToTick += _samplesPerTick;
                }
                var n = (int)Math.Ceiling(v.SamplesToTick);
                if (n > count) n = count;
                if (n < 1) n = 1;
                RenderSegment(v, offset, n);
                v.SamplesToTick -= n;
                offset += n;
                count -= n;
            }
        }

        private void Tick(Voice v)
        {
            if (v.Dying) return;
            var inst = v.Inst;
            var ch = Channels[v.Channel];
            var authentic = OutputMode == ChipOutputMode.Authentic;

            var volStep = v.Vol.Value(inst.VolumeMacro, 15);
            var arp = v.Arp.Value(inst.ArpeggioMacro, 0);
            var pitchStep = v.Pitch.Value(inst.PitchMacro, 0);
            int pitchCents;
            if (inst.PitchMacroRelative) { v.PitchAccum += pitchStep; pitchCents = v.PitchAccum; }
            else pitchCents = pitchStep;
            var defaultDuty = inst.Waveform == ChipWaveform.Noise ? (inst.NoiseShortMode ? 1 : 0) : (int)inst.Duty;
            var duty = v.Duty.Value(inst.DutyMacro, defaultDuty);

            // Vibrato: instrument (after its delay) plus mod wheel.
            var depth = v.TickCount >= inst.VibratoDelay ? inst.VibratoDepth : 0f;
            depth += ch.ModWheel / 127f * ModWheelVibratoCents;
            var vib = 0f;
            if (depth > 0f)
            {
                vib = depth * (float)Math.Sin(2.0 * Math.PI * v.VibPhase);
                v.VibPhase += Math.Max(0.1f, inst.VibratoRate) / _tickRate;
                if (v.VibPhase >= 1f) v.VibPhase -= (float)Math.Floor(v.VibPhase);
            }

            v.TickSemis = v.PlayNote + inst.Transpose + arp + (pitchCents + inst.FineTune + vib) / 100f;
            v.DutyIndex = duty & 3;
            v.ShortNoise = inst.Waveform == ChipWaveform.Noise && (duty & 1) != 0;

            // End of life checks.
            if (!inst.VolumeMacro.IsEmpty && v.Vol.Finished && volStep == 0) { End(v); return; }
            if (v.IsDrum && v.TickCount >= DrumMaxTicks && !v.Released) Release(v);
            // Fade out after key-up unless the volume macro's own release section is still playing
            // (a release tail that loops forever fades while it loops).
            var vm = inst.VolumeMacro;
            if (v.Released && !v.FadeActive && (vm.IsEmpty || vm.Release < 0 || v.Vol.Finished || vm.Loop > vm.Release))
            {
                if (inst.ReleaseTicks <= 0) { End(v); return; }
                v.FadeActive = true;
                v.FadeStep = 1f / inst.ReleaseTicks;
            }
            if (v.FadeActive)
            {
                v.Fade -= v.FadeStep;
                if (v.Fade <= 1e-4f) { End(v); return; }
            }

            var vel = v.Velocity / 127f;
            if (authentic)
            {
                var l15 = (int)Math.Round(volStep * vel * v.Fade);
                if (l15 < 0) l15 = 0; else if (l15 > 15) l15 = 15;
                if (volStep > 0 && l15 == 0 && v.Fade >= 1f) l15 = 1;
                if (inst.Waveform == ChipWaveform.Triangle) l15 = l15 > 0 ? 15 : 0; // the NES triangle has no volume control
                else if (inst.Waveform == ChipWaveform.Wavetable) l15 = ChipTables.QuantizeWaveVolume(l15);
                v.Level15 = l15;
                v.Level = l15 / 15f;
            }
            else
            {
                v.Level = volStep / 15f * vel * v.Fade;
            }

            v.Vol.Advance(inst.VolumeMacro, v.Released);
            v.Arp.Advance(inst.ArpeggioMacro, v.Released);
            v.Pitch.Advance(inst.PitchMacro, v.Released);
            v.Duty.Advance(inst.DutyMacro, v.Released);
            v.TickCount++;
        }

        private void End(Voice v)
        {
            if (OutputMode == ChipOutputMode.Clean && v.Smoothed > 1e-4f) { v.Dying = true; v.LevelTarget = 0f; v.Level = 0f; }
            else v.Active = false;
        }

        private void RenderSegment(Voice v, int offset, int n)
        {
            var inst = v.Inst;
            var ch = Channels[v.Channel];
            var authentic = OutputMode == ChipOutputMode.Authentic;
            var sr = SampleRate;

            var semis = v.TickSemis + ch.PitchOffsetSemitones + MasterTuneSemitones;
            var hz = 440.0 * Math.Pow(2.0, (semis - 69.0) / 12.0);
            if (authentic && QuantizePitch)
            {
                switch (v.Type)
                {
                    case ChipWaveform.Pulse: hz = ChipTables.QuantizePulse(hz); break;
                    case ChipWaveform.Triangle: hz = ChipTables.QuantizeTriangle(hz); break;
                    case ChipWaveform.Wavetable: hz = ChipTables.QuantizeWave(hz); break;
                }
            }
            var inc = hz / sr;
            if (inc > 0.49) inc = authentic ? inc - Math.Floor(inc) : 0.49;

            ch.GetPanGains(inst.Pan + v.PanOffset, out var panL, out var panR);
            panL *= Sqrt2;
            panR *= Sqrt2;
            var gain = ch.Gain * inst.Gain * v.KeyGain;

            if (authentic)
            {
                v.Smoothed = v.Level;
                var amp = v.Level15 * gain;
                if (v.Dying || amp <= 0f) { AdvanceSilently(v, inc, n); if (v.Dying) v.Active = false; return; }
                RenderAuthentic(v, offset, n, inc, amp * panL, amp * panR);
            }
            else
            {
                if (!v.Dying) v.LevelTarget = v.Level * gain;
                RenderClean(v, offset, n, inc, panL, panR);
                if (v.Dying && v.Smoothed < 1e-4f) v.Active = false;
            }
        }

        private void AdvanceSilently(Voice v, double inc, int n)
        {
            v.Phase += inc * n;
            v.Phase -= Math.Floor(v.Phase);
        }

        private void RenderAuthentic(Voice v, int offset, int n, double inc, float aL, float aR)
        {
            var phase = v.Phase;
            switch (v.Type)
            {
                case ChipWaveform.Pulse:
                {
                    var seq = ChipTables.DutySequences[v.DutyIndex];
                    for (var i = 0; i < n; i++)
                    {
                        var s = seq[(int)(phase * 8.0) & 7];
                        _pL[offset + i] += s * aL;
                        _pR[offset + i] += s * aR;
                        phase += inc;
                        if (phase >= 1.0) phase -= 1.0;
                    }
                    break;
                }
                case ChipWaveform.Triangle:
                {
                    var seq = ChipTables.TriangleSequence;
                    for (var i = 0; i < n; i++)
                    {
                        var s = seq[(int)(phase * 32.0) & 31] * (1f / 15f);
                        _tL[offset + i] += s * aL;
                        _tR[offset + i] += s * aR;
                        phase += inc;
                        if (phase >= 1.0) phase -= 1.0;
                    }
                    break;
                }
                case ChipWaveform.Wavetable:
                {
                    var w = v.WaveRaw;
                    for (var i = 0; i < n; i++)
                    {
                        // The wave channel shares the triangle's mixer input, scaled to sit level with the pulses.
                        var s = w[(int)(phase * 32.0) & 31] * (0.7f / 15f);
                        _tL[offset + i] += s * aL;
                        _tR[offset + i] += s * aR;
                        phase += inc;
                        if (phase >= 1.0) phase -= 1.0;
                    }
                    break;
                }
                default: // Noise
                {
                    var rate = ChipTables.NoiseClockHz(ChipTables.NoiseIndexForNote(VoiceNoiseNote(v))) / SampleRate;
                    var acc = v.NoiseAcc;
                    var shortMode = v.ShortNoise;
                    for (var i = 0; i < n; i++)
                    {
                        acc += rate;
                        while (acc >= 1.0) { v.Lfsr.Clock(shortMode); acc -= 1.0; }
                        var s = v.Lfsr.High ? 1f : 0f;
                        _nL[offset + i] += s * aL;
                        _nR[offset + i] += s * aR;
                    }
                    v.NoiseAcc = acc;
                    break;
                }
            }
            v.Phase = phase;
        }

        private float VoiceNoiseNote(Voice v) => v.TickSemis + Channels[v.Channel].PitchOffsetSemitones + MasterTuneSemitones;

        private void RenderClean(Voice v, int offset, int n, double inc, float panL, float panR)
        {
            var phase = v.Phase;
            var target = v.LevelTarget;
            var sm = v.Smoothed;
            var k = _smoothCoef;
            var dt = (float)inc;
            switch (v.Type)
            {
                case ChipWaveform.Pulse:
                {
                    var d = ChipTables.DutyFractions[v.DutyIndex];
                    var dc = 2f * d - 1f;
                    for (var i = 0; i < n; i++)
                    {
                        var t = (float)phase;
                        var y = t < d ? 1f : -1f;
                        y += ChipTables.PolyBlep(t, dt);
                        var t2 = t - d; if (t2 < 0f) t2 += 1f;
                        y -= ChipTables.PolyBlep(t2, dt);
                        y -= dc;
                        sm += (target - sm) * k;
                        var s = y * sm * CleanPulseScale;
                        _pL[offset + i] += s * panL;
                        _pR[offset + i] += s * panR;
                        phase += inc;
                        if (phase >= 1.0) phase -= 1.0;
                    }
                    break;
                }
                case ChipWaveform.Triangle:
                {
                    for (var i = 0; i < n; i++)
                    {
                        var t = (float)phase;
                        var y = t < 0.5f ? 4f * t - 1f : 3f - 4f * t;
                        var t2 = t + 0.5f; if (t2 >= 1f) t2 -= 1f;
                        // Corner correction; the scale was tuned empirically for the least aliasing energy.
                        y += 5f * dt * (ChipTables.PolyBlamp(t, dt) - ChipTables.PolyBlamp(t2, dt));
                        sm += (target - sm) * k;
                        var s = y * sm * CleanTriangleScale;
                        _pL[offset + i] += s * panL;
                        _pR[offset + i] += s * panR;
                        phase += inc;
                        if (phase >= 1.0) phase -= 1.0;
                    }
                    break;
                }
                case ChipWaveform.Wavetable:
                {
                    var w = v.Wave;
                    var dts = dt * 32f;
                    for (var i = 0; i < n; i++)
                    {
                        var x = (float)(phase * 32.0);
                        var idx = (int)x;
                        if (idx > 31) idx = 31;
                        var frac = x - idx;
                        var y = w[idx];
                        // Band-limit every step edge within one sample of the current position.
                        var dist = frac;
                        for (var j = 0; j < 32 && dist < dts; j++, dist += 1f)
                        {
                            var b = idx - j;
                            var h = w[b & 31] - w[(b - 1) & 31];
                            var tt = dist / dts;
                            y += 0.5f * h * (tt + tt - tt * tt - 1f);
                        }
                        dist = 1f - frac;
                        for (var j = 0; j < 32 && dist < dts; j++, dist += 1f)
                        {
                            var b = idx + 1 + j;
                            var h = w[b & 31] - w[(b - 1) & 31];
                            var tt = -dist / dts;
                            y += 0.5f * h * (tt * tt + tt + tt + 1f);
                        }
                        sm += (target - sm) * k;
                        var s = y * sm * CleanWaveScale;
                        _pL[offset + i] += s * panL;
                        _pR[offset + i] += s * panR;
                        phase += inc;
                        if (phase >= 1.0) phase -= 1.0;
                    }
                    break;
                }
                default: // Noise: box-filtered (averaged) LFSR output
                {
                    var rate = ChipTables.NoiseClockHz(ChipTables.NoiseIndexForNote(VoiceNoiseNote(v))) / SampleRate;
                    var acc = v.NoiseAcc;
                    var shortMode = v.ShortNoise;
                    // Averaging r independent states divides the variance by r; restore the loudness
                    // (the spectral density) of the raw noise so clean and authentic modes match.
                    var norm = (float)Math.Sqrt(Math.Max(1.0, rate));
                    for (var i = 0; i < n; i++)
                    {
                        double left = rate, sum = 0;
                        while (left > 1e-12)
                        {
                            var span = Math.Min(1.0 - acc, left);
                            sum += (v.Lfsr.High ? 1.0 : -1.0) * span;
                            left -= span;
                            acc += span;
                            if (acc >= 1.0 - 1e-12) { v.Lfsr.Clock(shortMode); acc = 0; }
                        }
                        var y = (float)(sum / rate) * norm;
                        sm += (target - sm) * k;
                        var s = y * sm * CleanNoiseScale;
                        _pL[offset + i] += s * panL;
                        _pR[offset + i] += s * panR;
                    }
                    v.NoiseAcc = acc;
                    break;
                }
            }
            v.Phase = phase;
            v.Smoothed = sm < 1e-20f ? 0f : sm;
        }
    }
}
