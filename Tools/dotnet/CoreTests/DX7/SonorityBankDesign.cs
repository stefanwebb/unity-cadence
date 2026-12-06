using System;
using System.Collections.Generic;
using StefanWebb.Sound.Synths.DX7;

namespace StefanWebb.Sound.Tests.DX7
{
    /// <summary>
    /// Human-readable source of the original "Sonority FM 1" and "Sonority FM 2" banks. Every patch
    /// here was designed for this project from FM synthesis principles (no factory data). The
    /// generator test (<see cref="DX7BankGenerator"/>) levels them and writes the embedded byte
    /// arrays and .syx files.
    /// </summary>
    public static class SonorityBankDesign
    {
        /// <summary>A fluent patch definition.</summary>
        public sealed class PD
        {
            public readonly DX7Patch P = new DX7Patch();
            public string Description;

            public PD(string name, int alg, int fb, string description)
            {
                P.Name = name;
                P.AlgorithmNumber = alg;
                P.Feedback = fb;
                P.PitchModSensitivity = 3;
                P.LfoSpeed = 35;
                Description = description;
                for (var i = 0; i < 6; i++)
                {
                    var op = P.Operators[i];
                    op.OutputLevel = 0;
                    op.Rates = new[] { 99, 99, 99, 99 };
                    op.Levels = new[] { 99, 99, 99, 0 };
                }
            }

            private static int[] Four(string s)
            {
                var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 4) throw new ArgumentException(s);
                var r = new int[4];
                for (var i = 0; i < 4; i++) r[i] = int.Parse(parts[i]);
                return r;
            }

            /// <summary>Ratio-mode operator <paramref name="n"/> (1–6).</summary>
            public PD Op(int n, double ratio, int ol, string rates, string levels, int vel = 0, int rs = 0, int det = 7, int ams = 0)
            {
                var op = P.Operators[n - 1];
                op.FixedFrequency = false;
                if (ratio < 1.0)
                {
                    op.FrequencyCoarse = 0;
                    op.FrequencyFine = (int)Math.Round((ratio / 0.5 - 1.0) * 100.0);
                }
                else
                {
                    op.FrequencyCoarse = Math.Min(31, (int)Math.Floor(ratio + 1e-9));
                    op.FrequencyFine = (int)Math.Round((ratio / op.FrequencyCoarse - 1.0) * 100.0);
                }
                op.FrequencyFine = Math.Max(0, Math.Min(99, op.FrequencyFine));
                Common(op, ol, rates, levels, vel, rs, det, ams);
                return this;
            }

            /// <summary>Fixed-frequency operator <paramref name="n"/> (1–6) at about <paramref name="hz"/>.</summary>
            public PD Fixed(int n, double hz, int ol, string rates, string levels, int vel = 0, int rs = 0, int det = 7, int ams = 0)
            {
                var op = P.Operators[n - 1];
                op.FixedFrequency = true;
                var lg = Math.Log10(hz);
                var coarse = Math.Max(0, Math.Min(3, (int)Math.Floor(lg)));
                var fine = (int)Math.Round((lg - coarse) * 100.0);
                if (fine > 99 && coarse < 3) { coarse++; fine -= 100; }
                op.FrequencyCoarse = coarse;
                op.FrequencyFine = Math.Max(0, Math.Min(99, fine));
                Common(op, ol, rates, levels, vel, rs, det, ams);
                return this;
            }

            private static void Common(DX7Operator op, int ol, string rates, string levels, int vel, int rs, int det, int ams)
            {
                op.OutputLevel = ol;
                op.Rates = Four(rates);
                op.Levels = Four(levels);
                op.VelocitySensitivity = vel;
                op.RateScaling = rs;
                op.Detune = det;
                op.AmpModSensitivity = ams;
            }

            /// <summary>Keyboard level scaling for operator <paramref name="n"/>; curves 0 -LIN, 1 -EXP, 2 +EXP, 3 +LIN.</summary>
            public PD Kls(int n, int breakPoint, int leftDepth, int rightDepth, int leftCurve = 0, int rightCurve = 0)
            {
                var op = P.Operators[n - 1];
                op.BreakPoint = breakPoint;
                op.LeftDepth = leftDepth;
                op.RightDepth = rightDepth;
                op.LeftCurve = (DX7ScalingCurve)leftCurve;
                op.RightCurve = (DX7ScalingCurve)rightCurve;
                return this;
            }

            public PD Peg(string rates, string levels)
            {
                P.PitchRates = Four(rates);
                P.PitchLevels = Four(levels);
                return this;
            }

            public PD Lfo(int speed, int delay, int pmd, int amd, DX7LfoWave wave, bool sync = true)
            {
                P.LfoSpeed = speed; P.LfoDelay = delay; P.LfoPitchModDepth = pmd; P.LfoAmpModDepth = amd;
                P.LfoWave = wave; P.LfoSync = sync;
                return this;
            }

            public PD Pms(int v) { P.PitchModSensitivity = v; return this; }
            public PD Transpose(int semitones) { P.Transpose = 24 + semitones; return this; }
            public PD FreeRun() { P.OscillatorSync = false; return this; }
        }

        private const DX7LfoWave Tri = DX7LfoWave.Triangle;
        private const DX7LfoWave Sine = DX7LfoWave.Sine;
        private const DX7LfoWave Sq = DX7LfoWave.Square;
        private const DX7LfoWave SawUp = DX7LfoWave.SawUp;
        private const DX7LfoWave SawDown = DX7LfoWave.SawDown;

        /// <summary>Patches that are drums or one-shot effects (levelled by their attack, not sustain).</summary>
        public static readonly HashSet<string> Percussive = new HashSet<string>
        {
            "LOG DRUM", "FM KICK", "METAL HIT", "LASER ZAP", "ORCH HIT", "TIMPANI", "POWER UP", "COIN", "EXPLOSION",
            "KICK", "SNARE", "CLOSED HAT", "OPEN HAT", "TOM", "CLAP", "CRASH", "RIDE", "COWBELL", "WOODBLOCK",
        };

