// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    public sealed partial class MT32PcmBank
    {
        private const double C4 = 261.6255653;

        private void GenerateAttacks()
        {
            // Piano: slightly inharmonic, two detuned strings per partial, hammer thump.
            var b = Buf(1.3);
            for (var k = 1; k <= 22; k++)
            {
                var f = k * C4 * Math.Sqrt(1 + 0.0004 * k * k);
                var a = Math.Pow(k, -0.95) * (k == 1 ? 0.8 : 1.0);
                var tau = 1.5 / (1 + 0.28 * k);
                AddSine(b, f * 1.0005, a * 0.5, tau, 0, k * 0.7);
                AddSine(b, f * 0.9995, a * 0.5, tau * 1.1, 0, k * 1.9);
            }
            AddNoise(b, 101, 0.25, 0.015, 0, 2500);
            Envelope(b, 0.002, 100);
            Set(MT32Pcm.PianoAttack, "Piano Atk", b, 60);

            // Electric piano: soft fundamental, bright metallic tine at the front.
            b = Buf(1.5);
            AddSine(b, C4, 1.0, 1.2);
            AddSine(b, C4 * 2, 0.22, 0.5, 0, 0.5);
            AddSine(b, C4 * 7.1, 0.35, 0.05, 0, 1);
            AddSine(b, C4 * 14.2, 0.12, 0.02, 0, 2);
            Envelope(b, 0.001, 100);
            Set(MT32Pcm.EPianoTine, "EPiano Atk", b, 60);

            // Flute chiff: breathy noise around the second harmonic as the tone speaks (C5).
            b = Buf(0.28);
            var c5 = C4 * 2;
            AddNoise(b, 102, 0.8, 0.04, 0, 0, 0.003, 0, c5 * 2, 3);
            AddNoise(b, 103, 0.3, 0.06, 2000, 7000, 0.005);
            {
                var tone = Buf(0.28);
                AddSine(tone, c5, 0.7, 0);
                AddSine(tone, c5 * 2, 0.2, 0);
                for (var i = 0; i < tone.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    tone[i] *= (float)(Math.Min(1.0, t / 0.06) * Math.Exp(-Math.Max(0, t - 0.06) / 0.08));
                }
                Mix(b, tone, 1f);
            }
            Set(MT32Pcm.FluteChiff, "Flute Atk", b, 72);

            // Bow scrape: rosin noise excited through a comb tuned to the string.
            b = Buf(0.35);
            {
                var rng = new Rng(104);
                var delay = (int)Math.Round(SampleRate / C4);
                var line = new float[delay];
                var lp = new Dsp.Biquad(); lp.Set(Dsp.BiquadType.LowPass, SampleRate, 3500, 0.7f);
                var w = 0;
                for (var i = 0; i < b.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    var x = rng.Next() * (float)(Math.Min(1.0, t / 0.02) * Math.Exp(-t / 0.12));
                    var y = x + 0.93f * line[w];
                    line[w] = y;
                    if (++w >= delay) w = 0;
                    b[i] = lp.Process(y);
                }
            }
            Set(MT32Pcm.BowScrape, "Bow Atk", b, HzNote(SampleRate / Math.Round(SampleRate / C4)));

            // Brass blat: a sawtooth that scoops up in pitch while its filter snaps open.
            b = Buf(0.3);
            {
                double ph = 0;
                var lp = new Dsp.Biquad();
                for (var i = 0; i < b.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    var f = C4 * Math.Pow(2, -1.5 * Math.Exp(-t / 0.015) / 12);
                    ph += f / SampleRate; if (ph >= 1) ph -= 1;
                    if ((i & 31) == 0) lp.Set(Dsp.BiquadType.LowPass, SampleRate, (float)(600 + 4000 * (1 - Math.Exp(-t / 0.03))), 1.6f);
                    var env = Math.Min(1, t / 0.008) * (0.45 + 0.55 * Math.Exp(-t / 0.06)) * (t > 0.2 ? Math.Max(0, 1 - (t - 0.2) / 0.1) : 1);
                    b[i] = (float)(lp.Process((float)(2 * ph - 1)) * env);
                }
            }
            Set(MT32Pcm.BrassBlat, "Brass Atk", b, 60);

            // Plucked strings (Karplus–Strong).
            const double e3 = 164.8138, e2 = 82.4069;
            b = Pluck(e3, 1.6, 2.2, 0.6, 0.18, 105);
            Envelope(b, 0.001, 100);
            Set(MT32Pcm.GuitarPluck, "Guitar Atk", b, 52);

            b = Pluck(e2, 1.0, 1.4, 0.95, 0.08, 106);
            AddSine(b, e2, 0.6, 0.05);
            AddNoise(b, 107, 0.3, 0.004, 1500);
            Set(MT32Pcm.BassSlap, "Slap Atk", b, 40);

            b = Pluck(e2, 1.4, 1.8, 0.25, 0.2, 108);
            Set(MT32Pcm.BassFinger, "Bass Atk", b, 40);

            // Church-bell strike (C5): hum, prime, tierce, quint, nominal and upper partials.
            b = Buf(2.6);
            double[] br = { 0.5, 1, 1.19, 1.5, 2.0, 2.51, 2.66, 3.01, 4.1 };
            double[] bt = { 2.6, 2.2, 1.8, 1.5, 1.2, 0.9, 0.8, 0.6, 0.4 };
            for (var i = 0; i < br.Length; i++) AddSine(b, c5 * br[i], 1.0 / (1 + 0.35 * i), bt[i], 0, i);
            AddNoise(b, 109, 0.15, 0.004, 2000);
            Set(MT32Pcm.BellStrike, "Bell Atk", b, 72);

            // Wooden mallet tick.
            b = Buf(0.15);
            AddSine(b, c5, 1.0, 0.03);
            AddSine(b, c5 * 3.9, 0.3, 0.01);
            AddNoise(b, 110, 0.3, 0.003, 0, 4000);
            Set(MT32Pcm.MalletWood, "Mallet Atk", b, 72);

            // Mallet instruments.
            b = Buf(2.5);
            AddSine(b, c5, 1.0, 2.2); AddSine(b, c5 * 4, 0.25, 0.4); AddSine(b, c5 * 10, 0.05, 0.08);
            AddNoise(b, 111, 0.08, 0.003, 0, 3000);
            Set(MT32Pcm.Vibraphone, "Vibes", b, 72);

            b = Buf(0.9);
            AddSine(b, c5, 1.0, 0.5); AddSine(b, c5 * 4, 0.2, 0.12); AddSine(b, c5 * 9.2, 0.06, 0.03);
            AddNoise(b, 112, 0.1, 0.004, 0, 2500);
            Set(MT32Pcm.Marimba, "Marimba", b, 72);

            var c6 = C4 * 4;
            b = Buf(0.55);
            AddSine(b, c6, 1.0, 0.25); AddSine(b, c6 * 3, 0.5, 0.12); AddSine(b, c6 * 6, 0.2, 0.05);
            AddNoise(b, 113, 0.15, 0.002, 2000);
            Set(MT32Pcm.Xylophone, "Xylophone", b, 84);

            b = Buf(1.6);
            AddSine(b, c6, 1.0, 1.2); AddSine(b, c6 * 2.76, 0.4, 0.6); AddSine(b, c6 * 5.4, 0.2, 0.3); AddSine(b, c6 * 8.9, 0.1, 0.1);
            Set(MT32Pcm.Glockenspiel, "Glock", b, 84);

            b = Buf(3.0);
            double[] tb = { 1, 2.02, 2.98, 4.16, 5.43, 6.79 }, tbA = { 0.6, 1.0, 0.7, 0.45, 0.25, 0.15 }, tbT = { 3, 2.6, 2.0, 1.5, 1.0, 0.7 };
            for (var i = 0; i < tb.Length; i++) AddSine(b, c5 * tb[i] / 2, tbA[i], tbT[i], 0, i * 0.9);
            AddNoise(b, 114, 0.1, 0.004, 2500);
            Set(MT32Pcm.TubularBell, "Tube Bell", b, 72);

            b = Pluck(C4, 1.8, 2.0, 0.55, 0.3, 115);
            Set(MT32Pcm.HarpPluck, "Harp Atk", b, 60);

            b = Pluck(C4, 1.4, 1.6, 0.85, 0.1, 116);
            Set(MT32Pcm.KotoPluck, "Koto Atk", b, 60);

            // Sitar: bright pluck with a buzzing bridge and sympathetic strings.
            b = Pluck(C4, 1.8, 2.0, 0.9, 0.12, 117);
            {
                var sym = Pluck(C4 * 1.5, 1.8, 2.5, 0.7, 0.3, 118);
                var oct = Pluck(C4 * 2, 1.8, 2.5, 0.7, 0.3, 119);
                Normalise(b, 1f);
                for (var i = 0; i < b.Length; i++)
                {
                    var x = b[i];
                    var buzz = (float)Math.Tanh(4 * x) - x * 0.5f;
                    b[i] = x * 0.5f + buzz * 0.5f + sym[i] * 0.08f + oct[i] * 0.06f;
                }
            }
            Set(MT32Pcm.SitarPluck, "Sitar Atk", b, 60);

            b = Pluck(C4, 1.4, 1.5, 0.95, 0.12, 120);
            Set(MT32Pcm.HarpsiPluck, "Harpsi Atk", b, 60);

            b = Pluck(C4, 0.6, 0.6, 1.0, 0.08, 121);
            Set(MT32Pcm.ClavPluck, "Clavi Atk", b, 60);

            b = Pluck(C4, 0.5, 0.45, 0.3, 0.25, 122);
            Set(MT32Pcm.Pizzicato, "Pizz Atk", b, 60);

            // Steel drum: beating harmonic pairs.
            b = Buf(1.2);
            for (var k = 1; k <= 3; k++) { AddSine(b, c5 * k * 1.002, 0.5 / k, 0.8 / k, 0, k); AddSine(b, c5 * k * 0.998, 0.5 / k, 0.7 / k, 0, 2 * k); }
            Envelope(b, 0.004, 100);
            Set(MT32Pcm.SteelDrum, "Steel Drum", b, 72);

            b = Buf(0.25);
            AddNoise(b, 123, 1.0, 0.06);
            Set(MT32Pcm.NoiseBurst, "Noise Burst", b, 60);

            b = Buf(0.4);
            AddNoise(b, 124, 1.0, 0.2, 0, 0, 0.04, 0, 1200, 0.8);
            Set(MT32Pcm.BreathNoise, "Breath", b, 60);

            b = Buf(0.03);
            AddNoise(b, 125, 1.0, 0.002, 1000);
            Set(MT32Pcm.Click, "Click", b, 60);

            b = Buf(0.25);
            AddSine(b, 60, 1.0, 0.08);
            AddNoise(b, 126, 0.4, 0.02, 0, 300);
            Set(MT32Pcm.Thump, "Thump", b, 60);

            // Bird chirp: two rising whistles.
            b = Buf(0.26);
            {
                double ph = 0;
                for (var i = 0; i < b.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    var tc = t < 0.12 ? t : t - 0.13;
                    var f = 2500 + 2000 * Math.Min(1, Math.Max(0, tc) / 0.07);
                    ph += TwoPi * f / SampleRate;
                    var env = tc < 0 ? 0 : Math.Sin(Math.PI * Math.Min(1, tc / 0.11));
                    b[i] = (float)(Math.Sin(ph) * env);
                }
            }
            Set(MT32Pcm.BirdChirp, "Bird", b, 60);

            b = Buf(1.0);
            AddSine(b, c5, 1.0, 0.7); AddSine(b, c5 * 5.9, 0.25, 0.04); AddSine(b, c5 * 2.01, 0.08, 0.3);
            Set(MT32Pcm.Kalimba, "Kalimba", b, 72);

            b = Buf(0.025);
            AddNoise(b, 127, 1.0, 0.003, 500, 6000);
            AddSine(b, 1900, 0.4, 0.004);
            Set(MT32Pcm.OrganClick, "Organ Clik", b, 60);

            // Reed attack: odd-heavy buzz growing through a formant.
            b = Buf(0.18);
            {
                double ph = 0;
                var bp = new Dsp.Biquad(); bp.Set(Dsp.BiquadType.BandPass, SampleRate, 1400, 1.2f);
                for (var i = 0; i < b.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    ph += C4 / SampleRate; if (ph >= 1) ph -= 1;
                    var x = (float)(ph < 0.35 ? 1 : -1) * (float)(Math.Min(1, t / 0.03) * Math.Exp(-t / 0.08));
                    b[i] = bp.Process(x) * 2 + x * 0.3f;
                }
            }
            Set(MT32Pcm.ReedAttack, "Reed Atk", b, 60);

            b = Buf(1.2);
            AddSine(b, c6, 1.0, 0.9); AddSine(b, c6 * 4, 0.2, 0.15); AddSine(b, c6 * 2, 0.1, 0.4);
            AddNoise(b, 128, 0.05, 0.003, 3000);
            Set(MT32Pcm.Celesta, "Celesta", b, 84);

            // Whistle: looped sine at C7 (integer-Hz partials make the 1 s loop seamless).
            b = Buf(1.0);
            AddSine(b, 2093, 1.0, 0);
            AddSine(b, 4186, 0.04, 0);
            AddLoopNoise(b, 129, 0.05, 1800, 3000);
            SetLoop(MT32Pcm.Whistle, "Whistle", b, HzNote(2093));
        }

        private void GenerateLoops()
        {
            const double f0 = 262; // integer Hz: every partial completes whole cycles in the 1 s loop
            var root = HzNote(f0);
            var root72 = HzNote(523);

            SetLoop(MT32Pcm.ChoirAah, "Choir Aah", Ensemble(f0, new[] { -1, 0, 1, 2 }, 9000, (f, k) => Formant(f, 730, 90, 1, 1090, 110, 0.5, 2440, 160, 0.25) / Math.Sqrt(k), 201), root);
            SetLoop(MT32Pcm.ChoirOoh, "Choir Ooh", Ensemble(f0, new[] { -1, 0, 1, 2 }, 6000, (f, k) => Formant(f, 300, 60, 1, 870, 90, 0.3, 2240, 120, 0.1) / Math.Sqrt(k), 202), root);
            var str = Ensemble(f0, new[] { -2, -1, 0, 1, 2 }, 9000, (f, k) => 1.0 / k / (1 + Math.Pow(f / 3000, 2)), 203);
            AddLoopNoise(str, 204, 0.02, 2000, 5000);
            SetLoop(MT32Pcm.Strings, "Strings", str, root);

            var fl = Ensemble(523, new[] { 0 }, 8000, (f, k) => k == 1 ? 1 : k == 2 ? 0.25 : k == 3 ? 0.12 : k == 4 ? 0.05 : 0, 205);
            AddLoopNoise(fl, 206, 0.06, 500, 3000);
            SetLoop(MT32Pcm.FluteLoop, "Flute Loop", fl, root72);

            SetLoop(MT32Pcm.ReedLoop, "Reed Loop", Ensemble(f0, new[] { 0 }, 9000, (f, k) => Math.Pow(k, -0.7) * (0.3 + Formant(f, 1500, 500, 1, 3000, 600, 0.4, 0, 1, 0)), 207), root);
            SetLoop(MT32Pcm.BrassLoop, "Brass Loop", Ensemble(f0, new[] { -1, 1 }, 9000, (f, k) => Math.Pow(k, -0.6) / (1 + Math.Pow(f / 2500, 2)), 208), root);

            var org = Buf(1.0);
            double[] drawF = { 0.5, 1, 1.5, 2, 3, 4, 8 }, drawA = { 0.8, 1, 0.8, 0.5, 0.3, 0.3, 0.2 };
            for (var i = 0; i < drawF.Length; i++) AddSine(org, f0 * drawF[i], drawA[i], 0, 0, i);
            SetLoop(MT32Pcm.OrganLoop, "Organ Loop", org, root);

            var pipe = Ensemble(f0, new[] { -1, 1 }, 10000, (f, k) =>
                k == 1 ? 1 : k == 2 ? 0.6 : k == 3 ? 0.4 : k == 4 ? 0.35 : k == 5 ? 0.15 : k == 6 ? 0.2 : k == 8 ? 0.15 : k == 12 ? 0.08 : k == 16 ? 0.06 : 0.02, 209);
            AddLoopNoise(pipe, 210, 0.01, 300, 2000);
            SetLoop(MT32Pcm.PipeOrganLoop, "Pipe Loop", pipe, root);

            SetLoop(MT32Pcm.AccordionLoop, "Accordion", Ensemble(f0, new[] { 0, 4 }, 8000, (f, k) => Math.Pow(k, -0.5) / (1 + Math.Pow(f / 4000, 2)), 211), root);

            var vib = Buf(1.0);
            AddSine(vib, 523, 1.0, 0); AddSine(vib, 2092, 0.15, 0);
            for (var i = 0; i < vib.Length; i++) vib[i] *= (float)(1 - 0.35 * (0.5 + 0.5 * Math.Cos(TwoPi * 6 * i / SampleRate)));
            SetLoop(MT32Pcm.VibesLoop, "Vibes Loop", vib, root72);

            SetLoop(MT32Pcm.EPianoLoop, "EPno Loop", Ensemble(f0, new[] { 0 }, 4000, (f, k) => k == 1 ? 1 : k == 2 ? 0.15 : k == 3 ? 0.05 : 0, 212), root);

            var bl = Buf(1.0);
            double[] bf = { 523, 1259, 1680, 2210, 2894 }, ba = { 1, 0.6, 0.4, 0.25, 0.15 };
            for (var i = 0; i < bf.Length; i++) AddSine(bl, bf[i], ba[i], 0, 0, i);
            SetLoop(MT32Pcm.BellLoop, "Bell Loop", bl, root72);

            var gl = Buf(1.0);
            AddSine(gl, 1047, 1.0, 0); AddSine(gl, 2429, 0.3, 0); AddSine(gl, 4397, 0.1, 0);
            SetLoop(MT32Pcm.GlassLoop, "Glass Loop", gl, HzNote(1047));

            var wn = Buf(1.0);
            AddLoopNoise(wn, 213, 1.0, 0, 0);
            SetLoop(MT32Pcm.WhiteNoise, "White Noise", wn, 60);

            var pn = Buf(1.0);
            {
                var rng = new Rng(214);
                double p0 = 0, p1 = 0, p2 = 0;
                for (var i = 0; i < pn.Length; i++)
                {
                    var w = rng.Next();
                    p0 = 0.99765 * p0 + w * 0.0990460;
                    p1 = 0.96300 * p1 + w * 0.2965164;
                    p2 = 0.57000 * p2 + w * 1.0526913;
                    pn[i] = (float)(p0 + p1 + p2 + w * 0.1848);
                }
            }
            SetLoop(MT32Pcm.PinkNoise, "Pink Noise", pn, 60);

            var bn = Buf(1.0);
            AddLoopNoise(bn, 215, 1.0, 400, 2500);
            SetLoop(MT32Pcm.BreathLoop, "Breath Loop", bn, 60);

            // Single-cycle spectra (122 samples = 262.3 Hz at 32 kHz).
            SetCycle(MT32Pcm.SpecSine, "Sine", k => k == 1 ? 1 : 0);
            SetCycle(MT32Pcm.SpecTriangle, "Triangle", k => k % 2 == 1 ? ((k / 2) % 2 == 0 ? 1.0 : -1.0) / (k * k) : 0);
            SetCycle(MT32Pcm.SpecOdd, "Odd Harm", k => k % 2 == 1 && k <= 15 ? 1.0 / k : 0);
            SetCycle(MT32Pcm.SpecHollow, "Hollow", k => (k - 1) % 3 == 0 && k <= 13 ? 1.0 / Math.Sqrt(k) : 0);
            SetCycle(MT32Pcm.SpecBright, "Bright", k => k <= 24 ? Math.Pow(k, -0.5) : 0);
            SetCycle(MT32Pcm.SpecNasal, "Nasal", k => 1.0 / k + Formant(k * 262.3, 1200, 300, 0.8, 0, 1, 0, 0, 1, 0));
            SetCycle(MT32Pcm.SpecVox, "Vox", k => Formant(k * 262.3, 730, 90, 1, 1090, 110, 0.5, 2440, 160, 0.25) + 0.02 / k);
            SetCycle(MT32Pcm.SpecBassy, "Bassy", k => k == 1 ? 1 : k == 2 ? 0.5 : k == 3 ? 0.2 : 0);
            SetCycle(MT32Pcm.SpecBell, "Bell Spec", k => k == 1 || k == 3 || k == 5 || k == 8 || k == 13 || k == 21 ? 1.0 / Math.Sqrt(k) : 0);
            SetCycle(MT32Pcm.SpecPulse25, "Pulse 25%", k => k <= 24 ? Math.Sin(Math.PI * k * 0.25) / k : 0);
            SetCycle(MT32Pcm.SpecPulse12, "Pulse 12%", k => k <= 24 ? Math.Sin(Math.PI * k * 0.125) / k : 0);
            SetCycle(MT32Pcm.SpecSawSoft, "Saw Soft", k => k <= 24 ? 1.0 / k / (1 + (k / 8.0) * (k / 8.0)) : 0);
            SetCycle(MT32Pcm.SpecOrgan2, "Organ 2", k => k == 1 ? 1 : k == 2 ? 1 : k == 3 ? 0.8 : k == 4 ? 0.6 : k == 6 ? 0.5 : k == 8 ? 0.4 : 0);
            SetCycle(MT32Pcm.SpecOrgan3, "Organ 3", k => k == 1 ? 1 : k == 3 ? 0.9 : k == 2 ? 0.4 : 0);
            SetCycle(MT32Pcm.SpecClarinet, "Clarinet", k => k > 20 ? 0 : k % 2 == 1 ? Math.Pow(k, -1.2) : 0.04 / k);
            SetCycle(MT32Pcm.SpecOboe, "Oboe", k => k == 1 ? 0.4 : k == 2 ? 1 : k == 3 ? 0.9 : k == 4 ? 0.7 : k == 5 ? 0.5 : k == 6 ? 0.3 : k <= 12 ? 0.15 / (k - 5) : 0);

            SetLoop(MT32Pcm.PianoLoop, "Piano Loop", Ensemble(f0, new[] { 0, 1 }, 6000, (f, k) => Math.Pow(k, -1.1), 216), root);
            SetLoop(MT32Pcm.StringsBright, "Strings 2", Ensemble(f0, new[] { -3, -2, -1, 0, 1, 2, 3 }, 11000, (f, k) => 1.0 / k / (1 + Math.Pow(f / 6000, 2)), 217), root);
            SetLoop(MT32Pcm.SitarDrone, "Sitar Loop", Ensemble(f0, new[] { 0 }, 11000, (f, k) => Math.Pow(k, -0.4) * Math.Abs(Math.Sin(k * Math.PI * 0.13)), 218), root);
            SetLoop(MT32Pcm.HarmonicaLoop, "Harmonica", Ensemble(523, new[] { 0, 2 }, 9000, (f, k) => k == 1 ? 0.6 : k == 2 ? 1 : k == 3 ? 0.8 : Math.Pow(k, -1.0), 219), root72);
            var sax = Ensemble(f0, new[] { 0 }, 9000, (f, k) => Math.Pow(k, -0.5) * (0.2 + Formant(f, 1300, 400, 1, 2600, 500, 0.5, 0, 1, 0)), 220);
            AddLoopNoise(sax, 221, 0.03, 1500, 5000);
            SetLoop(MT32Pcm.SaxLoop, "Sax Loop", sax, root);
            var sh = Ensemble(523, new[] { 0 }, 4000, (f, k) => k == 1 ? 1 : k == 2 ? 0.2 : 0.02, 222);
            AddLoopNoise(sh, 223, 0.25, 400, 2500);
            SetLoop(MT32Pcm.ShakuhachiLoop, "Shakuhachi", sh, root72);
            var sho = Buf(1.0);
            double[] shoF = { 440, 494, 659, 740, 880 };
            for (var i = 0; i < shoF.Length; i++)
                for (var k = 1; k <= 6; k++) AddSine(sho, shoF[i] * k, 0.4 / (k * k), 0, 0, i + k);
            SetLoop(MT32Pcm.ShoLoop, "Sho Loop", sho, 69);
            var bot = Buf(1.0);
            AddSine(bot, f0, 1.0, 0);
            AddLoopNoise(bot, 224, 0.35, 0, 1500);
            SetLoop(MT32Pcm.BottleLoop, "Bottle Loop", bot, root);

            // Spectrum 17–40: deterministic pseudo-random harmonic recipes.
            for (var i = MT32Pcm.SpecRandomFirst; i < Count; i++)
            {
                var rng = new Rng((uint)(1000 + i * 7919));
                var count = 4 + (int)((rng.Next() + 1) * 10);
                var tilt = 0.3 + (rng.Next() + 1) * 0.6;
                var amps = new double[25];
                for (var k = 1; k <= 24; k++) amps[k] = k <= count ? Math.Pow(k, -tilt) * (0.2 + 0.8 * Math.Abs(rng.Next())) : 0;
                SetCycle(i, "Spectrum " + (i - MT32Pcm.SpecRandomFirst + 17), k => k < amps.Length ? amps[k] : 0);
            }
        }

        /// <summary>A 1 s seamless loop: <paramref name="voices"/> detuned (integer Hz offsets) harmonic series.</summary>
        private static float[] Ensemble(double f0, int[] voices, double maxHz, Func<double, int, double> amp, uint seed)
        {
            var b = Buf(1.0);
            var rng = new Rng(seed);
            foreach (var dv in voices)
            {
                var f = f0 + dv;
                for (var k = 1; k * f < Math.Min(maxHz, SampleRate * 0.45); k++)
                {
                    var a = amp(k * f, k);
                    if (Math.Abs(a) < 1e-4) continue;
                    AddSine(b, k * f, a / voices.Length, 0, 0, (rng.Next() + 1) * Math.PI);
                }
            }
            return b;
        }

        /// <summary>Sum of three resonance peaks (centre, bandwidth, gain).</summary>
        private static double Formant(double f, double f1, double b1, double a1, double f2, double b2, double a2, double f3, double b3, double a3)
        {
            double R(double fc, double bw, double a) => a <= 0 ? 0 : a / (1 + Math.Pow((f - fc) / bw, 2));
            return R(f1, b1, a1) + R(f2, b2, a2) + R(f3, b3, a3);
        }

        /// <summary>Adds band-limited noise to a loop, cross-faded over its ends so the loop point is seamless.</summary>
        private static void AddLoopNoise(float[] b, uint seed, double amp, double highPass, double lowPass)
        {
            var n = Buf(b.Length / (double)SampleRate + 0.1);
            AddNoise(n, seed, 1.0, 0, highPass, lowPass, 0.0001);
            Normalise(n, 1f);
            var fade = SampleRate / 20;
            var extra = n.Length - b.Length; // the tail beyond the loop is cross-faded into its start
            for (var i = 0; i < b.Length; i++)
            {
                var x = n[i];
                if (i < fade && i < extra)
                {
                    var t = i / (float)fade;
                    x = x * t + n[b.Length + i] * (1 - t);
                }
                b[i] += (float)(x * amp);
            }
        }

        /// <summary>A single-cycle loop of 122 samples from harmonic amplitudes (harmonics ≤ 24).</summary>
        private void SetCycle(int index, string name, Func<int, double> amp)
        {
            const int len = 122;
            var b = new float[len];
            for (var k = 1; k <= 24; k++)
            {
                var a = amp(k);
                if (Math.Abs(a) < 1e-6) continue;
                for (var i = 0; i < len; i++) b[i] += (float)(a * Math.Sin(TwoPi * k * i / len));
            }
            SetLoop(index, name, b, HzNote(SampleRate / (double)len));
        }
    }
}
