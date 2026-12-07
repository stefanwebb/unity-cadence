using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.OPL;
using Xunit;

namespace StefanWebb.Cadence.Tests.OPL
{
    /// <summary>Renders demo WAVs to Tools/out: an original AdLib-style phrase and a tour of the bank.</summary>
    public class OPLDemoTests
    {
        private const double Bpm = 132;

        private static List<(double Beat, MidiMessage Msg)> Phrase()
        {
            var ev = new List<(double, MidiMessage)>();
            void Note(int ch, double beat, double len, int note, int vel = 100)
            {
                ev.Add((beat, MidiMessage.NoteOn(ch, note, vel)));
                ev.Add((beat + len * 0.92, MidiMessage.NoteOff(ch, note)));
            }

            ev.Add((0, MidiMessage.ProgramChange(0, 38)));  // synth bass
            ev.Add((0, MidiMessage.ProgramChange(1, 62)));  // synth brass lead
            ev.Add((0, MidiMessage.ProgramChange(2, 50)));  // synth strings pad
            ev.Add((0, MidiMessage.ProgramChange(3, 11)));  // vibraphone sparkle
            ev.Add((0, MidiMessage.ControlChange(2, MidiController.Pan, 24)));
            ev.Add((0, MidiMessage.ControlChange(1, MidiController.Pan, 100)));
            ev.Add((0, MidiMessage.ControlChange(3, MidiController.Pan, 104)));
            ev.Add((0, MidiMessage.ControlChange(2, MidiController.Volume, 80)));
            ev.Add((0, MidiMessage.ControlChange(3, MidiController.Volume, 70)));

            // Am  F  C  G  | Am  F  C  G | Am
            int[] roots = { 45, 41, 48, 43, 45, 41, 48, 43 };
            int[][] chords = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 55, 60, 64 }, new[] { 55, 59, 62 } };
            for (var bar = 0; bar < 8; bar++)
            {
                var b0 = bar * 4.0;
                var r = roots[bar];
                int[] bassPattern = { 0, 0, 12, 0, 0, 0, 12, 7 };
                for (var i = 0; i < 8; i++) Note(0, b0 + i * 0.5, 0.45, r + bassPattern[i], i % 2 == 0 ? 112 : 92);
                foreach (var n in chords[bar % 4]) Note(2, b0, 4.0, n, 90);
                var c = chords[bar % 4];
                for (var i = 0; i < 8; i++) Note(3, b0 + i * 0.5, 0.4, c[i % 3] + 12 + (i >= 6 ? 12 : 0), 70);

                // Drums
                Note(9, b0, 0.25, 36, 120); Note(9, b0 + 2, 0.25, 36, 120); Note(9, b0 + 2.5, 0.25, 36, 90);
                Note(9, b0 + 1, 0.25, 38, 110); Note(9, b0 + 3, 0.25, 38, 110);
                for (var i = 0; i < 8; i++) Note(9, b0 + i * 0.5, 0.2, i == 7 && bar % 2 == 1 ? 46 : 42, i % 2 == 0 ? 90 : 70);
                if (bar == 0 || bar == 4) Note(9, b0, 1, 49, 100);
                if (bar == 7) { Note(9, b0 + 3, 0.25, 45, 100); Note(9, b0 + 3.25, 0.25, 47, 100); Note(9, b0 + 3.5, 0.25, 48, 100); Note(9, b0 + 3.75, 0.25, 50, 110); }
            }

            // Lead melody (original).
            var mel = new (double, double, int)[]
            {
                (0, 1, 76), (1, 0.5, 81), (1.5, 0.5, 79), (2, 1, 76), (3, 0.5, 74), (3.5, 0.5, 76),
                (4, 1.5, 77), (5.5, 0.5, 76), (6, 2, 72),
                (8, 1, 79), (9, 0.5, 76), (9.5, 0.5, 72), (10, 1, 74), (11, 0.5, 76), (11.5, 0.5, 79),
                (12, 3, 74), (15, 1, 71),
                (16, 1, 81), (17, 0.5, 84), (17.5, 0.5, 83), (18, 1, 81), (19, 0.5, 79), (19.5, 0.5, 76),
                (20, 1, 77), (21, 1, 81), (22, 1, 84), (23, 1, 81),
                (24, 0.5, 79), (24.5, 0.5, 76), (25, 0.5, 72), (25.5, 0.5, 76), (26, 1, 79), (27, 1, 84),
                (28, 1, 83), (29, 0.5, 81), (29.5, 0.5, 79), (30, 2, 74),
            };
            foreach (var (beat, len, note) in mel) Note(1, beat, len, note, 105);
            ev.Add((26, MidiMessage.ControlChange(1, MidiController.ModulationWheel, 60)));
            ev.Add((30, MidiMessage.ControlChange(1, MidiController.ModulationWheel, 100)));

