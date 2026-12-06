// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>
    /// The MT-32-style reverb unit with four modes — Room, Hall, Plate and Tap Delay — each with
    /// its own topology settings (pre-delay, early reflections, diffusion, comb lengths, damping),
    /// a reverb time 0–7 and a level 0–7. Stereo in, stereo wet out. Allocation-free after construction.
    /// </summary>
    public sealed class MT32Reverb
    {
        private const int CombCount = 4;
        private const int AllPassCount = 3;

        private readonly int _sampleRate;
        private readonly float[] _pre;
        private int _preW;
        private readonly float[][] _combL = new float[CombCount][], _combR = new float[CombCount][];
        private readonly int[] _combIdxL = new int[CombCount], _combIdxR = new int[CombCount];
        private readonly int[] _combLenL = new int[CombCount], _combLenR = new int[CombCount];
        private readonly float[] _combFb = new float[CombCount * 2];
        private readonly float[] _combStoreL = new float[CombCount], _combStoreR = new float[CombCount];
        private readonly float[][] _apL = new float[AllPassCount][], _apR = new float[AllPassCount][];
        private readonly int[] _apIdxL = new int[AllPassCount], _apIdxR = new int[AllPassCount];
        private readonly int[] _apLenL = new int[AllPassCount], _apLenR = new int[AllPassCount];
        private readonly float[] _inAp = new float[4 * 2048];
        private readonly int[] _inApLen = new int[4], _inApIdx = new int[4];
        private readonly float[] _tapL, _tapR;
        private int _tapW;

        // Per-mode tables, indexed by MT32ReverbMode (Room, Hall, Plate, TapDelay).
        private static readonly float[][] CombMsTable =
        {
            new[] { 23.3f, 26.9f, 30.7f, 34.1f }, new[] { 50.3f, 56.9f, 63.7f, 71.3f },
            new[] { 29.7f, 33.1f, 37.9f, 41.3f }, new[] { 20f, 22f, 24f, 26f },
        };
        private static readonly float[][] AllPassMsTable =
        {
            new[] { 6.1f, 4.3f, 2.9f }, new[] { 12.7f, 9.3f, 5.9f }, new[] { 7.1f, 4.7f, 2.3f }, new[] { 5f, 3f, 2f },
        };
        private static readonly float[][] EarlyMsTable =
        {
            new[] { 5f, 9f, 13f, 17f, 22f, 28f }, new[] { 19f, 27f, 38f, 47f, 61f, 73f },
            new[] { 3f, 5f, 7f, 9f, 11f, 13f }, new[] { 1f, 2f, 3f, 4f, 5f, 6f },
        };
        private static readonly float[][] EarlyGainTable =
        {
            new[] { 0.7f, 0.55f, 0.5f, 0.42f, 0.35f, 0.3f }, new[] { 0.5f, 0.42f, 0.36f, 0.3f, 0.24f, 0.2f },
            new[] { 0.3f, 0.3f, 0.25f, 0.25f, 0.2f, 0.2f }, new[] { 0f, 0f, 0f, 0f, 0f, 0f },
        };
        private static readonly float[] InputAllPassMs = { 4.77f, 3.59f, 2.73f, 1.79f };
        // Output gain per mode so that switching modes keeps a similar loudness.
        private static readonly float[] ModeGain = { 1.0f, 1.45f, 0.85f, 0.95f };

        private MT32ReverbMode _mode = MT32ReverbMode.Room;
        private int _time = 5, _level = 3;

        // Per-mode derived settings
        private int _preDelay;
        private readonly int[] _erTaps = new int[6];
        private readonly float[] _erGains = new float[6];
        private float _erLevel, _damp, _apGain, _inApGain, _wet, _inputLp, _lpState;
        private int _inApUsed;
        private int _tapDelay;
        private float _tapFeedback, _tapLpState;

        /// <summary>Creates a reverb for a sample rate.</summary>
        public MT32Reverb(int sampleRate)
        {
            _sampleRate = sampleRate;
            var s = sampleRate / 1000f;
            _pre = new float[(int)(120 * s) + 8];
            for (var i = 0; i < CombCount; i++)
            {
                _combL[i] = new float[(int)(100 * s) + 8];
                _combR[i] = new float[(int)(100 * s) + 8];
            }
            for (var i = 0; i < AllPassCount; i++)
            {
                _apL[i] = new float[(int)(20 * s) + 8];
                _apR[i] = new float[(int)(20 * s) + 8];
            }
            _tapL = new float[(int)(1300 * s) + 8];
            _tapR = new float[(int)(1300 * s) + 8];
            Configure();
        }

        /// <summary>Reverb type.</summary>
        public MT32ReverbMode Mode
        {
            get => _mode;
            set { if (_mode != value) { _mode = value; Configure(); Clear(); } }
        }

        /// <summary>Reverb time 0–7.</summary>
        public int Time
        {
            get => _time;
            set { var v = Math.Max(0, Math.Min(7, value)); if (v != _time) { _time = v; Configure(); } }
        }

        /// <summary>Reverb level 0–7 (0 = off).</summary>
        public int Level
        {
            get => _level;
            set { var v = Math.Max(0, Math.Min(7, value)); if (v != _level) { _level = v; Configure(); } }
        }

        /// <summary>Sets mode, time and level at once.</summary>
        public void Set(MT32ReverbMode mode, int time, int level)
        {
            var changed = mode != _mode;
            _mode = mode;
            _time = Math.Max(0, Math.Min(7, time));
            _level = Math.Max(0, Math.Min(7, level));
            Configure();
            if (changed) Clear();
        }

        private void Configure()
        {
            var s = _sampleRate / 1000f;
            float rt60;
            switch (_mode)
            {
                case MT32ReverbMode.Hall:
                    rt60 = 1.0f + _time * 0.6f;               // 1.0 – 5.2 s
                    _preDelay = (int)(28 * s);
                    _erLevel = 0.5f; _damp = 0.45f; _apGain = 0.6f; _inApGain = 0.6f; _inApUsed = 2; _inputLp = 0.45f;
                    break;
                case MT32ReverbMode.Plate:
                    rt60 = 0.6f + _time * 0.35f;              // 0.6 – 3.05 s
                    _preDelay = (int)(2 * s);
                    _erLevel = 0.25f; _damp = 0.12f; _apGain = 0.72f; _inApGain = 0.75f; _inApUsed = 4; _inputLp = 0.9f;
                    break;
                case MT32ReverbMode.TapDelay:
                    rt60 = 0.4f;
                    _preDelay = 0;
                    _erLevel = 0f; _damp = 0.3f; _apGain = 0.5f; _inApGain = 0.5f; _inApUsed = 0; _inputLp = 0.6f;
                    _tapDelay = (int)((90 + _time * 45) * s);          // 90 – 405 ms
                    _tapFeedback = 0.3f + _time * 0.04f;
                    break;
                default: // Room
                    rt60 = 0.3f + _time * 0.2f;               // 0.3 – 1.7 s
                    _preDelay = (int)(4 * s);
                    _erLevel = 0.8f; _damp = 0.3f; _apGain = 0.5f; _inApGain = 0.5f; _inApUsed = 1; _inputLp = 0.7f;
                    break;
            }
            var m = (int)_mode & 3;
            var combMs = CombMsTable[m];
            var apMs = AllPassMsTable[m];
            var erMs = EarlyMsTable[m];
            var erG = EarlyGainTable[m];
            for (var i = 0; i < CombCount; i++)
            {
                _combLenL[i] = Math.Min(_combL[i].Length - 1, Math.Max(1, (int)(combMs[i] * s)));
                _combLenR[i] = Math.Min(_combR[i].Length - 1, Math.Max(1, (int)(combMs[i] * 1.031f * s + 7)));
                _combFb[i] = (float)Math.Pow(10.0, -3.0 * (_combLenL[i] / (double)_sampleRate) / rt60);
                _combFb[CombCount + i] = (float)Math.Pow(10.0, -3.0 * (_combLenR[i] / (double)_sampleRate) / rt60);
                if (_combIdxL[i] >= _combLenL[i]) _combIdxL[i] = 0;
                if (_combIdxR[i] >= _combLenR[i]) _combIdxR[i] = 0;
            }
            for (var i = 0; i < AllPassCount; i++)
            {
                _apLenL[i] = Math.Min(_apL[i].Length - 1, Math.Max(1, (int)(apMs[i] * s)));
                _apLenR[i] = Math.Min(_apR[i].Length - 1, Math.Max(1, (int)(apMs[i] * 1.07f * s + 3)));
                if (_apIdxL[i] >= _apLenL[i]) _apIdxL[i] = 0;
                if (_apIdxR[i] >= _apLenR[i]) _apIdxR[i] = 0;
            }
            var inApMs = InputAllPassMs;
            for (var i = 0; i < 4; i++)
            {
                _inApLen[i] = Math.Min(2047, Math.Max(1, (int)(inApMs[i] * s)));
                if (_inApIdx[i] >= _inApLen[i]) _inApIdx[i] = 0;
            }
            for (var i = 0; i < 6; i++)
            {
                _erTaps[i] = Math.Min(_pre.Length - 1, _preDelay + (int)(erMs[i] * s));
                _erGains[i] = erG[i];
            }
            if (_tapDelay * 3 >= _tapL.Length) _tapDelay = (_tapL.Length - 1) / 3;
            _wet = _level == 0 ? 0f : (float)Math.Pow(_level / 7.0, 1.3) * 0.9f * ModeGain[m];
        }

        /// <summary>Clears all delay lines.</summary>
        public void Clear()
        {
            Array.Clear(_pre, 0, _pre.Length);
            for (var i = 0; i < CombCount; i++) { Array.Clear(_combL[i], 0, _combL[i].Length); Array.Clear(_combR[i], 0, _combR[i].Length); }
            for (var i = 0; i < AllPassCount; i++) { Array.Clear(_apL[i], 0, _apL[i].Length); Array.Clear(_apR[i], 0, _apR[i].Length); }
            Array.Clear(_inAp, 0, _inAp.Length);
            Array.Clear(_tapL, 0, _tapL.Length);
            Array.Clear(_tapR, 0, _tapR.Length);
            Array.Clear(_combStoreL, 0, CombCount);
            Array.Clear(_combStoreR, 0, CombCount);
            _lpState = 0f;
            _tapLpState = 0f;
        }

        /// <summary>Reads the send signal and ADDS the wet output into <paramref name="outL"/>/<paramref name="outR"/>.</summary>
        public void Process(ReadOnlySpan<float> inL, ReadOnlySpan<float> inR, Span<float> outL, Span<float> outR)
        {
            if (_wet <= 0f) return;
            if (_mode == MT32ReverbMode.TapDelay) { ProcessTap(inL, inR, outL, outR); return; }

            var preLen = _pre.Length;
            for (var n = 0; n < inL.Length; n++)
            {
                var x = (inL[n] + inR[n]) * 0.5f;
                _lpState += (x - _lpState) * _inputLp;
                _pre[_preW] = _lpState;

                // Early reflections from the pre-delay line (alternating sides).
                float erL = 0f, erR = 0f;
                for (var t = 0; t < 6; t++)
                {
                    var idx = _preW - _erTaps[t];
                    if (idx < 0) idx += preLen;
                    if ((t & 1) == 0) erL += _pre[idx] * _erGains[t]; else erR += _pre[idx] * _erGains[t];
                }
                var pi = _preW - _preDelay;
                if (pi < 0) pi += preLen;
                var d = _pre[pi];
                if (++_preW >= preLen) _preW = 0;

                // Input diffusion
                for (var a = 0; a < _inApUsed; a++)
                {
                    var o = a * 2048;
                    var b = _inAp[o + _inApIdx[a]];
                    var y = -_inApGain * d + b;
                    _inAp[o + _inApIdx[a]] = d + _inApGain * y;
                    if (++_inApIdx[a] >= _inApLen[a]) _inApIdx[a] = 0;
                    d = y;
                }

                // Damped combs
                float l = 0f, r = 0f;
                var damp = _damp;
                for (var c = 0; c < CombCount; c++)
                {
                    var bl = _combL[c];
                    var yl = bl[_combIdxL[c]];
                    _combStoreL[c] = yl * (1f - damp) + _combStoreL[c] * damp;
                    if (Math.Abs(_combStoreL[c]) < 1e-20f) _combStoreL[c] = 0f;
                    bl[_combIdxL[c]] = d + _combStoreL[c] * _combFb[c];
                    if (++_combIdxL[c] >= _combLenL[c]) _combIdxL[c] = 0;
                    l += yl;

                    var br = _combR[c];
                    var yr = br[_combIdxR[c]];
                    _combStoreR[c] = yr * (1f - damp) + _combStoreR[c] * damp;
                    if (Math.Abs(_combStoreR[c]) < 1e-20f) _combStoreR[c] = 0f;
                    br[_combIdxR[c]] = d + _combStoreR[c] * _combFb[CombCount + c];
                    if (++_combIdxR[c] >= _combLenR[c]) _combIdxR[c] = 0;
                    r += yr;
                }

                // Output diffusion
                for (var a = 0; a < AllPassCount; a++)
                {
                    var bl = _apL[a];
                    var b = bl[_apIdxL[a]];
                    var y = -_apGain * l + b;
                    bl[_apIdxL[a]] = l + _apGain * y;
                    if (++_apIdxL[a] >= _apLenL[a]) _apIdxL[a] = 0;
                    l = y;

                    var br = _apR[a];
                    b = br[_apIdxR[a]];
                    y = -_apGain * r + b;
                    br[_apIdxR[a]] = r + _apGain * y;
                    if (++_apIdxR[a] >= _apLenR[a]) _apIdxR[a] = 0;
                    r = y;
                }

                outL[n] += (l * 0.3f + erL * _erLevel) * _wet;
                outR[n] += (r * 0.3f + erR * _erLevel) * _wet;
            }
        }

        private void ProcessTap(ReadOnlySpan<float> inL, ReadOnlySpan<float> inR, Span<float> outL, Span<float> outR)
        {
            var len = _tapL.Length;
            var d = _tapDelay;
            for (var n = 0; n < inL.Length; n++)
            {
                var x = (inL[n] + inR[n]) * 0.5f;
                // Taps: left at 1×, right at 1.5×, both at 3× (fed back, damped).
                var i1 = _tapW - d; if (i1 < 0) i1 += len;
                var i15 = _tapW - d * 3 / 2; if (i15 < 0) i15 += len;
                var i3 = _tapW - d * 3; if (i3 < 0) i3 += len;
                var t1 = _tapL[i1];
                var t15 = _tapL[i15];
                var t3 = _tapR[i3];
                _tapLpState += (t3 - _tapLpState) * 0.5f;
                if (Math.Abs(_tapLpState) < 1e-20f) _tapLpState = 0f;
                _tapL[_tapW] = x;
                _tapR[_tapW] = x + _tapLpState * _tapFeedback;
                if (++_tapW >= len) _tapW = 0;
                outL[n] += (t1 * 0.7f + t3 * 0.5f) * _wet;
                outR[n] += (t15 * 0.7f + t3 * 0.5f) * _wet;
            }
        }
    }
}
