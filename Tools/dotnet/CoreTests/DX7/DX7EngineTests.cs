using System;
using System.Diagnostics;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.DX7
{
    public class DX7EngineTests
    {
        private readonly ITestOutputHelper _out;
        private const int Rate = DX7TestHelpers.Rate;

        public DX7EngineTests(ITestOutputHelper output) { _out = output; }

        private static double Pitch(float[] x, double startSec = 0.2, double lenSec = 0.1, double maxHz = 4000) =>
            TestUtil.EstimatePitch(x, Rate, (int)(startSec * Rate), (int)(lenSec * Rate), 20, maxHz);

        [Fact]
        public void Algorithm32_Op1Only_IsPureSineAtCorrectPitch()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            var x = DX7TestHelpers.PlayNote(s, 69, 127, 0.5);
            Assert.True(TestUtil.AllFinite(x));
            Assert.InRange(Pitch(x), 439.0, 441.0);
            var thd = DX7TestHelpers.HarmonicRatio(x, Rate / 5, 9600, 440);
            _out.WriteLine($"THD {thd:E3}");
            Assert.True(thd < 0.001, $"harmonic ratio {thd}");
            Assert.True(TestUtil.Peak(x) < 1f, $"peak {TestUtil.Peak(x)}");
            var rms = TestUtil.Rms(x, Rate / 5, Rate / 10);
            Assert.True(rms > 0.03, $"rms {rms}");
            TestUtil.SaveWav("dx7-sine-a440", x, x, Rate);
        }

        [Theory]
        [InlineData(1, 0, 69, 440.0)]
        [InlineData(2, 0, 69, 880.0)]
        [InlineData(0, 0, 69, 220.0)]
        [InlineData(1, 50, 69, 660.0)]
        [InlineData(3, 0, 57, 660.0)]
        [InlineData(0, 50, 69, 330.0)]
        public void RatioMode_ProducesExpectedFrequency(int coarse, int fine, int note, double expected)
        {
            var p = DX7TestHelpers.SinePatch();
            p.Operators[0].FrequencyCoarse = coarse;
            p.Operators[0].FrequencyFine = fine;
            var s = DX7TestHelpers.CreateSynth(p);
            var x = DX7TestHelpers.PlayNote(s, note, 127, 0.4);
            Assert.InRange(Pitch(x), expected * 0.995, expected * 1.005);
        }

        [Theory]
        [InlineData(2, 0, 100.0)]
        [InlineData(2, 30, 199.53)]
        [InlineData(3, 0, 1000.0)]
        [InlineData(1, 50, 31.62)]
        public void FixedMode_IgnoresKeyAndProducesExpectedFrequency(int coarse, int fine, double expected)
        {
            foreach (var note in new[] { 40, 60, 90 })
            {
                var p = DX7TestHelpers.SinePatch();
                p.Operators[0].FixedFrequency = true;
                p.Operators[0].FrequencyCoarse = coarse;
                p.Operators[0].FrequencyFine = fine;
                var s = DX7TestHelpers.CreateSynth(p);
                var x = DX7TestHelpers.PlayNote(s, note, 127, 0.6);
                Assert.InRange(Pitch(x, 0.2, 0.3), expected * 0.99, expected * 1.01);
            }
        }

        [Fact]
        public void Transpose_ShiftsPitchByOctave()
        {
            var p = DX7TestHelpers.SinePatch();
            p.Transpose = 36;
            var s = DX7TestHelpers.CreateSynth(p);
            var x = DX7TestHelpers.PlayNote(s, 57, 127, 0.4);
            Assert.InRange(Pitch(x), 438, 442);
        }

        [Fact]
        public void PitchBend_UsesRpnRange()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.RpnMsb, 0));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.RpnLsb, 0));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.DataEntryMsb, 12));
            s.ProcessMidiMessage(MidiMessage.PitchBend(0, 16383));
            var x = DX7TestHelpers.PlayNote(s, 57, 127, 0.4);
            Assert.InRange(Pitch(x), 430, 445);
        }

        [Fact]
        public void Feedback_AddsHarmonics()
        {
            double prev = -1;
            for (var fb = 0; fb <= 7; fb++)
            {
                var p = DX7TestHelpers.SinePatch();
                p.Operators[0].OutputLevel = 0;
                p.Operators[5].OutputLevel = 99; // OP6 carries the feedback in algorithm 32
                p.Feedback = fb;
                var s = DX7TestHelpers.CreateSynth(p);
                var x = DX7TestHelpers.PlayNote(s, 57, 127, 0.4);
                var h = DX7TestHelpers.HarmonicRatio(x, Rate / 5, 9600, 220);
                _out.WriteLine($"FB {fb}: harmonic ratio {h:F4}");
                Assert.True(TestUtil.AllFinite(x));
                if (fb >= 3) Assert.True(h > prev, $"FB {fb} should be brighter than FB {fb - 1}");
                prev = h;
                if (fb == 7) TestUtil.SaveWav("dx7-feedback7", x, x, Rate);
            }
            Assert.True(prev > 0.3);
        }

        [Fact]
        public void Modulation_IncreasesWithModulatorLevel()
        {
            // Algorithm 1: OP2 modulates OP1. More OP2 level → more sidebands.
            double prev = -1;
            foreach (var ol in new[] { 0, 60, 75, 90, 99 })
            {
                var p = DX7TestHelpers.SinePatch();
                p.AlgorithmNumber = 1;
                p.Operators[1].OutputLevel = ol;
                var s = DX7TestHelpers.CreateSynth(p);
                var x = DX7TestHelpers.PlayNote(s, 57, 127, 0.4);
                var h = DX7TestHelpers.Centroid(x, Rate / 5);
                _out.WriteLine($"OP2 level {ol}: centroid {h:F1} Hz");
                Assert.True(h > prev);
                prev = h;
            }
        }

        [Fact]
        public void EveryAlgorithm_OnlyCarriersAreAudibleAlone()
        {
            for (var alg = 0; alg < 32; alg++)
            {
                for (var op = 0; op < 6; op++)
                {
                    var p = DX7TestHelpers.SinePatch();
                    p.Algorithm = alg;
                    p.Feedback = 0;
                    for (var i = 0; i < 6; i++) p.Operators[i].OutputLevel = i == op ? 99 : 0;
                    var s = DX7TestHelpers.CreateSynth(p);
                    var x = DX7TestHelpers.PlayNote(s, 60, 127, 0.1);
                    var rms = TestUtil.Rms(x, 2400, 2400);
                    var carrier = DX7Algorithms.IsCarrier(alg, op);
                    Assert.True(carrier ? rms > 0.01 : rms < 1e-6, $"alg {alg + 1} op {op + 1} carrier={carrier} rms={rms}");
                }
            }
        }

        [Fact]
        public void EveryAlgorithm_ModulatorsChangeTheirTargets()
        {
            for (var alg = 0; alg < 32; alg++)
            {
                for (var op = 0; op < 6; op++)
                {
                    var mods = DX7Algorithms.Modulators(alg, op);
                    if (mods.Length == 0 || !DX7Algorithms.IsCarrier(alg, op)) continue;
                    var p = DX7TestHelpers.SinePatch();
                    p.Algorithm = alg;
                    for (var i = 0; i < 6; i++) p.Operators[i].OutputLevel = 0;
                    p.Operators[op].OutputLevel = 99;
                    var plain = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), 57, 127, 0.3);
                    p.Operators[mods[0]].OutputLevel = 90;
                    p.Operators[mods[0]].FrequencyCoarse = 1;
                    var modded = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), 57, 127, 0.3);
                    var h0 = DX7TestHelpers.HarmonicRatio(plain, 4800, 4800, 220);
                    var h1 = DX7TestHelpers.HarmonicRatio(modded, 4800, 4800, 220);
                    Assert.True(h1 > h0 + 0.05, $"alg {alg + 1}: OP{mods[0] + 1} should modulate OP{op + 1} ({h0:F3} → {h1:F3})");
                }
            }
        }

        [Fact]
        public void Algorithms4And6_HaveMultiOperatorFeedbackLoops()
        {
            foreach (var alg in new[] { 3, 5 })
            {
                var spectra = new double[2][];
                foreach (var fb in new[] { 0, 7 })
                {
                    var p = DX7TestHelpers.SinePatch();
                    p.Algorithm = alg;
                    p.Feedback = fb;
                    for (var i = 0; i < 6; i++) p.Operators[i].OutputLevel = 0;
                    // chain carrier: OP4 (alg 4) / OP5 (alg 6) is the bottom of the 6→5(→4) chain
                    var carrier = alg == 3 ? 3 : 4;
                    p.Operators[carrier].OutputLevel = 99;
                    p.Operators[5].OutputLevel = 70;
                    if (alg == 3) p.Operators[4].OutputLevel = 70;
                    var x = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), 57, 127, 0.4);
                    Assert.True(TestUtil.AllFinite(x));
                    var spec = new double[20];
                    for (var k = 0; k < 20; k++) spec[k] = DX7TestHelpers.Magnitude(x, 9600, 9600, 220 * (k + 1));
                    spectra[fb == 0 ? 0 : 1] = spec;
                }
                double diff = 0, norm = 0;
                for (var k = 0; k < 20; k++)
                {
                    diff += (spectra[0][k] - spectra[1][k]) * (spectra[0][k] - spectra[1][k]);
                    norm += spectra[0][k] * spectra[0][k];
                }
                var rel = Math.Sqrt(diff / norm);
                _out.WriteLine($"alg {alg + 1}: spectral change from loop feedback {rel:F3}");
                Assert.True(rel > 0.1, $"alg {alg + 1} loop feedback should change the spectrum ({rel:F3})");
            }
        }

        private static DX7Patch EnvelopePatch(int r1, int r2, int r3, int r4, int l1, int l2, int l3, int l4)
        {
            var p = DX7TestHelpers.SinePatch();
            p.Operators[0].Rates = new[] { r1, r2, r3, r4 };
            p.Operators[0].Levels = new[] { l1, l2, l3, l4 };
            return p;
        }

        private static double TimeToReach(float[] x, double fraction, double reference)
        {
            var env = DX7TestHelpers.RmsEnvelope(x, 48);
            for (var i = 0; i < env.Length; i++) if (env[i] >= reference * fraction) return i * 48.0 / Rate;
            return double.PositiveInfinity;
        }

        [Fact]
        public void Envelope_AttackTimesAreMonotonicAndReasonable()
        {
            double prev = double.PositiveInfinity;
            foreach (var r in new[] { 30, 50, 70, 85, 99 })
            {
                var s = DX7TestHelpers.CreateSynth(EnvelopePatch(r, 99, 99, 99, 99, 99, 99, 0));
                var x = DX7TestHelpers.PlayNote(s, 69, 127, 3.0);
                var full = TestUtil.Rms(x, x.Length - 4800, 4800);
                var t = TimeToReach(x, 0.9, full);
                _out.WriteLine($"attack rate {r}: {t * 1000:F1} ms to 90%");
                Assert.True(t < prev, "faster rate must attack faster");
                prev = t;
                if (r == 99) Assert.True(t < 0.005);
                if (r == 50) Assert.InRange(t, 0.05, 1.5);
            }
        }

        [Fact]
        public void Envelope_DecayTimesAreMonotonicAndInDbDomain()
        {
            double prev = 0;
            foreach (var r in new[] { 85, 70, 60, 50 })
            {
                var s = DX7TestHelpers.CreateSynth(EnvelopePatch(99, r, 99, 99, 99, 0, 0, 0));
                var x = DX7TestHelpers.PlayNote(s, 69, 127, 4.0);
                var env = DX7TestHelpers.RmsEnvelope(x, 48);
                var peak = 0.0; var peakIdx = 0;
                for (var i = 0; i < env.Length; i++) if (env[i] > peak) { peak = env[i]; peakIdx = i; }
                // time from peak to -20 dB and to -40 dB: equal dB steps take equal time (linear in dB).
                int i20 = -1, i40 = -1;
                for (var i = peakIdx; i < env.Length; i++)
                {
                    if (i20 < 0 && env[i] < peak * 0.1) i20 = i;
                    if (i40 < 0 && env[i] < peak * 0.01) { i40 = i; break; }
                }
                Assert.True(i20 > 0 && i40 > 0, $"rate {r} should decay below -40 dB within 4 s");
                var t20 = (i20 - peakIdx) * 0.001;
                var t40 = (i40 - peakIdx) * 0.001;
                _out.WriteLine($"decay rate {r}: -20dB {t20:F3}s, -40dB {t40:F3}s");
                Assert.InRange(t40 / t20, 1.6, 2.4);
                Assert.True(t20 > prev, "slower rate must decay slower");
                prev = t20;
            }
        }

        [Fact]
        public void Envelope_ReleaseEndsNoteAndFreesVoice()
        {
            foreach (var r4 in new[] { 50, 70, 90 })
            {
                var s = DX7TestHelpers.CreateSynth(EnvelopePatch(99, 99, 99, r4, 99, 99, 90, 0));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
                TestUtil.Render(s, 0.3);
                Assert.Equal(1, s.ActiveVoiceCount);
                s.ProcessMidiMessage(MidiMessage.NoteOff(0, 60));
                var (tail, _) = TestUtil.Render(s, 3.0);
                Assert.Equal(0, s.ActiveVoiceCount);
                var end = TestUtil.Rms(tail, tail.Length - 4800, 4800);
                Assert.True(end < 1e-6, $"release {r4} should be silent at the end ({end})");
                // monotonic decay after note off
                var env = DX7TestHelpers.RmsEnvelope(tail, 2400);
                for (var i = 2; i < env.Length; i++) Assert.True(env[i] <= env[i - 1] * 1.05 + 1e-9);
            }
        }

        [Fact]
        public void Envelope_SustainHoldsUntilNoteOff()
        {
            var s = DX7TestHelpers.CreateSynth(EnvelopePatch(99, 80, 99, 70, 99, 80, 80, 0));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            var (x, _) = TestUtil.Render(s, 2.0);
            var a = TestUtil.Rms(x, Rate / 2, 4800);
            var b = TestUtil.Rms(x, x.Length - 4800, 4800);
            Assert.InRange(b / a, 0.97, 1.03);
            Assert.Equal(1, s.ActiveVoiceCount);
        }

        [Fact]
        public void Envelope_OutputLevelStepsAreAbout075Db()
        {
            double Level(int ol)
            {
                var p = DX7TestHelpers.SinePatch();
                p.Operators[0].OutputLevel = ol;
                var x = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), 69, 127, 0.3);
                return TestUtil.Rms(x, 4800, 4800);
            }
            var db = 20 * Math.Log10(Level(99) / Level(79));
            Assert.InRange(db, 14.0, 16.0); // 20 steps × 0.75 dB
        }

        [Fact]
        public void VelocitySensitivity_ChangesLevel()
        {
            double Level(int kvs, int vel)
            {
                var p = DX7TestHelpers.SinePatch();
                p.Operators[0].VelocitySensitivity = kvs;
                var x = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), 69, vel, 0.3);
                return TestUtil.Rms(x, 4800, 4800);
            }
            Assert.InRange(Level(0, 30) / Level(0, 127), 0.99, 1.01);
            Assert.True(Level(7, 127) > 3 * Level(7, 30));
            Assert.True(Level(7, 64) > Level(7, 30));
            Assert.True(Level(3, 30) > Level(7, 30));
        }

        [Fact]
        public void KeyboardLevelScaling_AttenuatesAwayFromBreakPoint()
        {
            double Level(int note)
            {
                var p = DX7TestHelpers.SinePatch();
                p.Operators[0].BreakPoint = 39; // C3 = MIDI 60
                p.Operators[0].RightDepth = 99;
                p.Operators[0].RightCurve = DX7ScalingCurve.NegativeLinear;
                p.Operators[0].LeftDepth = 50;
                p.Operators[0].LeftCurve = DX7ScalingCurve.NegativeExponential;
                var x = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), note, 127, 0.3);
                return TestUtil.Rms(x, 4800, 4800);
            }
            var c = Level(60);
            Assert.True(Level(72) < c * 0.5);
            Assert.True(Level(84) < Level(72));
            Assert.True(Level(36) < c);
        }

        [Fact]
        public void PitchEnvelope_BendsPitch()
        {
            var p = DX7TestHelpers.SinePatch();
            p.PitchLevels = new[] { 99, 50, 50, 50 };
            p.PitchRates = new[] { 99, 30, 99, 99 };
            var x = DX7TestHelpers.PlayNote(DX7TestHelpers.CreateSynth(p), 57, 127, 4.0);
            var early = Pitch(x, 0.02, 0.05, 20000);
            var late = Pitch(x, 3.8, 0.1);
            _out.WriteLine($"pitch EG: {early:F1} Hz → {late:F1} Hz");
            Assert.True(early > 400);
            Assert.InRange(late, 218, 222);
        }

        [Fact]
        public void Lfo_ModWheelAddsVibrato()
        {
            var p = DX7TestHelpers.SinePatch();
            p.PitchModSensitivity = 7;
            p.LfoSpeed = 40;
            p.LfoWave = DX7LfoWave.Sine;
            var s = DX7TestHelpers.CreateSynth(p);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.ModulationWheel, 127));
            var x = DX7TestHelpers.PlayNote(s, 69, 127, 1.0);
            double min = 1e9, max = 0;
            for (var t = 0.1; t < 0.9; t += 0.02)
            {
                var f = Pitch(x, t, 0.02);
                min = Math.Min(min, f); max = Math.Max(max, f);
            }
            _out.WriteLine($"vibrato {min:F1}..{max:F1}");
            Assert.True(max / min > 1.1);
        }

        [Fact]
        public void Multitimbral_ProgramChangesArePerChannel()
        {
            var s = DX7TestHelpers.CreateSynth();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 0));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 5));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(2, 37));
            s.GetChannelProgram(0, out var b0, out var v0, out _);
            s.GetChannelProgram(1, out var b1, out var v1, out _);
            s.GetChannelProgram(2, out var b2, out var v2, out _);
            Assert.Equal((0, 0), (b0, v0));
            Assert.Equal((0, 5), (b1, v1));
            Assert.Equal((1, 5), (b2, v2));
            Assert.Equal(s.Banks[0].Voices[5].Name, s.GetChannelPatch(1).Name);
            Assert.Equal(s.Banks[1].Voices[5].Name, s.GetChannelPatch(2).Name);

            // Bank select: CC0 = 1 → programs start at bank 4 (wrapping around the 2 built-in banks → 0)
            s.ProcessMidiMessage(MidiMessage.ControlChange(3, MidiController.BankSelectMsb, 1));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(3, 33));
            s.GetChannelProgram(3, out var b3, out var v3, out _);
            Assert.Equal((1, 1), (b3, v3));

            // Notes on two channels sound with their own patches simultaneously
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOn(1, 64, 100));
            TestUtil.Render(s, 0.1);
            Assert.Equal(2, s.ActiveVoiceCount);
        }

        [Fact]
        public void GmMapping_SelectsBuiltInPatchesAndDrums()
        {
            var s = new DX7Synthesizer { GeneralMidiMapping = true };
            s.Initialize(Rate);
            for (var prog = 0; prog < 128; prog++)
            {
                s.ProcessMidiMessage(MidiMessage.ProgramChange(0, prog));
                s.GetChannelProgram(0, out var bank, out var voice, out var builtIn);
                Assert.True(builtIn);
                Assert.InRange(bank, 0, DX7BuiltInBanks.Count - 1);
                Assert.InRange(voice, 0, 31);
            }
        }

        [Fact]
        public void LiveEdit_QueuedRatioChangeRetunesSoundingNote()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (a, _) = TestUtil.Render(s, 0.3);
            Assert.True(s.QueueOperatorParameter(0, 0, DX7OperatorParam.FrequencyCoarse, 2));
            var (b, _) = TestUtil.Render(s, 0.3);
            Assert.InRange(Pitch(a, 0.1, 0.1), 438, 442);
            Assert.InRange(Pitch(b, 0.1, 0.1), 876, 884);
            Assert.Equal(2, s.GetChannelPatch(0).Operators[0].FrequencyCoarse);
        }

        [Fact]
        public void LiveEdit_IsThreadSafeFromManyThreads()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            var threads = new System.Threading.Thread[4];
            for (var t = 0; t < threads.Length; t++)
            {
                var id = t;
                threads[t] = new System.Threading.Thread(() =>
                {
                    for (var i = 0; i < 200; i++)
                    {
                        while (!s.QueueOperatorParameter(0, id, DX7OperatorParam.OutputLevel, 50 + i % 49)) System.Threading.Thread.Yield();
                    }
                });
                threads[t].Start();
            }
            var buffer = new float[256];
            var buffer2 = new float[256];
            var alive = true;
            while (alive)
            {
                s.Render(buffer, buffer2);
                alive = false;
                foreach (var th in threads) if (th.IsAlive) alive = true;
            }
            s.Render(buffer, buffer2);
            for (var op = 0; op < 4; op++) Assert.Equal(50 + 199 % 49, s.GetChannelPatch(0).Operators[op].OutputLevel);
        }

        [Fact]
        public void Polyphony_IsLimitedPerChannelAndInTotal()
        {
            var s = new DX7Synthesizer(16, 64);
            s.Initialize(Rate);
            s.QueuePatch(0, EnvelopePatch(99, 99, 99, 99, 99, 99, 99, 0));
            for (var n = 0; n < 30; n++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 40 + n, 100));
            TestUtil.Render(s, 0.05);
            Assert.Equal(16, s.ActiveVoiceCount);
            for (var ch = 1; ch < 8; ch++)
            for (var n = 0; n < 16; n++)
                s.ProcessMidiMessage(MidiMessage.NoteOn(ch, 40 + n, 100));
            TestUtil.Render(s, 0.05);
            Assert.Equal(64, s.ActiveVoiceCount);
        }

        [Fact]
        public void VoiceStealing_IsClickFree()
        {
            var s = new DX7Synthesizer(4, 4);
            s.Initialize(Rate);
            s.QueuePatch(0, DX7TestHelpers.SinePatch());
            var (x, _) = TestUtil.Render(s, 1.0, 64, pos =>
            {
                if (pos % 2400 == 0) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 48 + (pos / 2400) % 24, 100));
            });
            Assert.True(TestUtil.AllFinite(x));
            // Largest sample-to-sample jump should stay well below a full-scale click.
            var maxJump = 0f;
            for (var i = 1; i < x.Length; i++) maxJump = Math.Max(maxJump, Math.Abs(x[i] - x[i - 1]));
            Assert.True(maxJump < 0.15f, $"max jump {maxJump}");
            Assert.Equal(4, s.ActiveVoiceCount);
        }

        [Fact]
        public void MonoMode_LegatoRetunesOneVoice()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.SetMonoMode(0, true);
            TestUtil.Render(s, 0.01); // apply the queued function change
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100));
            TestUtil.Render(s, 0.2);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (x, _) = TestUtil.Render(s, 0.3);
            Assert.Equal(1, s.ActiveVoiceCount);
            Assert.InRange(Pitch(x, 0.1, 0.1), 438, 442);
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 69));
            var (y, _) = TestUtil.Render(s, 0.3);
            Assert.InRange(Pitch(y, 0.1, 0.1), 218, 222);
        }

        [Fact]
        public void StolenVoiceThatEndsByItself_StillStartsTheWaitingNote()
        {
            var s = new DX7Synthesizer(1, 1);
            s.Initialize(Rate);
            var silent = DX7TestHelpers.SinePatch();
            silent.Operators[0].Levels = new[] { 0, 0, 0, 0 };
            s.QueuePatch(0, silent);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.QueuePatch(0, DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 64, 100));
            var (x, _) = TestUtil.Render(s, 0.3);
            Assert.Equal(1, s.ActiveVoiceCount);
            Assert.InRange(Pitch(x, 0.1, 0.1), 327, 332);
        }

        [Fact]
        public void MonoOnAndPolyOnControllers_SwitchMode()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.AllNotesOff, 0));
            Assert.False(s.GetFunctionSettings(0).Mono);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.MonoOn, 1));
            Assert.True(s.GetFunctionSettings(0).Mono);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 64, 100));
            TestUtil.Render(s, 0.05);
            Assert.Equal(1, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.PolyOn, 0));
            Assert.False(s.GetFunctionSettings(0).Mono);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.AllNotesOff, 0));
            Assert.False(s.GetFunctionSettings(0).Mono);
        }

        [Fact]
        public void Portamento_GlidesBetweenNotes()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Portamento, 127));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.PortamentoTime, 90));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100));
            TestUtil.Render(s, 0.3);
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 57));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (x, _) = TestUtil.Render(s, 3.0);
            var early = Pitch(x, 0.03, 0.03);
            var late = Pitch(x, 2.8, 0.1);
            Assert.True(early < 400, $"early {early}");
            Assert.InRange(late, 436, 444);
        }

        [Fact]
        public void VintageMode_StaysCloseToCleanOutput()
        {
            float[] Run(bool vintage)
            {
                var s = new DX7Synthesizer { VintageMode = vintage };
                s.Initialize(Rate);
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
                return TestUtil.Render(s, 0.5).L;
            }
            var clean = Run(false);
            var lofi = Run(true);
            Assert.True(TestUtil.AllFinite(lofi));
            var rc = TestUtil.Rms(clean, 4800, 9600);
            var rv = TestUtil.Rms(lofi, 4800, 9600);
            Assert.InRange(rv / rc, 0.6, 1.2);
            TestUtil.SaveWav("dx7-vintage", lofi, lofi, Rate);
        }

        [Fact]
        public void EnvelopeShape_MatchesEngineBehaviour()
        {
            var op = new DX7Operator { Rates = new[] { 70, 50, 40, 60 }, Levels = new[] { 99, 80, 70, 0 } };
            var pts = DX7EnvelopeShape.Operator(op, 60, out var rel);
            Assert.True(rel > 0);
            var max = 0f;
            foreach (var p in pts) max = Math.Max(max, p.Value);
            Assert.InRange(max, 0.95f, 1.0f);
            Assert.True(pts[pts.Count - 1].Value < 0.01f);
            // Sustain at level 70 ≈ -21.75 dB
            var atRelease = pts.Find(p => p.Time >= rel - 0.01f).Value;
            Assert.InRange(20 * Math.Log10(atRelease), -23.0, -20.5);

            var patch = DX7TestHelpers.SinePatch();
            patch.PitchLevels = new[] { 99, 50, 50, 50 };
            var pitch = DX7EnvelopeShape.Pitch(patch, out _);
            var top = 0f;
            foreach (var p in pitch) top = Math.Max(top, p.Value);
            Assert.InRange(top, 46f, 48.5f);
        }

        [Fact]
        public void ParameterMetadata_IsConsistent()
        {
            Assert.Equal("OP1 Output Level", DX7Parameters.GetName(DX7Parameters.OperatorParameter(0, DX7OperatorParam.OutputLevel)));
            Assert.Equal("OP6 EG Rate 1", DX7Parameters.GetName(0));
            Assert.Equal("Algorithm", DX7Parameters.GetName(134));
            Assert.Equal(31, DX7Parameters.MaxValue(134));
            Assert.Equal("C3", DX7Parameters.BreakPointName(39));
            Assert.Equal("A-1", DX7Parameters.BreakPointName(0));
            var p = new DX7Patch();
            for (var i = 0; i < DX7Parameters.VoiceParameterCount; i++)
            {
                Assert.True(p.SetParameter(i, 1000));
                Assert.Equal(DX7Parameters.MaxValue(i), p.GetParameter(i));
            }
            Assert.False(p.SetParameter(200, 1));
        }

        [Fact]
        public void AllSoundOff_SilencesQuickly()
        {
            var s = DX7TestHelpers.CreateSynth(DX7TestHelpers.SinePatch());
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            TestUtil.Render(s, 0.1);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.AllSoundOff, 0));
            TestUtil.Render(s, 0.01);
            Assert.Equal(0, s.ActiveVoiceCount);
        }
    }
}
