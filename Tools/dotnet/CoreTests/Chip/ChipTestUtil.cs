using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.Chip;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Tests.Chip
{
    /// <summary>Helpers for chip synth tests: spectra, single-instrument synths and scheduled MIDI rendering.</summary>
    public static class ChipTestUtil
    {
        public const int Rate = 48000;

        /// <summary>A synth holding exactly one melodic instrument (program 0 → instrument 0).</summary>
        public static ChipSynthesizer SingleInstrument(ChipInstrument inst, ChipOutputMode mode, int sampleRate = Rate)
        {
            var set = new ChipInstrumentSet { Name = "Test" };
            set.Instruments.Add(inst);
            var synth = new ChipSynthesizer(set)
            {
                OutputMode = mode,
                OutputFilter = ChipOutputFilter.None,
                NonLinearMixer = false,
                QuantizePitch = false,
            };
            synth.Initialize(sampleRate);
            return synth;
        }

        /// <summary>A constant-volume instrument with no macros.</summary>
        public static ChipInstrument Plain(ChipWaveform wave, ChipDuty duty = ChipDuty.Half)
        {
            return new ChipInstrument("Plain", wave) { Duty = duty, VolumeMacro = new ChipMacro(new[] { 15 }), ReleaseTicks = 1 };
        }

        /// <summary>Power spectrum (Hann window) of x[start..start+n), n a power of two.</summary>
        public static double[] PowerSpectrum(float[] x, int start, int n)
        {
            var re = new double[n];
            var im = new double[n];
            for (var i = 0; i < n; i++)
            {
                var w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
                re[i] = x[start + i] * w;
            }
            Fft(re, im);
            var p = new double[n / 2];
            for (var i = 0; i < p.Length; i++) p[i] = re[i] * re[i] + im[i] * im[i];
            return p;
        }

        /// <summary>Fraction of spectral energy NOT within ±tolerance bins of a harmonic of f0 (i.e. aliasing).</summary>
        public static double InharmonicFraction(double[] spectrum, double f0, int sampleRate, int fftSize, int toleranceBins = 4)
        {
            double total = 0, bad = 0;
            var binHz = (double)sampleRate / fftSize;
            for (var i = 1; i < spectrum.Length; i++)
            {
                var f = i * binHz;
                var h = Math.Round(f / f0);
                total += spectrum[i];
                if (Math.Abs(f - h * f0) > toleranceBins * binHz) bad += spectrum[i];
            }
            return bad / Math.Max(1e-30, total);
        }

        private static void Fft(double[] re, double[] im)
        {
            var n = re.Length;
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
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (var i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (var k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        var tr = re[b] * cr - im[b] * ci;
                        var ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        var ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }

        /// <summary>A timed MIDI event (seconds).</summary>
        public struct Event
        {
            public double Time;
            public MidiMessage Message;
            public Event(double time, MidiMessage message) { Time = time; Message = message; }
        }

        /// <summary>Renders a synth while delivering events at the right sample positions (sample-accurate).</summary>
        public static (float[] L, float[] R) RenderEvents(ISynthesizer synth, List<Event> events, double seconds)
        {
            events.Sort((a, b) => a.Time.CompareTo(b.Time));
            var frames = (int)(seconds * synth.SampleRate);
            var l = new float[frames];
            var r = new float[frames];
            var pos = 0;
            var e = 0;
            while (pos < frames)
            {
                while (e < events.Count && (int)(events[e].Time * synth.SampleRate) <= pos) synth.ProcessMidiMessage(events[e++].Message);
                var next = e < events.Count ? Math.Min(frames, (int)(events[e].Time * synth.SampleRate)) : frames;
                var n = Math.Min(512, Math.Max(1, next - pos));
                synth.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
                pos += n;
            }
            return (l, r);
        }
    }
}
