// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Sound.Synths.SoundFont
{
    /// <summary>
    /// Offline sample-generation toolkit used by <see cref="ProceduralGeneralMidiBank"/>: a deterministic RNG,
    /// an FFT, periodic (perfectly loopable) spectral tones, decaying additive partials, Karplus-Strong
    /// strings, filters and loop tools. Not real-time code; allocates freely.
    /// </summary>
    internal static class SampleSynthesis
    {
        // ---- random -------------------------------------------------------------------------------------

        /// <summary>Small deterministic xorshift RNG (identical output on every platform).</summary>
        public sealed class Rng
        {
            private ulong _s;
            public Rng(ulong seed) { _s = seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL; if (_s == 0) _s = 1; }

            public ulong NextU64()
            {
                _s ^= _s << 13;
                _s ^= _s >> 7;
                _s ^= _s << 17;
                return _s;
            }

            /// <summary>Uniform in [0, 1).</summary>
            public double Next() => (NextU64() >> 11) * (1.0 / 9007199254740992.0);

            /// <summary>Uniform in [−1, 1).</summary>
            public double Bipolar() => Next() * 2.0 - 1.0;

            /// <summary>Approximately Gaussian (sum of uniforms), unit variance.</summary>
            public double Gauss() => (Next() + Next() + Next() + Next() - 2.0) * 1.7320508;
        }

        // ---- pitch helpers --------------------------------------------------------------------------------

        public static double NoteHz(double note) => 440.0 * Math.Pow(2.0, (note - 69.0) / 12.0);

        /// <summary>Root key and pitch correction (cents) so that a sample whose real fundamental is <paramref name="actualHz"/> plays in tune.</summary>
        public static void RootAndCorrection(double actualHz, out int root, out int correction)
        {
            var note = 69.0 + 12.0 * Math.Log(actualHz / 440.0, 2.0);
            root = (int)Math.Round(note);
            correction = (int)Math.Round((root - note) * 100.0);
            if (root < 0) root = 0; else if (root > 127) root = 127;
            if (correction > 127) correction = 127; else if (correction < -128) correction = -128;
        }

        /// <summary>
        /// Picks a power-of-two loop length so bin quantization keeps the fundamental within ~±75 cents of the
        /// target (the sample header's pitch correction then makes it exact; harmonics stay exact multiples).
        /// </summary>
        public static int ChooseLoopLength(double f0, int sampleRate, int granularity = 1, int minLength = 2048, int maxLength = 32768)
        {
            var l = minLength;
            while (l < maxLength && sampleRate / (double)l * granularity * 0.5 > 0.043 * f0) l <<= 1;
            return l;
        }

        // ---- FFT --------------------------------------------------------------------------------------------

        /// <summary>In-place iterative radix-2 complex FFT. <paramref name="inverse"/> computes the unscaled inverse.</summary>
        public static void Fft(double[] re, double[] im, bool inverse)
        {
            var n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                var bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    var t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }
            for (var len = 2; len <= n; len <<= 1)
            {
                var ang = 2 * Math.PI / len * (inverse ? 1 : -1);
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (var i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (var k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        var xr = re[b] * cr - im[b] * ci;
                        var xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi;
                        re[a] += xr; im[a] += xi;
                        var ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }

        // ---- periodic spectral tones ---------------------------------------------------------------------

        /// <summary>
        /// A spectrum on a loop of <see cref="Length"/> samples: every component sits on an integer bin, so the
        /// synthesized signal repeats exactly every <see cref="Length"/> samples (a seamless loop by construction).
        /// </summary>
        public sealed class Spectrum
        {
            public readonly int Length, SampleRate;
            public readonly double[] Re, Im;
            public Spectrum(int length, int sampleRate)
            {
                Length = length;
                SampleRate = sampleRate;
                Re = new double[length];
                Im = new double[length];
            }

            public double BinHz => SampleRate / (double)Length;
            public int Bin(double hz) => (int)Math.Round(hz / BinHz);

            /// <summary>Adds a sinusoid (amplitude, phase) at the bin nearest <paramref name="hz"/>.</summary>
            public void AddPartial(double hz, double amplitude, double phase)
            {
                var k = Bin(hz);
                AddBin(k, amplitude, phase);
            }

            public void AddBin(int k, double amplitude, double phase)
            {
                if (k <= 0 || k >= Length / 2) return;
                Re[k] += amplitude * Math.Cos(phase);
                Im[k] += amplitude * Math.Sin(phase);
            }

            /// <summary>Adds band-limited noise with magnitude shape(hz) on every bin between lo and hi Hz.</summary>
            public void AddNoise(double loHz, double hiHz, Func<double, double> shape, double level, Rng rng)
            {
                int k0 = Math.Max(1, Bin(loHz)), k1 = Math.Min(Length / 2 - 1, Bin(hiHz));
                var norm = level / Math.Sqrt(Math.Max(1, k1 - k0 + 1));
                for (var k = k0; k <= k1; k++)
                {
                    var a = norm * shape(k * BinHz) * (0.5 + 0.5 * rng.Next());
                    AddBin(k, a, rng.Next() * 2 * Math.PI);
                }
            }

            /// <summary>Synthesizes one period (Length samples) by inverse FFT.</summary>
            public float[] Synthesize()
            {
                var re = new double[Length];
                var im = new double[Length];
                for (var k = 1; k < Length / 2; k++)
                {
                    re[k] = Re[k];
                    im[k] = Im[k];
                    re[Length - k] = Re[k];
                    im[Length - k] = -Im[k];
                }
                Fft(re, im, true);
                var o = new float[Length];
                for (var i = 0; i < Length; i++) o[i] = (float)(re[i] * 0.5); // amplitude per partial ≈ value
                return o;
            }
        }

        /// <summary>
        /// Adds a harmonic tone to a spectrum. With <paramref name="voices"/> &gt; 1 each voice is detuned
        /// (spread ±<paramref name="detuneCents"/>) and its partials are quantized independently, producing a
        /// chorus/ensemble whose beating repeats with the loop. Returns the quantized fundamental in Hz.
        /// </summary>
        public static double AddHarmonicTone(Spectrum s, double f0, Func<int, double, double> amp, Rng rng, int voices = 1, double detuneCents = 0,
            double maxHz = 10000, int granularity = 1, double inharmonicity = 0)
        {
            var baseBin = Math.Max(1, (int)Math.Round(f0 / s.BinHz / granularity)) * granularity;
            var f0q = baseBin * s.BinHz;
            var limit = Math.Min(maxHz, s.SampleRate * 0.45);
            for (var v = 0; v < voices; v++)
            {
                var det = voices == 1 ? 0.0 : detuneCents * (2.0 * v / (voices - 1) - 1.0) + rng.Bipolar() * detuneCents * 0.15;
                var ratio = Math.Pow(2.0, det / 1200.0);
                var gain = 1.0 / Math.Sqrt(voices);
                for (var n = 1; ; n++)
                {
                    var stretch = Math.Sqrt(1 + inharmonicity * n * n);
                    var hz = voices == 1 && inharmonicity == 0 ? n * f0q : n * f0q * ratio * stretch;
                    if (hz > limit) break;
                    var a = amp(n, hz);
                    if (a == 0) continue;
                    if (voices == 1 && inharmonicity == 0) s.AddBin(n * baseBin, a * gain, rng.Next() * 2 * Math.PI);
                    else s.AddPartial(hz, a * gain, rng.Next() * 2 * Math.PI);
                }
            }
            return f0q;
        }

        // ---- spectral shapes ------------------------------------------------------------------------------

        /// <summary>A resonance (formant) gain curve: 1 + peak at <paramref name="hz"/> with the given bandwidth.</summary>
        public static double Formant(double f, double hz, double bandwidth, double gain)
        {
            var x = (f - hz) / (bandwidth * 0.5);
            return gain / (1 + x * x);
        }

        /// <summary>Gentle low-pass magnitude (order-n Butterworth-like) at <paramref name="cutoff"/>.</summary>
        public static double LowPassMag(double f, double cutoff, int order = 2)
        {
            var x = f / cutoff;
            return 1.0 / Math.Sqrt(1 + Math.Pow(x, 2 * order));
        }

        /// <summary>High-pass magnitude.</summary>
        public static double HighPassMag(double f, double cutoff, int order = 2)
        {
            var x = cutoff / Math.Max(1e-6, f);
            return 1.0 / Math.Sqrt(1 + Math.Pow(x, 2 * order));
        }

        // ---- decaying additive partials ------------------------------------------------------------------

        /// <summary>One sinusoidal partial with an attack and a two-stage exponential decay.</summary>
        public struct Partial
        {
            public double Hz, Amp, Phase, Attack, Decay, Decay2, Mix2;
            public Partial(double hz, double amp, double decay, double attack = 0.001, double phase = 0)
            {
                Hz = hz; Amp = amp; Decay = decay; Attack = attack; Phase = phase; Decay2 = decay; Mix2 = 0;
            }
        }

        /// <summary>
        /// Renders decaying partials (frequencies quantized to the loop grid) for <paramref name="frozenAt"/>
        /// samples, then holds every partial's envelope constant for one more loop length, so the region
        /// [frozenAt, frozenAt + loopLength) loops seamlessly. The SoundFont volume envelope continues the decay.
        /// </summary>
        public static float[] RenderPartials(IList<Partial> partials, int sampleRate, int frozenAt, int loopLength, int extra = 8)
        {
            var total = frozenAt + loopLength + extra;
            var acc = new double[total];
            var binHz = sampleRate / (double)loopLength;
            foreach (var p in partials)
            {
                if (p.Hz <= 0 || p.Hz >= sampleRate * 0.47 || p.Amp == 0) continue;
                var k = Math.Max(1, Math.Round(p.Hz / binHz));
                var w = 2 * Math.PI * k / loopLength;
                double cr = Math.Cos(w), ci = Math.Sin(w);
                double zr = Math.Cos(p.Phase), zi = Math.Sin(p.Phase);
                var attackSamples = Math.Max(1.0, p.Attack * sampleRate);
                var d1 = Math.Exp(-1.0 / (Math.Max(1e-4, p.Decay) * sampleRate));
                var d2 = Math.Exp(-1.0 / (Math.Max(1e-4, p.Decay2) * sampleRate));
                double e1 = p.Amp * (1 - p.Mix2), e2 = p.Amp * p.Mix2;
                for (var i = 0; i < total; i++)
                {
                    var env = e1 + e2;
                    if (i < attackSamples) env *= i / attackSamples;
                    acc[i] += zi * env;
                    var nr = zr * cr - zi * ci;
                    zi = zr * ci + zi * cr;
                    zr = nr;
                    if (i < frozenAt) { e1 *= d1; e2 *= d2; }
                    if ((i & 1023) == 1023)
                    {
                        // Renormalize the phasor against drift.
                        var mag = Math.Sqrt(zr * zr + zi * zi);
                        zr /= mag; zi /= mag;
                    }
                }
            }
            var o = new float[total];
            for (var i = 0; i < total; i++) o[i] = (float)acc[i];
            return o;
        }

        // ---- Karplus-Strong ---------------------------------------------------------------------------------

        /// <summary>
        /// A Karplus-Strong plucked string with an integer delay of <paramref name="period"/> samples and the
        /// classic two-point averaging loss filter (true period = period + 0.5). <paramref name="excitation"/>
        /// is written into the delay line (length period). <paramref name="loss"/> is the per-period gain.
        /// Optional <paramref name="buzz"/> folds peaks back in the loop (sitar/shamisen bridge buzz).
        /// </summary>
        public static float[] KarplusStrong(double[] excitation, int period, int length, double loss, double buzz = 0, double stretch = 0.5)
        {
            var line = new double[period + 2];
            for (var i = 0; i < period; i++) line[i] = excitation[i % excitation.Length];
            var o = new float[length];
            var idx = 0;
            double prev = line[period - 1];
            for (var t = 0; t < length; t++)
            {
                var cur = line[idx];
                var y = loss * (stretch * cur + (1 - stretch) * prev);
                if (buzz > 0)
                {
                    var thr = buzz;
                    if (y > thr) y = thr + (y - thr) * 0.25;
                }
                prev = cur;
                line[idx] = y;
                o[t] = (float)cur;
                if (++idx >= period) idx = 0;
            }
            return o;
        }

        // ---- loop tools --------------------------------------------------------------------------------------

        /// <summary>
        /// Prepares a loop over a nearly periodic, slowly decaying signal: flattens the amplitude decay across
        /// [loopStart, loopStart + loopLength) so both ends match, crossfades the loop tail into the material
        /// that precedes the loop start, and truncates the sample just after the loop (plus guard points).
        /// </summary>
        public static float[] MakeFlattenedLoop(float[] data, int loopStart, int loopLength, int period, int crossfade, int extra = 8)
        {
            var end = loopStart + loopLength;
            if (end + extra > data.Length) throw new ArgumentException("Loop exceeds the data.");
            var r0 = RmsOf(data, loopStart, period);
            var r1 = RmsOf(data, end - period, period);
            var ratio = r1 > 1e-9 ? r0 / r1 : 1.0;
            var o = new float[end + extra];
            Array.Copy(data, o, loopStart);
            for (var i = loopStart; i < end + extra; i++)
            {
                var t = (i - loopStart) / (double)loopLength;
                o[i] = (float)(data[i] * Math.Pow(ratio, t));
            }
            crossfade = Math.Min(crossfade, Math.Min(loopStart, loopLength / 2));
            for (var i = 0; i < crossfade; i++)
            {
                var w = 0.5 - 0.5 * Math.Cos(Math.PI * (i + 1) / (crossfade + 1));
                var a = end - crossfade + i;
                var b = loopStart - crossfade + i;
                o[a] = (float)(o[a] * (1 - w) + o[b] * w);
            }
            for (var i = 0; i < extra; i++) o[end + i] = o[loopStart + i];
            return o;
        }

        /// <summary>
        /// Loops a nearly periodic, decaying signal on one exact cycle: the <paramref name="cycle"/> samples just
        /// before <paramref name="loopStart"/> are de-decayed (so the cycle's end joins its start) and tiled to at
        /// least <paramref name="minLoop"/> samples. The timbre of the sustained tail is frozen at the loop point;
        /// the SoundFont volume envelope continues the decay. Returns the truncated sample.
        /// </summary>
        public static float[] MakeCycleLoop(float[] data, int loopStart, int cycle, int minLoop, out int loopLength, int extra = 8)
        {
            if (loopStart < 3 * cycle) throw new ArgumentException("Need three cycles before the loop start.");
            var last = RmsOf(data, loopStart - cycle, cycle);
            var prev = RmsOf(data, loopStart - 2 * cycle, cycle);
            var rho = prev > 1e-12 && last > 1e-12 ? Math.Min(1.0, last / prev) : 1.0;
            var segment = new float[cycle];
            for (var j = 0; j < cycle; j++) segment[j] = (float)(data[loopStart - cycle + j] * Math.Pow(rho, -j / (double)cycle));
            // Blend the cycle's end into the material that precedes its start, so the wrap is seamless.
            var x = Math.Max(2, cycle / 4);
            for (var i = 0; i < x; i++)
            {
                var w = (i + 1) / (double)x;
                w = w * w * (3 - 2 * w);
                var j = cycle - x + i;
                segment[j] = (float)(segment[j] * (1 - w) + data[loopStart - cycle - x + i] * w);
            }
            var repeats = Math.Max(1, (minLoop + cycle - 1) / cycle);
            loopLength = repeats * cycle;
            var o = new float[loopStart + loopLength + extra];
            Array.Copy(data, o, loopStart);
            for (var i = 0; i < loopLength + extra; i++) o[loopStart + i] = segment[i % cycle];
            return o;
        }

        /// <summary>
        /// Crossfade loop for noise-like textures: the region before loop end is blended (equal power) with the
        /// region before loop start. Returns a copy truncated after the loop plus guard points.
        /// </summary>
        public static float[] MakeCrossfadeLoop(float[] data, int loopStart, int loopEnd, int crossfade, int extra = 8)
        {
            var o = new float[loopEnd + extra];
            Array.Copy(data, o, Math.Min(data.Length, loopEnd + extra));
            crossfade = Math.Min(crossfade, Math.Min(loopStart, (loopEnd - loopStart) / 2));
            for (var i = 0; i < crossfade; i++)
            {
                var t = (i + 1) / (double)(crossfade + 1);
                double wOut = Math.Cos(t * Math.PI / 2), wIn = Math.Sin(t * Math.PI / 2);
                var a = loopEnd - crossfade + i;
                var b = loopStart - crossfade + i;
                o[a] = (float)(o[a] * wOut + data[b] * wIn);
            }
            for (var i = 0; i < extra; i++) o[loopEnd + i] = o[loopStart + i];
            return o;
        }

        public static double RmsOf(float[] x, int start, int count)
        {
            double s = 0;
            var n = 0;
            for (var i = start; i < start + count && i < x.Length; i++) { s += x[i] * (double)x[i]; n++; }
            return Math.Sqrt(s / Math.Max(1, n));
        }

        // ---- simple processing ----------------------------------------------------------------------------

        public static float Peak(float[] x)
        {
            var p = 0f;
            for (var i = 0; i < x.Length; i++) { var a = Math.Abs(x[i]); if (a > p) p = a; }
            return p;
        }

        /// <summary>Scales to the given peak.</summary>
        public static float[] Normalize(float[] x, float peak = 0.9f)
        {
            var p = Peak(x);
            if (p < 1e-9f) return x;
            var g = peak / p;
            for (var i = 0; i < x.Length; i++) x[i] *= g;
            return x;
        }

        /// <summary>Applies a raised-cosine fade-out over the last <paramref name="samples"/> points.</summary>
        public static void FadeOut(float[] x, int samples)
        {
            samples = Math.Min(samples, x.Length);
            for (var i = 0; i < samples; i++)
            {
                var w = 0.5 + 0.5 * Math.Cos(Math.PI * (i + 1) / samples);
                x[x.Length - samples + i] *= (float)w;
            }
        }

        public static void FadeIn(float[] x, int samples)
        {
            samples = Math.Min(samples, x.Length);
            for (var i = 0; i < samples; i++) x[i] *= (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / samples));
        }

        /// <summary>Soft saturation (tanh) with drive, normalized so that ±1 maps to ±1.</summary>
        public static void Drive(float[] x, double drive)
        {
            var norm = 1.0 / Math.Tanh(drive);
            for (var i = 0; i < x.Length; i++) x[i] = (float)(Math.Tanh(x[i] * drive) * norm);
        }

        /// <summary>A double-precision RBJ biquad for offline filtering.</summary>
        public struct Filter
        {
            private double _b0, _b1, _b2, _a1, _a2, _z1, _z2;

            public static Filter LowPass(double sr, double hz, double q = 0.7071) => Make(sr, hz, q, 0);
            public static Filter HighPass(double sr, double hz, double q = 0.7071) => Make(sr, hz, q, 1);
            public static Filter BandPass(double sr, double hz, double q) => Make(sr, hz, q, 2);
            public static Filter Peak(double sr, double hz, double q, double gainDb) => Make(sr, hz, q, 3, gainDb);

            private static Filter Make(double sr, double hz, double q, int type, double gainDb = 0)
            {
                hz = Math.Max(5, Math.Min(hz, sr * 0.49));
                var w = 2 * Math.PI * hz / sr;
                double cs = Math.Cos(w), sn = Math.Sin(w), alpha = sn / (2 * q), a = Math.Pow(10, gainDb / 40);
                double b0, b1, b2, a0, a1, a2;
                switch (type)
                {
                    case 1: b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = b0; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break;
                    case 2: b0 = alpha; b1 = 0; b2 = -alpha; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break;
                    case 3: b0 = 1 + alpha * a; b1 = -2 * cs; b2 = 1 - alpha * a; a0 = 1 + alpha / a; a1 = -2 * cs; a2 = 1 - alpha / a; break;
                    default: b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = b0; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break;
                }
                return new Filter { _b0 = b0 / a0, _b1 = b1 / a0, _b2 = b2 / a0, _a1 = a1 / a0, _a2 = a2 / a0 };
            }

            public double Process(double x)
            {
                var y = _b0 * x + _z1;
                _z1 = _b1 * x - _a1 * y + _z2;
                _z2 = _b2 * x - _a2 * y;
                return y;
            }

            public void Apply(float[] x)
            {
                for (var i = 0; i < x.Length; i++) x[i] = (float)Process(x[i]);
            }

            public void Apply(double[] x)
            {
                for (var i = 0; i < x.Length; i++) x[i] = Process(x[i]);
            }
        }

        /// <summary>White noise buffer.</summary>
        public static float[] Noise(int length, Rng rng, double level = 1)
        {
            var o = new float[length];
            for (var i = 0; i < length; i++) o[i] = (float)(rng.Bipolar() * level);
            return o;
        }

        /// <summary>Exponential decay envelope multiply: x[i] *= exp(-i / (tau·sr)), starting at <paramref name="start"/>.</summary>
        public static void Decay(float[] x, double tau, int sampleRate, int start = 0)
        {
            var d = Math.Exp(-1.0 / (tau * sampleRate));
            var e = 1.0;
            for (var i = start; i < x.Length; i++) { x[i] *= (float)e; e *= d; }
        }

        /// <summary>Mixes <paramref name="src"/> × gain into <paramref name="dst"/> starting at an offset.</summary>
        public static void MixInto(float[] dst, float[] src, double gain = 1, int offset = 0)
        {
            for (var i = 0; i < src.Length && i + offset < dst.Length; i++)
                if (i + offset >= 0) dst[i + offset] += (float)(src[i] * gain);
        }

        /// <summary>Tiles a periodic buffer to a given length, starting at phase 0.</summary>
        public static float[] Tile(float[] period, int length)
        {
            var o = new float[length];
            for (var i = 0; i < length; i++) o[i] = period[i % period.Length];
            return o;
        }
    }
}
