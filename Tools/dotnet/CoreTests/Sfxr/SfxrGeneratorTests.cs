using System;
using System.IO;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Sfxr;
using Xunit;

namespace StefanWebb.Cadence.Tests.Sfxr
{
    public class SfxrGeneratorTests
    {
        private const int Rate = 44100;

        public static TheoryData<SfxrPreset> AllPresets()
        {
            var d = new TheoryData<SfxrPreset>();
            for (var i = 0; i < SfxrPresets.Count; i++) d.Add((SfxrPreset)i);
            return d;
        }

        [Theory]
        [MemberData(nameof(AllPresets))]
        public void PresetsRenderFiniteBoundedAudioOfTheRightLength(SfxrPreset preset)
        {
            for (var seed = 0; seed < 25; seed++)
            {
                var p = SfxrPresets.Create(preset, seed);
                var x = SfxrGenerator.Render(p, Rate);
                var max = SfxrGenerator.GetMaxLength(p, Rate);
                Assert.True(TestUtil.AllFinite(x), $"{preset}/{seed}: non-finite samples");
                Assert.True(TestUtil.Peak(x) <= 1f, $"{preset}/{seed}: peak {TestUtil.Peak(x)}");
                Assert.True(x.Length <= max, $"{preset}/{seed}: {x.Length} > {max}");
                if (p.minFrequency <= 0f) Assert.Equal(max, x.Length);
                Assert.Equal((int)(SfxrParams.EnvelopeSeconds(p.attackTime) * Rate) + (int)(SfxrParams.EnvelopeSeconds(p.sustainTime) * Rate)
                             + (int)(SfxrParams.EnvelopeSeconds(p.decayTime) * Rate), max);
                Assert.True(TestUtil.Rms(x) > 0.005, $"{preset}/{seed}: silent (rms {TestUtil.Rms(x)})");
            }
        }

        [Theory]
        [MemberData(nameof(AllPresets))]
        public void PresetsAreDeterministicForASeed(SfxrPreset preset)
        {
            var a = SfxrGenerator.Render(SfxrPresets.Create(preset, 1234), Rate);
            var b = SfxrGenerator.Render(SfxrPresets.Create(preset, 1234), Rate);
            Assert.Equal(a, b);
            var c = SfxrPresets.Create(preset, 1235);
            if (preset != SfxrPreset.Tone)
                Assert.False(c.ContentEquals(SfxrPresets.Create(preset, 1234)), "different seeds should give different variations");
        }

        [Fact]
        public void PresetWavsAreWrittenToToolsOut()
        {
            for (var i = 0; i < SfxrPresets.Count; i++)
            {
                var preset = (SfxrPreset)i;
                for (var seed = 0; seed < 3; seed++)
                {
                    var x = SfxrGenerator.Render(SfxrPresets.Create(preset, seed), Rate);
                    var path = Path.Combine(TestUtil.OutDir, $"sfxr_{preset}_{seed}.wav");
                    WavFile.Write(path, x, 1, Rate);
                    Assert.True(File.Exists(path));
                }
            }
        }

        [Fact]
        public void NoiseDependsOnlyOnSeed()
        {
            var p = SfxrPresets.Create(SfxrPreset.Explosion, 3);
            var a = SfxrGenerator.Render(p, Rate);
            p.seed++;
            var b = SfxrGenerator.Render(p, Rate);
            Assert.NotEqual(a, b);
            p.seed--;
            Assert.Equal(a, SfxrGenerator.Render(p, Rate));
        }

        [Fact]
        public void RenderedPitchMatchesStartFrequency()
        {
            var p = Tone(SfxrWaveType.Sine, 440f);
            var x = SfxrGenerator.Render(p, Rate);
            var f = TestUtil.EstimatePitch(x, Rate, Rate / 10, 4096);
            Assert.InRange(f, 435, 445);
        }

