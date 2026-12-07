using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    /// <summary>Renders demo WAVs to Tools/out and keeps the committed "Cadence GM.sf2" in sync with the generator.</summary>
    public class SoundFontDemoTests
    {
        private const int Rate = 44100;
        private readonly ITestOutputHelper _out;

        public SoundFontDemoTests(ITestOutputHelper output) { _out = output; }

        /// <summary>Path of the bank committed to the package.</summary>
        internal static string CommittedBankPath =>
            Path.GetFullPath(Path.Combine(TestUtil.OutDir, "../../Packages/com.stefanwebb.cadence/SoundBanks/SoundFont/Cadence GM.sf2"));

        /// <summary>
        /// The committed .sf2 must match what the generator produces: identical structure and headers, and sample
        /// data equal to within one 16-bit step (math libraries may round differently on other CPUs). Set
        /// CADENCE_WRITE_BANK=1 (or delete the file) to regenerate it after changing the sound design.
        /// </summary>
        [Fact]
        public void CommittedBank_MatchesGenerator()
        {
            var generated = ProceduralGeneralMidiBank.Shared;
            var path = CommittedBankPath;
            if (Environment.GetEnvironmentVariable("CADENCE_WRITE_BANK") == "1" || !File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var bytes = SoundFontWriter.Write(generated);
                File.WriteAllBytes(path, bytes);
                _out.WriteLine($"Wrote {path} ({bytes.Length} bytes)");
            }
            var committed = SoundFontReader.Read(File.ReadAllBytes(path));
            Assert.Equal(generated.Presets.Count, committed.Presets.Count);
            Assert.Equal(generated.Instruments.Count, committed.Instruments.Count);
            Assert.Equal(generated.Samples.Count, committed.Samples.Count);
            for (var i = 0; i < generated.Presets.Count; i++)
            {
                Assert.Equal(generated.Presets[i].Name, committed.Presets[i].Name);
                Assert.Equal(generated.Presets[i].Bank, committed.Presets[i].Bank);
                Assert.Equal(generated.Presets[i].Program, committed.Presets[i].Program);
            }
            for (var i = 0; i < generated.Samples.Count; i++)
            {
                var a = generated.Samples[i];
                var b = committed.Samples[i];
                Assert.Equal((a.Name, a.Start, a.End, a.LoopStart, a.LoopEnd, a.SampleRate, a.OriginalPitch, a.PitchCorrection),
                    (b.Name, b.Start, b.End, b.LoopStart, b.LoopEnd, b.SampleRate, b.OriginalPitch, b.PitchCorrection));
            }
            Assert.Equal(generated.SampleData.Length, committed.SampleData.Length);
            var maxDiff = 0f;
            for (var i = 0; i < generated.SampleData.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(generated.SampleData[i] - committed.SampleData[i]));
            Assert.True(maxDiff <= 1.5f / 32768f, $"sample data differs by up to {maxDiff * 32768:F1} LSB; regenerate with CADENCE_WRITE_BANK=1");
        }

        private sealed class Sequence
        {
            private readonly List<(double Time, MidiMessage Msg)> _events = new List<(double, MidiMessage)>();
            public void Add(double t, MidiMessage m) => _events.Add((t, m));
            public void Note(double t, double dur, int ch, int note, int vel)
            {
                Add(t, MidiMessage.NoteOn(ch, note, vel));
                Add(t + dur, MidiMessage.NoteOff(ch, note));
            }

            public (float[] L, float[] R) Render(SoundFontSynthesizer s, double seconds)
            {
                _events.Sort((a, b) => a.Time.CompareTo(b.Time));
                var frames = (int)(seconds * Rate);
                var l = new float[frames];
                var r = new float[frames];
                var next = 0;
                var pos = 0;
                while (pos < frames)
                {
                    while (next < _events.Count && (int)(_events[next].Time * Rate) <= pos) s.ProcessMidiMessage(_events[next++].Msg);
                    var until = next < _events.Count ? Math.Min(frames, (int)(_events[next].Time * Rate)) : frames;
                    var n = Math.Max(1, Math.Min(512, until - pos));
                    n = Math.Min(n, frames - pos);
                    s.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
                    pos += n;
                }
                return (l, r);
            }
        }

        private static SoundFontSynthesizer Synth()
        {
            var s = new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared);
            s.Initialize(Rate);
            return s;
        }

        private static void Check(float[] l, float[] r)
        {
            Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r));
            Assert.True(TestUtil.Peak(l) < 1f && TestUtil.Peak(r) < 1f, $"peak {TestUtil.Peak(l)} / {TestUtil.Peak(r)}");
        }

        [Fact]
        public void Demo_GmTour_AcrossFamilies()
        {
            int[] programs = { 0, 4, 6, 11, 12, 16, 19, 21, 24, 27, 29, 33, 38, 40, 46, 48, 52, 56, 60, 61, 65, 68, 71, 73, 75, 80, 81, 88, 89, 91, 95, 98, 104, 105, 108, 109, 114, 122 };
            var seq = new Sequence();
            var t = 0.0;
            int[] arp = { 0, 4, 7, 12, 7, 4 };
            foreach (var p in programs)
            {
                seq.Add(t, MidiMessage.ProgramChange(0, p));
                for (var i = 0; i < arp.Length; i++) seq.Note(t + i * 0.16, i == arp.Length - 1 ? 0.6 : 0.15, 0, 60 + arp[i], 96);
                seq.Note(t, 1.1, 1, 48, 80); // a sustained root on channel 2 with the same program
                seq.Add(t, MidiMessage.ProgramChange(1, p));
                t += 1.5;
            }
            var (l, r) = seq.Render(Synth(), t + 1.5);
            Check(l, r);
            _out.WriteLine(TestUtil.SaveWav("sf2-gm-tour", l, r, Rate));
        }

        [Fact]
        public void Demo_DrumGroove_WithBassAndKeys()
        {
            var seq = new Sequence();
            const double beat = 0.6; // 100 BPM
            seq.Add(0, MidiMessage.ProgramChange(0, 33)); // finger bass
            seq.Add(0, MidiMessage.ProgramChange(1, 4));  // electric piano
            seq.Add(0, MidiMessage.ControlChange(1, MidiController.Volume, 80));
            int[] bassLine = { 36, 36, 43, 41, 36, 36, 39, 43 };
            int[][] chords = { new[] { 60, 64, 67, 71 }, new[] { 58, 62, 65, 69 } };
            for (var bar = 0; bar < 8; bar++)
            {
                var b0 = bar * 4 * beat;
                for (var e = 0; e < 8; e++)
                {
                    var t = b0 + e * beat / 2;
                    seq.Note(t, 0.05, 9, e % 4 == 2 && bar % 4 == 3 ? 46 : 42, e % 2 == 0 ? 90 : 60); // hats
                }
                seq.Note(b0, 0.1, 9, 36, 115);
                seq.Note(b0 + 1.5 * beat, 0.1, 9, 36, 90);
                seq.Note(b0 + 2 * beat, 0.1, 9, 36, 110);
                seq.Note(b0 + beat, 0.1, 9, 38, 110);
                seq.Note(b0 + 3 * beat, 0.1, 9, 38, 112);
                if (bar % 4 == 3)
                {
                    int[] fill = { 50, 48, 47, 45, 43, 41 };
                    for (var i = 0; i < fill.Length; i++) seq.Note(b0 + 3 * beat + i * beat / 6, 0.1, 9, fill[i], 100);
                }
                if (bar % 4 == 0) seq.Note(b0, 0.1, 9, 49, 110);
                seq.Note(b0 + 0.5 * beat, 0.05, 9, 54, 50);
                for (var q = 0; q < 4; q++) seq.Note(b0 + q * beat, beat * 0.9, 0, bassLine[(bar * 4 + q) % bassLine.Length], 100);
                foreach (var n in chords[bar % 2]) seq.Note(b0, 4 * beat * 0.95, 1, n, 70);
            }
            var (l, r) = seq.Render(Synth(), 8 * 4 * beat + 2);
            Check(l, r);
            _out.WriteLine(TestUtil.SaveWav("sf2-drum-groove", l, r, Rate));
        }

        [Fact]
        public void Demo_Orchestral()
        {
            var seq = new Sequence();
            seq.Add(0, MidiMessage.ProgramChange(0, 48)); // strings
            seq.Add(0, MidiMessage.ProgramChange(1, 60)); // horn
            seq.Add(0, MidiMessage.ProgramChange(2, 47)); // timpani
            seq.Add(0, MidiMessage.ProgramChange(3, 46)); // harp
            seq.Add(0, MidiMessage.ProgramChange(4, 73)); // flute
            int[][] chords = { new[] { 48, 55, 64, 72 }, new[] { 45, 57, 64, 72 }, new[] { 41, 57, 65, 69 }, new[] { 43, 55, 62, 71 } };
            for (var c = 0; c < 4; c++)
            {
                var t = c * 2.4;
                foreach (var n in chords[c]) seq.Note(t, 2.3, 0, n, 85);
                seq.Note(t + 0.4, 1.8, 1, chords[c][2] - 12, 80);
                for (var i = 0; i < 8; i++) seq.Note(t + i * 0.08, 0.3, 3, chords[c][i % 4] + 12 * (i / 4), 70);
                seq.Note(t + 1.2, 1.0, 4, chords[c][3] + 12, 80);
            }
            for (var i = 0; i < 16; i++) seq.Note(9.6 + i * 0.06, 0.05, 2, 43, 60 + i * 3);
            seq.Note(10.6, 2, 0, 48, 100);
            seq.Note(10.6, 2, 0, 60, 100);
            seq.Note(10.6, 2, 0, 67, 100);
            seq.Note(10.6, 2, 1, 55, 100);
            seq.Note(10.6, 1, 2, 36, 120);
            var (l, r) = seq.Render(Synth(), 14);
            Check(l, r);
            _out.WriteLine(TestUtil.SaveWav("sf2-orchestral", l, r, Rate));
        }
    }
}
