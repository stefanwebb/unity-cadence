using System;
using StefanWebb.Cadence.Synths.OPL;
using Xunit;

namespace StefanWebb.Cadence.Tests.OPL
{
    public class OPLEngineTests
    {
        private static OPLInstrument SinePatch(int ws = 0, int fb = 0, int carrierDecay = 0, bool sustaining = true, int sl = 0, int mult = 1)
        {
            // Modulator fully attenuated so the carrier is a pure waveform.
            var mod = OPLOperatorParams.Make(15, 0, 0, 15, 1, 63);
            var car = OPLOperatorParams.Make(15, carrierDecay, sl, 8, mult, 0, ws, sustaining);
            return OPLInstrument.TwoOp("test", mod, car, fb, 0);
        }

        private static float[] RenderChip(OPLChip chip, int frames)
        {
            var l = new float[frames];
            var r = new float[frames];
            chip.Generate(l, r);
            return l;
        }

        private static OPLChip ChipWith(OPLInstrument inst, int block, int fnum, bool opl3 = true)
        {
            var chip = new OPLChip(opl3);
            chip.WriteRegister(0x01, 0x20);
            if (opl3) chip.WriteRegister(0x105, 1);
            chip.LoadInstrument(0, inst);
            chip.SetNote(0, block, fnum, true);
            return chip;
        }

        [Fact]
        public void MultiplierTable_HasChipQuirks()
        {
            var expected = new[] { 0.5, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 12, 12, 15, 15 };
            for (var i = 0; i < 16; i++) Assert.Equal(expected[i], OPLTables.Multiplier(i));
        }

        [Theory]
        [InlineData(4, 580)]   // ≈ 440 Hz
        [InlineData(3, 345)]
        [InlineData(5, 1000)]
        [InlineData(2, 700)]
        public void BlockFnum_ProducesDataSheetFrequency(int block, int fnum)
        {
            var expected = fnum * OPLTables.ChipRate / Math.Pow(2, 20 - block);
            Assert.Equal(expected, OPLTables.BlockFnumToHz(block, fnum), 6);
            var chip = ChipWith(SinePatch(), block, fnum);
            var x = RenderChip(chip, 20000);
            var hz = TestUtil.EstimatePitch(x, (int)Math.Round(OPLChip.SampleRate), 4000, 8000, 30, 3000);
            // EstimatePitch takes an integer rate; correct for the fractional chip rate.
            hz *= OPLChip.SampleRate / Math.Round(OPLChip.SampleRate);
            Assert.InRange(hz, expected * 0.995, expected * 1.005);
        }

        [Fact]
        public void A440_FnumIs580InBlock4()
        {
            OPLTables.HzToBlockFnum(440, out var block, out var fnum);
            Assert.Equal(4, block);
            Assert.Equal(580, fnum);
        }

        [Fact]
        public void MidiNotes_MapToBlockFnumWithinFourCents()
        {
            for (var note = 12; note <= 114; note++) // 6208 Hz is the highest OPL pitch
            {
                var hz = 440 * Math.Pow(2, (note - 69) / 12.0);
                OPLTables.HzToBlockFnum(hz, out var block, out var fnum);
                Assert.InRange(fnum, 0, 1023);
                if (block > 0) Assert.InRange(fnum, 512, 1023);
                var played = OPLTables.BlockFnumToHz(block, fnum);
                var cents = 1200 * Math.Log(played / hz, 2);
                Assert.InRange(cents, -4, 4);
            }
        }

        [Fact]
        public void LogSinAndExp_ReconstructSine()
        {
            for (var p = 0; p < 1024; p += 7)
            {
                var v = OPLTables.WaveSample(0, p, 0);
                var expected = Math.Sin((p + 0.5) * 2 * Math.PI / 1024) * 4085;
                Assert.InRange(v, expected - 40, expected + 40);
            }
        }