        [Theory]
        [InlineData(SfxrWaveType.Square)]
        [InlineData(SfxrWaveType.Sawtooth)]
        [InlineData(SfxrWaveType.Triangle)]
        [InlineData(SfxrWaveType.Sine)]
        public void SlideMovesPitchInTheExpectedDirection(SfxrWaveType wave)
        {
            var up = Tone(wave, 300f);
            up.slide = 0.1f; // 0.6 octaves/s
            var x = SfxrGenerator.Render(up, Rate);
            var early = TestUtil.EstimatePitch(x, Rate, Rate / 20, 2048);
            var late = TestUtil.EstimatePitch(x, Rate, Rate * 6 / 10, 2048);
            Assert.True(late > early * 1.2, $"slide up: {early:0} Hz → {late:0} Hz");

            var down = Tone(wave, 600f);
            down.slide = -0.1f;
            x = SfxrGenerator.Render(down, Rate);
            early = TestUtil.EstimatePitch(x, Rate, Rate / 20, 2048);
            late = TestUtil.EstimatePitch(x, Rate, Rate * 6 / 10, 2048);
            Assert.True(late < early / 1.2, $"slide down: {early:0} Hz → {late:0} Hz");
        }

        [Fact]
        public void DeltaSlideBendsTheSlide()
        {
            var p = Tone(SfxrWaveType.Sine, 300f);
            p.deltaSlide = 0.08f; // accelerating upwards from a flat start
            var x = SfxrGenerator.Render(p, Rate);
            var a = TestUtil.EstimatePitch(x, Rate, Rate / 20, 2048);
            var b = TestUtil.EstimatePitch(x, Rate, Rate * 3 / 10, 2048);
            var c = TestUtil.EstimatePitch(x, Rate, Rate * 6 / 10, 2048);
            Assert.True(c / b > b / a, $"{a:0} → {b:0} → {c:0} should accelerate");
        }

        [Theory]
        [InlineData(0.5f)]
        [InlineData(-0.3f)]
        public void ArpeggioJumpsBySpecifiedRatio(float mod)
        {
            var p = Tone(SfxrWaveType.Sine, 400f);
            p.arpeggioMod = mod;
            p.arpeggioSpeed = 0.5f; // jump after ~0.113 s
            var x = SfxrGenerator.Render(p, Rate);
            var before = TestUtil.EstimatePitch(x, Rate, Rate / 50, 2048);
            var after = TestUtil.EstimatePitch(x, Rate, Rate * 3 / 10, 2048);
            var expected = SfxrParams.ArpeggioMultiplier(mod);
            Assert.InRange(after / before, expected * 0.97, expected * 1.03);
            Assert.Equal(mod > 0, after > before);
        }

        [Fact]
        public void RepeatRetriggersThePitch()
        {
            var p = Tone(SfxrWaveType.Sine, 300f);
            p.slide = 0.25f;
            p.repeatSpeed = 0.6f; // ≈ 0.073 s between repeats
            var x = SfxrGenerator.Render(p, Rate);
            var period = (int)(SfxrParams.ChangeSeconds(0.6f) * Rate);
            var a = TestUtil.EstimatePitch(x, Rate, Rate / 2 + 200, 1024);
            var b = TestUtil.EstimatePitch(x, Rate, Rate / 2 + period + 200, 1024);
            Assert.InRange(b / a, 0.95, 1.05);
        }

        [Fact]
        public void MinFrequencyEndsDownwardSlidesEarly()
        {
            var p = Tone(SfxrWaveType.Square, 800f);
            p.slide = -0.3f;
            p.minFrequency = SfxrParams.NormalizedFrequency(200f);
            var x = SfxrGenerator.Render(p, Rate);
            Assert.True(x.Length < SfxrGenerator.GetMaxLength(p, Rate) / 2);
            Assert.True(Math.Abs(x[x.Length - 1]) < 0.01f, "should fade out, not click");
        }

        [Fact]
        public void LowPassReducesHighFrequencyEnergy()
        {
            var p = Tone(SfxrWaveType.Noise, 2000f);
            var open = SfxrGenerator.Render(p, Rate);
            p.lowPassCutoff = 0.3f; // ≈ 614 Hz
            var closed = SfxrGenerator.Render(p, Rate);
            var hfOpen = HighFrequencyRms(open) / TestUtil.Rms(open);
            var hfClosed = HighFrequencyRms(closed) / Math.Max(1e-9, TestUtil.Rms(closed));
            Assert.True(hfClosed < hfOpen * 0.35, $"HF ratio {hfOpen:0.000} → {hfClosed:0.000}");
        }