            // Final chord
            Note(0, 32, 3, 33, 120); Note(0, 32, 3, 45, 110);
            foreach (var n in new[] { 57, 60, 64, 69 }) Note(2, 32, 3.5, n, 95);
            Note(1, 32, 3.5, 81, 110);
            Note(9, 32, 1, 49, 120); Note(9, 32, 0.25, 36, 120);
            ev.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return ev;
        }

        internal static (float[] L, float[] R) RenderSequence(ISynthesizer synth, List<(double Beat, MidiMessage Msg)> ev, double tailBeats = 4)
        {
            var spb = 60.0 / Bpm * synth.SampleRate;
            var total = (int)((ev[ev.Count - 1].Beat + tailBeats) * spb);
            var l = new float[total];
            var r = new float[total];
            var pos = 0;
            var e = 0;
            while (pos < total)
            {
                while (e < ev.Count && (int)(ev[e].Beat * spb) <= pos) synth.ProcessMidiMessage(ev[e++].Msg);
                var next = e < ev.Count ? (int)(ev[e].Beat * spb) : total;
                var n = Math.Min(Math.Min(512, total - pos), Math.Max(1, next - pos));
                synth.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
                pos += n;
            }
            return (l, r);
        }

        [Theory]
        [InlineData("opl-demo-opl3", OPLChipMode.OPL3, OPLRenderMode.Authentic, OPLPanMode.Hardware)]
        [InlineData("opl-demo-opl2", OPLChipMode.OPL2, OPLRenderMode.Authentic, OPLPanMode.Mono)]
        [InlineData("opl-demo-clean", OPLChipMode.OPL3, OPLRenderMode.Clean, OPLPanMode.Smooth)]
        public void RenderDemoPhrase(string name, OPLChipMode chip, OPLRenderMode mode, OPLPanMode pan)
        {
            var s = new OPLSynthesizer(new OPLSynthesizerSettings { ChipMode = chip, RenderMode = mode, PanMode = pan });
            s.Initialize(48000);
            var (l, r) = RenderSequence(s, Phrase());
            Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r));
            var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
            Assert.InRange(peak, 0.2, 0.99);
            TestUtil.SaveWav(name, l, r, 48000);
        }

        [Fact]
        public void RenderBankTour()
        {
            var s = new OPLSynthesizer();
            s.Initialize(44100);
            var ev = new List<(double, MidiMessage)>();
            for (var p = 0; p < 128; p++)
            {
                var b = p * 2.0;
                ev.Add((b, MidiMessage.ProgramChange(0, p)));
                var bass = p >= 32 && p < 40 || p == 43 || p == 58;
                var root = bass ? 40 : 60;
                ev.Add((b, MidiMessage.NoteOn(0, root, 100))); ev.Add((b + 0.45, MidiMessage.NoteOff(0, root)));
                ev.Add((b + 0.5, MidiMessage.NoteOn(0, root + 4, 100))); ev.Add((b + 0.95, MidiMessage.NoteOff(0, root + 4)));
                ev.Add((b + 1.0, MidiMessage.NoteOn(0, root + 7, 100))); ev.Add((b + 1.8, MidiMessage.NoteOff(0, root + 7)));
            }
            for (var k = 35; k <= 81; k++)
            {
                var b = 256 + (k - 35) * 0.5;
                ev.Add((b, MidiMessage.NoteOn(9, k, 110))); ev.Add((b + 0.3, MidiMessage.NoteOff(9, k)));
            }
            ev.Sort((a, c) => a.Item1.CompareTo(c.Item1));
            var (l, r) = RenderSequence(s, ev, 2);
            Assert.True(TestUtil.AllFinite(l));
            Assert.True(TestUtil.Peak(l) < 1f);
            TestUtil.SaveWav("opl-bank-tour", l, r, 44100);
        }
    }
}