        [Fact]
        public void Waveforms_HaveTheirShapes()
        {
            int W(int ws, int p) => OPLTables.WaveSample(ws, p, 0);
            for (var p = 0; p < 1024; p++)
            {
                var sine = W(0, p);
                var q = p >> 8; // quarter
                // 1 half-sine
                Assert.Equal(p < 512 ? sine : 0, W(1, p));
                // 2 abs-sine
                Assert.Equal(Math.Abs(sine), W(2, p));
                // 3 quarter sine: rising quarters only, positive
                Assert.Equal((q & 1) == 0 ? Math.Abs(sine) : 0, W(3, p));
                // 4 alternating sine: double-speed sine, first half only
                Assert.Equal(p < 512 ? W(0, (p * 2) & 1023) : 0, W(4, p));
                // 5 camel sine: double-speed abs sine, first half only
                Assert.Equal(p < 512 ? Math.Abs(W(0, (p * 2) & 1023)) : 0, W(5, p));
                // 6 square
                Assert.Equal(p < 512 ? OPLTables.MaxOutput : -OPLTables.MaxOutput, W(6, p));
                // 7 log saw: positive first half, negative second
                var s = W(7, p);
                if (p < 512) Assert.True(s >= 0); else Assert.True(s <= 0);
                if (p < 256) Assert.True(s > 0);
                if (p >= 768) Assert.True(s < 0);
            }
            // Log saw decays (exponentially) within each half.
            for (var p = 1; p < 512; p++) Assert.True(W(7, p) <= W(7, p - 1));
            Assert.True(W(7, 0) > 8 * W(7, 300));
            // Attenuation of 256 log units = one octave = half amplitude.
            Assert.InRange(OPLTables.WaveSample(6, 0, 256), 2040, 2045);
        }

        [Fact]
        public void Opl2_IgnoresOpl3Waveforms_AndNeedsWaveSelectEnable()
        {
            var chip = new OPLChip(false);
            chip.LoadInstrument(0, SinePatch(ws: 1));
            chip.SetNote(0, 4, 580, true);
            var noWse = RenderChip(chip, 4000);
            Assert.Contains(noWse, v => v < -0.05f); // plain sine: negative half present
            chip.WriteRegister(0x01, 0x20);
            var halfSine = RenderChip(chip, 4000);
            Assert.DoesNotContain(halfSine, v => v < -0.001f);
        }

        private static int SamplesUntil(float[] x, Func<float, bool> cond, int windowSize = 256)
        {
            for (var i = 0; i + windowSize <= x.Length; i += windowSize)
            {
                float peak = 0; for (var k = 0; k < windowSize; k++) peak = Math.Max(peak, Math.Abs(x[i + k]));
                if (cond(peak)) return i;
            }
            return x.Length;
        }

        [Fact]
        public void DecayRates_AreMonotonicAndRoughlyDoubling()
        {
            var prev = int.MaxValue;
            double prevTime = 0;
            for (var dr = 6; dr <= 15; dr++)
            {
                var chip = ChipWith(SinePatch(carrierDecay: dr, sl: 15), 4, 580);
                var x = RenderChip(chip, (int)(OPLChip.SampleRate * 4));
                var t = SamplesUntil(x, p => p < 0.125f * 0.01f, 16); // −40 dB
                Assert.True(t < prev, $"DR {dr} took {t} samples, previous {prev}");
                if (dr > 6 && dr < 14) Assert.True(prevTime / t > 1.6 && prevTime / t < 2.5, $"DR {dr}: {t} vs {prevTime}");
                prev = t; prevTime = t;
            }
        }

        [Fact]
        public void AttackRates_AreMonotonic()
        {
            var prev = int.MaxValue;
            for (var ar = 4; ar <= 15; ar++)
            {
                var mod = OPLOperatorParams.Make(15, 0, 0, 15, 1, 63);
                var car = OPLOperatorParams.Make(ar, 0, 0, 8, 1, 0);
                var chip = ChipWith(OPLInstrument.TwoOp("a", mod, car, 0, 0), 4, 580);
                var x = RenderChip(chip, (int)(OPLChip.SampleRate * 3));
                var t = SamplesUntil(x, p => p > 0.125f * 0.7f, 64);
                Assert.True(t < prev || t == 0, $"AR {ar} took {t}, previous {prev}");
                prev = t;
            }
            Assert.Equal(0, prev); // AR 15 is instant
        }

        [Fact]
        public void PercussiveEnvelope_DecaysWhileHeld_SustainingHolds()
        {
            var sus = ChipWith(SinePatch(carrierDecay: 8, sustaining: true, sl: 4), 4, 580);
            var perc = ChipWith(SinePatch(carrierDecay: 8, sustaining: false, sl: 4), 4, 580);
            var n = (int)(OPLChip.SampleRate * 3);
            var a = RenderChip(sus, n);
            var b = RenderChip(perc, n);
            var lateA = TestUtil.Rms(a, n - 10000, 10000);
            var lateB = TestUtil.Rms(b, n - 10000, 10000);
            // Sustaining holds at SL 4 = −12 dB: 0.125 × 0.25 / √2 ≈ 0.022 RMS.
            Assert.InRange(lateA, 0.015, 0.03);
            Assert.True(lateB < lateA * 0.05, $"percussive {lateB} vs sustained {lateA}");
        }

