// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using static StefanWebb.Cadence.Synths.SoundFont.SampleSynthesis;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    public static partial class ProceduralGeneralMidiBank
    {
        // =====================================================================================================
        // Drum and noise designs
        // =====================================================================================================

        /// <summary>
        /// A membrane drum: a sine whose pitch falls from f0·sweep to f0 (time constant sweepTau), an inharmonic
        /// second mode, and a band-passed stick/skin noise burst.
        /// </summary>
        private static float[] Drum(Rng rng, double f0, double sweep, double sweepTau, double decay, double noise, double noiseHz, double overtone,
            int rate = SampleRate, double maxLength = 1.6)
        {
            var len = (int)(Math.Min(maxLength, decay * 3.5 + 0.05) * rate);
            var o = new float[len];
            double ph = 0, ph2 = 0;
            var bp = Filter.BandPass(rate, noiseHz, 0.8);
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)rate;
                var f = f0 * (1 + (sweep - 1) * Math.Exp(-t / sweepTau));
                ph += 2 * Math.PI * f / rate;
                ph2 += 2 * Math.PI * f * 1.59 / rate;
                var body = Math.Sin(ph) * Math.Exp(-t / decay) + overtone * 0.45 * Math.Sin(ph2) * Math.Exp(-t / (decay * 0.45));
                var n = bp.Process(rng.Bipolar()) * noise * 2.5 * Math.Exp(-t / 0.025);
                o[i] = (float)((body + n) * Math.Min(1, t / 0.0008));
            }
            FadeOut(o, len / 8);
            return o;
        }

        private static float[] Kick(Rng rng, double f0, double sweep, double sweepTau, double decay, double click, double drive)
        {
            var o = Drum(rng, f0, sweep, sweepTau, decay, 0, 1000, 0.15, SampleRate, 0.8);
            var hp = Filter.HighPass(SampleRate, 1200);
            for (var i = 0; i < (int)(0.01 * SampleRate); i++)
                o[i] += (float)(hp.Process(rng.Bipolar()) * click * Math.Exp(-i / (0.0025 * SampleRate)));
            if (drive > 0) Drive(o, drive);
            return o;
        }

        private static float[] Snare(Rng rng, double tone, double toneDecay, double noiseDecay, double noiseLevel, double brightHz, double length = 0.5)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            var hp = Filter.HighPass(SampleRate, 1200);
            var pk = Filter.Peak(SampleRate, brightHz, 0.8, 6);
            var lp = Filter.LowPass(SampleRate, 9500);
            double ph1 = 0, ph2 = 0;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var bend = 1 + 0.25 * Math.Exp(-t / 0.01);
                ph1 += 2 * Math.PI * tone * bend / SampleRate;
                ph2 += 2 * Math.PI * tone * 1.78 * bend / SampleRate;
                var body = (Math.Sin(ph1) + 0.6 * Math.Sin(ph2)) * Math.Exp(-t / toneDecay);
                var wires = lp.Process(pk.Process(hp.Process(rng.Bipolar()))) * noiseLevel * (0.8 * Math.Exp(-t / noiseDecay) + 0.2 * Math.Exp(-t / (noiseDecay * 2.5)));
                o[i] = (float)((body * 0.8 + wires * 1.6) * Math.Min(1, t / 0.0006));
            }
            FadeOut(o, len / 6);
            return o;
        }

        private static float[] Clap(Rng rng, double length = 0.45, int bursts = 4, double tail = 0.11)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            var bp = Filter.BandPass(SampleRate, 1150, 1.1);
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var env = 0.0;
                for (var b = 0; b < bursts; b++)
                {
                    var tb = t - b * 0.0095;
                    if (tb >= 0) env = Math.Max(env, Math.Exp(-tb / 0.0045));
                }
                var lastStart = (bursts - 1) * 0.0095;
                if (t >= lastStart) env = Math.Max(env, 0.7 * Math.Exp(-(t - lastStart) / tail));
                o[i] = (float)(bp.Process(rng.Bipolar()) * env * 3);
            }
            FadeOut(o, len / 6);
            return o;
        }

        /// <summary>Six detuned square oscillators (the classic metallic cluster) plus noise, high-passed.</summary>
        private static float[] Metal(Rng rng, int rate, int length, double scale, double noiseMix, double hpHz)
        {
            double[] f = { 205.3, 304.4, 369.6, 522.7, 540.0, 800.0 };
            var o = new float[length];
            var ph = new double[6];
            for (var k = 0; k < 6; k++) ph[k] = rng.Next();
            var hp1 = Filter.HighPass(rate, hpHz, 0.7);
            var hp2 = Filter.HighPass(rate, hpHz, 0.7);
            for (var i = 0; i < length; i++)
            {
                var s = 0.0;
                for (var k = 0; k < 6; k++)
                {
                    ph[k] += f[k] * scale / rate;
                    ph[k] -= Math.Floor(ph[k]);
                    s += ph[k] < 0.5 ? 1 : -1;
                }
                s = s / 6 * (1 - noiseMix) + rng.Bipolar() * noiseMix;
                o[i] = (float)hp2.Process(hp1.Process(s));
            }
            return o;
        }

        private static float[] HiHat(Rng rng, double decay, double length, double attack = 0.0005)
        {
            var len = (int)(length * HighSampleRate);
            var o = Metal(rng, HighSampleRate, len, 1.7, 0.45, 6500);
            var pk = Filter.Peak(HighSampleRate, 9500, 0.9, 4);
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)HighSampleRate;
                o[i] = (float)(pk.Process(o[i]) * Math.Exp(-t / decay) * Math.Min(1, t / attack));
            }
            FadeOut(o, len / 6);
            return o;
        }

        /// <summary>A crash-style cymbal: bright noise and metal whose high band decays faster than the body.</summary>
        private static float[] Cymbal(Rng rng, int rate, double length, double decay, double hpHz, double drive)
        {
            var len = (int)(length * rate);
            var metal = Metal(rng, rate, len, 2.6, 0.55, hpHz);
            var low = Noise(len, rng);
            var bp = Filter.BandPass(rate, Math.Min(rate * 0.3, hpHz * 1.6), 0.6);
            bp.Apply(low);
            var o = new float[len];
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)rate;
                var att = Math.Min(1, t / 0.0015);
                o[i] = (float)(att * (metal[i] * (0.6 * Math.Exp(-t / (decay * 0.5)) + 0.4 * Math.Exp(-t / decay)) + low[i] * 0.5 * Math.Exp(-t / (decay * 1.2))));
            }
            if (drive > 0) Drive(o, drive);
            FadeOut(o, len / 5);
            return o;
        }

        private static float[] Ride(Rng rng, double bell, double length = 1.8)
        {
            var len = (int)(length * HighSampleRate);
            var o = new float[len];
            var partials = new List<Partial>();
            for (var k = 0; k < 28; k++)
            {
                var hz = 2200 * Math.Pow(2, rng.Next() * 2.0);
                partials.Add(new Partial(hz, 0.25 + 0.5 * rng.Next(), 0.5 + 1.2 * rng.Next(), 0.0005, rng.Next() * 6.283));
            }
            if (bell > 0)
                foreach (var r in new[] { 1.0, 1.47, 2.09, 2.56, 3.37 })
                    partials.Add(new Partial(780 * r, bell * (1.2 / r), 1.2 / Math.Sqrt(r), 0.0005, rng.Next() * 6.283));
            var tone = RenderPartials(partials, HighSampleRate, len, 4096, 0);
            Array.Resize(ref tone, len);
            var wash = Noise(len, rng);
            var hp = Filter.HighPass(HighSampleRate, 5000); hp.Apply(wash);
            var ping = Noise(len, rng);
            var bp = Filter.BandPass(HighSampleRate, 6000, 1.5); bp.Apply(ping);
            var peakTone = Peak(tone);
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)HighSampleRate;
                o[i] = (float)(tone[i] / peakTone * 0.7 + wash[i] * 0.18 * Math.Exp(-t / 0.7) + ping[i] * 0.5 * Math.Exp(-t / 0.01));
            }
            FadeOut(o, len / 5);
            return o;
        }

        private static float[] Struck(Rng rng, int rate, double length, double click, double clickHz, params double[] hzAmpTau)
        {
            var len = (int)(length * rate);
            var partials = new List<Partial>();
            for (var i = 0; i + 2 < hzAmpTau.Length; i += 3) partials.Add(new Partial(hzAmpTau[i], hzAmpTau[i + 1], hzAmpTau[i + 2], 0.0004, rng.Next() * 6.283));
            var o = RenderPartials(partials, rate, len, 4096, 0);
            Array.Resize(ref o, len);
            if (click > 0) Click(o, rng, rate, click * Peak(o), clickHz, 0.002, 1.0);
            FadeOut(o, len / 6);
            return o;
        }

        private static float[] Shaker(Rng rng, int rate, double length, double attack, double decay, double hpHz, int grains = 1, double grainGap = 0.02)
        {
            var len = (int)(length * rate);
            var o = new float[len];
            var hp = Filter.HighPass(rate, hpHz, 0.8);
            var pk = Filter.Peak(rate, hpHz * 1.5, 1.0, 4);
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)rate;
                var env = 0.0;
                for (var g = 0; g < grains; g++)
                {
                    var tg = t - g * grainGap;
                    if (tg < 0) break;
                    env = Math.Max(env, Math.Min(1, tg / attack) * Math.Exp(-tg / decay) * (g == 0 ? 1 : 0.7));
                }
                o[i] = (float)(pk.Process(hp.Process(rng.Bipolar())) * env);
            }
            FadeOut(o, len / 6);
            return o;
        }

        private static float[] Whistle(Rng rng, double length, double hz)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            double ph = 0;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var trill = 1 + 0.035 * Math.Sin(2 * Math.PI * 28 * t);
                ph += 2 * Math.PI * hz * trill / SampleRate;
                var env = Math.Min(1, t / 0.01) * Math.Min(1, (length - t) / 0.02);
                o[i] = (float)((Math.Sin(ph) + 0.08 * rng.Bipolar()) * env * (0.8 + 0.2 * Math.Sin(2 * Math.PI * 28 * t)));
            }
            return o;
        }

        private static float[] Guiro(Rng rng, double length, int scrapes)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            var bp = Filter.BandPass(SampleRate, 2600, 2.0);
            var gap = length * 0.9 / scrapes;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var k = Math.Floor(t / gap);
                var tk = t - k * gap;
                var env = k < scrapes ? Math.Exp(-tk / 0.004) : 0;
                o[i] = (float)(bp.Process(rng.Bipolar()) * env * 3);
            }
            FadeOut(o, len / 8);
            return o;
        }

        private static float[] Cuica(Rng rng, double length, double fromHz, double toHz, double tau)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            double ph = 0;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var f = toHz + (fromHz - toHz) * Math.Exp(-t / tau);
                ph += 2 * Math.PI * f / SampleRate;
                var env = Math.Min(1, t / 0.008) * Math.Exp(-t / (length * 0.45));
                o[i] = (float)((Math.Sin(ph) + 0.25 * Math.Sin(2 * ph) + 0.05 * rng.Bipolar()) * env);
            }
            FadeOut(o, len / 5);
            return o;
        }

        private static float[] Sweep(Rng rng, double length, double fromHz, double toHz, double noiseMix)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            double ph = 0;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)len;
                var f = fromHz * Math.Pow(toHz / fromHz, t);
                ph += 2 * Math.PI * f / SampleRate;
                o[i] = (float)((Math.Sin(ph) * (1 - noiseMix) + rng.Bipolar() * noiseMix) * Math.Sin(Math.PI * t));
            }
            return o;
        }

        private static float[] Scratch(Rng rng, double length, bool up)
        {
            var len = (int)(length * SampleRate);
            var o = new float[len];
            var noise = Noise(len, rng);
            Filter f = default;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)len;
                var hz = up ? 300 * Math.Pow(12, t) : 3600 * Math.Pow(1 / 12.0, t);
                if ((i & 15) == 0) f = Filter.BandPass(SampleRate, hz, 2.5);
                o[i] = (float)(f.Process(noise[i]) * Math.Sin(Math.PI * t) * 3);
            }
            return o;
        }

        private static float[] FretNoise(Rng rng)
        {
            var len = (int)(0.35 * SampleRate);
            var o = new float[len];
            var noise = Noise(len, rng);
            Filter f = default;
            double ph = 0;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)len;
                var hz = 900 + 2600 * t;
                if ((i & 15) == 0) f = Filter.BandPass(SampleRate, hz, 6);
                ph += 2 * Math.PI * (hz * 0.5) / SampleRate;
                var env = Math.Sin(Math.PI * Math.Min(1, t * 1.2));
                o[i] = (float)((f.Process(noise[i]) * 4 + 0.15 * Math.Sin(ph)) * env);
            }
            return o;
        }

        /// <summary>A noise texture built on a circular timeline, so it loops seamlessly.</summary>
        private const int TextureRate = 16000;

        private static Gen LoopedTexture(float[] cycle, double attackSeconds = 0.05)
        {
            var a = (int)(attackSeconds * TextureRate);
            var data = Tile(cycle, a + cycle.Length + 8);
            // Start the sample at the same phase as the loop: rotate so data[a] == cycle[0].
            for (var i = 0; i < data.Length; i++) data[i] = cycle[((i - a) % cycle.Length + cycle.Length) % cycle.Length];
            FadeIn(data, Math.Max(1, a));
            Normalize(data, 0.9f);
            return new Gen { Data = data, Rate = TextureRate, Root = 60, LoopStart = a, LoopEnd = a + cycle.Length };
        }

        private static float[] PeriodicNoise(Rng rng, int length, Func<double, double> shape)
        {
            var s = new Spectrum(length, TextureRate);
            s.AddNoise(20, TextureRate * 0.45, shape, 1, rng);
            return s.Synthesize();
        }

        private static Gen BreathNoise(Rng rng)
        {
            var cycle = PeriodicNoise(rng, 8192, f => Formant(f, 1400, 1800, 1) + 0.3 * Formant(f, 3500, 2500, 1) + 0.05);
            return LoopedTexture(cycle, 0.08);
        }

        private static Gen Seashore(Rng rng)
        {
            var cycle = PeriodicNoise(rng, 32768, f => 1 / Math.Sqrt(Math.Max(30, f)) * LowPassMag(f, 4000, 1));
            // A slow surge (one "wave" per loop) shaped on the circular timeline.
            for (var i = 0; i < cycle.Length; i++)
            {
                var t = i / (double)cycle.Length;
                var surge = 0.35 + 0.65 * Math.Pow(0.5 - 0.5 * Math.Cos(2 * Math.PI * t), 1.5);
                cycle[i] *= (float)surge;
            }
            return LoopedTexture(cycle, 0.3);
        }

        private static Gen Helicopter(Rng rng)
        {
            const int length = 16384;
            var cycle = PeriodicNoise(rng, length, f => LowPassMag(f, 900, 2) + 0.15 * LowPassMag(f, 3000, 1));
            var beats = Math.Max(1, (int)Math.Round(length * 11.0 / TextureRate)); // ~11 Hz rotor, integer cycles per loop
            for (var i = 0; i < length; i++)
            {
                var ph = (i * (double)beats / length) % 1.0;
                var thump = Math.Exp(-ph / 0.18);
                cycle[i] = (float)(cycle[i] * (0.25 + thump) + 0.6 * thump * Math.Sin(2 * Math.PI * ph * 4));
            }
            return LoopedTexture(cycle, 0.2);
        }

        private static Gen Applause(Rng rng)
        {
            const int length = 32768;
            var cycle = new float[length];
            var bp = Filter.BandPass(TextureRate, 1300, 0.9);
            var clap = new float[(int)(0.03 * TextureRate)];
            for (var n = 0; n < 80; n++)
            {
                var start = (int)(rng.Next() * length);
                var level = 0.3 + 0.7 * rng.Next();
                var bright = Filter.BandPass(TextureRate, 900 + 1500 * rng.Next(), 1.0);
                for (var i = 0; i < clap.Length; i++)
                {
                    var v = bright.Process(rng.Bipolar()) * Math.Exp(-i / (0.004 * TextureRate)) * level;
                    cycle[(start + i) % length] += (float)v;
                }
            }
            for (var i = 0; i < length; i++) cycle[i] += (float)(bp.Process(rng.Bipolar()) * 0.08);
            return LoopedTexture(cycle, 0.25);
        }

        private static Gen BirdTweet(Rng rng)
        {
            var length = (int)(0.75 * SampleRate);
            var o = new float[length];
            double ph = 0;
            var chirps = new[] { 0.0, 0.11, 0.22, 0.42 };
            for (var i = 0; i < length; i++)
            {
                var t = i / (double)SampleRate;
                var v = 0.0;
                foreach (var c0 in chirps)
                {
                    var tc = t - c0;
                    if (tc < 0 || tc > 0.08) continue;
                    var f = 4200 - 1800 * (tc / 0.08) + 400 * Math.Sin(2 * Math.PI * 45 * tc);
                    ph += 2 * Math.PI * f / SampleRate;
                    v += Math.Sin(ph) * Math.Sin(Math.PI * tc / 0.08);
                }
                o[i] = (float)v;
            }
            Normalize(o, 0.9f);
            return new Gen { Data = Append(o, o, 8), Root = 60, LoopStart = 0, LoopEnd = length };
        }

        private static Gen TelephoneRing(Rng rng)
        {
            var length = (int)(1.2 * SampleRate);
            var o = new float[length];
            for (var i = 0; i < length; i++)
            {
                var t = i / (double)SampleRate;
                if (t > 0.8) continue;
                var alt = ((int)(t * 18) & 1) == 0;
                var f = alt ? 1040.0 : 1300.0;
                var tone = Math.Sin(2 * Math.PI * f * t) + 0.3 * Math.Sin(2 * Math.PI * f * 2 * t) + 0.15 * Math.Sin(2 * Math.PI * f * 3 * t);
                var env = Math.Min(1, t / 0.005) * Math.Min(1, (0.8 - t) / 0.01);
                o[i] = (float)(tone * env);
            }
            Normalize(o, 0.8f);
            return new Gen { Data = Append(o, o, 8), Root = 60, LoopStart = 0, LoopEnd = length };
        }

        private static float[] Gunshot(Rng rng)
        {
            var len = (int)(0.9 * SampleRate);
            var o = new float[len];
            var lp = Filter.LowPass(SampleRate, 2500, 0.7);
            var lp2 = Filter.LowPass(SampleRate, 900, 0.7);
            double ph = 0;
            for (var i = 0; i < len; i++)
            {
                var t = i / (double)SampleRate;
                var crack = rng.Bipolar() * Math.Exp(-t / 0.006);
                var body = lp.Process(rng.Bipolar()) * Math.Exp(-t / 0.08);
                var tail = lp2.Process(rng.Bipolar()) * 0.5 * Math.Exp(-t / 0.35);
                ph += 2 * Math.PI * (55 + 80 * Math.Exp(-t / 0.02)) / SampleRate;
                var thump = Math.Sin(ph) * Math.Exp(-t / 0.09);
                o[i] = (float)(crack * 1.2 + body * 1.5 + tail + thump * 0.9);
            }
            Drive(o, 1.5);
            FadeOut(o, len / 4);
            return o;
        }

        private static float[] Append(float[] a, float[] b, int countFromB)
        {
            var o = new float[a.Length + countFromB];
            Array.Copy(a, o, a.Length);
            Array.Copy(b, 0, o, a.Length, Math.Min(countFromB, b.Length));
            return o;
        }

        // =====================================================================================================
        // Kits
        // =====================================================================================================

        private struct DrumNote
        {
            public Gen Sample;
            public double Pan, VolumeDb, Release;
            public int Exclusive, Coarse;
        }

        private static DrumNote D(Gen g, double pan = 0, double volumeDb = 0, double release = 2.0, int exclusive = 0, int coarse = 0) =>
            new DrumNote { Sample = g, Pan = pan, VolumeDb = volumeDb, Release = release, Exclusive = exclusive, Coarse = coarse };

        private static void BuildDrumKits(Context c)
        {
            Gen G(string name, Func<Rng, float[]> make, int rate = SampleRate) => c.Single("Drum " + name, rng => OneShot(make(rng), rate));

            // --- Standard samples ---------------------------------------------------------------------------------
            var kickAcoustic = G("Kick Acoustic", r => Kick(r, 48, 2.3, 0.04, 0.3, 0.35, 1.3));
            var kick1 = G("Kick 1", r => Kick(r, 55, 2.0, 0.028, 0.24, 0.5, 1.6));
            var sideStick = G("Side Stick", r => Struck(r, SampleRate, 0.15, 1.2, 1900, 470, 0.6, 0.02, 1650, 0.5, 0.012, 3100, 0.3, 0.008));
            var snare = G("Snare", r => Snare(r, 185, 0.07, 0.13, 1.0, 5000));
            var snareElec = G("Snare Electric", r => Snare(r, 220, 0.05, 0.09, 1.2, 6500, 0.38));
            var clap = G("Clap", r => Clap(r));
            var toms = StandardToms(c).Samples;
            var hhClosed = G("HiHat Closed", r => HiHat(r, 0.028, 0.18), HighSampleRate);
            var hhPedal = G("HiHat Pedal", r => HiHat(r, 0.045, 0.22, 0.004), HighSampleRate);
            var hhOpen = G("HiHat Open", r => HiHat(r, 0.35, 1.0), HighSampleRate);
            var crash1 = G("Crash 1", r => Cymbal(r, HighSampleRate, 1.6, 0.6, 3200, 0), HighSampleRate);
            var crash2 = G("Crash 2", r => Cymbal(r, HighSampleRate, 1.7, 0.7, 2800, 0), HighSampleRate);
            var ride1 = G("Ride 1", r => Ride(r, 0, 1.5), HighSampleRate);
            var ride2 = G("Ride 2", r => Ride(r, 0.15, 1.6), HighSampleRate);
            var rideBell = G("Ride Bell", r => Ride(r, 1.2, 1.5), HighSampleRate);
            var china = G("China", r => Cymbal(r, HighSampleRate, 1.1, 0.4, 1800, 2.5), HighSampleRate);
            var splash = G("Splash", r => Cymbal(r, HighSampleRate, 0.9, 0.28, 4000, 0), HighSampleRate);
            var tambourine = G("Tambourine", r => Shaker(r, HighSampleRate, 0.5, 0.001, 0.07, 5500, 3, 0.03), HighSampleRate);
            var cowbell = G("Cowbell", r => Struck(r, SampleRate, 0.45, 0.4, 2000, 562, 1.0, 0.12, 845, 0.8, 0.1, 1690, 0.25, 0.05, 2400, 0.12, 0.03));
            var vibraslap = G("Vibraslap", r =>
            {
                var len = (int)(0.9 * SampleRate);
                var o = new float[len];
                for (var k = 0; k < 26; k++)
                {
                    var hit = Struck(r, SampleRate, 0.08, 0.6, 3500, 2900, 0.6, 0.015, 1900, 0.4, 0.02);
                    MixInto(o, hit, Math.Exp(-k * 0.11), (int)(k * SampleRate / 29.0));
                }
                FadeOut(o, len / 5);
                return o;
            });
            var bongoHi = G("Bongo Hi", r => Drum(r, 400, 1.25, 0.012, 0.11, 0.25, 3500, 0.5));
            var bongoLo = G("Bongo Lo", r => Drum(r, 300, 1.25, 0.012, 0.14, 0.25, 3000, 0.5));
            var congaMute = G("Conga Mute", r => Drum(r, 360, 1.15, 0.01, 0.035, 0.35, 2500, 0.6));
            var congaOpen = G("Conga Open", r => Drum(r, 330, 1.15, 0.012, 0.2, 0.2, 2500, 0.4));
            var congaLow = G("Conga Low", r => Drum(r, 225, 1.15, 0.015, 0.26, 0.2, 2000, 0.4));
            var timbaleHi = G("Timbale Hi", r => Struck(r, SampleRate, 0.7, 0.6, 4000, 480, 1.0, 0.22, 1105, 0.4, 0.15, 1730, 0.3, 0.1, 2650, 0.2, 0.08));
            var timbaleLo = G("Timbale Lo", r => Struck(r, SampleRate, 0.8, 0.6, 3500, 340, 1.0, 0.26, 780, 0.4, 0.17, 1225, 0.3, 0.12, 1880, 0.2, 0.08));
            var agogoHi = G("Agogo Hi", r => Struck(r, SampleRate, 0.5, 0.3, 3000, 910, 1.0, 0.25, 2300, 0.45, 0.12, 3820, 0.2, 0.06));
            var agogoLo = G("Agogo Lo", r => Struck(r, SampleRate, 0.55, 0.3, 3000, 620, 1.0, 0.28, 1570, 0.45, 0.14, 2600, 0.2, 0.07));
            var cabasa = G("Cabasa", r => Shaker(r, HighSampleRate, 0.28, 0.006, 0.06, 4500, 4, 0.012), HighSampleRate);
            var maracas = G("Maracas", r => Shaker(r, HighSampleRate, 0.14, 0.003, 0.025, 5500), HighSampleRate);
            var whistleShort = G("Whistle Short", r => Whistle(r, 0.18, 2350));
            var whistleLong = G("Whistle Long", r => Whistle(r, 0.75, 2350));
            var guiroShort = G("Guiro Short", r => Guiro(r, 0.16, 7));
            var guiroLong = G("Guiro Long", r => Guiro(r, 0.55, 26));
            var claves = G("Claves", r => Struck(r, SampleRate, 0.25, 0.3, 4000, 2500, 1.0, 0.045, 6100, 0.15, 0.02));
            var woodHi = G("Wood Block Hi", r => Struck(r, SampleRate, 0.25, 0.6, 4000, 1050, 1.0, 0.035, 2650, 0.4, 0.015));
            var woodLo = G("Wood Block Lo", r => Struck(r, SampleRate, 0.28, 0.6, 3500, 760, 1.0, 0.04, 1950, 0.4, 0.017));
            var cuicaMute = G("Cuica Mute", r => Cuica(r, 0.18, 480, 720, 0.04));
            var cuicaOpen = G("Cuica Open", r => Cuica(r, 0.45, 640, 360, 0.12));
            var triMute = G("Triangle Mute", r => Struck(r, HighSampleRate, 0.25, 0.3, 8000, 1250, 1, 0.07, 3650, 0.6, 0.06, 7140, 0.5, 0.05, 11060, 0.35, 0.04), HighSampleRate);
            var triOpen = G("Triangle Open", r => Struck(r, HighSampleRate, 1.2, 0.3, 8000, 1250, 1, 1.6, 3650, 0.6, 1.1, 7140, 0.5, 0.8, 11060, 0.35, 0.6), HighSampleRate);
            // GS extensions 27–34 and 82–87.
            var highQ = G("High Q", r => Sweep(r, 0.12, 1800, 250, 0.05));
            var slap = G("Slap", r => Struck(r, SampleRate, 0.15, 1.5, 1500, 210, 0.8, 0.04, 520, 0.3, 0.02));
            var scratchPush = G("Scratch Push", r => Scratch(r, 0.16, true));
            var scratchPull = G("Scratch Pull", r => Scratch(r, 0.2, false));
            var sticks = G("Sticks", r => Struck(r, SampleRate, 0.12, 0.8, 3000, 2200, 1, 0.025, 4700, 0.4, 0.012));
            var squareClick = G("Square Click", r =>
            {
                var o = new float[(int)(0.02 * SampleRate)];
                for (var i = 0; i < o.Length; i++) o[i] = (float)((i / 7 % 2 == 0 ? 1 : -1) * Math.Exp(-i / 80.0));
                return o;
            });
            var metroClick = G("Metronome Click", r => Struck(r, SampleRate, 0.06, 1.0, 3000, 3000, 0.6, 0.008));
            var metroBell = G("Metronome Bell", r => Struck(r, SampleRate, 0.6, 0.2, 5000, 2800, 1, 0.3, 7300, 0.4, 0.15));
            var shaker = G("Shaker", r => Shaker(r, HighSampleRate, 0.2, 0.02, 0.05, 5000, 2, 0.06), HighSampleRate);
            var jingle = G("Jingle Bell", r =>
            {
                var len = (int)(0.7 * HighSampleRate);
                var o = new float[len];
                for (var k = 0; k < 9; k++)
                {
                    var f = 3000 + 3000 * r.Next();
                    var b = Struck(r, HighSampleRate, 0.4, 0.2, 9000, f, 1, 0.12, f * 2.3, 0.5, 0.06);
                    MixInto(o, b, 0.4 + 0.6 * r.Next(), (int)(r.Next() * 0.08 * HighSampleRate));
                }
                FadeOut(o, len / 5);
                return o;
            }, HighSampleRate);
            var belltree = G("Belltree", r =>
            {
                var len = (int)(1.2 * HighSampleRate);
                var o = new float[len];
                for (var k = 0; k < 14; k++)
                {
                    var f = 5200 * Math.Pow(0.92, k);
                    var b = Struck(r, HighSampleRate, 0.6, 0.1, 9000, f, 1, 0.3, f * 2.76, 0.3, 0.15);
                    MixInto(o, b, 0.6, (int)(k * 0.045 * HighSampleRate));
                }
                FadeOut(o, len / 4);
                return o;
            }, HighSampleRate);
            var castanets = G("Castanets", r =>
            {
                var o = new float[(int)(0.12 * SampleRate)];
                var a = Struck(r, SampleRate, 0.05, 0.8, 2200, 1800, 1, 0.01, 4100, 0.5, 0.006);
                MixInto(o, a, 1.0);
                MixInto(o, a, 0.7, (int)(0.022 * SampleRate));
                return o;
            });
            var surdoMute = G("Surdo Mute", r => Drum(r, 78, 1.3, 0.02, 0.09, 0.15, 1500, 0.5));
            var surdoOpen = G("Surdo Open", r => Drum(r, 76, 1.25, 0.025, 0.35, 0.12, 1500, 0.5));

            var standard = new Dictionary<int, DrumNote>
            {
                [27] = D(highQ, 0, -4), [28] = D(slap, 0.1, -3), [29] = D(scratchPush, -0.2, -4), [30] = D(scratchPull, -0.2, -4),
                [31] = D(sticks, 0, -3), [32] = D(squareClick, 0, -8), [33] = D(metroClick, 0, -4), [34] = D(metroBell, 0, -4),
                [35] = D(kickAcoustic, 0, -2), [36] = D(kick1, 0, -2), [37] = D(sideStick, 0, 0), [38] = D(snare, 0, 0),
                [39] = D(clap, 0.05, -1), [40] = D(snareElec, 0, 0),
                [41] = D(toms[0], 0.35, -3), [43] = D(toms[1], 0.25, -3), [45] = D(toms[2], 0.1, -3), [47] = D(toms[3], -0.05, -3), [48] = D(toms[4], -0.2, -3), [50] = D(toms[5], -0.35, -3),
                [42] = D(hhClosed, -0.3, -1, 2.0, 1), [44] = D(hhPedal, -0.3, -2, 2.0, 1), [46] = D(hhOpen, -0.3, -2, 3.0, 1),
                [49] = D(crash1, -0.4, -3, 6), [51] = D(ride1, 0.35, -4, 6), [52] = D(china, 0.5, -4, 6), [53] = D(rideBell, 0.35, -4, 6),
                [54] = D(tambourine, 0.2, -4), [55] = D(splash, -0.45, -4, 5), [56] = D(cowbell, 0.25, -5), [57] = D(crash2, 0.4, -3, 6),
                [58] = D(vibraslap, 0.3, -5, 4), [59] = D(ride2, 0.3, -4, 6),
                [60] = D(bongoHi, 0.25, -3), [61] = D(bongoLo, 0.35, -3), [62] = D(congaMute, -0.25, -3), [63] = D(congaOpen, -0.25, -3),
                [64] = D(congaLow, -0.35, -3), [65] = D(timbaleHi, 0.2, -4), [66] = D(timbaleLo, 0.3, -4), [67] = D(agogoHi, 0.3, -5),
                [68] = D(agogoLo, 0.2, -5), [69] = D(cabasa, -0.4, -5), [70] = D(maracas, 0.45, -5),
                [71] = D(whistleShort, -0.3, -8, 0.1, 3), [72] = D(whistleLong, -0.3, -8, 0.15, 3),
                [73] = D(guiroShort, 0.3, -5, 1, 4), [74] = D(guiroLong, 0.3, -5, 1, 4), [75] = D(claves, 0.35, -5),
                [76] = D(woodHi, 0.25, -4), [77] = D(woodLo, 0.35, -4), [78] = D(cuicaMute, -0.25, -5, 1, 5), [79] = D(cuicaOpen, -0.25, -5, 1, 5),
                [80] = D(triMute, 0.4, -6, 1, 2), [81] = D(triOpen, 0.4, -6, 4, 2),
                [82] = D(shaker, -0.35, -5), [83] = D(jingle, 0.3, -5, 3), [84] = D(belltree, 0.4, -6, 4), [85] = D(castanets, 0.3, -4),
                [86] = D(surdoMute, -0.2, -2, 2, 6), [87] = D(surdoOpen, -0.2, -2, 3, 6),
            };
            Kit(c, 0, "Standard Kit", standard, 0.15);

            // Room: same instruments, toms and kick a little lower and roomier.
            var room = new Dictionary<int, DrumNote>(standard);
            foreach (var k in new[] { 35, 36, 41, 43, 45, 47, 48, 50 }) { var d = room[k]; d.Coarse = -1; room[k] = d; }
            Kit(c, 8, "Room Kit", room, 0.4);

            // Power: bigger, driven kick and fat snare.
            var powerKick = G("Kick Power", r => Kick(r, 45, 2.6, 0.05, 0.4, 0.6, 2.4));
            var powerSnare = G("Snare Power", r => Snare(r, 170, 0.1, 0.2, 1.1, 4000, 0.7));
            var power = new Dictionary<int, DrumNote>(standard) { [35] = D(powerKick), [36] = D(powerKick, 0, 0, 2, 0, 1), [38] = D(powerSnare, 0, -1), [40] = D(powerSnare, 0, -1, 2, 0, 1) };
            foreach (var k in new[] { 41, 43, 45, 47, 48, 50 }) { var d = power[k]; d.Coarse = -2; power[k] = d; }
            Kit(c, 16, "Power Kit", power, 0.3);

            // Electronic: synth kick, gated snare and sweeping toms.
            var elecKick = G("Kick Electronic", r => Kick(r, 52, 3.5, 0.03, 0.45, 0.4, 2.0));
            var elecSnare = G("Snare Electronic", r => Snare(r, 200, 0.08, 0.15, 1.3, 3500, 0.32));
            var elecToms = ElectronicToms(c).Samples;
            var electronic = new Dictionary<int, DrumNote>(standard) { [35] = D(elecKick), [36] = D(elecKick, 0, 0, 2, 0, 1), [38] = D(elecSnare, 0, -1), [40] = D(elecSnare, 0, -1, 2, 0, 2) };
            int[] tomKeys = { 41, 43, 45, 47, 48, 50 };
            for (var i = 0; i < 6; i++) electronic[tomKeys[i]] = TunedTom(elecToms, TomNotes[i] + 2, standard[tomKeys[i]].Pan);
            Kit(c, 24, "Electronic Kit", electronic, 0.2);

            // Analog: the classic drum-machine recipes (long sine kick, two-tone snare, square-cluster hats and cowbell).
            var anKick = G("Kick Analog", r => Kick(r, 50, 1.6, 0.012, 0.6, 0.1, 0));
            var anSnare = G("Snare Analog", r => Snare(r, 238, 0.06, 0.08, 0.8, 7000, 0.35));
            var anClap = G("Clap Analog", r => Clap(r, 0.5, 4, 0.15));
            var anHhC = G("HiHat Analog Closed", r => HiHat(r, 0.018, 0.12), HighSampleRate);
            var anHhO = G("HiHat Analog Open", r => HiHat(r, 0.25, 0.9), HighSampleRate);
            var anCym = G("Cymbal Analog", r => Cymbal(r, HighSampleRate, 1.4, 0.55, 5000, 0), HighSampleRate);
            var anCow = G("Cowbell Analog", r => Struck(r, SampleRate, 0.35, 0, 1000, 540, 1, 0.09, 800, 1, 0.09, 1620, 0.15, 0.05));
            var anClave = G("Clave Analog", r => Struck(r, SampleRate, 0.12, 0, 1000, 2500, 1, 0.02));
            var anToms = c.Set("Drum Toms Analog", Roots(41, 48, 55), (note, rng) => OneShot(Drum(rng, NoteHz(note), 1.25, 0.02, 0.22, 0.02, 3000, 0), SampleRate, note)).Samples;
            var analog = new Dictionary<int, DrumNote>(standard)
            {
                [35] = D(anKick), [36] = D(anKick, 0, 0, 2, 0, 2), [38] = D(anSnare, 0, -1), [40] = D(anSnare, 0, -1, 2, 0, 2), [39] = D(anClap, 0.05, -2),
                [42] = D(anHhC, -0.3, -3, 2, 1), [44] = D(anHhC, -0.3, -5, 2, 1), [46] = D(anHhO, -0.3, -3, 3, 1),
                [49] = D(anCym, -0.4, -4, 6), [56] = D(anCow, 0.25, -5), [75] = D(anClave, 0.35, -5),
            };
            for (var i = 0; i < 6; i++) analog[tomKeys[i]] = TunedTom(anToms, TomNotes[i] + 1, standard[tomKeys[i]].Pan);
            Kit(c, 25, "Analog Kit", analog, 0.15);

            // Jazz: tuned-up, lighter kick; otherwise standard.
            var jazz = new Dictionary<int, DrumNote>(standard) { [35] = D(kickAcoustic, 0, -2, 2, 0, 3), [36] = D(kick1, 0, -2, 2, 0, 2) };
            Kit(c, 32, "Jazz Kit", jazz, 0.25);

            // Brush: brushed snares (soft taps and swishes).
            var brushTap = G("Brush Tap", r => Snare(r, 190, 0.03, 0.12, 0.9, 3500, 0.4));
            var brushSlap = G("Brush Slap", r => Snare(r, 200, 0.02, 0.07, 1.0, 4000, 0.3));
            var brushSwirl = G("Brush Swirl", r => Shaker(r, SampleRate, 0.9, 0.25, 0.3, 2500));
            var brush = new Dictionary<int, DrumNote>(jazz) { [38] = D(brushTap, 0, -3), [40] = D(brushSwirl, 0, -4), [39] = D(brushSlap, 0.05, -3) };
            Kit(c, 40, "Brush Kit", brush, 0.25);

            // Orchestra: concert bass drum, timpani on keys 41–53, concert cymbals.
            var concertBd = G("Concert Bass Drum", r => Drum(r, 42, 1.2, 0.05, 0.6, 0.08, 400, 0.6, SampleRate, 1.4));
            var orchestra = new Dictionary<int, DrumNote>(standard) { [35] = D(concertBd, 0, 0, 4), [36] = D(concertBd, 0, 0, 4, 0, 2) };
            for (var k = 41; k <= 53; k++) orchestra.Remove(k);
            orchestra[49] = D(crash2, -0.3, -2, 8);
            orchestra[57] = D(crash1, 0.3, -2, 8);
            Kit(c, 48, "Orchestra Kit", orchestra, 0.45, new Layer
            {
                Set = c.Set("Timpani", Roots(36, 48, 60), (n, r) => throw new InvalidOperationException("Timpani must already exist.")),
                KeyLo = 41, KeyHi = 53, Decay = 14, SustainDb = -100, Release = 2.5, Reverb = 0.45, VolumeDb = -2,
            });
        }

        /// <summary>Natural pitches (MIDI notes) of the six GM toms, low floor to high.</summary>
        private static readonly int[] TomNotes = { 40, 43, 46, 49, 52, 55 };

        private static SampleSet StandardToms(Context c) => c.Set("Drum Toms", TomNotes, (note, rng) =>
        {
            var i = Array.IndexOf(TomNotes, note);
            return OneShot(Drum(rng, NoteHz(note), 1.5, 0.035, 0.24 - 0.02 * i, 0.12, 2500, 0.8), SampleRate, note);
        });

        private static SampleSet ElectronicToms(Context c) => c.Set("Drum Toms Electronic", Roots(42, 49, 56), (note, rng) =>
            OneShot(Drum(rng, NoteHz(note), 2.2, 0.08, 0.24, 0.05, 4000, 0.2), SampleRate, note));

        /// <summary>A tom from a pitched set, transposed to sound at <paramref name="targetNote"/> when played on its kit key.</summary>
        private static DrumNote TunedTom(List<Gen> samples, int targetNote, double pan)
        {
            var best = samples[0];
            foreach (var g in samples) if (Math.Abs(g.Root - targetNote) < Math.Abs(best.Root - targetNote)) best = g;
            return D(best, pan, 0, 2, 0, targetNote - best.Root);
        }

        private static void Kit(Context c, int program, string name, Dictionary<int, DrumNote> notes, double reverb, params Layer[] extra)
        {
            var layers = new List<Layer>();
            var keys = new List<int>(notes.Keys);
            keys.Sort();
            foreach (var key in keys)
            {
                var n = notes[key];
                layers.Add(new Layer
                {
                    Sample = n.Sample, KeyLo = key, KeyHi = key, RootOverride = key, Coarse = n.Coarse, Pan = n.Pan, VolumeDb = n.VolumeDb,
                    Release = n.Release, ExclusiveClass = n.Exclusive, Reverb = reverb, Attack = 0.001,
                });
            }
            layers.AddRange(extra);
            Program(c, 128, program, name, layers.ToArray());
        }
    }
}
