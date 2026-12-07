using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;

namespace StefanWebb.Cadence.Tests.DX7
{
    /// <summary>Shared helpers for DX7 tests.</summary>
    public static class DX7TestHelpers
    {
        public const int Rate = 48000;

        /// <summary>Algorithm 32 with only OP1 audible: a pure sine at ratio 1.00.</summary>
        public static DX7Patch SinePatch()
        {
            var p = new DX7Patch { AlgorithmNumber = 32, Feedback = 0, Name = "SINE" };
            for (var i = 0; i < 6; i++)
            {
                var op = p.Operators[i];
                op.OutputLevel = i == 0 ? 99 : 0;
                op.Rates = new[] { 99, 99, 99, 99 };
                op.Levels = new[] { 99, 99, 99, 0 };
                op.FrequencyCoarse = 1;
                op.FrequencyFine = 0;
                op.Detune = 7;
            }
            p.PitchModSensitivity = 0;
            return p;
        }

        public static DX7Synthesizer CreateSynth(DX7Patch patch = null, int channel = 0)
        {
            var s = new DX7Synthesizer();
            s.Initialize(Rate);
            if (patch != null)
            {
                s.QueuePatch(channel, patch);
                Span<float> l = stackalloc float[16], r = stackalloc float[16];
                s.Render(l, r); // drain the queue
            }
            return s;
        }

        /// <summary>Plays one note and renders <paramref name="hold"/> seconds held plus <paramref name="tail"/> released.</summary>
        public static float[] PlayNote(DX7Synthesizer s, int note, int velocity, double hold, double tail = 0, int channel = 0)
        {
            s.ProcessMidiMessage(MidiMessage.NoteOn(channel, note, velocity));
            var (l1, _) = TestUtil.Render(s, hold);
            if (tail <= 0) return l1;
            s.ProcessMidiMessage(MidiMessage.NoteOff(channel, note));
            var (l2, _) = TestUtil.Render(s, tail);
            var all = new float[l1.Length + l2.Length];
            Array.Copy(l1, all, l1.Length);
            Array.Copy(l2, 0, all, l1.Length, l2.Length);
            return all;
        }

        /// <summary>Magnitude of the frequency component at <paramref name="hz"/> (Goertzel) over a segment.</summary>
        public static double Magnitude(float[] x, int start, int length, double hz, int rate = Rate)
        {
            var w = 2 * Math.PI * hz / rate;
            var coeff = 2 * Math.Cos(w);
            double s1 = 0, s2 = 0;
            for (var i = 0; i < length; i++)
            {
                // Hann window to limit leakage
                var win = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1));
                var s0 = x[start + i] * win + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            var power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
            return Math.Sqrt(Math.Max(0, power)) / length;
        }

        /// <summary>Energy in harmonics 2..<paramref name="maxHarmonic"/> relative to the fundamental.</summary>
        public static double HarmonicRatio(float[] x, int start, int length, double f0, int maxHarmonic = 12)
        {
            var fund = Magnitude(x, start, length, f0);
            double h = 0;
            for (var k = 2; k <= maxHarmonic; k++)
            {
                if (k * f0 > Rate / 2.0) break;
                var m = Magnitude(x, start, length, k * f0);
                h += m * m;
            }
            return Math.Sqrt(h) / Math.Max(1e-12, fund);
        }

        /// <summary>Magnitude spectrum (Hann window, radix-2 FFT) of <paramref name="n"/> samples (n a power of two).</summary>
        public static double[] Spectrum(float[] x, int start, int n)
        {
            var re = new double[n];
            var im = new double[n];
            for (var i = 0; i < n; i++)
            {
                var idx = start + i;
                re[i] = (idx < x.Length ? x[idx] : 0) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
            }
            for (int i = 1, j = 0; i < n; i++)
            {
                var bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (var len = 2; len <= n; len <<= 1)
            {
                var ang = -2 * Math.PI / len;
                for (var i = 0; i < n; i += len)
                for (var k = 0; k < len / 2; k++)
                {
                    double wr = Math.Cos(ang * k), wi = Math.Sin(ang * k);
                    int a = i + k, c = i + k + len / 2;
                    var tr = re[c] * wr - im[c] * wi;
                    var ti = re[c] * wi + im[c] * wr;
                    re[c] = re[a] - tr; im[c] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                }
            }
            var mag = new double[n / 2];
            for (var i = 0; i < n / 2; i++) mag[i] = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
            return mag;
        }

        /// <summary>Spectral centroid in Hz (power-weighted) of a 4096-sample segment.</summary>
        public static double Centroid(float[] x, int start, int rate = Rate)
        {
            const int n = 4096;
            var mag = Spectrum(x, start, n);
            double num = 0, den = 0;
            for (var i = 1; i < mag.Length; i++)
            {
                var p = mag[i] * mag[i];
                num += p * i * rate / (double)n;
                den += p;
            }
            return den > 0 ? num / den : 0;
        }

        /// <summary>RMS envelope in windows of <paramref name="window"/> samples.</summary>
        public static double[] RmsEnvelope(float[] x, int window)
        {
            var n = x.Length / window;
            var env = new double[n];
            for (var i = 0; i < n; i++) env[i] = TestUtil.Rms(x, i * window, window);
            return env;
        }

        /// <summary>A random but valid patch (for round-trip tests).</summary>
        public static DX7Patch RandomPatch(Random rnd)
        {
            var p = new DX7Patch();
            for (var i = 0; i < DX7Parameters.VoiceParameterCount; i++)
            {
                var max = DX7Parameters.MaxValue(i);
                var v = i >= DX7Parameters.Name ? rnd.Next(32, 127) : rnd.Next(0, max + 1);
                p.SetParameter(i, v);
            }
            return p;
        }
    }
}
