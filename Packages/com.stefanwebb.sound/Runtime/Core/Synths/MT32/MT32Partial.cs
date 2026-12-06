// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>Live per-part modulation values the partials read at control rate.</summary>
    internal sealed class LaPartControls
    {
        /// <summary>Pitch bend in semitones (already scaled by the patch's bender range).</summary>
        public float BendSemitones;
        /// <summary>Mod wheel 0..1.</summary>
        public float Modulation;
    }

    /// <summary>
    /// One of the synthesizer's partials: a wave generator (bandlimited square/sawtooth or a PCM
    /// wave), a resonant TVF (synth partials only), a TVA, and the pitch envelope and LFO. Renders
    /// mono at unit scale into <see cref="Buffer"/>; the note combines pairs per structure.
    /// Control parameters update every <see cref="ControlInterval"/> samples.
    /// </summary>
    internal sealed class LaPartial
    {
        public const int StateFree = 0, StatePlaying = 1, StateAborting = 2;
        public const int ControlInterval = 16;
        public const int MaxBlock = 128;

        /// <summary>Envelope time in seconds for a parameter value 0–100 (≈1 ms … ≈12 s, exponential).</summary>
        public static float EnvSeconds(int v) => 0.001f * (float)Math.Exp(0.0939 * Math.Max(0, Math.Min(100, v)));

        private static readonly float[] PitchEnvDepthSemis = { 0f, 0.5f, 1f, 2f, 3f, 5f, 7f, 10f, 14f, 19f, 24f };

        public readonly float[] Buffer = new float[MaxBlock];
        public int State;
        public LaNote Owner;
        public int Part;
        public bool Pcm;

        /// <summary>Mix gain, pan and reverb send used while fading out after being stolen.</summary>
        public float OutGain, OutPanL, OutPanR;
        public bool OutReverb;

        private readonly LaEnvelope _tva = new LaEnvelope();
        private readonly LaEnvelope _tvf = new LaEnvelope();
        private readonly LaEnvelope _tvp = new LaEnvelope();

        private int _sampleRate;
        private float _ticksPerSecond;

        // Wave generator
        private MT32PcmSample _sample;
        private double _pos, _pcmRateScale;
        private double _phase, _inc;
        private bool _saw;
        private float _duty;
        private float _basePitch;
        private bool _bender;
        private float _pitchEnvDepth;
        private bool _pitchEnvActive;
        private float _lfoPhase, _lfoInc, _lfoDepth, _lfoModSens;
        private float _tuneSemis;

        // TVF
        private bool _filter;
        private float _cutoffOct, _envDepthOct, _k, _resComp;
        private float _a1, _a2, _a3, _ic1, _ic2;

        // TVA
        private float _staticGain;
        private float _amp, _ampStep, _abortDelta;
        private int _ctrl;
        private bool _finishing;

        public void Initialize(int sampleRate)
        {
            _sampleRate = sampleRate;
            _ticksPerSecond = sampleRate / (float)ControlInterval;
            _pcmRateScale = MT32PcmBank.SampleRate / (double)sampleRate;
        }

        private int Ticks(float seconds) => Math.Max(1, (int)(seconds * _ticksPerSecond + 0.5f));

        /// <summary>
        /// Starts the partial from 58 parameter bytes.
        /// </summary>
        /// <param name="p">The partial parameters (MT-32 layout).</param>
        /// <param name="pcm">True if the structure makes this a PCM partial.</param>
        /// <param name="key">The key including the patch key shift.</param>
        /// <param name="velocity">1–127.</param>
        /// <param name="fineCents">Patch fine tune in cents.</param>
        /// <param name="tuneSemis">Master tune offset in semitones.</param>
        /// <param name="hold">False for "no sustain" envelope mode.</param>
        /// <param name="bank">PCM bank.</param>
        public void Start(ReadOnlySpan<byte> p, bool pcm, int key, int velocity, float fineCents, float tuneSemis, bool hold, MT32PcmBank bank)
        {
            State = StatePlaying;
            Pcm = pcm;
            _finishing = false;
            _amp = 0f;
            _ampStep = 0f;
            _ctrl = 0;
            _ic1 = _ic2 = 0f;
            _phase = 0;
            _pos = 0;
            _tuneSemis = tuneSemis;
            var vel = velocity / 127f;
            var keyOct = (key - 60) / 12f;

            // ---- Wave generator & pitch
            var kfIndex = Math.Min(16, (int)p[MT32PartialOffset.PitchKeyFollow]);
            var kf = MT32KeyFollow.Pitch[kfIndex];
            _basePitch = 60f + (Math.Min(96, (int)p[MT32PartialOffset.PitchCoarse]) - 36)
                         + kf * (key - 60)
                         + (Math.Min(100, (int)p[MT32PartialOffset.PitchFine]) - 50) / 100f
                         + fineCents / 100f;
            _bender = p[MT32PartialOffset.BenderSwitch] != 0;
            _saw = (p[MT32PartialOffset.Waveform] & 1) != 0;
            if (pcm)
            {
                _sample = bank[p[MT32PartialOffset.PcmWave]];
                _basePitch -= (float)_sample.RootNote - 60f; // so that playback note == root plays at the original rate
            }
            else
            {
                var pw = Math.Min(100, (int)p[MT32PartialOffset.PulseWidth]) / 100f;
                var pwv = (Math.Min(14, (int)p[MT32PartialOffset.PulseWidthVelocitySens]) - 7) / 7f;
                pw = Math.Max(0f, Math.Min(0.96f, pw + pwv * (vel - 0.5f) * 0.6f));
                _duty = 0.5f - 0.48f * pw;
            }

            // ---- Pitch envelope
            var penvDepth = PitchEnvDepthSemis[Math.Min(10, (int)p[MT32PartialOffset.PEnvDepth])];
            var penvVs = Math.Min(3, (int)p[MT32PartialOffset.PEnvVelocitySens]) / 3f;
            _pitchEnvDepth = penvDepth * (1f - penvVs * (1f - vel)) / 50f;
            _pitchEnvActive = penvDepth > 0f;
            var penvTkf = Math.Min(4, (int)p[MT32PartialOffset.PEnvTimeKeyFollow]) / 4f;
            var penvTimeScale = (float)Math.Pow(2.0, -penvTkf * keyOct);
            // Segments: T1 → L1, T2 → L2, T3 → sustain level (offsets 16, 17, 18); release T4 → end level.
            for (var i = 0; i < 3; i++)
                _tvp.SetSegment(i, Math.Min(100, (int)p[MT32PartialOffset.PEnvLevel0 + 1 + i]) - 50f, Ticks(EnvSeconds(p[MT32PartialOffset.PEnvTime1 + i]) * penvTimeScale));
            _tvp.SetRelease(Math.Min(100, (int)p[MT32PartialOffset.PEnvEnd]) - 50f, Ticks(EnvSeconds(p[MT32PartialOffset.PEnvTime1 + 3]) * penvTimeScale));
            _tvp.Begin(Math.Min(100, (int)p[MT32PartialOffset.PEnvLevel0]) - 50f, 3, hold);

            // ---- LFO
            var rate = Math.Min(100, (int)p[MT32PartialOffset.LfoRate]);
            var lfoHz = 0.2f * (float)Math.Pow(2.0, rate / 16.7);
            _lfoInc = (float)(2.0 * Math.PI * lfoHz * ControlInterval / _sampleRate);
            _lfoPhase = 0f;
            _lfoDepth = Math.Min(100, (int)p[MT32PartialOffset.LfoDepth]) / 100f;
            _lfoModSens = Math.Min(100, (int)p[MT32PartialOffset.LfoModSens]) / 100f;

            // ---- TVF (synth partials only; PCM partials bypass it)
            _filter = !pcm;
            if (_filter)
            {
                var cutoff = Math.Min(100, (int)p[MT32PartialOffset.TvfCutoff]);
                var res = Math.Min(30, (int)p[MT32PartialOffset.TvfResonance]);
                var fkf = MT32KeyFollow.Filter[Math.Min(14, (int)p[MT32PartialOffset.TvfKeyFollow])];
                _cutoffOct = cutoff * 0.097f + fkf * keyOct
                             + BiasOctaves(p[MT32PartialOffset.TvfBiasPoint], p[MT32PartialOffset.TvfBiasLevel], key);
                _k = 1.414f * (1f - 0.95f * res / 30f);
                _resComp = 0.5f + 0.5f * _k / 1.414f; // tame the resonant peak's gain a little (−6 dB at maximum)
                var depth = Math.Min(100, (int)p[MT32PartialOffset.TvfEnvDepth]) / 100f;
                var fvs = Math.Min(100, (int)p[MT32PartialOffset.TvfEnvVelocitySens]) / 100f;
                var dkf = Math.Min(4, (int)p[MT32PartialOffset.TvfEnvDepthKeyFollow]) / 4f;
                depth *= 1f - fvs * (1f - vel);
                depth *= Math.Max(0f, Math.Min(2f, 1f + dkf * keyOct * 0.25f));
                _envDepthOct = depth * 9.5f;
                var ftkf = Math.Min(4, (int)p[MT32PartialOffset.TvfEnvTimeKeyFollow]) / 4f;
                var fts = (float)Math.Pow(2.0, -ftkf * keyOct);
                for (var i = 0; i < 4; i++)
                {
                    var lvl = i < 3 ? p[MT32PartialOffset.TvfEnvLevel1 + i] : p[MT32PartialOffset.TvfEnvSustain];
                    _tvf.SetSegment(i, Math.Min(100, (int)lvl), Ticks(EnvSeconds(p[MT32PartialOffset.TvfEnvTime1 + i]) * fts));
                }
                _tvf.SetRelease(0f, Ticks(EnvSeconds(p[MT32PartialOffset.TvfEnvTime1 + 4]) * fts));
                _tvf.Begin(0f, 4, hold);
            }

            // ---- TVA
            var level = Math.Min(100, (int)p[MT32PartialOffset.TvaLevel]) / 100f;
            var vs = (Math.Min(100, (int)p[MT32PartialOffset.TvaVelocitySens]) - 50) / 50f;
            var velDb = vs >= 0f
                ? vs * 30f * (float)Math.Log10(Math.Max(0.01f, vel))
                : -vs * 30f * (float)Math.Log10(Math.Max(0.01f, 1f - vel + 1f / 127f));
            var biasDb = LevelBiasDb(p[MT32PartialOffset.TvaBiasPoint1], p[MT32PartialOffset.TvaBiasLevel1], key)
                         + LevelBiasDb(p[MT32PartialOffset.TvaBiasPoint2], p[MT32PartialOffset.TvaBiasLevel2], key);
            _staticGain = level * level * (float)Math.Pow(10.0, (velDb + biasDb) / 20.0);
            if (_filter) _staticGain *= _resComp;

            var tkf = Math.Min(4, (int)p[MT32PartialOffset.TvaEnvTimeKeyFollow]) / 4f;
            var tvf = Math.Min(4, (int)p[MT32PartialOffset.TvaEnvTimeVelocityFollow]) / 4f;
            var keyScale = (float)Math.Pow(2.0, -tkf * keyOct);
            var velScale = (float)Math.Pow(2.0, -tvf * (velocity - 64) / 32f);
            for (var i = 0; i < 4; i++)
            {
                var lvl = i < 3 ? p[MT32PartialOffset.TvaEnvLevel1 + i] : p[MT32PartialOffset.TvaEnvSustain];
                var secs = EnvSeconds(p[MT32PartialOffset.TvaEnvTime1 + i]) * keyScale * (i == 0 ? velScale : 1f);
                _tva.SetSegment(i, Math.Min(100, (int)lvl), Ticks(secs));
            }
            _tva.SetRelease(0f, Ticks(EnvSeconds(p[MT32PartialOffset.TvaEnvTime1 + 4]) * keyScale));
            _tva.Begin(0f, 4, hold);
        }

        /// <summary>Filter bias in octaves: point byte (0–63 below, 64–127 above key 33+n), level byte 0–14.</summary>
        private static float BiasOctaves(int point, int level, int key)
        {
            var amount = (Math.Min(14, level) - 7) / 7f;
            if (amount == 0f) return 0f;
            var pointKey = 33 + (point & 63);
            var dist = point >= 64 ? key - pointKey : pointKey - key;
            return dist > 0 ? amount * dist / 12f : 0f;
        }

        /// <summary>Level bias attenuation in dB: level byte 0–12 = −12..0, 1.5 dB per octave per step.</summary>
        private static float LevelBiasDb(int point, int level, int key)
        {
            var amount = Math.Min(12, level) - 12; // -12..0
            if (amount == 0) return 0f;
            var pointKey = 33 + (point & 63);
            var dist = point >= 64 ? key - pointKey : pointKey - key;
            return dist > 0 ? amount * 0.125f * 12f * dist / 12f : 0f;
        }

        /// <summary>Key released: envelopes enter their release phases.</summary>
        public void Release()
        {
            _tva.Release();
            _tvf.Release();
            _tvp.Release();
        }

        /// <summary>True once the key has been released.</summary>
        public bool Released => _tva.Released;

        /// <summary>Starts a fast fade-out (partial stolen); it stops counting against the partial limit.</summary>
        public void Abort(int sampleRate)
        {
            if (State != StatePlaying) return;
            State = StateAborting;
            Owner = null;
            var fadeSamples = Math.Max(ControlInterval, sampleRate * 3 / 1000);
            _abortDelta = Math.Max(1e-5f, Math.Max(_amp, _amp + _ampStep * ControlInterval) * ControlInterval / fadeSamples);
        }

        /// <summary>Current amplitude, for stealing decisions.</summary>
        public float Amplitude => _amp;

        /// <summary>Stops immediately.</summary>
        public void Kill()
        {
            State = StateFree;
            Owner = null;
            _amp = 0f;
        }

        private void ControlTick(LaPartControls ctl)
        {
            if (_finishing) { State = StateFree; Owner = null; return; }

            float target;
            if (State == StateAborting)
            {
                target = Math.Max(0f, _amp - _abortDelta);
                if (target <= 0f) _finishing = true;
            }
            else
            {
                var lvl = _tva.Tick();
                var g = lvl * 0.01f;
                target = _staticGain * g * g;
                if (_tva.Done || (_tva.Sustaining && lvl <= 0f)) { target = 0f; _finishing = true; }
            }
            _ampStep = (target - _amp) / ControlInterval;

            // Pitch
            var pitch = _basePitch + _tuneSemis;
            if (_bender) pitch += ctl.BendSemitones;
            if (_pitchEnvActive) pitch += _tvp.Tick() * _pitchEnvDepth;
            var lfoDepth = _lfoDepth + ctl.Modulation * _lfoModSens;
            if (lfoDepth > 0f)
            {
                _lfoPhase += _lfoInc;
                if (_lfoPhase > 6.2831853f) _lfoPhase -= 6.2831853f;
                pitch += (float)Math.Sin(_lfoPhase) * Math.Min(2f, lfoDepth);
            }
            var ratio = Math.Pow(2.0, (pitch - 69f) / 12.0);
            if (Pcm) _inc = Math.Pow(2.0, (pitch - 60f) / 12.0) * _pcmRateScale;
            else _inc = Math.Min(0.45, 440.0 * ratio / _sampleRate);

            // Filter
            if (_filter)
            {
                var oct = _cutoffOct + _tvf.Tick() * 0.01f * _envDepthOct;
                var fc = 25.0 * Math.Pow(2.0, oct);
                if (fc < 20.0) fc = 20.0;
                var max = _sampleRate * 0.45;
                if (fc > max) fc = max;
                var g = (float)Math.Tan(Math.PI * fc / _sampleRate);
                _a1 = 1f / (1f + g * (g + _k));
                _a2 = g * _a1;
                _a3 = g * _a2;
            }
        }

        private static float Blep(double t, double dt)
        {
            if (t < dt) { var x = t / dt; return (float)(x + x - x * x - 1.0); }
            if (t > 1.0 - dt) { var x = (t - 1.0) / dt; return (float)(x * x + x + x + 1.0); }
            return 0f;
        }

        /// <summary>Renders <paramref name="n"/> (≤ <see cref="MaxBlock"/>) samples into <see cref="Buffer"/>.</summary>
        public void Render(int n, LaPartControls ctl)
        {
            var buf = Buffer;
            var i = 0;
            while (i < n)
            {
                if (_ctrl == 0)
                {
                    ControlTick(ctl);
                    _ctrl = ControlInterval;
                    if (State == StateFree)
                    {
                        Array.Clear(buf, i, n - i);
                        return;
                    }
                }
                var run = Math.Min(_ctrl, n - i);
                var end = i + run;
                var amp = _amp;
                var step = _ampStep;
                if (Pcm)
                {
                    var data = _sample.Data;
                    var looped = _sample.Looped;
                    var loopStart = _sample.LoopStart;
                    var loopEnd = _sample.LoopEnd;
                    var len = data.Length;
                    for (; i < end; i++)
                    {
                        float s;
                        var idx = (int)_pos;
                        if (looped)
                        {
                            var next = idx + 1 >= loopEnd ? loopStart : idx + 1;
                            var fr = (float)(_pos - idx);
                            s = data[idx] + (data[next] - data[idx]) * fr;
                            _pos += _inc;
                            while (_pos >= loopEnd) _pos -= loopEnd - loopStart;
                        }
                        else if (idx + 1 < len)
                        {
                            var fr = (float)(_pos - idx);
                            s = data[idx] + (data[idx + 1] - data[idx]) * fr;
                            _pos += _inc;
                        }
                        else
                        {
                            s = 0f;
                            _finishing = true;
                        }
                        buf[i] = s * amp;
                        amp += step;
                    }
                }
                else
                {
                    var ph = _phase;
                    var dt = _inc;
                    float ic1 = _ic1, ic2 = _ic2, a1 = _a1, a2 = _a2, a3 = _a3;
                    for (; i < end; i++)
                    {
                        float v;
                        if (_saw) v = (float)(2.0 * ph - 1.0) - Blep(ph, dt);
                        else
                        {
                            var d = _duty;
                            v = ph < d ? 1f : -1f;
                            v += Blep(ph, dt);
                            var t2 = ph - d;
                            if (t2 < 0) t2 += 1.0;
                            v -= Blep(t2, dt);
                            v -= 2f * d - 1f;
                        }
                        ph += dt;
                        if (ph >= 1.0) ph -= 1.0;

                        // TPT state-variable low-pass
                        var v3 = v - ic2;
                        var v1 = a1 * ic1 + a2 * v3;
                        var v2 = ic2 + a2 * ic1 + a3 * v3;
                        ic1 = 2f * v1 - ic1;
                        ic2 = 2f * v2 - ic2;

                        buf[i] = v2 * amp;
                        amp += step;
                    }
                    if (Math.Abs(ic1) < 1e-20f) ic1 = 0f;
                    if (Math.Abs(ic2) < 1e-20f) ic2 = 0f;
                    _phase = ph;
                    _ic1 = ic1;
                    _ic2 = ic2;
                }
                _amp = amp < 0f ? 0f : amp;
                _ctrl -= run;
            }
        }
    }
}