        [Fact]
        public void LowPassSweepDownDarkensOverTime()
        {
            var p = Tone(SfxrWaveType.Sawtooth, 220f);
            p.lowPassCutoff = 0.9f;
            p.lowPassSweep = -1f;
            var x = SfxrGenerator.Render(p, Rate);
            var early = HighFrequencyRms(x, Rate / 20, 4096) / TestUtil.Rms(x, Rate / 20, 4096);
            var late = HighFrequencyRms(x, Rate * 6 / 10, 4096) / Math.Max(1e-9, TestUtil.Rms(x, Rate * 6 / 10, 4096));
            Assert.True(late < early * 0.5, $"{early:0.000} → {late:0.000}");
        }

        [Fact]
        public void HighPassReducesLowFrequencyEnergy()
        {
            var p = Tone(SfxrWaveType.Sawtooth, 110f);
            var open = SfxrGenerator.Render(p, Rate);
            p.highPassCutoff = 0.45f; // ≈ 1215 Hz
            var cut = SfxrGenerator.Render(p, Rate);
            var lfOpen = LowFrequencyRms(open) / TestUtil.Rms(open);
            var lfCut = LowFrequencyRms(cut) / Math.Max(1e-9, TestUtil.Rms(cut));
            Assert.True(lfCut < lfOpen * 0.5, $"LF ratio {lfOpen:0.000} → {lfCut:0.000}");
        }

        [Fact]
        public void ResonantFilterStaysBounded()
        {
            var p = Tone(SfxrWaveType.Sawtooth, 100f);
            p.lowPassCutoff = 0.2f;
            p.lowPassResonance = 1f;
            p.lowPassSweep = 0.5f;
            p.volume = 1f;
            var x = SfxrGenerator.Render(p, Rate);
            Assert.True(TestUtil.AllFinite(x));
            Assert.True(TestUtil.Peak(x) <= 1f);
        }

        [Fact]
        public void EnvelopeAttacksAndDecays()
        {
            var p = Tone(SfxrWaveType.Sine, 440f);
            p.attackTime = 0.3f; // 0.2 s
            p.sustainTime = 0.3f;
            p.decayTime = 0.4f;
            var x = SfxrGenerator.Render(p, Rate);
            var a = (int)(SfxrParams.EnvelopeSeconds(0.3f) * Rate);
            Assert.True(TestUtil.Rms(x, 0, a / 4) < TestUtil.Rms(x, a * 3 / 4, a / 4));
            Assert.True(TestUtil.Rms(x, x.Length - 2048, 2048) < TestUtil.Rms(x, a, 2048) * 0.2);
            Assert.True(Math.Abs(x[0]) < 0.01f);
        }

        [Fact]
        public void StreamingMatchesOfflineRender()
        {
            var p = SfxrPresets.Create(SfxrPreset.Magic, 5);
            var offline = SfxrGenerator.Render(p, Rate);
            var synth = new SfxrSynth();
            synth.Start(p, Rate);
            var streamed = new float[offline.Length];
            var pos = 0;
            while (!synth.IsFinished) pos += synth.Generate(streamed.AsSpan(pos, Math.Min(333, streamed.Length - pos)));
            Assert.Equal(offline.Length, pos);
            Assert.Equal(offline, streamed);
        }

        [Fact]
        public void WorksAtOtherSampleRates()
        {
            var p = Tone(SfxrWaveType.Square, 440f);
            var x = SfxrGenerator.Render(p, 22050);
            Assert.InRange(TestUtil.EstimatePitch(x, 22050, 2205, 2048), 434, 446);
            var y = SfxrGenerator.Render(p, 48000);
            Assert.InRange(TestUtil.EstimatePitch(y, 48000, 4800, 4096), 434, 446);
            Assert.InRange(y.Length / (double)x.Length, 48000 / 22050.0 * 0.99, 48000 / 22050.0 * 1.01);
        }

