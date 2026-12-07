using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.Chip;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.Chip
{
    public class ChipOscillatorTests
    {
        private readonly ITestOutputHelper _out;
        public ChipOscillatorTests(ITestOutputHelper output) { _out = output; }

        [Fact]
        public void Lfsr_LongAndShortPeriods()
        {
            Assert.Equal(32767, ChipLfsr.MeasurePeriod(false));
            Assert.Equal(93, ChipLfsr.MeasurePeriod(true));
        }

        [Theory]
        [InlineData(ChipDuty.Eighth, 0.125)]
        [InlineData(ChipDuty.Quarter, 0.25)]
        [InlineData(ChipDuty.Half, 0.5)]
        [InlineData(ChipDuty.ThreeQuarters, 0.75)]
        public void Pulse_DutyMeasuredFromWaveform(ChipDuty duty, double expected)
        {
            foreach (var mode in new[] { ChipOutputMode.Authentic, ChipOutputMode.Clean })
            {
                var s = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse, duty), mode);
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 127)); // 220 Hz
                var (l, _) = TestUtil.Render(s, 0.5);
                int start = 4800, len = 19200;
                float min = float.MaxValue, max = float.MinValue;
                for (var i = start; i < start + len; i++) { min = Math.Min(min, l[i]); max = Math.Max(max, l[i]); }
                var mid = (min + max) / 2f;
                var high = 0;
                for (var i = start; i < start + len; i++) if (l[i] > mid) high++;
                var measured = (double)high / len;
                _out.WriteLine($"{mode} {duty}: {measured:F4}");
                Assert.InRange(measured, expected - 0.02, expected + 0.02);
                Assert.InRange(TestUtil.EstimatePitch(l, 48000, start, 4800), 217, 223);
            }
        }

        [Fact]
        public void Triangle_Authentic_Is4BitStepped()
        {
            var s = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Triangle), ChipOutputMode.Authentic);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 33, 127)); // 55 Hz: ~27 samples per step
            var (l, _) = TestUtil.Render(s, 1.0);
            int start = 9600, len = 48000 / 55 * 20; // 20 periods
            var jumps = new List<float>();
            for (var i = start + 1; i < start + len; i++)
            {
                var d = Math.Abs(l[i] - l[i - 1]);
                if (d > 0.005f) jumps.Add(d);
            }
            var periods = len * 55.0 / 48000;
            var perPeriod = jumps.Count / periods;
            _out.WriteLine($"jumps/period {perPeriod:F2}");
            // 32 steps per period, of which 30 change level (0→0 and 15→15 repeat).
            Assert.InRange(perPeriod, 29, 31);
            jumps.Sort();
            var median = jumps[jumps.Count / 2];
            foreach (var j in jumps) Assert.InRange(j, median * 0.8f, median * 1.2f);
            // Equal steps: the peak-to-peak range spans exactly 15 of them.
            float min = float.MaxValue, max = float.MinValue;
            for (var i = start; i < start + len; i++) { min = Math.Min(min, l[i]); max = Math.Max(max, l[i]); }
            Assert.InRange((max - min) / median, 14.5, 15.5);
        }

        [Fact]
        public void Triangle_Clean_IsSmooth()
        {
            var s = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Triangle), ChipOutputMode.Clean);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 33, 127));
            var (l, _) = TestUtil.Render(s, 1.0);
            float maxStep = 0f, min = float.MaxValue, max = float.MinValue;
            for (var i = 9601; i < 48000; i++)
            {
                maxStep = Math.Max(maxStep, Math.Abs(l[i] - l[i - 1]));
                min = Math.Min(min, l[i]); max = Math.Max(max, l[i]);
            }
            // A smooth 55 Hz triangle moves 2*(max-min)*55/48000 per sample.
            Assert.True(maxStep < (max - min) * 4 * 55 / 48000.0 * 1.5, $"max step {maxStep}");
        }

        [Theory]
        [InlineData(ChipWaveform.Pulse)]
        [InlineData(ChipWaveform.Triangle)]
        [InlineData(ChipWaveform.Wavetable)]
        public void Clean_HasFarLessAliasingThanAuthentic(ChipWaveform wave)
        {
            const int n = 32768;
            var note = 96; // C7, 2093 Hz
            var f0 = MidiNote.ToFrequency(note);
            double Measure(ChipOutputMode mode)
            {
                var inst = ChipTestUtil.Plain(wave, ChipDuty.Quarter);
                inst.Wavetable = ChipWavetables.Saw();
                var s = ChipTestUtil.SingleInstrument(inst, mode, 44100);
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, note, 127));
                var (l, _) = TestUtil.Render(s, 1.0);
                return ChipTestUtil.InharmonicFraction(ChipTestUtil.PowerSpectrum(l, 4410, n), f0, 44100, n);
            }
            var authentic = Measure(ChipOutputMode.Authentic);
            var clean = Measure(ChipOutputMode.Clean);
            _out.WriteLine($"{wave}: authentic alias fraction {authentic:E3} ({10 * Math.Log10(authentic):F1} dB), clean {clean:E3} ({10 * Math.Log10(clean):F1} dB)");
            Assert.True(clean < authentic * 0.1, $"clean {clean} vs authentic {authentic}");
        }

        [Fact]
        public void Noise_ShortModeIsPeriodic_LongModeIsNot()
        {
            // Render noise at a fixed period in authentic mode and look for the 93-step repetition.
            foreach (var shortMode in new[] { true, false })
            {
                var inst = ChipTestUtil.Plain(ChipWaveform.Noise);
                inst.NoiseShortMode = shortMode;
                var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Authentic);
                var idx = 13; // period 1016 cycles → 1761.6 Hz clock
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, ChipTables.NoteForNoiseIndex(idx), 127));
                var (l, _) = TestUtil.Render(s, 1.0);
                var lag = (int)Math.Round(93 * 48000 / ChipTables.NoiseClockHz(idx));
                double num = 0, den = 0;
                for (var i = 4800; i < 4800 + 20000; i++) { num += l[i] * l[i + lag]; den += l[i] * l[i]; }
                var corr = num / den;
                _out.WriteLine($"short={shortMode} corr@93 steps = {corr:F3}");
                if (shortMode) Assert.True(corr > 0.6, $"corr {corr}");
                else Assert.True(Math.Abs(corr) < 0.3, $"corr {corr}");
            }
        }

        [Fact]
        public void PitchQuantisation_MatchesHardwareTimers()
        {
            // A4 on the NES pulse: t = round(1789773 / (16·440)) − 1 = 253 → 440.4 Hz.
            Assert.InRange(ChipTables.QuantizePulse(440), 440.0, 441.0);
            Assert.InRange(ChipTables.QuantizeTriangle(220), 219.5, 220.5);
            Assert.InRange(ChipTables.QuantizeWave(440), 438, 442);
            var s = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse), ChipOutputMode.Authentic);
            s.QuantizePitch = true;
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l, _) = TestUtil.Render(s, 0.5);
            Assert.InRange(TestUtil.EstimatePitch(l, 48000, 4800, 9600), 437, 443);
        }

        [Fact]
        public void NoiseIndexMapping_RoundTrips()
        {
            for (var i = 0; i < 16; i++) Assert.Equal(i, ChipTables.NoiseIndexForNote(ChipTables.NoteForNoiseIndex(i)));
            Assert.Equal(15, ChipTables.NoiseIndexForNote(0));
            Assert.Equal(0, ChipTables.NoiseIndexForNote(127));
        }
    }
}