        [Fact]
        public void Release_SilencesAfterKeyOff()
        {
            var chip = ChipWith(SinePatch(), 4, 580);
            RenderChip(chip, 5000);
            chip.SetNote(0, 4, 580, false);
            var x = RenderChip(chip, (int)OPLChip.SampleRate);
            Assert.True(TestUtil.Rms(x, x.Length - 5000, 5000) < 1e-4);
        }

        private static double HarmonicRatio(float[] x, int sampleRate, double f0)
        {
            // Energy at harmonics 2..10 relative to the fundamental (Goertzel).
            double Power(double f)
            {
                double w = 2 * Math.PI * f / sampleRate, c = 2 * Math.Cos(w), s1 = 0, s2 = 0;
                for (var i = 0; i < x.Length; i++) { var s0 = x[i] + c * s1 - s2; s2 = s1; s1 = s0; }
                return s1 * s1 + s2 * s2 - c * s1 * s2;
            }
            // Fraction of the signal energy that is not the fundamental.
            var fund = 2 * Power(f0) / x.Length;
            double total = 0; foreach (var v in x) total += v * v;
            return 1 - fund / total;
        }

        [Fact]
        public void Feedback_AddsHarmonics()
        {
            double prev = -1;
            foreach (var fb in new[] { 0, 3, 5, 7 })
            {
                // Modulator alone (additive connection, carrier silent) so feedback is audible directly.
                var mod = OPLOperatorParams.Make(15, 0, 0, 15, 1, 0);
                var car = OPLOperatorParams.Make(15, 0, 0, 15, 1, 63);
                var chip = ChipWith(OPLInstrument.TwoOp("fb", mod, car, fb, 1), 4, 580);
                var x = RenderChip(chip, 16000);
                var seg = new float[12000]; Array.Copy(x, 4000, seg, 0, seg.Length);
                var ratio = HarmonicRatio(seg, (int)OPLChip.SampleRate, OPLTables.BlockFnumToHz(4, 580));
                Assert.True(ratio > prev, $"FB {fb}: harmonic ratio {ratio} not above {prev}");
                prev = ratio;
            }
            Assert.True(prev > 0.3);
        }

        [Fact]
        public void Tremolo_ModulatesLevel()
        {
            var mod = OPLOperatorParams.Make(15, 0, 0, 15, 1, 63);
            var car = OPLOperatorParams.Make(15, 0, 0, 8, 1, 0, tremolo: true);
            var chip = ChipWith(OPLInstrument.TwoOp("am", mod, car, 0, 0), 4, 580);
            chip.WriteRegister(0xBD, 0x80); // deep tremolo 4.8 dB
            var x = RenderChip(chip, (int)OPLChip.SampleRate);
            double min = 1, max = 0;
            for (var i = 0; i + 1000 <= x.Length; i += 1000) { var p = TestUtil.Peak(x[i..(i + 1000)]); min = Math.Min(min, p); max = Math.Max(max, p); }
            var depthDb = 20 * Math.Log10(max / min);
            Assert.InRange(depthDb, 3.5, 5.5);
        }

        [Fact]
        public void FourOpMode_ProducesSound_AndPairsChannels()
        {
            var chip = new OPLChip(true);
            chip.WriteRegister(0x105, 1);
            chip.WriteRegister(0x104, 1); // channels 0+3 form a 4-op pair
            var silentMod = OPLOperatorParams.Make(15, 0, 0, 15, 1, 63);
            var car = OPLOperatorParams.Make(15, 0, 0, 8, 1, 0);
            // Mode 3 (1 + (2→3) + 4): only op 4 audible.
            chip.LoadInstrument(0, OPLInstrument.TwoOp("a", silentMod, silentMod, 0, 1));
            chip.LoadInstrument(3, OPLInstrument.TwoOp("b", silentMod, car, 0, 1));
            chip.SetNote(0, 4, 580, true);
            var x = RenderChip(chip, 8000);
            Assert.True(TestUtil.Rms(x, 2000, 6000) > 0.05);
            var hz = TestUtil.EstimatePitch(x, 49716, 2000, 4000, 100, 2000);
            Assert.InRange(hz, 430, 450);
        }
    }
}