        /// <summary>"Sonority FM 1": a general-purpose bank of keys, mallets, basses, brass, strings, pads, leads and effects.</summary>
        public static List<PD> Bank1()
        {
            var b = new List<PD>();

            // 1 — Electric piano, tine flavour: body pair, tine pair (×14 modulator), chorus pair.
            b.Add(new PD("TINE EP", 5, 4, "Electric piano with a bright tine attack and soft chorus")
                .Op(1, 1, 99, "96 25 25 55", "99 85 0 0", vel: 2, rs: 3)
                .Op(2, 1, 77, "95 40 30 60", "99 75 0 0", vel: 6, rs: 3)
                .Op(3, 1, 89, "97 33 25 55", "99 78 0 0", vel: 2, rs: 3, det: 9)
                .Op(4, 14, 76, "98 65 35 70", "99 40 0 0", vel: 7, rs: 3)
                .Op(5, 1, 84, "96 25 25 55", "99 85 0 0", vel: 2, rs: 3, det: 5)
                .Op(6, 1, 66, "95 45 30 60", "99 70 0 0", vel: 5, rs: 3)
                .Kls(2, 39, 0, 25).Kls(4, 46, 0, 40)
                .Lfo(36, 0, 0, 0, Sine).Pms(3));

            // 2 — Electric piano, bell flavour: 7:1 bell partial and octave carrier.
            b.Add(new PD("BELL EP", 5, 3, "Electric piano with a glassy bell attack")
                .Op(1, 1, 99, "96 28 22 56", "99 80 0 0", vel: 2, rs: 3)
                .Op(2, 1, 72, "95 45 30 60", "99 70 0 0", vel: 6, rs: 3)
                .Op(3, 1, 88, "98 38 25 58", "99 70 0 0", vel: 3, rs: 3, det: 9)
                .Op(4, 7, 78, "98 52 30 65", "99 52 0 0", vel: 7, rs: 3)
                .Op(5, 2, 72, "99 45 25 60", "99 60 0 0", vel: 4, rs: 3, det: 6)
                .Op(6, 14, 62, "99 70 30 70", "99 30 0 0", vel: 7, rs: 3)
                .Kls(4, 46, 0, 35).Kls(6, 46, 0, 50));

            // 3 — Acoustic-style FM piano: two 3-op stacks, hammer modulator.
            b.Add(new PD("FM PIANO", 3, 4, "Acoustic-style piano: hammer, bright attack, long decay")
                .Op(1, 1, 99, "97 30 28 58", "99 80 0 0", vel: 3, rs: 3)
                .Op(2, 1, 80, "96 45 30 60", "99 68 0 0", vel: 6, rs: 3)
                .Op(3, 5, 70, "99 72 40 70", "99 30 0 0", vel: 7, rs: 3)
                .Op(4, 1, 92, "97 30 28 58", "99 80 0 0", vel: 3, rs: 3, det: 9)
                .Op(5, 2, 70, "96 48 30 60", "99 60 0 0", vel: 6, rs: 3)
                .Op(6, 1, 60, "96 50 30 60", "99 60 0 0", vel: 4, rs: 3)
                .Kls(1, 48, 0, 18).Kls(4, 48, 0, 18).Kls(2, 39, 0, 30).Kls(5, 39, 0, 30));

            // 4 — Harpsichord: bright plucked stack with a buzzy feedback operator.
            b.Add(new PD("HARPSICHRD", 5, 6, "Bright plucked harpsichord with a quick damper release")
                .Op(1, 1, 99, "99 42 28 72", "99 72 0 0", rs: 2)
                .Op(2, 1, 86, "99 42 30 72", "99 74 0 0", vel: 2, rs: 2)
                .Op(3, 2, 86, "99 45 30 72", "99 70 0 0", rs: 2, det: 8)
                .Op(4, 3, 80, "99 55 30 72", "99 62 0 0", vel: 2, rs: 2)
                .Op(5, 4, 72, "99 50 30 72", "99 60 0 0", rs: 2)
                .Op(6, 1, 74, "99 60 30 72", "99 50 0 0", rs: 2)
                .Kls(1, 48, 0, 20).Kls(3, 48, 0, 25).Kls(5, 48, 0, 30));

            // 5 — Clavinet: two 3-op stacks, very bright, funky damped release.
            b.Add(new PD("CLAVINET", 3, 6, "Funky clavinet with velocity-controlled brightness")
                .Op(1, 1, 99, "99 40 30 82", "99 80 0 0", vel: 2, rs: 2)
                .Op(2, 1, 88, "99 48 32 82", "99 74 0 0", vel: 5, rs: 2)
                .Op(3, 3, 80, "99 70 35 82", "99 45 0 0", vel: 7, rs: 2)
                .Op(4, 1, 92, "99 40 30 82", "99 80 0 0", vel: 2, rs: 2, det: 9)
                .Op(5, 3, 78, "99 60 30 82", "99 55 0 0", vel: 5, rs: 2)
                .Op(6, 1, 72, "99 55 30 82", "99 60 0 0", vel: 3, rs: 2));

            // 6 — Pipe organ: additive 16' 8' 4' 2 2/3' 2' 1'.
            b.Add(new PD("PIPE ORGAN", 32, 2, "Church pipe organ with full principal registration")
                .Op(1, 1, 99, "76 99 99 60", "99 99 99 0")
                .Op(2, 0.5, 90, "70 99 99 58", "99 99 99 0")
                .Op(3, 2, 91, "80 99 99 60", "99 99 99 0")
                .Op(4, 3, 80, "82 99 99 62", "99 99 99 0")
                .Op(5, 4, 86, "88 70 99 62", "99 92 92 0")
                .Op(6, 8, 72, "90 70 99 62", "99 88 88 0")
                .Kls(6, 60, 0, 30).Pms(0));

            // 7 — Rock organ: drawbars, decaying 3rd-harmonic percussion, key click, rotary wobble.
            b.Add(new PD("ROCK ORGAN", 32, 5, "Drawbar organ with percussion, key click and rotary speaker")
                .Op(1, 0.5, 90, "99 99 99 85", "99 99 99 0", ams: 1)
                .Op(2, 1.5, 84, "99 99 99 85", "99 99 99 0", ams: 1)
                .Op(3, 1, 99, "99 99 99 85", "99 99 99 0", ams: 1)
                .Op(4, 3, 88, "99 52 99 80", "99 0 0 0", vel: 2)
                .Op(5, 2, 88, "99 99 99 85", "99 99 99 0", ams: 1)
                .Op(6, 6, 68, "99 82 99 85", "99 0 0 0")
                .Lfo(45, 0, 5, 30, Sine, false).Pms(1));

            // 8 — Marimba: fundamental plus 4th partial, mallet hardness on velocity.
            b.Add(new PD("MARIMBA", 5, 0, "Wooden marimba; harder mallets with velocity")
                .Op(1, 1, 99, "99 50 35 60", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 4, 80, "99 74 40 70", "99 0 0 0", vel: 5, rs: 2)
                .Op(3, 4, 76, "99 62 40 70", "99 0 0 0", vel: 4, rs: 2)
                .Op(4, 10, 52, "99 85 50 70", "99 0 0 0", vel: 6, rs: 2)
                .Kls(3, 50, 0, 30));

            // 9 — Vibraphone: 1:4 bars with motor tremolo.
            b.Add(new PD("VIBES", 5, 0, "Vibraphone with motor tremolo and soft damper")
                .Op(1, 1, 99, "99 38 30 50", "99 0 0 0", vel: 2, rs: 2, ams: 2)
                .Op(2, 1, 70, "99 75 40 70", "99 0 0 0", vel: 6, rs: 2)
                .Op(3, 4, 82, "99 48 30 50", "99 0 0 0", vel: 3, rs: 2, ams: 2)
                .Op(4, 1, 52, "99 80 40 70", "99 0 0 0", vel: 6, rs: 2)
                .Lfo(36, 0, 0, 40, Sine, false).Pms(0));

            // 10 — Glockenspiel: sounds an octave up, inharmonic 2.76 and 5.4 partials.
            b.Add(new PD("GLOCKEN", 5, 0, "Glockenspiel, an octave above the played key")
                .Op(1, 1, 99, "99 40 30 50", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 3.5, 66, "99 70 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Op(3, 2.76, 82, "99 50 30 50", "99 0 0 0", vel: 3, rs: 2)
                .Op(4, 1, 50, "99 70 40 60", "99 0 0 0", vel: 3, rs: 2)
                .Op(5, 5.4, 72, "99 60 40 55", "99 0 0 0", vel: 3, rs: 2)
                .Transpose(12).Pms(0));

            // 11 — Tubular bells: hum (0.5), strike (1 with 3.5 modulator) and octave nominal.
            b.Add(new PD("TUBE BELLS", 5, 0, "Orchestral tubular bells with a long inharmonic ring")
                .Op(1, 1, 99, "99 30 25 40", "99 0 0 0", vel: 3, rs: 1)
                .Op(2, 3.5, 80, "99 40 30 45", "99 0 0 0", vel: 4, rs: 1)
                .Op(3, 2, 86, "99 35 25 40", "99 0 0 0", vel: 3, rs: 1, det: 9)
                .Op(4, 5.4, 70, "99 50 30 45", "99 0 0 0", vel: 4, rs: 1)
                .Op(5, 0.5, 80, "95 26 25 40", "99 0 0 0", vel: 2, rs: 1)
                .Op(6, 1.21, 55, "99 40 30 45", "99 0 0 0", rs: 1)
                .Pms(0));

            // 12 — Crystal: glassy high partials with detuned shimmer.
            b.Add(new PD("CRYSTAL", 5, 0, "Crystalline glass bells with shimmer")
                .Op(1, 1, 99, "99 35 28 45", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 3.5, 78, "99 45 30 50", "99 20 0 0", vel: 4, rs: 2)
                .Op(3, 4, 84, "99 40 28 45", "99 0 0 0", vel: 3, rs: 2, det: 10)
                .Op(4, 7.07, 72, "99 50 30 50", "99 0 0 0", vel: 4, rs: 2)
                .Op(5, 1, 82, "90 35 28 45", "99 0 0 0", vel: 2, rs: 2, det: 4)
                .Op(6, 11, 58, "99 60 30 50", "99 0 0 0", vel: 5, rs: 2)
                .Transpose(12).Pms(0));

            // 13 — Kalimba: thumb piano with a quick metallic overtone.
            b.Add(new PD("KALIMBA", 5, 0, "Thumb piano with a bright metallic pluck")
                .Op(1, 1, 99, "99 48 35 60", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 5.9, 78, "99 74 45 70", "99 0 0 0", vel: 5, rs: 2)
                .Op(3, 6, 72, "99 72 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Op(4, 1, 42, "99 80 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Pms(0));

            // 14 — Steel drum: tuned pan with a short pitch "doi" on the attack.
            b.Add(new PD("STEEL DRUM", 5, 0, "Caribbean steel pan with a pitch drop on the attack")
                .Op(1, 1, 99, "99 45 32 55", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 2, 74, "99 55 40 60", "99 30 0 0", vel: 4, rs: 2)
                .Op(3, 2, 84, "99 50 32 55", "99 0 0 0", vel: 3, rs: 2, det: 8)
                .Op(4, 3, 58, "99 60 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Op(5, 3, 74, "99 55 35 55", "99 0 0 0", vel: 3, rs: 2)
                .Peg("99 50 99 99", "53 50 50 50").Pms(0));

            // 15 — Harp: soft pluck, long ring, darker in the bass.
            b.Add(new PD("HARP", 5, 0, "Concert harp, soft pluck and long ring")
                .Op(1, 1, 99, "99 42 30 52", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 1, 78, "99 60 35 60", "99 20 0 0", vel: 5, rs: 2)
                .Op(3, 2, 78, "99 50 30 52", "99 0 0 0", vel: 3, rs: 2)
                .Op(4, 1, 55, "99 70 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Kls(2, 39, 20, 0).Pms(0));

            // 16 — Koto: twangy pluck with a small pitch scoop.
            b.Add(new PD("KOTO", 5, 0, "Japanese koto with a twangy pluck")
                .Op(1, 1, 99, "99 45 32 60", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 3, 86, "99 58 35 60", "99 35 0 0", vel: 5, rs: 2)
                .Op(3, 1, 86, "99 48 32 60", "99 0 0 0", vel: 2, rs: 2, det: 9)
                .Op(4, 5, 72, "99 76 40 70", "99 0 0 0", vel: 6, rs: 2)
                .Peg("99 60 99 99", "52 50 50 50").Pms(0));

            // 17 — Slap bass: body + sub, a fast slap "pop" on velocity.
            b.Add(new PD("SLAP BASS", 5, 4, "Slapped electric bass with a velocity pop")
                .Op(1, 1, 99, "99 42 30 72", "99 70 0 0", vel: 2, rs: 1)
                .Op(2, 1, 84, "99 60 35 72", "99 50 0 0", vel: 4, rs: 1)
                .Op(3, 1, 88, "99 70 50 72", "99 0 0 0", vel: 4, rs: 1, det: 8)
                .Op(4, 3, 90, "99 78 50 70", "99 0 0 0", vel: 7, rs: 1)
                .Op(5, 0.5, 72, "99 40 30 72", "99 70 0 0", rs: 1)
                .Op(6, 1, 52, "99 50 30 72", "99 50 0 0", rs: 1)
                .Pms(0));

            // 18 — Synth bass: resonant-sweep style via a decaying feedback modulator.
            b.Add(new PD("SYNTH BASS", 2, 6, "Punchy analog-style synth bass with a filter-like sweep")
                .Op(1, 1, 99, "99 40 35 75", "99 85 80 0", vel: 1)
                .Op(2, 1, 86, "99 55 40 75", "99 60 40 0", vel: 4)
                .Op(3, 0.5, 88, "99 40 35 75", "99 90 85 0", vel: 1)
                .Op(4, 0.5, 75, "99 50 40 75", "99 50 40 0", vel: 4)
                .Op(5, 1, 60, "99 50 40 75", "99 50 40 0")
                .Pms(0));

            // 19 — Brass section: one bright pair plus three detuned carriers under a feedback modulator.
            b.Add(new PD("BRASS SECT", 22, 6, "Big brass section with a swell and fall-off")
                .Op(1, 1, 99, "72 45 35 62", "99 95 92 0", vel: 1)
                .Op(2, 1, 84, "62 40 35 62", "99 88 85 0", vel: 3)
                .Op(3, 1, 94, "72 45 35 62", "99 95 92 0", vel: 1, det: 4)
                .Op(4, 1, 94, "72 45 35 62", "99 95 92 0", vel: 1, det: 10)
                .Op(5, 1, 90, "72 45 35 62", "99 95 92 0", vel: 1, det: 7)
                .Op(6, 1, 86, "62 40 35 62", "99 88 85 0", vel: 3)
                .Peg("99 40 99 50", "47 50 50 47")
                .Lfo(38, 40, 8, 0, Sine).Pms(3));

            // 20 — Solo brass (trumpet-like): scoop, delayed vibrato.
            b.Add(new PD("SOLO BRASS", 1, 5, "Expressive solo trumpet with delayed vibrato")
                .Op(1, 1, 99, "68 45 30 60", "99 95 90 0", vel: 1)
                .Op(2, 1, 90, "60 42 30 62", "99 90 85 0", vel: 4)
                .Op(3, 1, 86, "68 45 30 60", "99 95 90 0", vel: 1, det: 8)
                .Op(4, 1, 86, "60 42 30 62", "99 90 85 0", vel: 4)
                .Op(5, 3, 58, "60 42 30 62", "99 85 80 0", vel: 4)
                .Op(6, 1, 70, "60 42 30 62", "99 85 80 0", vel: 3)
                .Peg("99 45 99 55", "46 50 50 46")
                .Lfo(40, 45, 12, 0, Sine).Pms(3));

            // 21 — Strings: two detuned saw-ish stacks with slow attack.
            b.Add(new PD("STRINGS", 1, 6, "Lush string ensemble with slow attack and gentle vibrato")
                .Op(1, 1, 99, "45 30 25 45", "99 92 90 0", det: 10)
                .Op(2, 1, 85, "50 35 25 45", "99 88 86 0", vel: 2)
                .Op(3, 1, 96, "45 30 25 45", "99 92 90 0", det: 4)
                .Op(4, 1, 82, "50 35 25 45", "99 88 86 0", vel: 2)
                .Op(5, 2, 55, "50 35 25 45", "99 85 82 0")
                .Op(6, 1, 76, "50 35 25 45", "99 88 86 0")
                .Lfo(38, 50, 12, 0, Sine).Pms(4));

            // 22 — Choir pad: soft harmonic stacks with slow attack and vibrato.
            b.Add(new PD("CHOIR PAD", 5, 2, "Breathy choir-like pad")
                .Op(1, 1, 99, "40 30 25 40", "99 95 92 0")
                .Op(2, 1, 74, "45 30 25 40", "99 85 80 0", vel: 2)
                .Op(3, 2, 82, "40 30 25 40", "99 95 92 0", det: 9)
                .Op(4, 1, 60, "45 30 25 40", "99 85 80 0")
                .Op(5, 3, 76, "40 30 25 40", "99 95 92 0", det: 5)
                .Op(6, 1, 55, "45 30 25 40", "99 85 80 0")
                .Lfo(36, 30, 14, 0, Sine).Pms(3));

            // 23 — Sweep pad: modulators breathe with a slow LFO on amplitude modulation.
            b.Add(new PD("SWEEP PAD", 1, 5, "Slowly sweeping analog-style pad")
                .Op(1, 1, 99, "38 25 25 38", "99 95 95 0", det: 9)
                .Op(2, 1, 86, "30 22 20 35", "99 50 85 0", ams: 3)
                .Op(3, 0.5, 92, "38 25 25 38", "99 95 95 0", det: 5)
                .Op(4, 1, 80, "25 25 22 35", "80 99 60 0", ams: 3)
                .Op(5, 2, 60, "30 25 22 35", "99 80 80 0")
                .Op(6, 1, 66, "30 25 22 35", "99 80 80 0")
                .Lfo(12, 0, 0, 45, Tri, false).Pms(2));

            // 24 — Flute: soft tone plus an inharmonic breath-noise carrier.
            b.Add(new PD("FLUTE", 5, 7, "Breathy flute with delayed vibrato")
                .Op(1, 1, 99, "62 45 35 60", "99 95 92 0", vel: 1)
                .Op(2, 1, 64, "60 45 35 60", "99 80 75 0", vel: 3)
                .Op(3, 2, 72, "65 45 35 60", "99 85 80 0", vel: 1)
                .Op(5, 3.17, 58, "80 60 40 60", "99 60 55 0", vel: 2)
                .Op(6, 7.23, 99, "80 60 40 60", "99 90 90 0")
                .Lfo(38, 40, 12, 0, Sine).Pms(4));

            // 25 — Reed: clarinet-like odd harmonics (carrier:modulator = 1:2).
            b.Add(new PD("REED", 5, 0, "Woody clarinet/oboe-like reed")
                .Op(1, 1, 99, "60 45 35 62", "99 95 92 0", vel: 1)
                .Op(2, 2, 86, "58 45 35 62", "99 90 86 0", vel: 3)
                .Op(3, 3, 70, "60 45 35 62", "99 95 92 0", vel: 1)
                .Op(4, 2, 70, "58 45 35 62", "99 90 86 0", vel: 3)
                .Lfo(38, 50, 8, 0, Sine).Pms(3));

            // 26 — Synth lead: feedback-driven saw-like lead, detuned double.
            b.Add(new PD("SYNTH LEAD", 2, 7, "Fat saw-like synth lead; mod wheel for vibrato")
                .Op(1, 1, 99, "85 50 40 60", "99 95 92 0", vel: 1)
                .Op(2, 1, 88, "85 50 40 60", "99 90 85 0", vel: 2)
                .Op(3, 1, 92, "85 50 40 60", "99 95 92 0", vel: 1, det: 11)
                .Op(4, 1, 82, "85 50 40 60", "99 90 85 0", vel: 2)
                .Op(5, 1, 60, "85 50 40 60", "99 85 80 0")
                .Pms(4));

            // 27 — Sync lead: carrier on the 3rd harmonic swept by a high-index fundamental modulator.
            b.Add(new PD("SYNC LEAD", 1, 0, "Hard-sync style lead with a formant sweep")
                .Op(1, 3, 99, "85 50 40 60", "99 95 92 0", vel: 1)
                .Op(2, 1, 94, "90 35 40 60", "99 70 75 0", vel: 3)
                .Op(3, 1, 88, "85 50 40 60", "99 95 92 0", vel: 1)
                .Op(4, 1, 76, "85 45 40 60", "99 85 80 0", vel: 2)
                .Pms(4));

            // 28 — Log drum: hollow wooden tok with a small pitch drop.
            b.Add(new PD("LOG DRUM", 5, 0, "Hollow log drum / wood percussion")
                .Op(1, 1, 99, "99 58 40 65", "99 0 0 0", vel: 3, rs: 1)
                .Op(2, 1.41, 72, "99 80 50 70", "99 0 0 0", vel: 4, rs: 1)
                .Op(3, 2.76, 70, "99 70 40 65", "99 0 0 0", vel: 3, rs: 1)
                .Peg("99 55 99 99", "54 50 50 50").Pms(0));

            // 29 — FM kick: pitch-swept sine with a click; C3 sounds a deep kick.
            b.Add(new PD("FM KICK", 1, 0, "Electronic kick drum with pitch sweep (best around C3)")
                .Op(1, 1, 99, "99 62 99 70", "99 0 0 0", vel: 3)
                .Op(2, 1.5, 84, "99 86 99 80", "99 0 0 0", vel: 4)
                .Op(3, 7.3, 72, "99 90 99 90", "99 0 0 0", vel: 4)
                .Op(4, 11.1, 85, "99 90 99 90", "99 0 0 0")
                .Peg("99 72 99 99", "85 50 50 50").Transpose(-12).Pms(0));

            // 30 — Metallic hit: inharmonic cascade with feedback.
            b.Add(new PD("METAL HIT", 1, 6, "Clanging metallic impact (SFX)")
                .Op(1, 1, 99, "99 40 30 45", "99 0 0 0", vel: 3)
                .Op(2, 1.41, 90, "99 45 30 45", "99 0 0 0", vel: 3)
                .Op(3, 3.17, 90, "99 42 30 45", "99 0 0 0", vel: 3)
                .Op(4, 4.52, 86, "99 45 30 45", "99 0 0 0", vel: 3)
                .Op(5, 2.33, 80, "99 50 30 45", "99 0 0 0", vel: 3)
                .Op(6, 7.6, 80, "99 50 30 45", "99 0 0 0", vel: 3)
                .Peg("99 40 99 99", "55 50 50 50").Pms(0));

            // 31 — Laser zap: huge downward pitch sweep.
            b.Add(new PD("LASER ZAP", 2, 7, "Sci-fi laser 'pew' (SFX)")
                .Op(1, 1, 99, "99 60 99 70", "99 0 0 0", vel: 2)
                .Op(2, 1, 85, "99 55 99 70", "99 40 0 0", vel: 3)
                .Peg("99 62 99 99", "99 20 20 50").Pms(0));

            // 32 — Electric (finger) bass: round, slightly growly.
            b.Add(new PD("ELEC BASS", 3, 3, "Round fingered electric bass")
                .Op(1, 1, 99, "99 38 30 70", "99 80 0 0", vel: 2, rs: 1)
                .Op(2, 1, 78, "99 50 35 70", "99 55 0 0", vel: 4, rs: 1)
                .Op(3, 2, 62, "99 70 40 70", "99 30 0 0", vel: 5, rs: 1)
                .Op(4, 1, 86, "99 38 30 70", "99 80 0 0", vel: 2, rs: 1, det: 8)
                .Op(5, 1, 62, "99 50 35 70", "99 50 0 0", vel: 3, rs: 1)
                .Op(6, 1, 55, "99 50 35 70", "99 50 0 0", rs: 1)
                .Pms(0));

            return b;
        }

        /// <summary>"Sonority FM 2": guitars, GM fill-ins, game sound effects and an FM drum kit.</summary>
        public static List<PD> Bank2()
        {
            var b = new List<PD>();

            b.Add(new PD("NYLON GTR", 5, 0, "Nylon-string classical guitar")
                .Op(1, 1, 99, "99 40 28 60", "99 70 0 0", vel: 2, rs: 2)
                .Op(2, 1, 74, "99 58 32 60", "99 40 0 0", vel: 4, rs: 2)
                .Op(3, 2, 78, "99 50 30 60", "99 50 0 0", vel: 3, rs: 2)
                .Op(4, 3, 60, "99 72 40 65", "99 20 0 0", vel: 5, rs: 2)
                .Pms(0));

            b.Add(new PD("CLEAN GTR", 3, 4, "Clean electric guitar with light chorus")
                .Op(1, 1, 99, "99 40 28 62", "99 75 0 0", vel: 2, rs: 2)
                .Op(2, 1, 80, "99 50 32 62", "99 55 0 0", vel: 4, rs: 2)
                .Op(3, 3, 70, "99 70 40 65", "99 20 0 0", vel: 5, rs: 2)
                .Op(4, 1, 90, "99 40 28 62", "99 75 0 0", vel: 2, rs: 2, det: 9)
                .Op(5, 2, 72, "99 50 32 62", "99 55 0 0", vel: 4, rs: 2)
                .Op(6, 1, 60, "99 55 32 62", "99 50 0 0", vel: 3, rs: 2)
                .Pms(2));

            b.Add(new PD("DIST GTR", 2, 7, "Overdriven power guitar")
                .Op(1, 1, 99, "99 30 25 70", "99 90 70 0", vel: 1)
                .Op(2, 1, 95, "99 30 25 70", "99 95 90 0", vel: 2)
                .Op(3, 0.5, 90, "99 30 25 70", "99 90 70 0", vel: 1, det: 8)
                .Op(4, 1, 90, "99 30 25 70", "99 95 90 0", vel: 2)
                .Op(5, 2, 80, "99 30 25 70", "99 95 90 0")
                .Op(6, 1, 70, "99 30 25 70", "99 95 90 0")
                .Pms(3));

            b.Add(new PD("FRETLESS", 3, 3, "Singing fretless bass")
                .Op(1, 1, 99, "90 35 30 70", "99 85 0 0", vel: 2, rs: 1)
                .Op(2, 1, 76, "70 45 30 70", "99 75 0 0", vel: 3, rs: 1)
                .Op(3, 2, 60, "70 45 30 70", "99 60 0 0", vel: 3, rs: 1)
                .Op(4, 1, 84, "90 35 30 70", "99 85 0 0", vel: 2, rs: 1, det: 8)
                .Op(5, 1, 60, "70 45 30 70", "99 70 0 0", rs: 1)
                .Op(6, 1, 50, "70 45 30 70", "99 70 0 0", rs: 1)
                .Lfo(38, 60, 6, 0, Sine).Pms(3));

            b.Add(new PD("PIZZICATO", 5, 0, "Plucked string section")
                .Op(1, 1, 99, "99 60 40 70", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 1, 78, "99 66 45 70", "99 0 0 0", vel: 4, rs: 2)
                .Op(3, 1, 90, "99 60 40 70", "99 0 0 0", vel: 2, rs: 2, det: 9)
                .Op(4, 2, 66, "99 70 45 70", "99 0 0 0", vel: 4, rs: 2)
                .Op(5, 2, 70, "99 65 40 70", "99 0 0 0", vel: 2, rs: 2, det: 5)
                .Pms(0));

            b.Add(new PD("ORCH HIT", 22, 7, "Orchestra stab")
                .Op(1, 1, 99, "99 55 40 60", "99 0 0 0", vel: 2)
                .Op(2, 1, 90, "99 55 40 60", "99 0 0 0", vel: 2)
                .Op(3, 0.5, 96, "99 55 40 60", "99 0 0 0", vel: 2, det: 3)
                .Op(4, 1, 96, "99 55 40 60", "99 0 0 0", vel: 2, det: 11)
                .Op(5, 2, 90, "99 55 40 60", "99 0 0 0", vel: 2, det: 6)
                .Op(6, 1, 88, "99 50 40 60", "99 0 0 0", vel: 2)
                .Peg("99 50 99 99", "53 50 50 50").Pms(0));

            b.Add(new PD("ACCORDION", 5, 6, "Musette accordion with beating reeds")
                .Op(1, 1, 99, "80 99 99 70", "99 99 99 0", vel: 1)
                .Op(2, 1, 82, "80 99 99 70", "99 99 99 0", vel: 2)
                .Op(3, 1, 97, "80 99 99 70", "99 99 99 0", vel: 1, det: 12)
                .Op(4, 1, 82, "80 99 99 70", "99 99 99 0", vel: 2)
                .Op(5, 2, 80, "80 99 99 70", "99 99 99 0", vel: 1)
                .Op(6, 1, 76, "80 99 99 70", "99 99 99 0", vel: 2)
                .Pms(2));

            b.Add(new PD("PAN FLUTE", 5, 0, "Breathy pan pipes with chiff")
                .Op(1, 1, 99, "70 45 35 60", "99 90 88 0", vel: 1)
                .Op(2, 1, 55, "70 45 35 60", "99 80 75 0", vel: 2)
                .Op(3, 5.62, 72, "88 55 40 60", "99 55 50 0", vel: 2)
                .Op(4, 7.31, 99, "88 55 40 60", "99 90 90 0")
                .Op(5, 2, 60, "70 45 35 60", "99 90 88 0", vel: 1)
                .Lfo(38, 45, 10, 0, Sine).Pms(4));

            b.Add(new PD("SAX", 1, 6, "Breathy tenor saxophone")
                .Op(1, 1, 99, "65 45 30 62", "99 95 90 0", vel: 1)
                .Op(2, 1, 86, "62 45 30 62", "99 90 85 0", vel: 5)
                .Op(3, 1, 85, "65 45 30 62", "99 95 90 0", vel: 1, det: 8)
                .Op(4, 3, 76, "62 45 30 62", "99 90 85 0", vel: 5)
                .Op(5, 1, 60, "62 45 30 62", "99 85 80 0", vel: 3)
                .Op(6, 1, 70, "62 45 30 62", "99 85 80 0", vel: 3)
                .Peg("99 45 99 99", "47 50 50 50")
                .Lfo(40, 40, 14, 0, Sine).Pms(4));

            b.Add(new PD("TIMPANI", 5, 0, "Orchestral kettle drum")
                .Op(1, 1, 99, "99 40 30 50", "99 0 0 0", vel: 3, rs: 1)
                .Op(2, 1.5, 76, "99 55 35 55", "99 0 0 0", vel: 4, rs: 1)
                .Op(3, 2, 80, "99 45 30 50", "99 0 0 0", vel: 3, rs: 1, det: 9)
                .Op(4, 1, 55, "99 60 35 55", "99 0 0 0", vel: 4, rs: 1)
                .Peg("99 50 99 99", "52 50 50 50").Pms(0));

            b.Add(new PD("MUSIC BOX", 5, 0, "Music box comb, an octave up")
                .Op(1, 1, 99, "99 42 30 55", "99 0 0 0", vel: 2, rs: 2)
                .Op(2, 5, 64, "99 70 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Op(3, 4, 76, "99 55 30 55", "99 0 0 0", vel: 3, rs: 2)
                .Op(4, 7, 58, "99 70 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Op(5, 1, 74, "99 45 30 55", "99 0 0 0", vel: 2, rs: 2, det: 9)
                .Op(6, 13, 48, "99 70 40 60", "99 0 0 0", vel: 4, rs: 2)
                .Transpose(12).Pms(0));

            b.Add(new PD("SQUARE LD", 2, 0, "Hollow square-wave lead (chip style)")
                .Op(1, 1, 99, "99 99 99 75", "99 99 99 0")
                .Op(2, 2, 88, "99 99 99 75", "99 99 99 0")
                .Pms(4));

            b.Add(new PD("POLY SYNTH", 2, 7, "Brassy polysynth")
                .Op(1, 1, 99, "80 45 35 55", "99 92 88 0", vel: 1)
                .Op(2, 1, 85, "75 40 35 55", "99 82 78 0", vel: 3)
                .Op(3, 1, 96, "80 45 35 55", "99 92 88 0", vel: 1, det: 12)
                .Op(4, 1, 84, "75 40 35 55", "99 82 78 0", vel: 3)
                .Op(5, 1, 50, "75 40 35 55", "99 82 78 0", det: 2)
                .Pms(3));

            b.Add(new PD("WARM PAD", 5, 3, "Warm, soft analog pad")
                .Op(1, 1, 99, "42 30 28 40", "99 96 94 0")
                .Op(2, 1, 72, "42 30 28 40", "99 90 88 0")
                .Op(3, 0.5, 88, "42 30 28 40", "99 96 94 0", det: 9)
                .Op(4, 1, 58, "42 30 28 40", "99 90 88 0")
                .Op(5, 1, 92, "42 30 28 40", "99 96 94 0", det: 3)
                .Op(6, 2, 50, "42 30 28 40", "99 90 88 0")
                .Lfo(30, 20, 6, 0, Tri).Pms(3));

            b.Add(new PD("SPACE PAD", 5, 4, "Shimmering ambient space pad")
                .Op(1, 1, 99, "44 25 22 34", "99 90 92 0")
                .Op(2, 3.5, 62, "40 22 20 34", "99 60 80 0", ams: 3)
                .Op(3, 2, 84, "44 25 22 34", "99 90 92 0", det: 10)
                .Op(4, 5.4, 55, "40 22 20 34", "99 60 80 0", ams: 3)
                .Op(5, 0.5, 80, "44 25 22 34", "99 90 92 0", det: 5)
                .Op(6, 1, 50, "40 22 20 34", "99 80 80 0")
                .Lfo(8, 0, 0, 50, Tri, false).Pms(2));

            b.Add(new PD("SITAR", 3, 7, "Buzzing sitar with sympathetic shimmer")
                .Op(1, 1, 99, "99 38 28 55", "99 75 0 0", vel: 2, rs: 2)
                .Op(2, 1, 86, "99 30 28 55", "99 85 0 0", vel: 3, rs: 2)
                .Op(3, 3, 68, "99 45 30 55", "99 60 0 0", vel: 3, rs: 2)
                .Op(4, 2, 80, "75 30 28 50", "99 70 0 0", vel: 2, rs: 2, det: 9)
                .Op(5, 7, 66, "99 45 30 55", "99 60 0 0", vel: 3, rs: 2)
                .Op(6, 1, 80, "99 40 30 55", "99 70 0 0", vel: 3, rs: 2)
                .Peg("99 30 99 99", "49 50 50 50").Pms(0));

            b.Add(new PD("POWER UP", 2, 0, "Rising power-up chime with a chip trill (SFX)")
                .Op(1, 1, 99, "99 99 55 70", "99 99 0 0")
                .Op(2, 2, 82, "99 99 55 70", "99 99 0 0")
                .Peg("99 45 99 99", "40 75 75 50")
                .Lfo(70, 0, 99, 0, Sq).Pms(5));

            b.Add(new PD("COIN", 2, 0, "Two-tone coin pickup (SFX)")
                .Op(1, 1, 99, "99 99 52 70", "99 99 0 0")
                .Op(2, 2, 80, "99 99 52 70", "99 99 0 0")
                .Peg("25 99 99 99", "50 71 71 49").Pms(0));

            b.Add(new PD("EXPLOSION", 1, 7, "Rumbling explosion (SFX; play low)")
                .Op(1, 0.5, 99, "99 40 30 40", "99 0 0 0", vel: 2)
                .Op(2, 0.71, 99, "99 35 30 40", "99 0 0 0")
                .Op(3, 1, 90, "99 45 30 40", "99 0 0 0", vel: 2)
                .Op(4, 1.37, 99, "99 40 30 40", "99 0 0 0")
                .Op(5, 2.11, 99, "99 40 30 40", "99 0 0 0")
                .Op(6, 3.3, 99, "99 40 30 40", "99 0 0 0")
                .Peg("99 35 99 99", "60 45 45 50").Pms(0));

            b.Add(new PD("ALARM", 2, 0, "Wailing siren / alarm (SFX)")
                .Op(1, 1, 99, "99 99 99 70", "99 99 99 0")
                .Op(2, 2, 80, "99 99 99 70", "99 99 99 0")
                .Lfo(22, 0, 99, 0, Tri).Pms(7));

            b.Add(new PD("WIND", 1, 7, "Howling wind (SFX)")
                .Op(1, 2, 99, "44 30 25 34", "99 80 85 0", ams: 2)
                .Op(2, 2.67, 92, "44 30 25 34", "99 90 90 0")
                .Op(3, 3, 90, "44 30 25 34", "99 80 85 0", ams: 2)
                .Op(4, 4.1, 99, "44 30 25 34", "99 99 99 0")
                .Op(5, 5.6, 99, "44 30 25 34", "99 99 99 0")
                .Op(6, 7.7, 99, "44 30 25 34", "99 99 99 0")
                .Lfo(6, 0, 60, 30, Tri, false).Pms(5));

            b.Add(new PD("BUBBLES", 2, 0, "Rising underwater bubbles (SFX)")
                .Op(1, 1, 99, "99 99 99 60", "99 99 99 0", ams: 3)
                .Op(2, 1, 50, "99 99 99 60", "99 99 99 0")
                .Lfo(55, 0, 99, 70, SawUp).Pms(7));

            // ---- FM drum kit (GM channel 10 map); carriers end at level 0 so hits ring out by themselves.
            b.Add(new PD("KICK", 1, 0, "Kick drum")
                .Fixed(1, 52, 99, "99 60 99 70", "99 0 0 0", vel: 3)
                .Fixed(2, 104, 80, "99 80 99 80", "99 0 0 0", vel: 4)
                .Fixed(3, 3000, 70, "99 90 99 90", "99 0 0 0", vel: 4)
                .Fixed(4, 4100, 85, "99 90 99 90", "99 0 0 0")
                .Peg("99 70 99 99", "85 50 50 50").Pms(0));

            b.Add(new PD("SNARE", 5, 7, "Snare drum: tone body and noisy snares")
                .Fixed(1, 185, 96, "99 66 99 70", "99 0 0 0", vel: 3)
                .Fixed(2, 330, 70, "99 70 99 70", "99 0 0 0", vel: 3)
                .Fixed(3, 3200, 99, "99 60 99 70", "99 0 0 0", vel: 3)
                .Fixed(4, 5830, 99, "99 60 99 70", "99 0 0 0")
                .Fixed(5, 7500, 90, "99 64 99 70", "99 0 0 0", vel: 3)
                .Fixed(6, 2330, 99, "99 60 99 70", "99 0 0 0")
                .Peg("99 75 99 99", "58 50 50 50").Pms(0));

            b.Add(new PD("CLOSED HAT", 5, 7, "Closed hi-hat")
                .Fixed(1, 7000, 99, "99 80 99 85", "99 0 0 0", vel: 3)
                .Fixed(2, 10300, 99, "99 80 99 85", "99 0 0 0")
                .Fixed(3, 8900, 95, "99 80 99 85", "99 0 0 0", vel: 3)
                .Fixed(4, 4730, 99, "99 80 99 85", "99 0 0 0")
                .Fixed(5, 6100, 92, "99 80 99 85", "99 0 0 0", vel: 3)
                .Fixed(6, 12600, 99, "99 80 99 85", "99 0 0 0")
                .Pms(0));

            b.Add(new PD("OPEN HAT", 5, 7, "Open hi-hat")
                .Fixed(1, 7000, 99, "99 52 99 70", "99 0 0 0", vel: 3)
                .Fixed(2, 10300, 99, "99 52 99 70", "99 0 0 0")
                .Fixed(3, 8900, 95, "99 52 99 70", "99 0 0 0", vel: 3)
                .Fixed(4, 4730, 99, "99 52 99 70", "99 0 0 0")
                .Fixed(5, 6100, 92, "99 52 99 70", "99 0 0 0", vel: 3)
                .Fixed(6, 12600, 99, "99 52 99 70", "99 0 0 0")
                .Pms(0));

            b.Add(new PD("TOM", 5, 0, "Tunable tom (pitch follows the key)")
                .Op(1, 1, 99, "99 52 99 65", "99 0 0 0", vel: 3)
                .Op(2, 1.5, 74, "99 70 99 70", "99 0 0 0", vel: 4)
                .Op(3, 2.3, 70, "99 65 99 65", "99 0 0 0", vel: 3)
                .Op(4, 3.7, 70, "99 80 99 70", "99 0 0 0", vel: 4)
                .Peg("99 60 99 99", "57 50 50 50").Pms(0));

            b.Add(new PD("CLAP", 1, 7, "Hand clap")
                .Fixed(1, 1200, 99, "99 58 99 70", "99 0 0 0", vel: 3, ams: 3)
                .Fixed(2, 1730, 99, "99 58 99 70", "99 0 0 0")
                .Fixed(3, 2400, 90, "99 62 99 70", "99 0 0 0", vel: 3, ams: 3)
                .Fixed(4, 3330, 99, "99 58 99 70", "99 0 0 0")
                .Fixed(5, 4410, 99, "99 58 99 70", "99 0 0 0")
                .Fixed(6, 5900, 99, "99 58 99 70", "99 0 0 0")
                .Lfo(85, 0, 0, 99, SawDown).Pms(0));

            b.Add(new PD("CRASH", 1, 7, "Crash cymbal")
                .Fixed(1, 3300, 99, "99 42 99 45", "99 0 0 0", vel: 3)
                .Fixed(2, 4640, 99, "99 42 99 45", "99 0 0 0")
                .Fixed(3, 5600, 92, "99 38 99 45", "99 0 0 0", vel: 3)
                .Fixed(4, 8800, 99, "99 42 99 45", "99 0 0 0")
                .Fixed(5, 2470, 85, "99 42 99 45", "99 0 0 0")
                .Fixed(6, 6990, 99, "99 42 99 45", "99 0 0 0")
                .Pms(0));

            b.Add(new PD("RIDE", 5, 5, "Ride cymbal with bell ping")
                .Fixed(1, 2900, 99, "99 45 99 50", "99 0 0 0", vel: 3)
                .Fixed(2, 4370, 82, "99 45 99 50", "99 0 0 0")
                .Fixed(3, 6600, 88, "99 45 99 50", "99 0 0 0", vel: 3)
                .Fixed(4, 9300, 95, "99 45 99 50", "99 0 0 0")
                .Fixed(5, 5100, 80, "99 45 99 50", "99 0 0 0", vel: 3)
                .Fixed(6, 7800, 85, "99 45 99 50", "99 0 0 0")
                .Pms(0));

            b.Add(new PD("COWBELL", 5, 0, "Cowbell")
                .Fixed(1, 560, 99, "99 66 99 70", "99 0 0 0", vel: 3)
                .Fixed(2, 1120, 80, "99 66 99 70", "99 0 0 0")
                .Fixed(3, 840, 96, "99 66 99 70", "99 0 0 0", vel: 3)
                .Fixed(4, 1680, 80, "99 66 99 70", "99 0 0 0")
                .Pms(0));

            b.Add(new PD("WOODBLOCK", 5, 0, "Wood block / claves (pitch follows the key)")
                .Op(1, 1, 99, "99 68 99 80", "99 0 0 0", vel: 3)
                .Op(2, 2.76, 70, "99 85 99 80", "99 0 0 0", vel: 4)
                .Op(3, 4.1, 78, "99 76 99 80", "99 0 0 0", vel: 3)
                .Pms(0));

            return b;
        }
    }
}
