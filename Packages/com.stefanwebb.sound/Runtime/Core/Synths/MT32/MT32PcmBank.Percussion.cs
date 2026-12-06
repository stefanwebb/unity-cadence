// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    public sealed partial class MT32PcmBank
    {
        private static readonly double[] HatFreqs = { 317.0, 465.3, 563.1, 735.9, 822.4, 1040.7 };
        private static readonly double[] CymbalFreqs = { 263.4, 401.8, 527.2, 619.5, 845.3, 1190.6, 1471.2, 1623.9 };

        private void GeneratePercussion()
        {
            // Acoustic kick: pitch-dropping sine body, beater click.
            var b = Buf(0.6);
            AddSweep(b, 165, 48, 0.045, 1.0, 0.28);
            AddSweep(b, 330, 96, 0.03, 0.15, 0.06);
            AddNoise(b, 11, 0.45, 0.004, 0, 4000);
            Set(MT32Pcm.Kick1, "Kick 1", b, 60);

            // Tight kick: faster drop, harder beater.
            b = Buf(0.45);
            AddSweep(b, 210, 54, 0.022, 1.0, 0.17);
            AddSine(b, 1500, 0.35, 0.003);
            AddNoise(b, 12, 0.35, 0.006, 800, 7000);
            Set(MT32Pcm.Kick2, "Kick 2", b, 60);

            // Snare: two drum-head modes and a bright rattling noise.
            b = Buf(0.45);
            AddSine(b, 185, 0.6, 0.06);
            AddSine(b, 332, 0.32, 0.04, 0, 0.7);
            AddNoise(b, 13, 0.75, 0.12, 1200, 9000);
            AddNoise(b, 14, 0.25, 0.02, 0, 3000);
            Set(MT32Pcm.Snare1, "Snare 1", b, 60);

            // Deep/electronic snare.
            b = Buf(0.5);
            AddSweep(b, 230, 160, 0.03, 0.7, 0.09);
            AddNoise(b, 15, 0.7, 0.18, 600, 6000);
            Set(MT32Pcm.Snare2, "Snare 2", b, 60);

            // Rim shot: high crack and woody ring.
            b = Buf(0.18);
            AddSine(b, 1720, 0.6, 0.008);
            AddSine(b, 510, 0.5, 0.03, 0, 0.3);
            AddNoise(b, 16, 0.4, 0.01, 2000);
            Set(MT32Pcm.RimShot, "Rim Shot", b, 60);

            // Hand clap: four quick bursts and a diffuse tail.
            b = Buf(0.42);
            double[] bursts = { 0, 0.011, 0.022, 0.031 };
            for (var i = 0; i < bursts.Length; i++)
                AddNoise(b, (uint)(17 + i), 0.8, 0.0045, 0, 0, 0.0003, bursts[i], 1150, 1.4);
            AddNoise(b, 21, 0.6, 0.1, 0, 0, 0.002, 0.031, 1100, 1.0);
            Set(MT32Pcm.HandClap, "Hand Clap", b, 60);

            // Acoustic tom: slight downward glide, second membrane mode, stick noise.
            b = Buf(0.9);
            AddSweep(b, 138, 110, 0.05, 1.0, 0.3);
            AddSweep(b, 225, 178, 0.05, 0.25, 0.1);
            AddNoise(b, 22, 0.3, 0.01, 0, 3000);
            Set(MT32Pcm.Tom, "Tom", b, 60);

            // Electronic tom: big sweep.
            b = Buf(0.8);
            AddSweep(b, 220, 85, 0.09, 1.0, 0.35);
            AddNoise(b, 23, 0.1, 0.005, 0, 5000);
            Set(MT32Pcm.ElecTom, "Elec Tom", b, 60);

            // Hi-hats: six detuned squares through a high-pass, plus noise.
            b = Buf(0.16);
            AddMetal(b, HatFreqs, 1.0, 0.03, 7000);
            AddNoise(b, 24, 0.3, 0.025, 8000);
            Set(MT32Pcm.HiHatClosed, "HiHat Cls", b, 60);

            b = Buf(1.0);
            AddMetal(b, HatFreqs, 1.0, 0.33, 6500);
            AddNoise(b, 25, 0.3, 0.28, 8000);
            Set(MT32Pcm.HiHatOpen, "HiHat Open", b, 60);

            b = Buf(0.22);
            AddMetal(b, HatFreqs, 0.8, 0.06, 6000, 0.004);
            AddNoise(b, 26, 0.25, 0.05, 7000);
            Set(MT32Pcm.HiHatPedal, "HiHat Pedl", b, 60);

            // Crash and splash: dense metallic wash.
            b = Buf(2.2);
            AddMetal(b, CymbalFreqs, 0.8, 0.65, 3500, 0.002);
            AddNoise(b, 27, 0.6, 0.55, 4000, 14000, 0.002);
            AddNoise(b, 28, 0.25, 1.1, 6000, 0, 0.01);
            Set(MT32Pcm.Crash, "Crash Cym", b, 60);

            b = Buf(0.8);
            AddMetal(b, CymbalFreqs, 0.8, 0.22, 4500, 0.001);
            AddNoise(b, 29, 0.6, 0.18, 5000);
            Set(MT32Pcm.Splash, "Splash Cym", b, 60);

            // Ride: pinging inharmonic partials over a quiet wash.
            b = Buf(1.6);
            double[] ride = { 3120, 4710, 5290, 6130, 7890 };
            for (var i = 0; i < ride.Length; i++) AddSine(b, ride[i], 0.35 / (1 + i * 0.3), 0.9 - i * 0.1, 0, i);
            AddNoise(b, 30, 0.28, 0.6, 5000);
            AddNoise(b, 31, 0.3, 0.004, 2000);
            Set(MT32Pcm.Ride, "Ride Cym", b, 60);

            b = Buf(1.5);
            double[] bell = { 1220, 2490, 3710, 4930, 6280 };
            for (var i = 0; i < bell.Length; i++) AddSine(b, bell[i], 0.6 / (1 + i * 0.5), 1.2 - i * 0.15, 0, i * 0.7);
            AddNoise(b, 32, 0.15, 0.3, 4000);
            Set(MT32Pcm.RideBell, "Ride Bell", b, 60);

            // Cowbell: two squares, band-limited, quick then slower decay.
            b = Buf(0.45);
            AddMetal(b, new[] { 562.0, 845.0 }, 0.7, 0.05, 400);
            AddMetal(b, new[] { 562.0, 845.0 }, 0.4, 0.25, 400);
            {
                var lp = new Dsp.Biquad(); lp.Set(Dsp.BiquadType.LowPass, SampleRate, 4200, 0.9f);
                for (var i = 0; i < b.Length; i++) b[i] = lp.Process(b[i]);
            }
            Set(MT32Pcm.Cowbell, "Cowbell", b, 60);

            // Congas and bongos: resonant membranes with a hand slap.
            b = Buf(0.35);
            AddSine(b, 320, 0.8, 0.05);
            AddNoise(b, 33, 0.7, 0.008, 0, 0, 0.0003, 0, 2000, 1.5);
            Set(MT32Pcm.CongaSlap, "Conga Slap", b, 60);

            b = Buf(0.7);
            AddSweep(b, 335, 300, 0.02, 1.0, 0.22);
            AddSine(b, 640, 0.15, 0.05);
            AddNoise(b, 34, 0.3, 0.006, 0, 0, 0.0003, 0, 1500, 1.0);
            Set(MT32Pcm.CongaOpen, "Conga Open", b, 60);

            b = Buf(0.35);
            AddSweep(b, 470, 420, 0.015, 1.0, 0.1);
            AddSine(b, 860, 0.2, 0.03);
            AddNoise(b, 35, 0.35, 0.005, 1000);
            Set(MT32Pcm.Bongo, "Bongo", b, 60);

            // Timbale: shell ring over the membrane.
            b = Buf(0.7);
            AddSine(b, 380, 0.8, 0.25);
            AddSine(b, 1050, 0.25, 0.3, 0, 0.4);
            AddSine(b, 1730, 0.18, 0.22, 0, 1.1);
            AddNoise(b, 36, 0.35, 0.05, 3000);
            Set(MT32Pcm.Timbale, "Timbale", b, 60);

            // Agogo: small bell.
            b = Buf(0.6);
            double[] ag = { 1, 2.1, 3.4, 4.9 }, agA = { 1, 0.5, 0.3, 0.15 }, agT = { 0.35, 0.2, 0.12, 0.08 };
            for (var i = 0; i < ag.Length; i++) AddSine(b, 900 * ag[i], agA[i], agT[i], 0, i);
            Set(MT32Pcm.Agogo, "Agogo", b, 60);

            // Shakers.
            b = Buf(0.22);
            AddNoise(b, 37, 1.0, 0.06, 5000, 0, 0.015);
            Set(MT32Pcm.Cabasa, "Cabasa", b, 60);

            b = Buf(0.13);
            AddNoise(b, 38, 1.0, 0.035, 6000, 0, 0.003);
            Set(MT32Pcm.Maracas, "Maracas", b, 60);

            // Claves and wood block: hard wooden resonances.
            b = Buf(0.16);
            AddSine(b, 2500, 1.0, 0.035);
            AddSine(b, 5050, 0.1, 0.01);
            Set(MT32Pcm.Claves, "Claves", b, 60);

            b = Buf(0.16);
            AddSine(b, 1210, 1.0, 0.04);
            AddSine(b, 2790, 0.3, 0.015);
            AddNoise(b, 39, 0.2, 0.003, 1500);
            Set(MT32Pcm.WoodBlock, "Wood Block", b, 60);

            // Quijada (vibraslap): a decaying train of rattling clicks.
            b = Buf(1.1);
            {
                var t = 0.0;
                var gap = 0.022;
                var k = 0;
                while (t < 1.0)
                {
                    var a = Math.Exp(-t / 0.35);
                    AddSine(b, 2400 + (k % 3) * 210, 0.6 * a, 0.008, t, k);
                    AddSine(b, 3150, 0.3 * a, 0.006, t);
                    t += gap;
                    gap *= 1.035;
                    k++;
                }
            }
            Set(MT32Pcm.Quijada, "Quijada", b, 60);

            // Tambourine: jingles.
            b = Buf(0.5);
            double[] jing = { 5300, 6710, 8230, 9810 };
            for (var i = 0; i < jing.Length; i++) AddSine(b, jing[i], 0.25, 0.15, 0, i * 1.3);
            AddNoise(b, 40, 0.6, 0.12, 6000);
            AddNoise(b, 41, 0.4, 0.05, 6000, 0, 0.001, 0.03);
            Set(MT32Pcm.Tambourine, "Tambourine", b, 60);

            // Castanets: two quick clicks.
            b = Buf(0.12);
            AddNoise(b, 42, 0.8, 0.006, 0, 0, 0.0002, 0, 2500, 2);
            AddSine(b, 1800, 0.5, 0.01);
            AddNoise(b, 43, 0.6, 0.006, 0, 0, 0.0002, 0.025, 2600, 2);
            AddSine(b, 1850, 0.4, 0.01, 0.025);
            Set(MT32Pcm.Castanets, "Castanets", b, 60);

            // Triangle: long shimmering ring.
            b = Buf(2.0);
            double[] tri = { 1, 2.01, 2.98, 4.07, 5.11 };
            for (var i = 0; i < tri.Length; i++) AddSine(b, 3600 * tri[i] / 1.0 / (i > 2 ? 1.6 : 1), 0.5 / (1 + i), 1.5 - i * 0.2, 0, i);
            Set(MT32Pcm.Triangle, "Triangle", b, 60);

            // Timpani (pitched, G2): membrane modes and a soft mallet thump.
            b = Buf(1.8);
            const double timp = 98.0;
            double[] tm = { 1, 1.5, 1.98, 2.44, 2.94 }, tmA = { 1, 0.5, 0.35, 0.2, 0.1 }, tmT = { 1.6, 1.0, 0.7, 0.5, 0.4 };
            for (var i = 0; i < tm.Length; i++) AddSine(b, timp * tm[i], tmA[i], tmT[i], 0, i);
            AddNoise(b, 44, 0.4, 0.02, 0, 800);
            Set(MT32Pcm.Timpani, "Timpani", b, HzNote(timp));

            // Taiko: deep drum.
            b = Buf(1.2);
            AddSweep(b, 82, 60, 0.08, 1.0, 0.5);
            AddSweep(b, 130, 98, 0.08, 0.25, 0.2);
            AddNoise(b, 45, 0.6, 0.03, 0, 1500);
            Set(MT32Pcm.Taiko, "Taiko", b, 60);

            // Orchestra hit: a brassy/string C major stack with a noisy front.
            b = Buf(0.85);
            double[] chord = { 261.63, 392.0, 523.25, 659.26 };
            for (var c = 0; c < chord.Length; c++)
                for (var h = 1; h <= 12; h++)
                {
                    AddSine(b, chord[c] * h * 1.0015, 0.5 / h, 0.25, 0, c + h);
                    AddSine(b, chord[c] * h * 0.9985, 0.5 / h, 0.22, 0, c * 2 + h);
                }
            AddNoise(b, 46, 0.5, 0.03, 300, 6000);
            Envelope(b, 0.005, 10.0);
            Set(MT32Pcm.OrchHit, "Orch Hit", b, 60);
        }
    }
}