        [Fact]
        public void RandomizeAndMutateAreDeterministicAndBounded()
        {
            for (var seed = 0; seed < 200; seed++)
            {
                var a = new SfxrParams(); a.Randomize(seed);
                var b = new SfxrParams(); b.Randomize(seed);
                Assert.True(a.ContentEquals(b));
                CheckRanges(a);
                var x = SfxrGenerator.Render(a, Rate);
                Assert.True(TestUtil.AllFinite(x) && TestUtil.Peak(x) <= 1f, $"randomize seed {seed}");

                var m1 = a.Clone(); m1.Mutate(seed + 1);
                var m2 = a.Clone(); m2.Mutate(seed + 1);
                Assert.True(m1.ContentEquals(m2));
                Assert.False(m1.ContentEquals(a));
                Assert.Equal(a.waveType, m1.waveType);
                CheckRanges(m1);
            }
        }

        [Fact]
        public void CompactStringRoundTripsExactly()
        {
            for (var seed = 0; seed < 100; seed++)
            {
                var p = new SfxrParams(); p.Randomize(seed);
                var s = p.ToCompactString();
                Assert.StartsWith("sfxr1:", s);
                Assert.DoesNotContain("=", s);
                var q = SfxrParams.FromCompactString(s);
                Assert.True(p.ContentEquals(q), s);
                Assert.Equal(p.GetContentHash(), q.GetContentHash());
            }
            var defaults = new SfxrParams().ToCompactString();
            Assert.True(defaults.Length <= 20, defaults);
            Assert.True(new SfxrParams().ContentEquals(SfxrParams.FromCompactString(defaults)));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("hello")]
        [InlineData("sfxr1:")]
        [InlineData("sfxr1:!!!")]
        [InlineData("sfxr1:AQAAAAAA")]
        public void InvalidCompactStringsAreRejected(string s)
        {
            Assert.False(SfxrParams.TryParse(s, out _));
            Assert.Throws<FormatException>(() => SfxrParams.FromCompactString(s));
        }

        [Fact]
        public void IndexerClampsAndMetadataCoversAllParams()
        {
            var p = new SfxrParams();
            for (var i = 0; i < SfxrParams.ParamCount; i++)
            {
                var id = (SfxrParamId)i;
                var info = SfxrParams.GetInfo(id);
                Assert.Equal(id, info.Id);
                Assert.Equal(SfxrParams.GetDefault(id), p[id]);
                p[id] = 5f; Assert.Equal(1f, p[id]);
                p[id] = -5f; Assert.Equal(info.Min, p[id]);
                Assert.False(string.IsNullOrEmpty(SfxrParams.FormatValue(id, 0.5f)));
            }
        }

        private static void CheckRanges(SfxrParams p)
        {
            for (var i = 0; i < SfxrParams.ParamCount; i++)
            {
                var info = SfxrParams.GetInfo((SfxrParamId)i);
                Assert.InRange(p[(SfxrParamId)i], info.Min, info.Max);
            }
        }

        private static SfxrParams Tone(SfxrWaveType wave, float hz)
        {
            return new SfxrParams
            {
                waveType = wave,
                startFrequency = SfxrParams.NormalizedFrequency(hz),
                attackTime = 0f,
                sustainTime = 0.6f, // 0.81 s
                decayTime = 0.2f,
                volume = 0.5f,
            };
        }

        // RMS of the first difference: a crude high-pass emphasising high frequencies.
        private static double HighFrequencyRms(float[] x, int start = 0, int count = -1)
        {
            if (count < 0) count = x.Length - start;
            double s = 0;
            for (var i = start + 1; i < start + count; i++) { var d = x[i] - x[i - 1]; s += d * d; }
            return Math.Sqrt(s / Math.Max(1, count - 1));
        }

        // RMS after a one-pole low-pass at ~200 Hz.
        private static double LowFrequencyRms(float[] x)
        {
            var a = Math.Exp(-2 * Math.PI * 200 / Rate);
            double y = 0, s = 0;
            foreach (var v in x) { y = v + (y - v) * a; s += y * y; }
            return Math.Sqrt(s / x.Length);
        }
    }
}
