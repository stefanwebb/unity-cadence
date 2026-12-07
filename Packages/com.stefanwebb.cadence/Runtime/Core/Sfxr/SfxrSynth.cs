// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Dsp;

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>
    /// Streaming renderer for <see cref="SfxrParams"/>: call <see cref="Start"/>, then
    /// <see cref="Generate"/> repeatedly until <see cref="IsFinished"/>. The oscillator, filters and
    /// phaser run 4× oversampled and are decimated through a 4th-order anti-aliasing low-pass, so
    /// high, bright sounds stay clean. Allocation-free after the first <see cref="Start"/> at a given
    /// sample rate, so one instance can be reused (e.g. for real-time previews).
    /// <para>Not thread-safe; use one instance per thread.</para>
    /// </summary>
    public sealed class SfxrSynth
    {
        /// <summary>Internal oversampling factor.</summary>
        public const int Oversampling = 4;

        private const float Ln2 = 0.693147181f;
        private const int NoiseLength = 32;

        // Settings captured at Start (so editing the params during playback has no effect).
        private SfxrWaveType _wave;
        private float _sampleRate, _innerRate, _dt;
        private int _attack, _sustain, _decay, _total;
        private float _punch, _volume;
        private float _startHz, _minHz, _slide0, _deltaSlide;
        private float _vibDepth, _vibHz;
        private float _arpMul; private int _arpSamples;
        private float _duty0, _dutySweep;
        private int _repeatSamples;
        private bool _phaserOn; private float _phaserDelay0, _phaserSweep, _phaserMax;
        private bool _lpOn, _hpOn; private float _lpHz0, _lpSweep, _lpK, _hpHz0, _hpSweep;
        private bool _declickStart;

        // Running state.
        private int _pos, _sinceRestart;
        private float _phase, _freq, _slide, _duty, _vibPhase, _arpLeft;
        private bool _arpDone, _finished;
        private int _fadeOutLeft, _fadeOutLength;
        private float _lpHz, _hpHz;
        private float _lpIc1, _lpIc2, _hpIc1, _hpIc2;
        private float _phaserDelay;
        private float[] _phaserBuf = new float[1];
        private int _phaserPos;
        private readonly float[] _noise = new float[NoiseLength];
        private float _p0, _p1, _p2, _p3, _p4, _p5, _p6; // pink noise filter state
        private Biquad _aa1, _aa2;
        private DcBlocker _dc;
        private SfxrRandom _rng;

        /// <summary>Planned length in samples (attack + sustain + decay); a min-frequency cut can end earlier.</summary>
        public int TotalSamples => _total;

        /// <summary>Samples generated so far.</summary>
        public int Position => _pos;

        /// <summary>True once the sound has ended.</summary>
        public bool IsFinished => _finished;

        /// <summary>Output sample rate passed to <see cref="Start"/>.</summary>
        public int SampleRate => (int)_sampleRate;

        /// <summary>Resets the synth and starts rendering <paramref name="p"/> at <paramref name="sampleRate"/>.</summary>
        public void Start(SfxrParams p, int sampleRate)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            if (sampleRate < 1000) throw new ArgumentOutOfRangeException(nameof(sampleRate));

            _sampleRate = sampleRate;
            _innerRate = sampleRate * (float)Oversampling;
            _dt = 1f / sampleRate;
            _wave = p.waveType;

            _attack = (int)(SfxrParams.EnvelopeSeconds(Clamp01(p.attackTime)) * sampleRate);
            _sustain = (int)(SfxrParams.EnvelopeSeconds(Clamp01(p.sustainTime)) * sampleRate);
            _decay = (int)(SfxrParams.EnvelopeSeconds(Clamp01(p.decayTime)) * sampleRate);
            _total = Math.Max(1, _attack + _sustain + _decay);
            _punch = Clamp01(p.sustainPunch);
            _volume = Clamp01(p.volume);
            _declickStart = _attack < sampleRate / 1000;

            _startHz = SfxrParams.FrequencyHz(Clamp01(p.startFrequency));
            _minHz = p.minFrequency > 0f ? SfxrParams.FrequencyHz(Clamp01(p.minFrequency)) : 0f;
            _slide0 = SfxrParams.SlideOctavesPerSecond(ClampBi(p.slide));
            _deltaSlide = SfxrParams.DeltaSlideOctavesPerSecond2(ClampBi(p.deltaSlide));
            _vibDepth = Clamp01(p.vibratoDepth) * 0.5f;
            _vibHz = SfxrParams.VibratoHz(Clamp01(p.vibratoSpeed));
            _arpMul = SfxrParams.ArpeggioMultiplier(ClampBi(p.arpeggioMod));
            _arpSamples = p.arpeggioMod == 0f ? -1 : (int)(SfxrParams.ChangeSeconds(Clamp01(p.arpeggioSpeed)) * sampleRate);
            _duty0 = SfxrParams.DutyFraction(Clamp01(p.squareDuty));
            _dutySweep = -ClampBi(p.dutySweep) * 2.2f;
            _repeatSamples = p.repeatSpeed <= 0f ? 0 : Math.Max(1, (int)(SfxrParams.ChangeSeconds(Clamp01(p.repeatSpeed)) * sampleRate));

            _phaserOn = p.phaserOffset != 0f || p.phaserSweep != 0f;
            _phaserMax = 0.023f;
            _phaserDelay0 = SfxrParams.PhaserSeconds(ClampBi(p.phaserOffset));
            var ps = ClampBi(p.phaserSweep);
            _phaserSweep = Math.Sign(ps) * ps * ps;
            var need = (int)Math.Ceiling(_phaserMax * _innerRate) + 4;
            if (_phaserOn && _phaserBuf.Length < need) _phaserBuf = new float[need];
            Array.Clear(_phaserBuf, 0, _phaserBuf.Length);
            _phaserPos = 0;

            _lpOn = !(p.lowPassCutoff >= 1f && p.lowPassSweep >= 0f);
            _lpHz0 = SfxrParams.LowPassHz(Clamp01(p.lowPassCutoff));
            _lpSweep = ClampBi(p.lowPassSweep) * 6f;
            _lpK = 1f / SfxrParams.LowPassQ(Clamp01(p.lowPassResonance));
            _hpOn = !(p.highPassCutoff <= 0f && p.highPassSweep <= 0f);
            _hpHz0 = Math.Max(10f, SfxrParams.HighPassHz(Clamp01(p.highPassCutoff)));
            _hpSweep = ClampBi(p.highPassSweep) * 6f;

            _rng = new SfxrRandom(p.seed);
            _p0 = _p1 = _p2 = _p3 = _p4 = _p5 = _p6 = 0f;
            _lpIc1 = _lpIc2 = _hpIc1 = _hpIc2 = 0f;
            _lpHz = _lpHz0;
            _hpHz = _hpHz0;
            _phaserDelay = _phaserDelay0;
            _vibPhase = 0f;
            _phase = 0f;
            _pos = 0;
            _finished = false;
            _fadeOutLeft = -1;
            _fadeOutLength = Math.Max(1, sampleRate * 3 / 1000);
            _aa1 = default; _aa2 = default;
            // 4th-order Butterworth (two biquads with Q 0.541 and 1.307) just below the output Nyquist.
            _aa1.Set(BiquadType.LowPass, _innerRate, 0.45f * _sampleRate, 0.5412f);
            _aa2.Set(BiquadType.LowPass, _innerRate, 0.45f * _sampleRate, 1.3066f);
            _dc.Reset();
            Restart();
            FillNoise();
        }

        // Retrigger (start and every repeat): resets pitch, slide, duty and arpeggio.
        private void Restart()
        {
            _freq = _startHz;
            _slide = _slide0;
            _duty = _duty0;
            _arpLeft = _arpSamples;
            _arpDone = _arpSamples < 0;
            _sinceRestart = 0;
        }

        /// <summary>
        /// Renders the next samples into <paramref name="output"/> (overwriting it) and returns how many
        /// were written; fewer than requested means the sound ended (the rest of the span is zeroed).
        /// </summary>
        public int Generate(Span<float> output)
        {
            var n = 0;
            while (n < output.Length && !_finished)
            {
                output[n++] = NextSample();
            }
            for (var i = n; i < output.Length; i++) output[i] = 0f;
            return n;
        }

        private float NextSample()
        {
            // ---- per output sample: modulation -------------------------------------------------
            if (_repeatSamples > 0 && _sinceRestart >= _repeatSamples) Restart();
            _sinceRestart++;

            if (!_arpDone && --_arpLeft <= 0) { _freq *= _arpMul; _arpDone = true; }

            _slide += _deltaSlide * _dt;
            _freq *= (float)Math.Exp(_slide * Ln2 * _dt);
            if (_freq > _innerRate * 0.45f) _freq = _innerRate * 0.45f;
            if (_freq < 1f) _freq = 1f;
            if (_minHz > 0f && _freq < _minHz && _fadeOutLeft < 0) _fadeOutLeft = _fadeOutLength;

            var f = _freq;
            if (_vibDepth > 0f)
            {
                _vibPhase += _vibHz * _dt;
                if (_vibPhase >= 1f) _vibPhase -= (float)Math.Floor(_vibPhase);
                f *= 1f + (float)Math.Sin(2.0 * Math.PI * _vibPhase) * _vibDepth;
            }

            _duty += _dutySweep * _dt;
            if (_duty < 0.01f) _duty = 0.01f; else if (_duty > 0.5f) _duty = 0.5f;

            // Envelope.
            float env;
            var t = _pos;
            if (t < _attack) env = (float)t / _attack;
            else if ((t -= _attack) < _sustain) env = 1f + (1f - (float)t / _sustain) * 2f * _punch;
            else if ((t -= _sustain) < _decay) env = 1f - (float)t / _decay;
            else env = 0f;

            float lpA1 = 0, lpA2 = 0, lpA3 = 0, hpA1 = 0, hpA2 = 0, hpA3 = 0;
            const float hpK = 1.41421356f;
            if (_lpOn)
            {
                if (_lpSweep != 0f) _lpHz = Clamp(_lpHz * (float)Math.Exp(_lpSweep * Ln2 * _dt), 20f, 22020f);
                var g = (float)Math.Tan(Math.PI * Math.Min(_lpHz, _innerRate * 0.45f) / _innerRate);
                lpA1 = 1f / (1f + g * (g + _lpK)); lpA2 = g * lpA1; lpA3 = g * lpA2;
            }
            if (_hpOn)
            {
                if (_hpSweep != 0f) _hpHz = Clamp(_hpHz * (float)Math.Exp(_hpSweep * Ln2 * _dt), 10f, 20000f);
                var g = (float)Math.Tan(Math.PI * Math.Min(_hpHz, _innerRate * 0.45f) / _innerRate);
                hpA1 = 1f / (1f + g * (g + hpK)); hpA2 = g * hpA1; hpA3 = g * hpA2;
            }
            var phaserSamples = 0;
            if (_phaserOn)
            {
                _phaserDelay = Clamp(_phaserDelay + _phaserSweep * _dt, -_phaserMax, _phaserMax);
                phaserSamples = Math.Min(_phaserBuf.Length - 2, (int)(Math.Abs(_phaserDelay) * _innerRate));
            }

            // ---- oversampled oscillator + filters ----------------------------------------------
            var inc = f / _innerRate;
            var y = 0f;
            for (var s = 0; s < Oversampling; s++)
            {
                _phase += inc;
                if (_phase >= 1f)
                {
                    _phase -= (float)Math.Floor(_phase);
                    if (_wave == SfxrWaveType.Noise || _wave == SfxrWaveType.PinkNoise) FillNoise();
                }

                float x;
                switch (_wave)
                {
                    case SfxrWaveType.Square: x = _phase < _duty ? 0.7f : -0.7f; break;
                    case SfxrWaveType.Sawtooth: x = 2f * _phase - 1f; break;
                    case SfxrWaveType.Sine: x = (float)Math.Sin(2.0 * Math.PI * _phase); break;
                    case SfxrWaveType.Triangle: x = 1f - 4f * Math.Abs(_phase - 0.5f); break;
                    default: x = _noise[Math.Min(NoiseLength - 1, (int)(_phase * NoiseLength))]; break;
                }

                if (_lpOn)
                {
                    var v3 = x - _lpIc2;
                    var v1 = lpA1 * _lpIc1 + lpA2 * v3;
                    var v2 = _lpIc2 + lpA2 * _lpIc1 + lpA3 * v3;
                    _lpIc1 = Flush(2f * v1 - _lpIc1);
                    _lpIc2 = Flush(2f * v2 - _lpIc2);
                    x = v2;
                }
                if (_hpOn)
                {
                    var v3 = x - _hpIc2;
                    var v1 = hpA1 * _hpIc1 + hpA2 * v3;
                    var v2 = _hpIc2 + hpA2 * _hpIc1 + hpA3 * v3;
                    _hpIc1 = Flush(2f * v1 - _hpIc1);
                    _hpIc2 = Flush(2f * v2 - _hpIc2);
                    x = x - hpK * v1 - v2;
                }
                if (_phaserOn)
                {
                    var len = _phaserBuf.Length;
                    _phaserBuf[_phaserPos] = x;
                    var r = _phaserPos - phaserSamples;
                    if (r < 0) r += len;
                    x = (x + _phaserBuf[r]) * 0.7f;
                    if (++_phaserPos >= len) _phaserPos = 0;
                }

                y = _aa2.Process(_aa1.Process(x));
            }

            // ---- output stage ------------------------------------------------------------------
            y *= env * _volume;
            y = _dc.Process(y, 0.9995f);
            if (_declickStart && _pos < 24) y *= _pos / 24f;
            if (_fadeOutLeft >= 0)
            {
                y *= (float)_fadeOutLeft / _fadeOutLength;
                if (--_fadeOutLeft <= 0) _finished = true;
            }
            y = Limit(y);
            if (float.IsNaN(y) || float.IsInfinity(y)) y = 0f;

            if (++_pos >= _total) _finished = true;
            return y;
        }

        private void FillNoise()
        {
            if (_wave == SfxrWaveType.PinkNoise)
            {
                for (var i = 0; i < NoiseLength; i++)
                {
                    // Pink noise by summing first-order filtered white noise (−3 dB/oct, ±0.05 dB ripple).
                    var w = _rng.NextSigned();
                    _p0 = 0.99886f * _p0 + w * 0.0555179f;
                    _p1 = 0.99332f * _p1 + w * 0.0750759f;
                    _p2 = 0.96900f * _p2 + w * 0.1538520f;
                    _p3 = 0.86650f * _p3 + w * 0.3104856f;
                    _p4 = 0.55000f * _p4 + w * 0.5329522f;
                    _p5 = -0.7616f * _p5 - w * 0.0168980f;
                    var pink = _p0 + _p1 + _p2 + _p3 + _p4 + _p5 + _p6 + w * 0.5362f;
                    _p6 = w * 0.115926f;
                    _noise[i] = pink * 0.25f;
                }
            }
            else
            {
                for (var i = 0; i < NoiseLength; i++) _noise[i] = _rng.NextSigned();
            }
        }

        // Transparent below 0.9, smoothly saturating to ±1 above.
        private static float Limit(float x)
        {
            var a = Math.Abs(x);
            if (a <= 0.9f) return x;
            var s = 0.9f + 0.1f * (float)Math.Tanh((a - 0.9f) / 0.1f);
            return x < 0f ? -s : s;
        }

        private static float Flush(float x) => Math.Abs(x) < 1e-20f ? 0f : x;
        private static float Clamp(float x, float lo, float hi) => x < lo ? lo : x > hi ? hi : x;
        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        private static float ClampBi(float x) => x < -1f ? -1f : x > 1f ? 1f : x;
    }
}
