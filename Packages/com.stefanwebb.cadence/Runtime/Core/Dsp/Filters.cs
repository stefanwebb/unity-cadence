// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Dsp
{
    /// <summary>Biquad filter types (RBJ Audio EQ Cookbook).</summary>
    public enum BiquadType { LowPass, HighPass, BandPass, Notch, Peak, LowShelf, HighShelf, AllPass }

    /// <summary>
    /// A transposed direct form II biquad. A struct so voices can embed it without allocation;
    /// keep it in a field or array element and call methods through a ref.
    /// </summary>
    public struct Biquad
    {
        private float _b0, _b1, _b2, _a1, _a2;
        private float _z1, _z2;

        /// <summary>Sets coefficients. <paramref name="q"/> is resonance (0.707 = Butterworth); gain for Peak/Shelf types.</summary>
        public void Set(BiquadType type, float sampleRate, float frequency, float q, float gainDb = 0f)
        {
            var f = Math.Max(10f, Math.Min(frequency, sampleRate * 0.49f));
            q = Math.Max(0.05f, q);
            var w0 = 2.0 * Math.PI * f / sampleRate;
            double cos = Math.Cos(w0), sin = Math.Sin(w0);
            var alpha = sin / (2.0 * q);
            var a = Math.Pow(10.0, gainDb / 40.0);
            double b0, b1, b2, a0, a1, a2;
            switch (type)
            {
                case BiquadType.HighPass:
                    b0 = (1 + cos) / 2; b1 = -(1 + cos); b2 = b0; a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha; break;
                case BiquadType.BandPass:
                    b0 = alpha; b1 = 0; b2 = -alpha; a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha; break;
                case BiquadType.Notch:
                    b0 = 1; b1 = -2 * cos; b2 = 1; a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha; break;
                case BiquadType.AllPass:
                    b0 = 1 - alpha; b1 = -2 * cos; b2 = 1 + alpha; a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha; break;
                case BiquadType.Peak:
                    b0 = 1 + alpha * a; b1 = -2 * cos; b2 = 1 - alpha * a; a0 = 1 + alpha / a; a1 = -2 * cos; a2 = 1 - alpha / a; break;
                case BiquadType.LowShelf:
                {
                    var s = 2 * Math.Sqrt(a) * alpha;
                    b0 = a * ((a + 1) - (a - 1) * cos + s); b1 = 2 * a * ((a - 1) - (a + 1) * cos); b2 = a * ((a + 1) - (a - 1) * cos - s);
                    a0 = (a + 1) + (a - 1) * cos + s; a1 = -2 * ((a - 1) + (a + 1) * cos); a2 = (a + 1) + (a - 1) * cos - s; break;
                }
                case BiquadType.HighShelf:
                {
                    var s = 2 * Math.Sqrt(a) * alpha;
                    b0 = a * ((a + 1) + (a - 1) * cos + s); b1 = -2 * a * ((a - 1) + (a + 1) * cos); b2 = a * ((a + 1) + (a - 1) * cos - s);
                    a0 = (a + 1) - (a - 1) * cos + s; a1 = 2 * ((a - 1) - (a + 1) * cos); a2 = (a + 1) - (a - 1) * cos - s; break;
                }
                default: // LowPass
                    b0 = (1 - cos) / 2; b1 = 1 - cos; b2 = b0; a0 = 1 + alpha; a1 = -2 * cos; a2 = 1 - alpha; break;
            }
            _b0 = (float)(b0 / a0); _b1 = (float)(b1 / a0); _b2 = (float)(b2 / a0);
            _a1 = (float)(a1 / a0); _a2 = (float)(a2 / a0);
        }

        public float Process(float x)
        {
            var y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            // Flush denormals.
            if (Math.Abs(_z1) < 1e-20f) _z1 = 0f;
            if (Math.Abs(_z2) < 1e-20f) _z2 = 0f;
            return y;
        }

        public void Process(Span<float> buffer)
        {
            for (var i = 0; i < buffer.Length; i++) buffer[i] = Process(buffer[i]);
        }

        public void Reset() { _z1 = 0f; _z2 = 0f; }
    }

    /// <summary>One-pole low-pass smoother (also usable as a parameter de-zipper).</summary>
    public struct OnePole
    {
        private float _a, _y;

        /// <summary>Configures for a cutoff frequency in Hz.</summary>
        public void SetCutoff(float sampleRate, float frequency) =>
            _a = (float)Math.Exp(-2.0 * Math.PI * Math.Max(1f, frequency) / sampleRate);

        /// <summary>Configures for a time constant in seconds (time to reach ~63%).</summary>
        public void SetTime(float sampleRate, float seconds) =>
            _a = seconds <= 0f ? 0f : (float)Math.Exp(-1.0 / (seconds * sampleRate));

        public float Value { get => _y; set => _y = value; }

        public float Process(float x) { _y = x + (_y - x) * _a; return _y; }
    }

    /// <summary>Removes DC offset (first-order high-pass at ~10–20 Hz).</summary>
    public struct DcBlocker
    {
        private float _x1, _y1;
        public float Process(float x, float r = 0.995f)
        {
            var y = x - _x1 + r * _y1;
            _x1 = x;
            _y1 = Math.Abs(y) < 1e-20f ? 0f : y;
            return y;
        }
        public void Reset() { _x1 = 0f; _y1 = 0f; }
    }

    /// <summary>Small numeric helpers for DSP code.</summary>
    public static class DspMath
    {
        public static float DbToGain(float db) => (float)Math.Pow(10.0, db / 20.0);
        public static float GainToDb(float gain) => gain <= 1e-10f ? -200f : 20f * (float)Math.Log10(gain);

        /// <summary>Smooth saturating clip with unity slope near zero; output stays within ±1.</summary>
        public static float SoftClip(float x)
        {
            if (x > 3f) return 1f;
            if (x < -3f) return -1f;
            var x2 = x * x;
            return x * (27f + x2) / (27f + 9f * x2);
        }

        public static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>4-point, 3rd-order Hermite interpolation between y1 and y2 at fraction t.</summary>
        public static float Hermite(float y0, float y1, float y2, float y3, float t)
        {
            var c1 = 0.5f * (y2 - y0);
            var c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3;
            var c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            return ((c3 * t + c2) * t + c1) * t + y1;
        }
    }
}
