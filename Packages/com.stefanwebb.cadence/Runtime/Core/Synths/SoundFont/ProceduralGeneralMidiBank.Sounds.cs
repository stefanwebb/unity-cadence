// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using static StefanWebb.Cadence.Synths.SoundFont.SampleSynthesis;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    public static partial class ProceduralGeneralMidiBank
    {
        // =====================================================================================================
        // Spectral recipes (amplitude of harmonic n at frequency f)
        // =====================================================================================================

        private static double Saw(int n, double f) => 1.0 / n;
        private static double Square(int n, double f) => (n & 1) == 1 ? 1.0 / n : 0.0;

        private static double BowedString(int n, double f, double scale)
        {
            var body = 0.35 + Formant(f, 290 * scale, 120 * scale, 1.4) + Formant(f, 470 * scale, 160 * scale, 1.0)
                       + Formant(f, 1050 * scale, 350 * scale, 0.6) + Formant(f, 2600 * scale, 1000 * scale, 1.5)
                       + Formant(f, 4300 * scale, 1500 * scale, 0.6);
            return body / Math.Pow(n, 0.95) * LowPassMag(f, 7500 * Math.Sqrt(scale), 2);
        }

        private static double Brass(int n, double f, double cutoff, double formantHz, int order = 3)
        {
            return Math.Pow(n, -0.45) * LowPassMag(f, cutoff, order) * (1 + Formant(f, formantHz, formantHz * 0.9, 1.3));
        }

        private static double Vowel(double f, bool ooh)
        {
            if (ooh)
                return 0.02 + 0.5 * LowPassMag(f, 300, 2) + Formant(f, 320, 90, 1.0) + Formant(f, 820, 120, 0.35) + Formant(f, 2300, 220, 0.06) + Formant(f, 3000, 300, 0.04);
            return 0.02 + 0.45 * LowPassMag(f, 450, 2) + Formant(f, 760, 120, 1.0) + Formant(f, 1180, 140, 0.55) + Formant(f, 2650, 220, 0.3) + Formant(f, 3400, 300, 0.15);
        }

        private static double Reed(int n, double f, double slope, double formantHz, double cutoff) =>
            Math.Pow(n, -slope) * (1 + Formant(f, formantHz, formantHz * 0.8, 1.2)) * LowPassMag(f, cutoff, 2);

        /// <summary>Hammond-style drawbar registration (levels 0–8 for 16', 5⅓', 8', 4', 2⅔', 2', 1⅗', 1⅓', 1'), relative to the 16' pitch.</summary>
        private static double Drawbars(int halfHarmonic, int[] levels)
        {
            int[] footage = { 1, 3, 2, 4, 6, 8, 10, 12, 16 };
            var a = 0.0;
            for (var i = 0; i < 9; i++)
                if (footage[i] == halfHarmonic && levels[i] > 0) a += Math.Pow(10, (levels[i] - 8) * 3 / 20.0);
            return a;
        }

        // =====================================================================================================
        // Excitations for plucked strings
        // =====================================================================================================

        /// <summary>A pluck: triangle displacement peaking at <paramref name="position"/> of the string, plus noise, smoothed by <paramref name="brightness"/> (0 dark … 1 bright).</summary>
        private static Func<int, Rng, double[]> Excite(double position, double brightness, double noise)
        {
            return (p, rng) =>
            {
                var e = new double[p];
                var peak = Math.Max(1, (int)(position * p));
                for (var i = 0; i < p; i++)
                {
                    var tri = i < peak ? i / (double)peak : (p - i) / (double)(p - peak);
                    e[i] = tri + noise * rng.Bipolar();
                }
                // Smoothing passes: fewer passes = brighter.
                var passes = (int)Math.Round((1 - brightness) * 6);
                for (var k = 0; k < passes; k++)
                {
                    var prev = e[p - 1];
                    for (var i = 0; i < p; i++) { var cur = e[i]; e[i] = 0.5 * (cur + prev); prev = cur; }
                }
                var mean = 0.0;
                foreach (var v in e) mean += v;
                mean /= p;
                for (var i = 0; i < p; i++) e[i] -= mean;
                return e;
            };
        }

        private static Action<float[]> Peaks(int rate, params double[] hzQDb)
        {
            return x =>
            {
                for (var i = 0; i + 2 < hzQDb.Length; i += 3)
                {
                    var f = Filter.Peak(rate, hzQDb[i], hzQDb[i + 1], hzQDb[i + 2]);
                    f.Apply(x);
                }
            };
        }

        private static double Expo(int note, int refNote, double atRef, double semitonesPerHalving) =>
            atRef * Math.Pow(2, -(note - refNote) / semitonesPerHalving);

        /// <summary>Additive "bell" partials: triples of (ratio, amplitude, decay seconds).</summary>
        private static Func<double, List<Partial>> Bell(Rng rng, double decayScale, params double[] ratioAmpTau)
        {
            return f0 =>
            {
                var list = new List<Partial>();
                for (var i = 0; i + 2 < ratioAmpTau.Length; i += 3)
                    list.Add(new Partial(f0 * ratioAmpTau[i], ratioAmpTau[i + 1], ratioAmpTau[i + 2] * decayScale, 0.0015, rng.Next() * 6.283));
                return list;
            };
        }

        /// <summary>
        /// Adds a band-passed noise burst. <paramref name="maxSamples"/> bounds it (tapered to zero), so a
        /// transient added to a periodic sample never reaches the loop.
        /// </summary>
        private static void Click(float[] data, Rng rng, int rate, double level, double hz, double tau, double q = 1.0, int maxSamples = int.MaxValue)
        {
            var n = Math.Min(Math.Min(data.Length, maxSamples), (int)(tau * 8 * rate));
            var bp = Filter.BandPass(rate, hz, q);
            var d = Math.Exp(-1.0 / (tau * rate));
            var e = level;
            for (var i = 0; i < n; i++)
            {
                var taper = 0.5 + 0.5 * Math.Cos(Math.PI * i / n);
                data[i] += (float)(bp.Process(rng.Bipolar()) * e * 3 * taper);
                e *= d;
            }
        }

        // =====================================================================================================
        // Sample sets
        // =====================================================================================================

        private static SampleSet PianoSet(Context c) => c.Set("Piano", Roots(24, 36, 48, 60, 72, 84, 96), (note, rng) =>
        {
            var freeze = note <= 48 ? 0.45 : note <= 72 ? 0.32 : 0.22;
            return Additive(note, rng, f0 =>
            {
                var list = new List<Partial>();
                var b = Math.Max(0.00004, Math.Min(0.004, 0.00025 * Math.Pow(2, (note - 60) / 15.0)));
                var tau1 = Math.Max(0.35, Math.Min(4.5, Expo(note, 36, 3.4, 20)));
                for (var n = 1; n <= 72; n++)
                {
                    var fn = n * f0 * Math.Sqrt(1 + b * n * n);
                    if (fn > 9500) break;
                    var strike = Math.Abs(Math.Sin(Math.PI * n * 0.121)) * 0.8 + 0.2;
                    var amp = strike / Math.Pow(n, 0.75) * LowPassMag(fn, 2600 + 40 * note, 2);
                    var tau = tau1 / (1 + 0.07 * (n - 1) + fn / 5000.0);
                    var p = new Partial(fn, amp, tau * 0.45, 0.0012, rng.Next() * 6.283) { Decay2 = tau * 1.6, Mix2 = 0.35 };
                    list.Add(p);
                }
                return list;
            }, freeze, 8192, (data, f0) =>
            {
                // Hammer thump: a short low-passed noise burst.
                var lp = Filter.LowPass(SampleRate, Math.Min(4000, 6 * f0 + 300), 0.7);
                for (var i = 0; i < (int)(0.012 * SampleRate); i++)
                    data[i] += (float)(lp.Process(rng.Bipolar()) * 0.25 * Math.Exp(-i / (0.003 * SampleRate)) * Peak(data));
            });
        });

        private static SampleSet EpTineSet(Context c, bool dx) => c.Set(dx ? "EP DX" : "EP Tine", Roots(36, 48, 60, 72, 84, 96), (note, rng) =>
        {
            var f0 = NoteHz(note);
            var l = ChooseLoopLength(f0, SampleRate, 1, 4096);
            var bin = SampleRate / (double)l;
            var fq = Math.Max(1, Math.Round(f0 / bin)) * bin;
            var tineRatio = dx ? 14 : 7;
            var ft = Math.Round(fq * tineRatio / bin) * bin;
            var a = (int)(0.3 * SampleRate);
            var data = new float[a + l + 8];
            var tau = Expo(note, 48, dx ? 1.6 : 2.2, 24);
            for (var i = 0; i < data.Length; i++)
            {
                var t = Math.Min(i, a) / (double)SampleRate;
                var ph = 2 * Math.PI * fq * i / SampleRate;
                var index = dx ? 2.6 * Math.Exp(-t / 0.12) + 0.55 : 1.3 * Math.Exp(-t / 0.3) + 0.3;
                var y = Math.Sin(ph + index * Math.Sin(ph));
                if (!dx) y += 0.12 * Math.Sin(2 * ph) * Math.Exp(-t / 0.5); // a little 2nd-harmonic "bark"
                var tine = (dx ? 0.35 : 0.22) * Math.Exp(-t / (dx ? 0.05 : 0.025)) * Math.Sin(2 * Math.PI * ft * i / SampleRate);
                var amp = Math.Exp(-t / tau);
                data[i] = (float)(amp * y + tine);
            }
            FadeIn(data, 20);
            Normalize(data, 0.9f);
            RootAndCorrection(fq, out var root, out var corr);
            return new Gen { Data = data, Root = root, Correction = corr, LoopStart = a, LoopEnd = a + l };
        });

        private static SampleSet HarpsichordSet(Context c) => c.Set("Harpsichord", Roots(36, 48, 60, 72, 84), (note, rng) =>
            Pluck(note, rng, Excite(0.1, 0.95, 0.3), Expo(note, 48, 4.0, 24), 0.22, 0, Peaks(SampleRate, 2500, 1.0, 3, 6000, 0.8, 2)));

        private static SampleSet ClavinetSet(Context c) => c.Set("Clavinet", Roots(36, 48, 60, 72, 84), (note, rng) =>
            Pluck(note, rng, Excite(0.07, 1.0, 0.15), Expo(note, 48, 2.6, 24), 0.2, 0, x =>
            {
                var hp = Filter.HighPass(SampleRate, 250); hp.Apply(x);
                var pk = Filter.Peak(SampleRate, 1400, 1.2, 7); pk.Apply(x);
            }));

        private static SampleSet MalletSet(Context c, string name, int[] roots, double decayRef, double halving, double[] partials,
            double clickLevel = 0.1, double clickHz = 3000) => c.Set(name, roots, (note, rng) =>
            Additive(note, rng, Bell(rng, Expo(note, roots[roots.Length / 2], decayRef, halving), partials), 0.2, 4096,
                (data, f0) => Click(data, rng, SampleRate, clickLevel * Peak(data), Math.Min(9000, clickHz), 0.004, 0.8)));

        private static SampleSet DrawbarSet(Context c, string name, int[] levels, double drive, double click) => c.Set(name, Roots(36, 48, 60, 72, 84, 96), (note, rng) =>
            Periodic(note, rng, (s, f0) => AddHarmonicTone(s, f0 / 2, (n, f) => Drawbars(n, levels) * LowPassMag(f, 7000, 2), rng, granularity: 1) * 2,
                0.03, 2048, 2, (data, a, f) =>
                {
                    if (drive > 0)
                    {
                        Drive(data, drive);
                        // The filter settles within the attack segment, so the loop stays periodic.
                        var lp = Filter.LowPass(SampleRate, 6000, 0.7);
                        lp.Apply(data);
                    }
                    Click(data, rng, SampleRate, click * Peak(data), 2500, 0.003, 0.5, a);
                }, SampleRate, 0.004, 0.27));

        private static SampleSet PipeOrganSet(Context c) => c.Set("Pipe Organ", Roots(36, 48, 60, 72, 84, 96), (note, rng) =>
            Periodic(note, rng, (s, f0) =>
            {
                double Principal(double k) => k < 1 ? 0 : Math.Pow(k, -1.25);
                var fq = AddHarmonicTone(s, f0, (n, f) =>
                {
                    var w = Principal(n);
                    if (n % 2 == 0) w += 0.65 * Principal(n / 2.0);
                    if (n % 4 == 0) w += 0.4 * Principal(n / 4.0);
                    if (n % 3 == 0) w += 0.3 * Principal(n / 3.0);
                    if (n % 8 == 0) w += 0.25 * Principal(n / 8.0);
                    return w * LowPassMag(f, 6500, 2);
                }, rng);
                s.AddNoise(200, 6000, f => LowPassMag(f, 2000, 1), 0.012, rng);
                return fq;
            }, 0.06, 4096, 1, (data, a, f) => Click(data, rng, SampleRate, 0.12 * Peak(data), Math.Min(8000, f * 3), 0.02, 2, a), SampleRate, 0.05, 0.27));

        private static SampleSet ReedSet(Context c, string name, int[] roots, double slope, double formant, double cutoff, int voices, double detune, double breath) =>
            c.Set(name, roots, (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var fq = AddHarmonicTone(s, f0, (n, f) => Reed(n, f, slope, formant, cutoff), rng, voices, detune);
                if (breath > 0) s.AddNoise(300, 7000, f => Formant(f, formant, formant, 1) + 0.2, breath, rng);
                return fq;
            }, 0.03, voices > 1 || breath >= 0.02 ? 8192 : 4096, 1, null, SampleRate, 0.02, 0.26));

        private static SampleSet GuitarSet(Context c, string name, Func<int, Rng, double[]> excite, double t60, Action<float[]> post, bool loop = true) =>
            c.Set(name, Roots(40, 52, 64, 76), (note, rng) => Pluck(note, rng, excite, Expo(note, 40, t60, 30), 0.22, 0, post, loop, 0.5));

        private static SampleSet DriveGuitarSet(Context c, string name, double drive, double cutoff) => c.Set(name, Roots(40, 52, 64, 76), (note, rng) =>
            Pluck(note, rng, Excite(0.2, 0.7, 0.1), 8, 0.28, 0, x =>
            {
                for (var i = 0; i < x.Length; i++) x[i] *= 1.5f;
                Drive(x, drive);
                var hp = Filter.HighPass(SampleRate, 90); hp.Apply(x);
                var pk = Filter.Peak(SampleRate, 1100, 0.9, 4); pk.Apply(x);
                var lp1 = Filter.LowPass(SampleRate, cutoff, 0.8); lp1.Apply(x);
                var lp2 = Filter.LowPass(SampleRate, cutoff * 1.3, 0.6); lp2.Apply(x);
            }));

        private static SampleSet BassSet(Context c, string name, Func<int, Rng, double[]> excite, double t60, Action<float[]> post) =>
            c.Set(name, Roots(28, 40, 52), (note, rng) => Pluck(note, rng, excite, Expo(note, 28, t60, 30), 0.25, 0, post));

        private static SampleSet BowedSet(Context c, string name, int[] roots, double scale, int voices, double detune) =>
            c.Set(name, roots, (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var fq = AddHarmonicTone(s, f0, (n, f) => BowedString(n, f, scale), rng, voices, detune, 9000);
                s.AddNoise(1500, 9000, f => HighPassMag(f, 2500, 1), 0.01, rng);
                return fq;
            }, 0.05, voices > 1 ? 16384 : 4096, 1, (data, a, f) => Click(data, rng, SampleRate, 0.05 * Peak(data), 3000, 0.015, 0.7, a), SampleRate, 0.04, 0.26));

        private static SampleSet ChoirSet(Context c, string name, bool ooh, int voices, double detune, double slope) =>
            c.Set(name, Roots(48, 60, 72, 84), (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var fq = AddHarmonicTone(s, f0, (n, f) => Math.Pow(n, -slope) * Vowel(f, ooh), rng, voices, detune, 8000);
                s.AddNoise(300, 8000, f => Vowel(f, ooh), 0.015, rng);
                return fq;
            }, 0.06, voices > 3 ? 16384 : 8192, 1, null, SampleRate, 0.05, 0.26));

        private static SampleSet BrassSet(Context c, string name, int[] roots, double cutoff, double formant, int order, int voices, double detune) =>
            c.Set(name, roots, (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var fq = AddHarmonicTone(s, f0, (n, f) => Brass(n, f, cutoff, formant, order), rng, voices, detune, 9000);
                s.AddNoise(500, 6000, f => Formant(f, formant, formant, 1), 0.006, rng);
                return fq;
            }, 0.03, voices > 1 ? 8192 : 4096, 1, null, SampleRate, 0.02, 0.26));

        private static SampleSet WindSet(Context c, string name, int[] roots, Func<int, double, double> amp, double breath, Func<double, double> breathShape,
            double chiff) => c.Set(name, roots, (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var fq = AddHarmonicTone(s, f0, amp, rng, 1, 0, 9000);
                if (breath > 0) s.AddNoise(150, 9000, f => breathShape(f / fq), breath, rng);
                return fq;
            }, 0.06, breath > 0 ? 8192 : 2048, 1, (data, a, f) =>
            {
                if (chiff > 0) Click(data, rng, SampleRate, chiff * Peak(data), Math.Min(9000, f * 2.5), 0.012, 1.5, a);
            }, SampleRate, 0.03, 0.26));

        private static SampleSet SynthSet(Context c, string name, int[] roots, Func<int, double, double> amp, int voices, double detune, double maxHz = 9500) =>
            c.Set(name, roots, (note, rng) => Periodic(note, rng, (s, f0) => AddHarmonicTone(s, f0, amp, rng, voices, detune, maxHz),
                0.01, voices > 1 ? 16384 : 2048, 1, null, SampleRate, 0.004, 0.26));

        private static SampleSet InharmonicPadSet(Context c, string name, int[] roots, double[] ratioAmp, int voices, double detune) =>
            c.Set(name, roots, (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var baseBin = Math.Max(1, (int)Math.Round(f0 / s.BinHz));
                var fq = baseBin * s.BinHz;
                for (var v = 0; v < voices; v++)
                {
                    var det = voices == 1 ? 1.0 : Math.Pow(2, detune * (2.0 * v / (voices - 1) - 1) / 1200);
                    for (var i = 0; i + 1 < ratioAmp.Length; i += 2)
                    {
                        var hz = (i == 0 && v == 0) ? fq : fq * ratioAmp[i] * det;
                        if (hz < SampleRate * 0.45) s.AddPartial(hz, ratioAmp[i + 1] / Math.Sqrt(voices), rng.Next() * 6.283);
                    }
                }
                return fq;
            }, 0.02, voices > 1 ? 8192 : 4096, 1, null, SampleRate, 0.01, 0.26));

        // =====================================================================================================
        // Program table
        // =====================================================================================================

        /// <summary>
        /// Adds a key-tracked low-pass whose cutoff starts two octaves above <paramref name="hzAtMiddleC"/> and closes
        /// to it over <paramref name="seconds"/>: the frozen tail of a decaying sample then darkens naturally, as
        /// real strings and bars lose their upper partials first.
        /// </summary>
        private static Layer Darken(Layer l, double hzAtMiddleC, double seconds)
        {
            l.FilterHz = hzAtMiddleC;
            l.KeyTrack = 0.5;
            l.ModDecay = seconds;
            l.ModSustain = 0;
            l.ModToFilter = 2400;
            return l;
        }

        private static void BuildMelodic(Context c)
        {
            var piano = PianoSet(c);
            var epTine = EpTineSet(c, false);
            var epDx = EpTineSet(c, true);
            var harpsi = HarpsichordSet(c);
            var clav = ClavinetSet(c);

            // --- Piano 0–7 -------------------------------------------------------------------------------------
            Layer PianoLayer(double filterHz, double modToFilter) => new Layer
            {
                Set = piano, Decay = 20, SustainDb = -100, KeyToDecay = 60, Release = 0.45, FilterHz = filterHz, KeyTrack = 0.6,
                ModDecay = 3.5, ModSustain = 0, ModToFilter = modToFilter, Reverb = 0.22,
            };
            Program(c, 0, 0, GeneralMidi.ProgramNames[0], PianoLayer(2200, 2400));
            Program(c, 0, 1, GeneralMidi.ProgramNames[1], PianoLayer(4200, 1800));
            var eg = PianoLayer(3600, 1800); eg.Chorus = 0.25; eg.VolumeDb = -1.5;
            Program(c, 0, 2, GeneralMidi.ProgramNames[2], eg,
                new Layer { Set = epTine, Decay = 12, SustainDb = -100, KeyToDecay = 50, Release = 0.4, VolumeDb = -9, Chorus = 0.3, Reverb = 0.2 });
            var ht1 = PianoLayer(3400, 1800); ht1.Fine = -14; ht1.Pan = -0.25; ht1.VolumeDb = -3;
            var ht2 = PianoLayer(3400, 1800); ht2.Fine = 14; ht2.Pan = 0.25; ht2.VolumeDb = -3;
            Program(c, 0, 3, GeneralMidi.ProgramNames[3], ht1, ht2);
            Program(c, 0, 4, GeneralMidi.ProgramNames[4], new Layer
            {
                Set = epTine, Decay = 14, SustainDb = -100, KeyToDecay = 50, Release = 0.35, FilterHz = 5000, KeyTrack = 0.3,
                LfoHz = 4.5, LfoToVolumeDb = 1.2, Chorus = 0.2, Reverb = 0.2, VolumeDb = -4,
            });
            Program(c, 0, 5, GeneralMidi.ProgramNames[5], new Layer
            {
                Set = epDx, Decay = 12, SustainDb = -100, KeyToDecay = 50, Release = 0.4, Chorus = 0.5, Reverb = 0.25,
            });
            Program(c, 0, 6, GeneralMidi.ProgramNames[6],
                Darken(new Layer { Set = harpsi, Decay = 12, SustainDb = -100, KeyToDecay = 60, Release = 0.15, Reverb = 0.2 }, 5000, 2.5),
                Darken(new Layer { Set = harpsi, Coarse = 12, Decay = 9, SustainDb = -100, KeyToDecay = 60, Release = 0.12, VolumeDb = -9, Reverb = 0.2 }, 5000, 2.0));
            Program(c, 0, 7, GeneralMidi.ProgramNames[7], new Layer
            {
                Set = clav, Decay = 6, SustainDb = -100, KeyToDecay = 50, Release = 0.06, FilterHz = 3500, FilterQ = 4, KeyTrack = 0.4,
                ModDecay = 0.4, ModSustain = 0.3, ModToFilter = 2400, Reverb = 0.08,
            });

            // --- Chromatic percussion 8–15 ------------------------------------------------------------------------
            var celesta = MalletSet(c, "Celesta", Roots(60, 72, 84, 96), 1.2, 24, new[] { 1, 1, 1.0, 3, 0.06, 0.4, 4, 0.18, 0.3, 10, 0.05, 0.08 }, 0.06);
            var glock = MalletSet(c, "Glockenspiel", Roots(72, 84, 96, 108), 1.6, 24, new[] { 1, 1, 1.0, 2.71, 0.35, 0.25, 5.15, 0.2, 0.12, 8.43, 0.1, 0.06 }, 0.15, 6000);
            var musicBox = MalletSet(c, "Music Box", Roots(60, 72, 84, 96), 1.0, 24, new[] { 1, 1, 1.0, 2, 0.12, 0.5, 6.27, 0.3, 0.12, 17.55, 0.08, 0.04 }, 0.08, 5000);
            var vibes = MalletSet(c, "Vibraphone", Roots(53, 65, 77, 89), 3.2, 24, new[] { 1, 1, 1.0, 4, 0.25, 0.2, 10, 0.07, 0.05 }, 0.05, 2000);
            var marimba = MalletSet(c, "Marimba", Roots(45, 57, 69, 81, 93), 0.8, 18, new[] { 1, 1, 1.0, 3.93, 0.28, 0.16, 9.2, 0.1, 0.06 }, 0.15, 1500);
            var xylo = MalletSet(c, "Xylophone", Roots(65, 77, 89, 101), 0.45, 18, new[] { 1, 1, 1.0, 3, 0.5, 0.3, 6, 0.22, 0.12 }, 0.2, 3500);
            var tubular = MalletSet(c, "Tubular Bells", Roots(60, 72, 84), 4.0, 30, new[] { 1, 1, 1.0, 2, 0.45, 0.8, 2.76, 0.5, 0.55, 5.4, 0.3, 0.3, 8.9, 0.16, 0.15, 13.3, 0.08, 0.08 }, 0.08, 4000);
            var dulcimer = c.Set("Dulcimer", Roots(48, 60, 72, 84), (note, rng) =>
                Pluck(note, rng, Excite(0.1, 0.85, 0.12), Expo(note, 48, 3.5, 24), 0.22, 0, Peaks(SampleRate, 2600, 1.0, 5)));

            Layer Mallet(SampleSet set, double decay, double release, double reverb = 0.25) => Darken(new Layer
            {
                Set = set, Decay = decay, SustainDb = -100, KeyToDecay = 40, Release = release, Reverb = reverb,
            }, 4500, Math.Max(1.0, decay * 0.2));
            var celestaL = Mallet(celesta, 10, 0.5); celestaL.VolumeDb = -4;
            Program(c, 0, 8, GeneralMidi.ProgramNames[8], celestaL);
            var glockL = Mallet(glock, 14, 0.8); glockL.VolumeDb = -4;
            Program(c, 0, 9, GeneralMidi.ProgramNames[9], glockL);
            var musicBoxL = Mallet(musicBox, 9, 0.6, 0.3); musicBoxL.VolumeDb = -3;
            Program(c, 0, 10, GeneralMidi.ProgramNames[10], musicBoxL);
            var vib = Mallet(vibes, 30, 0.6); vib.LfoHz = 5.5; vib.LfoToVolumeDb = 2.5; vib.VolumeDb = -5;
            Program(c, 0, 11, GeneralMidi.ProgramNames[11], vib);
            Program(c, 0, 12, GeneralMidi.ProgramNames[12], Mallet(marimba, 6, 0.3, 0.2));
            Program(c, 0, 13, GeneralMidi.ProgramNames[13], Mallet(xylo, 4, 0.25, 0.2));
            var tubularL = Mallet(tubular, 40, 1.5, 0.3); tubularL.VolumeDb = -4;
            Program(c, 0, 14, GeneralMidi.ProgramNames[14], tubularL);
            Program(c, 0, 15, GeneralMidi.ProgramNames[15],
                Darken(new Layer { Set = dulcimer, Decay = 14, SustainDb = -100, KeyToDecay = 40, Release = 0.6, Fine = -5, Pan = -0.15, VolumeDb = -3, Reverb = 0.2 }, 4000, 2.5),
                Darken(new Layer { Set = dulcimer, Decay = 14, SustainDb = -100, KeyToDecay = 40, Release = 0.6, Fine = 5, Pan = 0.15, VolumeDb = -3, Reverb = 0.2 }, 4000, 2.5));

            // --- Organ 16–23 --------------------------------------------------------------------------------------
            var drawbar = DrawbarSet(c, "Drawbar Organ", new[] { 3, 0, 8, 6, 4, 5, 0, 2, 3 }, 0, 0.12);
            var rockOrgan = DrawbarSet(c, "Rock Organ", new[] { 2, 4, 8, 8, 6, 6, 3, 4, 6 }, 2.2, 0.15);
            var pipeOrgan = PipeOrganSet(c);
            var sine = SynthSet(c, "Sine", Roots(36, 48, 60, 72, 84, 96), (n, f) => n == 1 ? 1 : 0, 1, 0);
            var reedOrgan = ReedSet(c, "Reed Organ", Roots(36, 48, 60, 72, 84), 1.1, 1000, 4500, 1, 0, 0.01);
            var accordion = ReedSet(c, "Accordion", Roots(48, 60, 72, 84), 0.6, 1600, 6000, 3, 13, 0.0);
            var harmonica = ReedSet(c, "Harmonica", Roots(60, 72, 84), 0.8, 1300, 5000, 1, 0, 0.05);

            Layer Organ(SampleSet set, double release = 0.08) => new Layer { Set = set, Attack = 0.006, Release = release, Reverb = 0.2 };
            Program(c, 0, 16, GeneralMidi.ProgramNames[16], Organ(drawbar));
            Program(c, 0, 17, GeneralMidi.ProgramNames[17], Organ(drawbar),
                new Layer { Set = sine, Coarse = 19, Fine = 2, Decay = 3.5, SustainDb = -100, Release = 0.05, VolumeDb = -3, Reverb = 0.2 });
            var rock = Organ(rockOrgan); rock.LfoHz = 6.2; rock.LfoToPitch = 6; rock.LfoToVolumeDb = 1.5; rock.Chorus = 0.3;
            Program(c, 0, 18, GeneralMidi.ProgramNames[18], rock);
            var church = Organ(pipeOrgan, 0.5); church.Attack = 0.06; church.Reverb = 0.55;
            Program(c, 0, 19, GeneralMidi.ProgramNames[19], church);
            var reedO = Organ(reedOrgan, 0.15); reedO.Attack = 0.05; reedO.FilterHz = 3500;
            Program(c, 0, 20, GeneralMidi.ProgramNames[20], reedO);
            var acc = Organ(accordion, 0.12); acc.Attack = 0.03;
            Program(c, 0, 21, GeneralMidi.ProgramNames[21], acc);
            Program(c, 0, 22, GeneralMidi.ProgramNames[22], new Layer
            {
                Set = harmonica, Attack = 0.04, Release = 0.12, VibDelay = 0.4, VibHz = 5.2, VibCents = 12, Reverb = 0.15,
                FilterHz = 2500, ModAttack = 0.08, ModDecay = 0.4, ModSustain = 0.6, ModToFilter = 1800,
            });
            Program(c, 0, 23, GeneralMidi.ProgramNames[23],
                new Layer { Set = harmonica, Attack = 0.03, Release = 0.12, Fine = -8, Pan = -0.2, VolumeDb = -3, FilterHz = 3000, Reverb = 0.18 },
                new Layer { Set = harmonica, Attack = 0.03, Release = 0.12, Fine = 8, Pan = 0.2, VolumeDb = -3, FilterHz = 3000, Reverb = 0.18 });

            // --- Guitar 24–31 -------------------------------------------------------------------------------------
            var nylon = GuitarSet(c, "Nylon Guitar", Excite(0.25, 0.35, 0.04), 3.6, Peaks(SampleRate, 110, 1.4, 5, 220, 1.5, 3, 420, 1.5, 2, 5500, 0.7, -6));
            var steel = GuitarSet(c, "Steel Guitar", Excite(0.17, 0.8, 0.15), 5.0, Peaks(SampleRate, 120, 1.4, 3, 240, 1.5, 2, 3200, 1.0, 2));
            var clean = GuitarSet(c, "Clean Guitar", Excite(0.2, 0.6, 0.05), 5.5, x =>
            {
                var lp = Filter.LowPass(SampleRate, 5000, 0.7); lp.Apply(x);
                var pk = Filter.Peak(SampleRate, 2200, 1.5, 3); pk.Apply(x);
            });
            var muted = GuitarSet(c, "Muted Guitar", Excite(0.15, 0.45, 0.05), 1.0, Peaks(SampleRate, 150, 1.0, 4), false);
            var overdrive = DriveGuitarSet(c, "Overdrive Guitar", 4, 4800);
            var distortion = DriveGuitarSet(c, "Distortion Guitar", 14, 3600);
            var gtrHarm = MalletSet(c, "Guitar Harmonics", Roots(52, 64, 76, 88), 2.5, 30, new[] { 1, 1, 1.0, 2, 0.08, 0.3, 3, 0.03, 0.15 }, 0.03, 2000);

            Layer Guitar(SampleSet set, double decay, double release, double reverb = 0.18) => Darken(new Layer
            {
                Set = set, Decay = decay, SustainDb = -100, KeyToDecay = 40, Release = release, Reverb = reverb,
            }, 3000, 2.5);
            Program(c, 0, 24, GeneralMidi.ProgramNames[24], Guitar(nylon, 9, 0.35));
            Program(c, 0, 25, GeneralMidi.ProgramNames[25], Guitar(steel, 11, 0.35));
            var jazz = Guitar(clean, 9, 0.25); jazz.FilterHz = 1800; jazz.KeyTrack = 0.4;
            Program(c, 0, 26, GeneralMidi.ProgramNames[26], jazz);
            var cleanL = Guitar(clean, 11, 0.3); cleanL.Chorus = 0.35;
            Program(c, 0, 27, GeneralMidi.ProgramNames[27], cleanL);
            Program(c, 0, 28, GeneralMidi.ProgramNames[28], Guitar(muted, 3, 0.1, 0.1));
            var od = new Layer { Set = overdrive, Decay = 10, SustainDb = -18, Release = 0.2, Reverb = 0.15, Chorus = 0.1, VolumeDb = -3 };
            Program(c, 0, 29, GeneralMidi.ProgramNames[29], od);
            var dist = new Layer { Set = distortion, Decay = 12, SustainDb = -12, Release = 0.2, Reverb = 0.15, VolumeDb = -4 };
            Program(c, 0, 30, GeneralMidi.ProgramNames[30], dist);
            var harmL = Guitar(gtrHarm, 12, 0.8, 0.3); harmL.VolumeDb = -6;
            Program(c, 0, 31, GeneralMidi.ProgramNames[31], harmL);

            // --- Bass 32–39 ---------------------------------------------------------------------------------------
            var acBass = BassSet(c, "Acoustic Bass", Excite(0.3, 0.15, 0.02), 2.8, Peaks(SampleRate, 90, 1.2, 6, 180, 1.5, 3, 1800, 0.7, -8));
            var fingerBass = BassSet(c, "Finger Bass", Excite(0.2, 0.35, 0.02), 6, Peaks(SampleRate, 80, 1.0, 3, 2500, 0.7, -6));
            var pickBass = BassSet(c, "Pick Bass", Excite(0.12, 0.65, 0.1), 5, Peaks(SampleRate, 900, 1.0, 3));
            var slapBass = BassSet(c, "Slap Bass", Excite(0.06, 0.95, 0.3), 3.6, Peaks(SampleRate, 2500, 1.0, 6, 500, 1.0, -4));
            var saw = SynthSet(c, "Saw", Roots(24, 36, 48, 60, 72, 84, 96), Saw, 1, 0);
            var square = SynthSet(c, "Square", Roots(24, 36, 48, 60, 72, 84, 96), Square, 1, 0);

            Layer Bass(SampleSet set, double decay, double release, double filterHz = 0) => Darken(new Layer
            {
                Set = set, Decay = decay, SustainDb = -100, KeyToDecay = 30, Release = release, Reverb = 0.06,
            }, filterHz > 0 ? filterHz : 1600, 1.5);
            Program(c, 0, 32, GeneralMidi.ProgramNames[32], Bass(acBass, 6, 0.2));
            Program(c, 0, 33, GeneralMidi.ProgramNames[33], Bass(fingerBass, 10, 0.12));
            Program(c, 0, 34, GeneralMidi.ProgramNames[34], Bass(pickBass, 9, 0.1));
            var fretless = Bass(fingerBass, 12, 0.2, 1200); fretless.Attack = 0.02; fretless.VibDelay = 0.5; fretless.VibCents = 8; fretless.VibHz = 5;
            Program(c, 0, 35, GeneralMidi.ProgramNames[35], fretless);
            Program(c, 0, 36, GeneralMidi.ProgramNames[36], Bass(slapBass, 6, 0.1));
            var slap2 = Bass(slapBass, 5, 0.1, 2500); slap2.FilterQ = 6; slap2.ModDecay = 0.25; slap2.ModSustain = 0.2; slap2.ModToFilter = 1800;
            Program(c, 0, 37, GeneralMidi.ProgramNames[37], slap2);
            Program(c, 0, 38, GeneralMidi.ProgramNames[38], new Layer
            {
                Set = saw, Release = 0.08, FilterHz = 650, FilterQ = 12, KeyTrack = 0.5, ModDecay = 0.35, ModSustain = 0.25, ModToFilter = 3600,
                Decay = 4, SustainDb = -8, VolumeDb = -2, Reverb = 0.05,
            });
            Program(c, 0, 39, GeneralMidi.ProgramNames[39], new Layer
            {
                Set = square, Release = 0.06, FilterHz = 900, FilterQ = 8, KeyTrack = 0.5, ModDecay = 0.2, ModSustain = 0.3, ModToFilter = 3000,
                Decay = 2.5, SustainDb = -10, VolumeDb = -2, Reverb = 0.05,
            });

            // --- Strings 40–47 ------------------------------------------------------------------------------------
            var violin = BowedSet(c, "Violin", Roots(55, 67, 79, 91), 1.0, 1, 0);
            var viola = BowedSet(c, "Viola", Roots(48, 60, 72, 84), 0.82, 1, 0);
            var cello = BowedSet(c, "Cello", Roots(36, 48, 60, 72), 0.6, 1, 0);
            var contrabass = BowedSet(c, "Contrabass", Roots(28, 40, 52), 0.45, 1, 0);
            var ensemble = BowedSet(c, "String Ensemble", Roots(36, 48, 60, 72, 84), 0.8, 6, 11);
            var pizz = c.Set("Pizzicato", Roots(36, 48, 60, 72, 84), (note, rng) =>
                Pluck(note, rng, Excite(0.3, 0.3, 0.05), Expo(note, 48, 0.9, 24), 0.3, 0, Peaks(SampleRate, 300, 1.5, 5, 500, 1.5, 3, 2800, 1.2, 3), false, 0.5));
            var harp = c.Set("Harp", Roots(24, 36, 48, 60, 72, 84), (note, rng) =>
                Pluck(note, rng, Excite(0.3, 0.55, 0.06), Expo(note, 36, 6, 24), 0.25, 0, Peaks(SampleRate, 200, 1.0, 3, 6000, 0.7, -4)));
            var timpani = c.Set("Timpani", Roots(36, 48, 60), (note, rng) =>
                Additive(note, rng, Bell(rng, 1.0, 0.62, 0.35, 0.12, 1, 1, 1.8, 1.5, 0.45, 1.0, 1.98, 0.3, 0.8, 2.44, 0.15, 0.6, 2.9, 0.08, 0.45),
                    0.4, 4096, (data, f0) =>
                    {
                        var lp = Filter.LowPass(SampleRate, 400, 0.7);
                        var pk = Peak(data);
                        for (var i = 0; i < (int)(0.08 * SampleRate); i++)
                            data[i] += (float)(lp.Process(rng.Bipolar()) * 1.2 * pk * Math.Exp(-i / (0.02 * SampleRate)));
                    }));

            Layer Solo(SampleSet set, double attack, double vib) => new Layer
            {
                Set = set, Attack = attack, Release = 0.25, VibDelay = 0.25, VibHz = 5.6, VibCents = vib, Reverb = 0.3,
                FilterHz = 2500, ModAttack = attack * 1.5, ModDecay = 0.6, ModSustain = 0.7, ModToFilter = 2000,
            };
            Program(c, 0, 40, GeneralMidi.ProgramNames[40], Solo(violin, 0.06, 14));
            Program(c, 0, 41, GeneralMidi.ProgramNames[41], Solo(viola, 0.07, 12));
            Program(c, 0, 42, GeneralMidi.ProgramNames[42], Solo(cello, 0.08, 11));
            Program(c, 0, 43, GeneralMidi.ProgramNames[43], Solo(contrabass, 0.09, 8));
            Program(c, 0, 44, GeneralMidi.ProgramNames[44], new Layer
            {
                Set = ensemble, Attack = 0.05, Release = 0.3, LfoHz = 7.5, LfoToVolumeDb = 6, Reverb = 0.35, FilterHz = 6000,
            });
            Program(c, 0, 45, GeneralMidi.ProgramNames[45], new Layer
            {
                Set = pizz, Decay = 3, SustainDb = -100, KeyToDecay = 40, Release = 0.15, Reverb = 0.35,
            });
            Program(c, 0, 46, GeneralMidi.ProgramNames[46], Darken(new Layer
            {
                Set = harp, Decay = 16, SustainDb = -100, KeyToDecay = 50, Release = 1.2, Reverb = 0.35,
            }, 3500, 3.0));
            Program(c, 0, 47, GeneralMidi.ProgramNames[47], new Layer
            {
                Set = timpani, Decay = 14, SustainDb = -100, KeyToDecay = 40, Release = 1.2, Reverb = 0.35, FilterHz = 1600,
                ModDecay = 1.5, ModSustain = 0, ModToFilter = 2400,
            });

            // --- Ensemble 48–55 -----------------------------------------------------------------------------------
            var supersaw = SynthSet(c, "Supersaw", Roots(36, 48, 60, 72, 84), Saw, 7, 16, 9000);
            var choirAah = ChoirSet(c, "Choir Aah", false, 5, 10, 1.2);
            var choirOoh = ChoirSet(c, "Voice Ooh", true, 3, 7, 1.4);
            var synthVox = ChoirSet(c, "Synth Voice", false, 2, 5, 0.8);
            var orchHit = c.Set("Orchestra Hit", Roots(52, 67), (note, rng) =>
            {
                var len = (int)(0.7 * SampleRate);
                var data = new float[len];
                foreach (var interval in new[] { 0, 7, 12, 16, 19 })
                {
                    var s = new Spectrum(8192, SampleRate);
                    AddHarmonicTone(s, NoteHz(note + interval), (n, f) => Brass(n, f, 3500, 1000) + 0.6 * BowedString(n, f, 0.8), rng, 3, 10, 9000);
                    var tone = Tile(s.Synthesize(), len);
                    MixInto(data, tone, interval == 0 ? 1.0 : 0.7);
                }
                var noise = Noise(len, rng);
                var lp = Filter.LowPass(SampleRate, 3000, 0.7); lp.Apply(noise);
                Decay(noise, 0.05, SampleRate);
                MixInto(data, noise, 0.6 * Peak(data));
                for (var i = 0; i < len; i++)
                {
                    var t = i / (double)SampleRate;
                    data[i] *= (float)(Math.Min(1, t / 0.004) * (0.75 * Math.Exp(-t / 0.18) + 0.25 * Math.Exp(-t / 0.5)));
                }
                FadeOut(data, len / 5);
                return OneShot(data, SampleRate, note);
            });

            Program(c, 0, 48, GeneralMidi.ProgramNames[48], new Layer
            {
                Set = ensemble, Attack = 0.12, Release = 0.45, VibDelay = 0.3, VibHz = 5.3, VibCents = 6, Reverb = 0.4, FilterHz = 7000,
            });
            Program(c, 0, 49, GeneralMidi.ProgramNames[49], new Layer
            {
                Set = ensemble, Attack = 0.45, Release = 0.7, Reverb = 0.45, FilterHz = 3800, VibDelay = 0.5, VibCents = 5,
            });
            Program(c, 0, 50, GeneralMidi.ProgramNames[50], new Layer
            {
                Set = supersaw, Attack = 0.08, Release = 0.5, FilterHz = 3200, KeyTrack = 0.3, Chorus = 0.4, Reverb = 0.35, VolumeDb = -2,
            });
            Program(c, 0, 51, GeneralMidi.ProgramNames[51], new Layer
            {
                Set = supersaw, Attack = 0.35, Release = 0.8, FilterHz = 1800, FilterQ = 6, LfoHz = 0.3, LfoToFilter = 900, Chorus = 0.5, Reverb = 0.4, VolumeDb = -2,
            });
            Program(c, 0, 52, GeneralMidi.ProgramNames[52], new Layer
            {
                Set = choirAah, Attack = 0.2, Release = 0.5, VibDelay = 0.3, VibHz = 5, VibCents = 8, Reverb = 0.5, Chorus = 0.2,
            });
            Program(c, 0, 53, GeneralMidi.ProgramNames[53], new Layer
            {
                Set = choirOoh, Attack = 0.15, Release = 0.45, VibDelay = 0.3, VibHz = 5, VibCents = 7, Reverb = 0.45,
            });
            Program(c, 0, 54, GeneralMidi.ProgramNames[54], new Layer
            {
                Set = synthVox, Attack = 0.08, Release = 0.5, VibDelay = 0.2, VibHz = 5.5, VibCents = 12, Chorus = 0.4, Reverb = 0.4, FilterHz = 4000,
            });
            Program(c, 0, 55, GeneralMidi.ProgramNames[55], new Layer { Set = orchHit, Release = 0.3, Reverb = 0.35 });

            // --- Brass 56–63 --------------------------------------------------------------------------------------
            var trumpet = BrassSet(c, "Trumpet", Roots(58, 70, 82), 3800, 1300, 3, 1, 0);
            var trombone = BrassSet(c, "Trombone", Roots(40, 52, 64), 2200, 550, 3, 1, 0);
            var tuba = BrassSet(c, "Tuba", Roots(28, 40, 52), 1000, 260, 3, 1, 0);
            var horn = BrassSet(c, "French Horn", Roots(41, 53, 65), 1300, 420, 4, 1, 0);
            var brassSection = BrassSet(c, "Brass Section", Roots(36, 48, 60, 72, 84), 3000, 900, 3, 4, 9);
            var mutedTpt = c.Set("Muted Trumpet", Roots(58, 70, 82), (note, rng) => Periodic(note, rng, (s, f0) =>
                AddHarmonicTone(s, f0, (n, f) => (n == 1 ? 3.0 : 1.0) * Math.Pow(n, -0.3) * (Formant(f, 1800, 700, 2.5) + 0.06) * LowPassMag(f, 5000, 4) * HighPassMag(f, 650, 2), rng, 1, 0, 9000),
                0.03, 4096, 1, null, SampleRate, 0.02, 0.26));

            Layer BrassL(SampleSet set, double attack, double filterHz, double modToFilter, double vib) => new Layer
            {
                Set = set, Attack = attack, Release = 0.18, FilterHz = filterHz, KeyTrack = 0.4, ModAttack = attack * 2.2, ModDecay = 0.5,
                ModSustain = 0.55, ModToFilter = modToFilter, VibDelay = 0.4, VibHz = 5.2, VibCents = vib, Reverb = 0.25,
            };
            Program(c, 0, 56, GeneralMidi.ProgramNames[56], BrassL(trumpet, 0.02, 1500, 3000, 10));
            Program(c, 0, 57, GeneralMidi.ProgramNames[57], BrassL(trombone, 0.03, 800, 2800, 6));
            Program(c, 0, 58, GeneralMidi.ProgramNames[58], BrassL(tuba, 0.035, 450, 2400, 4));
            var mtp = BrassL(mutedTpt, 0.02, 2500, 1200, 8); mtp.VolumeDb = -2;
            Program(c, 0, 59, GeneralMidi.ProgramNames[59], mtp);
            var hornL = BrassL(horn, 0.06, 700, 1800, 5); hornL.Reverb = 0.4;
            Program(c, 0, 60, GeneralMidi.ProgramNames[60], hornL);
            var section = BrassL(brassSection, 0.03, 1100, 3000, 5); section.Reverb = 0.3;
            Program(c, 0, 61, GeneralMidi.ProgramNames[61], section);
            Program(c, 0, 62, GeneralMidi.ProgramNames[62], new Layer
            {
                Set = supersaw, Attack = 0.01, Release = 0.25, FilterHz = 500, FilterQ = 5, KeyTrack = 0.5, ModAttack = 0.05, ModDecay = 0.6,
                ModSustain = 0.45, ModToFilter = 3600, Reverb = 0.25, VolumeDb = -2,
            });
            Program(c, 0, 63, GeneralMidi.ProgramNames[63], new Layer
            {
                Set = saw, Attack = 0.04, Release = 0.3, FilterHz = 600, FilterQ = 8, KeyTrack = 0.5, ModAttack = 0.2, ModDecay = 1.0,
                ModSustain = 0.5, ModToFilter = 3000, Chorus = 0.5, Reverb = 0.3, VolumeDb = -2,
            });

            // --- Reed 64–71 ---------------------------------------------------------------------------------------
            var saxHigh = ReedSet(c, "Alto Sax", Roots(56, 68, 80), 0.85, 650, 5500, 1, 0, 0.03);
            var saxLow = ReedSet(c, "Tenor Sax", Roots(38, 50, 62), 0.85, 450, 4500, 1, 0, 0.03);
            var oboe = c.Set("Oboe", Roots(60, 72, 84), (note, rng) => Periodic(note, rng, (s, f0) =>
                AddHarmonicTone(s, f0, (n, f) => (n == 1 ? 0.35 : 1.0) * Math.Pow(n, -0.5) * (Formant(f, 1100, 500, 3) + Formant(f, 2800, 900, 1.5) + 0.2) * LowPassMag(f, 5000, 3), rng, 1, 0, 9000),
                0.03, 4096, 1, null, SampleRate, 0.02, 0.26));
            var bassoon = c.Set("Bassoon", Roots(36, 48, 60), (note, rng) => Periodic(note, rng, (s, f0) =>
                AddHarmonicTone(s, f0, (n, f) => Math.Pow(n, -0.6) * (Formant(f, 480, 300, 3) + Formant(f, 1150, 500, 1.4) + 0.15) * LowPassMag(f, 3500, 3), rng, 1, 0, 9000),
                0.03, 4096, 1, null, SampleRate, 0.02, 0.26));
            var clarinet = c.Set("Clarinet", Roots(52, 64, 76, 88), (note, rng) => Periodic(note, rng, (s, f0) =>
            {
                var fq = AddHarmonicTone(s, f0, (n, f) => (f < 1500 ? ((n & 1) == 1 ? 1.0 : 0.07) : 0.45) / n * LowPassMag(f, 4500, 2), rng, 1, 0, 9000);
                s.AddNoise(400, 6000, f => 1, 0.008, rng);
                return fq;
            }, 0.03, 4096, 1, null, SampleRate, 0.02, 0.26));

            Layer ReedL(SampleSet set, double attack, double filterHz, double vib, int coarse = 0) => new Layer
            {
                Set = set, Attack = attack, Release = 0.15, FilterHz = filterHz, KeyTrack = 0.3, ModAttack = attack * 2, ModDecay = 0.4,
                ModSustain = 0.7, ModToFilter = 1500, VibDelay = 0.35, VibHz = 5.3, VibCents = vib, Reverb = 0.25, Coarse = coarse,
            };
            Program(c, 0, 64, GeneralMidi.ProgramNames[64], ReedL(saxHigh, 0.02, 3500, 12));
            Program(c, 0, 65, GeneralMidi.ProgramNames[65], ReedL(saxHigh, 0.025, 2600, 10));
            Program(c, 0, 66, GeneralMidi.ProgramNames[66], ReedL(saxLow, 0.025, 2200, 10));
            Program(c, 0, 67, GeneralMidi.ProgramNames[67], ReedL(saxLow, 0.03, 1500, 8));
            Program(c, 0, 68, GeneralMidi.ProgramNames[68], ReedL(oboe, 0.03, 4000, 9));
            Program(c, 0, 69, GeneralMidi.ProgramNames[69], ReedL(oboe, 0.035, 2000, 8));
            Program(c, 0, 70, GeneralMidi.ProgramNames[70], ReedL(bassoon, 0.03, 2500, 6));
            Program(c, 0, 71, GeneralMidi.ProgramNames[71], ReedL(clarinet, 0.03, 3500, 5));

            // --- Pipe 72–79 ---------------------------------------------------------------------------------------
            var flute = WindSet(c, "Flute", Roots(60, 72, 84, 96), (n, f) => n == 1 ? 1 : n == 2 ? 0.3 : n == 3 ? 0.12 : n == 4 ? 0.05 : 0.08 / (n * n),
                0.05, h => HighPassMag(h * 261, 1200, 1) * (0.4 + 0.6 * LowPassMag(h * 261, 7000, 1)), 0.25);
            var breathy = WindSet(c, "Breathy Pipe", Roots(48, 60, 72, 84), (n, f) => n == 1 ? 1 : n == 2 ? 0.1 : n == 3 ? 0.04 : 0,
                0.3, h => 0.25 + 1.0 / (1 + 40 * Math.Pow(h - Math.Round(h), 2)) / Math.Max(1, Math.Round(h)), 0.5);
            var ocarina = SynthSet(c, "Ocarina", Roots(60, 72, 84), (n, f) => n == 1 ? 1 : n == 2 ? 0.04 : n == 3 ? 0.08 : 0, 1, 0);

            Layer Pipe(SampleSet set, double attack, double vib, double filterHz = 0) => new Layer
            {
                Set = set, Attack = attack, Release = 0.15, VibDelay = 0.3, VibHz = 5, VibCents = vib, Reverb = 0.3, FilterHz = filterHz,
            };
            Program(c, 0, 72, GeneralMidi.ProgramNames[72], Pipe(flute, 0.03, 8));
            Program(c, 0, 73, GeneralMidi.ProgramNames[73], Pipe(flute, 0.05, 10));
            Program(c, 0, 74, GeneralMidi.ProgramNames[74], Pipe(flute, 0.03, 3, 2200));
            Program(c, 0, 75, GeneralMidi.ProgramNames[75], Pipe(breathy, 0.04, 6));
            var bottle = Pipe(breathy, 0.12, 0, 1500); bottle.Coarse = 0;
            Program(c, 0, 76, GeneralMidi.ProgramNames[76], bottle);
            var shaku = Pipe(breathy, 0.08, 16, 3000); shaku.VibHz = 4.5; shaku.VibDelay = 0.5;
            Program(c, 0, 77, GeneralMidi.ProgramNames[77], shaku);
            Program(c, 0, 78, GeneralMidi.ProgramNames[78], Pipe(sine, 0.02, 15));
            Program(c, 0, 79, GeneralMidi.ProgramNames[79], Pipe(ocarina, 0.04, 6));

            // --- Synth lead 80–87 ---------------------------------------------------------------------------------
            Layer Lead(SampleSet set, double filterHz = 0, double q = 0) => new Layer
            {
                Set = set, Attack = 0.004, Release = 0.1, FilterHz = filterHz, FilterQ = q, KeyTrack = filterHz > 0 ? 0.6 : 0,
                VibDelay = 0.5, VibHz = 5.5, VibCents = 8, Reverb = 0.2, Chorus = 0.1, VolumeDb = -1,
            };
            Program(c, 0, 80, GeneralMidi.ProgramNames[80], Lead(square, 4000));
            Program(c, 0, 81, GeneralMidi.ProgramNames[81], Lead(saw, 4500, 4));
            var calliope = Lead(breathy); calliope.VolumeDb = -2;
            var calliopeSq = Lead(square, 1800); calliopeSq.VolumeDb = -12;
            Program(c, 0, 82, GeneralMidi.ProgramNames[82], calliope, calliopeSq);
            var chiff = Lead(square, 1500, 3); chiff.ModDecay = 0.08; chiff.ModSustain = 0; chiff.ModToFilter = 3600;
            var chiffBreath = Lead(breathy); chiffBreath.Decay = 0.25; chiffBreath.SustainDb = -100; chiffBreath.VolumeDb = -6;
            Program(c, 0, 83, GeneralMidi.ProgramNames[83], chiff, chiffBreath);
            Program(c, 0, 84, GeneralMidi.ProgramNames[84], new Layer
            {
                Set = distortion, Release = 0.15, FilterHz = 3000, FilterQ = 6, Decay = 6, SustainDb = -6, Reverb = 0.2, VolumeDb = -4,
            });
            var voiceLead = Lead(synthVox); voiceLead.VolumeDb = -3;
            var voiceSaw = Lead(saw, 2000); voiceSaw.VolumeDb = -10;
            Program(c, 0, 85, GeneralMidi.ProgramNames[85], voiceLead, voiceSaw);
            var fifthA = Lead(saw, 3000); fifthA.VolumeDb = -5;
            var fifthB = Lead(saw, 3000); fifthB.Coarse = 7; fifthB.VolumeDb = -7;
            Program(c, 0, 86, GeneralMidi.ProgramNames[86], fifthA, fifthB);
            var bl1 = Lead(saw, 3500, 3); bl1.VolumeDb = -5;
            var bl2 = Lead(square, 1200); bl2.Coarse = -12; bl2.VolumeDb = -6;
            Program(c, 0, 87, GeneralMidi.ProgramNames[87], bl1, bl2);

            // --- Synth pad 88–95 ----------------------------------------------------------------------------------
            var warmPad = SynthSet(c, "Warm Pad", Roots(36, 48, 60, 72, 84), (n, f) => Math.Pow(n, -1.3) * LowPassMag(f, 2500, 2), 5, 8, 8000);
            var glass = InharmonicPadSet(c, "Glass", Roots(48, 60, 72, 84, 96), new[] { 1, 1, 2, 0.06, 3, 0.08, 4.21, 0.04, 5.43, 0.02 }, 1, 0);
            var metallic = InharmonicPadSet(c, "Metallic Pad", Roots(48, 60, 72, 84), new[] { 1, 1, 2.756, 0.45, 5.404, 0.3, 8.933, 0.15, 13.34, 0.07 }, 2, 6);

            Layer Pad(SampleSet set, double attack, double release, double filterHz = 0) => new Layer
            {
                Set = set, Attack = attack, Release = release, FilterHz = filterHz, Reverb = 0.45, Chorus = 0.35,
            };
            var newAgeBell = Mallet(vibes, 20, 1.2, 0.45); newAgeBell.VolumeDb = -8;
            Program(c, 0, 88, GeneralMidi.ProgramNames[88], Pad(warmPad, 0.4, 1.2, 3000), newAgeBell);
            Program(c, 0, 89, GeneralMidi.ProgramNames[89], Pad(warmPad, 0.5, 1.2, 1800));
            var poly = Pad(supersaw, 0.02, 0.6, 900); poly.FilterQ = 4; poly.KeyTrack = 0.4; poly.ModAttack = 0.05; poly.ModDecay = 0.8; poly.ModSustain = 0.4; poly.ModToFilter = 3000;
            Program(c, 0, 90, GeneralMidi.ProgramNames[90], poly);
            Program(c, 0, 91, GeneralMidi.ProgramNames[91], Pad(choirAah, 0.7, 1.5));
            Program(c, 0, 92, GeneralMidi.ProgramNames[92], Pad(glass, 0.9, 1.5));
            var metal = Pad(metallic, 0.4, 1.4, 5000);
            var metalSaw = Pad(warmPad, 0.4, 1.4, 1500); metalSaw.VolumeDb = -9;
            Program(c, 0, 93, GeneralMidi.ProgramNames[93], metal, metalSaw);
            var halo1 = Pad(choirOoh, 0.8, 1.6); halo1.VolumeDb = -4;
            var halo2 = Pad(glass, 0.8, 1.6); halo2.VolumeDb = -8; halo2.Coarse = 12;
            Program(c, 0, 94, GeneralMidi.ProgramNames[94], halo1, halo2);
            var sweep = Pad(supersaw, 0.3, 1.2, 1800); sweep.FilterQ = 8; sweep.LfoHz = 0.15; sweep.LfoToFilter = 2400;
            Program(c, 0, 95, GeneralMidi.ProgramNames[95], sweep);

            // --- Synth effects 96–103 -----------------------------------------------------------------------------
            var rainBell = Mallet(musicBox, 6, 0.8, 0.5); rainBell.VolumeDb = -5;
            Program(c, 0, 96, GeneralMidi.ProgramNames[96], rainBell, Pad(warmPad, 0.3, 1.0, 1200));
            var st1 = Pad(warmPad, 0.9, 2.0, 2200);
            var st2 = Pad(choirOoh, 1.2, 2.0); st2.VolumeDb = -7;
            Program(c, 0, 97, GeneralMidi.ProgramNames[97], st1, st2);
            var cr1 = Mallet(glock, 12, 1.5, 0.5); cr1.VolumeDb = -4;
            var cr2 = Pad(glass, 0.5, 1.5); cr2.VolumeDb = -8;
            Program(c, 0, 98, GeneralMidi.ProgramNames[98], cr1, cr2);
            var at1 = Guitar(nylon, 9, 0.6, 0.45); at1.VolumeDb = -3;
            var at2 = Pad(warmPad, 0.6, 1.5, 1500); at2.VolumeDb = -8;
            Program(c, 0, 99, GeneralMidi.ProgramNames[99], at1, at2);
            var br1 = Pad(supersaw, 0.15, 1.2, 6000);
            var br2 = Pad(glass, 0.3, 1.2); br2.VolumeDb = -8; br2.Coarse = 12;
            Program(c, 0, 100, GeneralMidi.ProgramNames[100], br1, br2);
            var gob = Pad(choirOoh, 0.8, 1.5, 2500); gob.LfoHz = 0.35; gob.LfoToPitch = 35; gob.LfoToFilter = 1200;
            var gob2 = Pad(saw, 0.8, 1.5, 900); gob2.VolumeDb = -10; gob2.FilterQ = 8;
            Program(c, 0, 101, GeneralMidi.ProgramNames[101], gob, gob2);
            var echo = Mallet(epTine, 10, 2.5, 0.6); echo.LfoHz = 3.2; echo.LfoToVolumeDb = 8; echo.Chorus = 0.3; echo.VolumeDb = -9;
            Program(c, 0, 102, GeneralMidi.ProgramNames[102], echo);
            var scifi = Pad(metallic, 0.2, 1.5, 3000); scifi.FilterQ = 8; scifi.LfoHz = 5; scifi.LfoToPitch = 40; scifi.LfoToFilter = 1800;
            Program(c, 0, 103, GeneralMidi.ProgramNames[103], scifi);

            // --- Ethnic 104–111 -----------------------------------------------------------------------------------
            var sitar = c.Set("Sitar", Roots(48, 60, 72), (note, rng) =>
                Pluck(note, rng, Excite(0.08, 0.95, 0.15), Expo(note, 48, 4.5, 30), 0.25, 0.12, Peaks(SampleRate, 2800, 1.2, 6, 250, 1.0, -3)));
            var banjo = c.Set("Banjo", Roots(48, 60, 72, 84), (note, rng) =>
                Pluck(note, rng, Excite(0.1, 0.95, 0.2), Expo(note, 48, 1.7, 30), 0.2, 0, x =>
                {
                    var hp = Filter.HighPass(SampleRate, 220); hp.Apply(x);
                    var pk = Filter.Peak(SampleRate, 2300, 1.4, 8); pk.Apply(x);
                }));
            var shamisen = c.Set("Shamisen", Roots(48, 60, 72), (note, rng) =>
                Pluck(note, rng, Excite(0.08, 0.95, 0.2), Expo(note, 48, 1.6, 30), 0.2, 0.22, x =>
                {
                    var hp = Filter.HighPass(SampleRate, 260); hp.Apply(x);
                    var pk = Filter.Peak(SampleRate, 3000, 1.2, 5); pk.Apply(x);
                }));
            var koto = c.Set("Koto", Roots(48, 60, 72, 84), (note, rng) =>
                Pluck(note, rng, Excite(0.2, 0.65, 0.08), Expo(note, 48, 3.0, 30), 0.22, 0, Peaks(SampleRate, 1000, 1.0, 3, 180, 1.2, 3)));
            var kalimba = MalletSet(c, "Kalimba", Roots(60, 72, 84), 1.0, 24, new[] { 1, 1, 1.0, 5.6, 0.25, 0.1, 14.8, 0.08, 0.03 }, 0.15, 2500);
            var bagpipe = c.Set("Bagpipe", Roots(60, 72, 84), (note, rng) => Periodic(note, rng, (s, f0) =>
                AddHarmonicTone(s, f0, (n, f) => Math.Pow(n, -0.4) * (1 + Formant(f, 1300, 900, 2)) * LowPassMag(f, 5000, 3), rng, 1, 0, 9000),
                0.03, 4096, 1, null, SampleRate, 0.02, 0.26));

            Program(c, 0, 104, GeneralMidi.ProgramNames[104], Darken(new Layer { Set = sitar, Decay = 14, SustainDb = -100, KeyToDecay = 40, Release = 0.5, Reverb = 0.3 }, 5000, 3.0));
            Program(c, 0, 105, GeneralMidi.ProgramNames[105], Darken(new Layer { Set = banjo, Decay = 4, SustainDb = -100, KeyToDecay = 40, Release = 0.2, Reverb = 0.12 }, 4500, 1.2));
            Program(c, 0, 106, GeneralMidi.ProgramNames[106], Darken(new Layer { Set = shamisen, Decay = 3.5, SustainDb = -100, KeyToDecay = 40, Release = 0.2, Reverb = 0.2 }, 4500, 1.2));
            Program(c, 0, 107, GeneralMidi.ProgramNames[107], Darken(new Layer { Set = koto, Decay = 10, SustainDb = -100, KeyToDecay = 40, Release = 0.4, Reverb = 0.3 }, 4000, 2.5));
            Program(c, 0, 108, GeneralMidi.ProgramNames[108], Mallet(kalimba, 7, 0.4, 0.25));
            Program(c, 0, 109, GeneralMidi.ProgramNames[109],
                new Layer { Set = bagpipe, Attack = 0.02, Release = 0.1, Reverb = 0.25, VolumeDb = -2 },
                new Layer { Sample = bagpipe.Samples[0], ScaleTuning = 0, Coarse = 45 - bagpipe.Samples[0].Root, Attack = 0.1, Release = 0.3, VolumeDb = -9, Reverb = 0.25 });
            var fiddle = Solo(violin, 0.03, 18); fiddle.FilterHz = 4500; fiddle.VibHz = 6.2; fiddle.Reverb = 0.2;
            Program(c, 0, 110, GeneralMidi.ProgramNames[110], fiddle);
            var shanai = ReedL(oboe, 0.02, 5000, 20); shanai.VibHz = 6;
            Program(c, 0, 111, GeneralMidi.ProgramNames[111], shanai);

            // --- Percussive 112–119 -------------------------------------------------------------------------------
            var tinkle = MalletSet(c, "Tinkle Bell", Roots(72, 84, 96), 1.0, 24, new[] { 1, 1, 1.0, 2.32, 0.6, 0.6, 4.25, 0.4, 0.35, 6.63, 0.25, 0.2, 9.38, 0.12, 0.12 }, 0.1, 6000);
            var agogo = MalletSet(c, "Agogo", Roots(60, 72, 84), 0.4, 24, new[] { 1, 1, 1.0, 2.53, 0.45, 0.4, 4.2, 0.25, 0.2 }, 0.2, 3000);
            var steelDrum = MalletSet(c, "Steel Drums", Roots(48, 60, 72, 84), 1.0, 24, new[] { 1, 1, 1.0, 2, 0.55, 0.6, 3, 0.3, 0.35, 4.03, 0.12, 0.2 }, 0.1, 1500);
            var woodblock = c.Set("Woodblock", Roots(60, 72, 84), (note, rng) =>
            {
                var f0 = NoteHz(note);
                var len = (int)(0.25 * SampleRate);
                var data = RenderPartials(new List<Partial>
                {
                    new Partial(f0, 1, 0.05, 0.0005), new Partial(f0 * 2.3, 0.4, 0.025, 0.0005), new Partial(f0 * 5.1, 0.2, 0.012, 0.0005),
                }, SampleRate, len, 4096, 0);
                Array.Resize(ref data, len);
                Click(data, rng, SampleRate, 0.3, 4000, 0.002, 0.8);
                FadeOut(data, len / 4);
                RootAndCorrection(f0, out var root, out var corr);
                return OneShot(data, SampleRate, root, corr);
            });
            var taiko = c.Set("Taiko", Roots(41), (note, rng) => OneShot(Drum(rng, NoteHz(note), 1.35, 0.03, 0.32, 0.35, 900, 1.0), SampleRate, note));
            var melTom = StandardToms(c);
            var synDrum = ElectronicToms(c);
            var revCym = c.Single("Reverse Cymbal", rng =>
            {
                var cym = Cymbal(rng, SampleRate, 1.4, 0.7, 3000, 0.0);
                Array.Reverse(cym);
                FadeIn(cym, SampleRate / 10);
                FadeOut(cym, 64);
                return OneShot(cym);
            });

            Program(c, 0, 112, GeneralMidi.ProgramNames[112], Mallet(tinkle, 8, 0.8, 0.35));
            Program(c, 0, 113, GeneralMidi.ProgramNames[113], Mallet(agogo, 3, 0.3, 0.2));
            Program(c, 0, 114, GeneralMidi.ProgramNames[114], Mallet(steelDrum, 8, 0.5, 0.3));
            Program(c, 0, 115, GeneralMidi.ProgramNames[115], new Layer { Set = woodblock, Release = 0.2, Reverb = 0.2 });
            Program(c, 0, 116, GeneralMidi.ProgramNames[116], new Layer { Set = taiko, Release = 1.0, Reverb = 0.35 });
            Program(c, 0, 117, GeneralMidi.ProgramNames[117], new Layer { Set = melTom, Release = 0.8, Reverb = 0.3 });
            Program(c, 0, 118, GeneralMidi.ProgramNames[118], new Layer { Set = synDrum, Release = 0.8, Reverb = 0.25 });
            Program(c, 0, 119, GeneralMidi.ProgramNames[119], new Layer { Sample = revCym, Release = 0.15, ScaleTuning = 25, RootOverride = 60, Reverb = 0.3 });

            // --- Sound effects 120–127 ----------------------------------------------------------------------------
            var fret = c.Single("Fret Noise", rng => OneShot(FretNoise(rng)));
            var breath = c.Single("Breath Noise", rng => BreathNoise(rng));
            var seashore = c.Single("Seashore", rng => Seashore(rng));
            var bird = c.Single("Bird Tweet", rng => BirdTweet(rng));
            var phone = c.Single("Telephone", rng => TelephoneRing(rng));
            var heli = c.Single("Helicopter", rng => Helicopter(rng));
            var applause = c.Single("Applause", rng => Applause(rng));
            var gun = c.Single("Gunshot", rng => OneShot(Gunshot(rng)));

            Layer Fx(Gen g, double release, int scale = 50, double attack = 0.002) => new Layer
            {
                Sample = g, Release = release, Attack = attack, ScaleTuning = scale, RootOverride = 60, Reverb = 0.25,
            };
            Program(c, 0, 120, GeneralMidi.ProgramNames[120], Fx(fret, 0.1));
            Program(c, 0, 121, GeneralMidi.ProgramNames[121], Fx(breath, 0.3, 30, 0.05));
            var sea = Fx(seashore, 1.5, 10, 0.5); sea.LfoHz = 0.11; sea.LfoToVolumeDb = 9; sea.FilterHz = 3000; sea.LfoToFilter = 1500;
            Program(c, 0, 122, GeneralMidi.ProgramNames[122], sea);
            var birdL = Fx(bird, 0.2, 100); birdL.VolumeDb = -4;
            Program(c, 0, 123, GeneralMidi.ProgramNames[123], birdL);
            var phoneL = Fx(phone, 0.1, 100); phoneL.VolumeDb = -7;
            Program(c, 0, 124, GeneralMidi.ProgramNames[124], phoneL);
            Program(c, 0, 125, GeneralMidi.ProgramNames[125], Fx(heli, 0.6, 20, 0.3));
            Program(c, 0, 126, GeneralMidi.ProgramNames[126], Fx(applause, 1.0, 10, 0.3));
            Program(c, 0, 127, GeneralMidi.ProgramNames[127], Fx(gun, 0.5, 30));
        }
    }
}
