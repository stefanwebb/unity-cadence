using System;
using System.Collections.Generic;
using System.Diagnostics;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using GeneralMidi = StefanWebb.Cadence.Synths.SoundFont.GeneralMidi;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    public class ProceduralBankBehaviourTests
    {
        private const int Rate = 44100;
        private readonly ITestOutputHelper _out;

        public ProceduralBankBehaviourTests(ITestOutputHelper output) { _out = output; }

        private static SoundFontSynthesizer CreateSynth(bool effects = false, int polyphony = 128)
        {
            var s = new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared, polyphony);
            if (!effects) { s.ReverbLevel = 0; s.ChorusLevel = 0; }
            s.Initialize(Rate);
            return s;
        }

        [Fact]
        public void EveryLoopedSample_IsContinuousAcrossTheLoopPoint()
        {
            var sf = ProceduralGeneralMidiBank.Shared;
            var d = sf.SampleData;
            var bad = new List<string>();
            var looped = 0;
            foreach (var preset in sf.Presets)
            foreach (var pz in preset.Zones)
            foreach (var iz in pz.Instrument.Zones)
            {
                if (!iz.TryGetGenerator(GeneratorType.SampleModes, out var modes) || (modes & 1) == 0) continue;
                var s = iz.Sample;
                looped++;
                // Typical step size inside the loop, versus the step across the wrap (loopEnd-1 → loopStart).
                var maxStep = 0f;
                for (var i = s.LoopStart + 1; i < s.LoopEnd; i++) maxStep = Math.Max(maxStep, Math.Abs(d[i] - d[i - 1]));
                var wrap = Math.Abs(d[s.LoopStart] - d[s.LoopEnd - 1]);
                if (wrap > maxStep * 1.05f + 1e-4f) bad.Add($"{s.Name}: wrap step {wrap:F4} > max in-loop step {maxStep:F4}");
                // Loop region must hold real signal.
                if (s.LoopEnd - s.LoopStart < 32) bad.Add($"{s.Name}: loop too short");
            }
            Assert.True(looped > 300, $"only {looped} looped zones");
            Assert.True(bad.Count == 0, string.Join("\n", new HashSet<string>(bad)));
        }

        [Theory]
        [InlineData(16)] [InlineData(19)] [InlineData(21)] [InlineData(40)] [InlineData(48)] [InlineData(52)]
        [InlineData(56)] [InlineData(61)] [InlineData(65)] [InlineData(71)] [InlineData(73)] [InlineData(75)]
        [InlineData(80)] [InlineData(81)] [InlineData(89)] [InlineData(91)] [InlineData(92)] [InlineData(0)] [InlineData(24)] [InlineData(33)]
        public void SustainedNotes_HaveNoClicks(int program)
        {
            var s = CreateSynth();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, program));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100));
            var (l, _) = TestUtil.Render(s, 3.0);
            // Second difference highlights discontinuities; compare 10 ms windows with the typical window.
            var w = 441;
            var start = (int)(0.6 * Rate);
            var energies = new List<double>();
            for (var p = start; p + w < l.Length; p += w)
            {
                double e = 0;
                for (var i = p; i < p + w; i++)
                {
                    var d2 = l[i] - 2 * l[i - 1] + l[i - 2];
                    e += d2 * d2;
                }
                energies.Add(Math.Sqrt(e / w));
            }
            var sorted = new List<double>(energies);
            sorted.Sort();
            var median = sorted[sorted.Count / 2];
            var max = sorted[sorted.Count - 1];
            _out.WriteLine($"program {program}: d2 median {median:E2} max {max:E2} ratio {max / Math.Max(1e-12, median):F2}");
            Assert.True(max < 5 * median + 1e-6, $"click suspected: max {max:E2} vs median {median:E2}");
        }

        [Fact]
        public void DrumKeys_ProduceDecayingHits_AndEnd()
        {
            var failures = new List<string>();
            for (var key = 27; key <= 87; key++)
            {
                var s = CreateSynth();
                s.ProcessMidiMessage(MidiMessage.NoteOn(9, key, 110));
                var (a, _) = TestUtil.Render(s, 0.1);
                s.ProcessMidiMessage(MidiMessage.NoteOff(9, key));
                var (b, _) = TestUtil.Render(s, 2.9);
                var name = $"{key} {GeneralMidi.GetPercussionName(key)}";
                var head = TestUtil.Rms(a);
                var tail = TestUtil.Rms(b, b.Length - 4410, 4410);
                if (!TestUtil.AllFinite(a) || !TestUtil.AllFinite(b)) failures.Add(name + ": non-finite");
                if (head < 1e-3) failures.Add($"{name}: too quiet ({head:E2})");
                if (tail > head * 0.05) failures.Add($"{name}: does not decay (head {head:E2}, tail {tail:E2})");
                if (Math.Max(TestUtil.Peak(a), TestUtil.Peak(b)) >= 1f) failures.Add(name + ": clipping");
                var (c, _) = TestUtil.Render(s, 4.0);
                if (s.ActiveVoiceCount != 0) failures.Add($"{name}: {s.ActiveVoiceCount} voices still active after 7 s");
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        [Fact]
        public void ClosedHiHat_ChokesOpenHiHat()
        {
            double Tail(bool choke)
            {
                var s = CreateSynth();
                s.ProcessMidiMessage(MidiMessage.NoteOn(9, 46, 110));
                TestUtil.Render(s, 0.1);
                if (choke) s.ProcessMidiMessage(MidiMessage.NoteOn(9, 44, 1)); // pedal hat, very soft
                var (l, _) = TestUtil.Render(s, 0.3);
                return TestUtil.Rms(l, (int)(0.15 * Rate), (int)(0.1 * Rate));
            }
            var open = Tail(false);
            var choked = Tail(true);
            _out.WriteLine($"open tail {open:E2}, choked tail {choked:E2}");
            Assert.True(choked < open * 0.05, $"open {open:E2} choked {choked:E2}");
        }

        [Fact]
        public void PercussionChannel_KitSelection_FollowsProgramChange()
        {
            var s = CreateSynth();
            Assert.Equal("Standard Kit", s.GetChannelPresetName(9));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(9, 25));
            Assert.Equal("Analog Kit", s.GetChannelPresetName(9));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(9, 99)); // missing kit → standard
            Assert.Equal("Standard Kit", s.GetChannelPresetName(9));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 40));
            Assert.Equal("Violin", s.GetChannelPresetName(0));
            // GS: make channel 11 a drum part.
            s.ProcessSysEx(new byte[] { 0xF0, 0x41, 0x10, 0x42, 0x12, 0x40, 0x1A, 0x15, 0x01, 0x10, 0xF7 });
            Assert.True(s.Channels[10].IsPercussion);
            Assert.Equal("Standard Kit", s.GetChannelPresetName(10));
        }

        [Fact]
        public void Benchmark_64Voices_RenderFasterThanRealTime()
        {
            var s = CreateSynth(true, 128);
            s.Interpolation = SampleInterpolation.Hermite;
            int[] programs = { 0, 48, 89, 61, 24, 52, 81, 19 };
            for (var ch = 0; ch < 8; ch++) s.ProcessMidiMessage(MidiMessage.ProgramChange(ch, programs[ch]));
            for (var v = 0; v < 64; v++) s.ProcessMidiMessage(MidiMessage.NoteOn(v % 8, 36 + (v * 7) % 48, 90));
            var seconds = 10.0;
            var frames = (int)(seconds * Rate);
            var l = new float[512];
            var r = new float[512];
            var maxVoices = 0;
            for (var w = 0; w < 200; w++) s.Render(l, r); // warm up (JIT tiering)
            var sw = Stopwatch.StartNew();
            for (var pos = 0; pos < frames; pos += 512)
            {
                // Keep about 64 voices sounding: retrigger notes as decaying ones finish.
                if (s.ActiveVoiceCount < 64)
                    for (var v = s.ActiveVoiceCount; v < 64; v++) s.ProcessMidiMessage(MidiMessage.NoteOn(v % 8, 36 + (v * 5 + pos / 512) % 48, 90));
                Array.Clear(l, 0, 512);
                Array.Clear(r, 0, 512);
                s.Render(l, r);
                maxVoices = Math.Max(maxVoices, s.ActiveVoiceCount);
            }
            var elapsed = sw.Elapsed.TotalSeconds;
            var factor = seconds / elapsed;
            _out.WriteLine($"Rendered {seconds} s with ~64 voices (max {maxVoices}) + reverb/chorus in {elapsed:F2} s: {factor:F1}x real time");
            Assert.True(maxVoices >= 64);
#if DEBUG
            Assert.True(factor > 3, $"only {factor:F1}x real time (Debug build)"); // loose: tests run in parallel, often beside the Editor
#else
            Assert.True(factor > 10, $"only {factor:F1}x real time");
#endif
        }
    }
}
