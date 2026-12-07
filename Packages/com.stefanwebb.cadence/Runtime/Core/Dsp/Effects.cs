// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Dsp
{
    /// <summary>
    /// A stereo Schroeder/Moorer reverb in the Freeverb topology (8 damped combs + 4 all-passes per
    /// side), tuned for the sample rate. Allocation-free after construction.
    /// </summary>
    public sealed class Reverb
    {
        private static readonly int[] CombTuning = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
        private static readonly int[] AllPassTuning = { 556, 441, 341, 225 };
        private const int StereoSpread = 23;

        private readonly Comb[] _combL, _combR;
        private readonly AllPass[] _apL, _apR;
        private float _roomSize = 0.7f, _damping = 0.4f, _width = 1f, _wet = 1f;
        private float _wet1, _wet2;

        public Reverb(int sampleRate)
        {
            var scale = sampleRate / 44100f;
            _combL = new Comb[CombTuning.Length];
            _combR = new Comb[CombTuning.Length];
            for (var i = 0; i < CombTuning.Length; i++)
            {
                _combL[i] = new Comb((int)(CombTuning[i] * scale));
                _combR[i] = new Comb((int)((CombTuning[i] + StereoSpread) * scale));
            }
            _apL = new AllPass[AllPassTuning.Length];
            _apR = new AllPass[AllPassTuning.Length];
            for (var i = 0; i < AllPassTuning.Length; i++)
            {
                _apL[i] = new AllPass((int)(AllPassTuning[i] * scale));
                _apR[i] = new AllPass((int)((AllPassTuning[i] + StereoSpread) * scale));
            }
            Update();
        }

        /// <summary>0..1, larger = longer tail.</summary>
        public float RoomSize { get => _roomSize; set { _roomSize = DspMath.Clamp01(value); Update(); } }
        /// <summary>0..1 high-frequency damping in the tail.</summary>
        public float Damping { get => _damping; set { _damping = DspMath.Clamp01(value); Update(); } }
        /// <summary>0..1 stereo width of the tail.</summary>
        public float Width { get => _width; set { _width = DspMath.Clamp01(value); Update(); } }
        /// <summary>Output level of the wet signal.</summary>
        public float WetLevel { get => _wet; set { _wet = Math.Max(0f, value); Update(); } }

        private void Update()
        {
            var feedback = 0.7f + _roomSize * 0.28f;
            var damp = _damping * 0.4f;
            foreach (var c in _combL) { c.Feedback = feedback; c.Damp = damp; }
            foreach (var c in _combR) { c.Feedback = feedback; c.Damp = damp; }
            var wet = _wet * 3f; // Freeverb's fixed wet scale
            _wet1 = wet * (_width / 2f + 0.5f);
            _wet2 = wet * ((1f - _width) / 2f);
        }

        /// <summary>
        /// Reads a (mono-summed) send signal from <paramref name="inL"/>/<paramref name="inR"/> and ADDS the
        /// wet reverb into <paramref name="outL"/>/<paramref name="outR"/>. Input and output may alias.
        /// </summary>
        public void Process(ReadOnlySpan<float> inL, ReadOnlySpan<float> inR, Span<float> outL, Span<float> outR)
        {
            const float fixedGain = 0.015f;
            for (var i = 0; i < inL.Length; i++)
            {
                var input = (inL[i] + inR[i]) * fixedGain;
                float l = 0f, r = 0f;
                for (var c = 0; c < _combL.Length; c++) { l += _combL[c].Process(input); r += _combR[c].Process(input); }
                for (var a = 0; a < _apL.Length; a++) { l = _apL[a].Process(l); r = _apR[a].Process(r); }
                outL[i] += l * _wet1 + r * _wet2;
                outR[i] += r * _wet1 + l * _wet2;
            }
        }

        public void Clear()
        {
            foreach (var c in _combL) c.Clear();
            foreach (var c in _combR) c.Clear();
            foreach (var a in _apL) a.Clear();
            foreach (var a in _apR) a.Clear();
        }

        private sealed class Comb
        {
            private readonly float[] _buf;
            private int _idx;
            private float _store;
            public float Feedback, Damp;
            public Comb(int size) { _buf = new float[Math.Max(1, size)]; }
            public float Process(float x)
            {
                var y = _buf[_idx];
                _store = y * (1f - Damp) + _store * Damp;
                if (Math.Abs(_store) < 1e-20f) _store = 0f;
                _buf[_idx] = x + _store * Feedback;
                if (++_idx >= _buf.Length) _idx = 0;
                return y;
            }
            public void Clear() { Array.Clear(_buf, 0, _buf.Length); _store = 0f; }
        }

        private sealed class AllPass
        {
            private readonly float[] _buf;
            private int _idx;
            public AllPass(int size) { _buf = new float[Math.Max(1, size)]; }
            public float Process(float x)
            {
                var b = _buf[_idx];
                var y = -x + b;
                var s = x + b * 0.5f;
                _buf[_idx] = Math.Abs(s) < 1e-20f ? 0f : s;
                if (++_idx >= _buf.Length) _idx = 0;
                return y;
            }
            public void Clear() { Array.Clear(_buf, 0, _buf.Length); }
        }
    }

    /// <summary>A stereo chorus: two modulated delay lines with quadrature LFOs. Allocation-free after construction.</summary>
    public sealed class Chorus
    {
        private readonly float[] _bufL, _bufR;
        private readonly int _sampleRate;
        private int _write;
        private double _phase;

        public Chorus(int sampleRate, float maxDelayMs = 50f)
        {
            _sampleRate = sampleRate;
            var size = (int)(sampleRate * maxDelayMs / 1000f) + 4;
            _bufL = new float[size];
            _bufR = new float[size];
        }

        public float RateHz = 0.6f;
        public float DepthMs = 3f;
        public float DelayMs = 12f;
        public float Feedback = 0.1f;
        public float WetLevel = 1f;

        /// <summary>Reads the send signal from in* and ADDS the wet chorus into out*. Input and output may alias.</summary>
        public void Process(ReadOnlySpan<float> inL, ReadOnlySpan<float> inR, Span<float> outL, Span<float> outR)
        {
            var len = _bufL.Length;
            var inc = 2.0 * Math.PI * RateHz / _sampleRate;
            var baseDelay = DelayMs * 0.001f * _sampleRate;
            var depth = DepthMs * 0.001f * _sampleRate;
            for (var i = 0; i < inL.Length; i++)
            {
                var dl = baseDelay + depth * (float)Math.Sin(_phase);
                var dr = baseDelay + depth * (float)Math.Cos(_phase);
                _phase += inc;
                if (_phase > 2.0 * Math.PI) _phase -= 2.0 * Math.PI;

                var yl = ReadFrac(_bufL, _write - dl, len);
                var yr = ReadFrac(_bufR, _write - dr, len);
                _bufL[_write] = inL[i] + yl * Feedback;
                _bufR[_write] = inR[i] + yr * Feedback;
                if (++_write >= len) _write = 0;
                outL[i] += yl * WetLevel;
                outR[i] += yr * WetLevel;
            }
        }

        private static float ReadFrac(float[] buf, float pos, int len)
        {
            while (pos < 0) pos += len;
            var i0 = (int)pos;
            var t = pos - i0;
            var a = buf[i0 % len];
            var b = buf[(i0 + 1) % len];
            return a + (b - a) * t;
        }

        public void Clear() { Array.Clear(_bufL, 0, _bufL.Length); Array.Clear(_bufR, 0, _bufR.Length); }
    }
}
