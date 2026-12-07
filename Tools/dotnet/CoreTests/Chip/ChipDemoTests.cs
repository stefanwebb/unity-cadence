using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.Chip;
using Xunit;

namespace StefanWebb.Cadence.Tests.Chip
{
    /// <summary>Renders an original 8-bar chiptune phrase (composed for this package) to Tools/out.</summary>
    public class ChipDemoTests
    {
        private const double Eighth = 60.0 / 140.0 / 2.0;

        /// <summary>The demo as timed MIDI events: lead, arpeggio, triangle bass and drums. Ends at <see cref="DemoLength"/>.</summary>
        public static List<ChipTestUtil.Event> DemoEvents()
        {
            var ev = new List<ChipTestUtil.Event>();
            void Note(int ch, int bar, double slot, double len, int note, int vel = 110)
            {
                var t = (bar * 8 + slot) * Eighth;
                ev.Add(new ChipTestUtil.Event(t, MidiMessage.NoteOn(ch, note, vel)));
                ev.Add(new ChipTestUtil.Event(t + len * Eighth * 0.92, MidiMessage.NoteOff(ch, note)));
            }
            void Program(int ch, double time, int instrument)
            {
                ev.Add(new ChipTestUtil.Event(time, MidiMessage.ControlChange(ch, MidiController.BankSelectMsb, 1)));
                ev.Add(new ChipTestUtil.Event(time, MidiMessage.ProgramChange(ch, instrument)));
            }

            Program(0, 0, ChipBuiltInBank.Index.PulseLead);
            Program(2, 0, ChipBuiltInBank.Index.TriangleBass);
            Program(3, 0, ChipBuiltInBank.Index.EchoLead);
            ev.Add(new ChipTestUtil.Event(0, MidiMessage.ControlChange(1, MidiController.Pan, 40)));
            ev.Add(new ChipTestUtil.Event(0, MidiMessage.ControlChange(3, MidiController.Pan, 96)));
            ev.Add(new ChipTestUtil.Event(0, MidiMessage.ControlChange(1, MidiController.Volume, 80)));
            ev.Add(new ChipTestUtil.Event(0, MidiMessage.ControlChange(3, MidiController.Volume, 70)));

            // Lead melody: (bar, slot, length, note)
            int[,] lead =
            {
                { 0, 0, 1, 76 }, { 0, 1, 1, 81 }, { 0, 2, 2, 84 }, { 0, 4, 1, 83 }, { 0, 5, 1, 81 }, { 0, 6, 2, 76 },
                { 1, 0, 3, 77 }, { 1, 3, 1, 76 }, { 1, 4, 1, 74 }, { 1, 5, 1, 72 }, { 1, 6, 2, 74 },
                { 2, 0, 1, 76 }, { 2, 1, 1, 79 }, { 2, 2, 2, 84 }, { 2, 4, 1, 86 }, { 2, 5, 1, 84 }, { 2, 6, 2, 79 },
                { 3, 0, 3, 83 }, { 3, 3, 1, 81 }, { 3, 4, 1, 79 }, { 3, 5, 1, 74 }, { 3, 6, 2, 79 },
                { 4, 0, 1, 76 }, { 4, 1, 1, 81 }, { 4, 2, 2, 84 }, { 4, 4, 1, 88 }, { 4, 5, 1, 86 }, { 4, 6, 2, 84 },
                { 5, 0, 2, 81 }, { 5, 2, 1, 84 }, { 5, 3, 1, 81 }, { 5, 4, 2, 77 }, { 5, 6, 1, 76 }, { 5, 7, 1, 77 },
                { 6, 0, 2, 79 }, { 6, 2, 1, 83 }, { 6, 3, 1, 86 }, { 6, 4, 2, 91 }, { 6, 6, 1, 89 }, { 6, 7, 1, 86 },
                { 7, 0, 2, 83 }, { 7, 2, 6, 81 },
            };
            for (var i = 0; i < lead.GetLength(0); i++) Note(0, lead[i, 0], lead[i, 1], lead[i, 2], lead[i, 3]);

            // Echo counter-line in the second half, an octave up on off-beats.
            int[] echo = { 88, 84, 81, 84, 89, 84, 81, 77, 91, 86, 83, 86, 93, 88, 84, 81 };
            for (var i = 0; i < echo.Length; i++) Note(3, 4 + i / 4, (i % 4) * 2 + 1, 1, echo[i], 90);

            // Chords: root, arpeggio instrument, bass root
            var roots = new[] { 69, 65, 72, 67, 69, 65, 67, 69 };
            var minor = new[] { true, false, false, false, true, false, false, true };
            var bass = new[] { 45, 41, 48, 43, 45, 41, 43, 45 };
            for (var bar = 0; bar < 8; bar++)
            {
                Program(1, bar * 8 * Eighth, minor[bar] ? ChipBuiltInBank.Index.MinorArp : ChipBuiltInBank.Index.MajorArp);
                for (var beat = 0; beat < 4; beat++) Note(1, bar, beat * 2, 2, roots[bar], 100);
                for (var e = 0; e < 8; e++) Note(2, bar, e, 1, bass[bar] + (e % 2 == 1 ? 12 : 0), 110);
            }

            // Drums
            for (var bar = 0; bar < 8; bar++)
            {
                Note(9, bar, 0, 1, 36); Note(9, bar, 3, 1, 36, 90); Note(9, bar, 4, 1, 36);
                Note(9, bar, 2, 1, 38); Note(9, bar, 6, 1, 38);
                for (var e = 0; e < 8; e++)
                {
                    if (bar == 7 && e >= 4) continue;
                    if (bar % 2 == 1 && e == 7) Note(9, bar, e, 1, 46, 90);
                    else Note(9, bar, e, 1, 42, e % 2 == 0 ? 100 : 70);
                }
                if (bar == 0 || bar == 4) Note(9, bar, 0, 4, 49, 100);
            }
            Note(9, 7, 4, 1, 50); Note(9, 7, 5, 1, 48); Note(9, 7, 6, 1, 47); Note(9, 7, 7, 1, 45);
            Note(9, 8, 0, 4, 49, 110); Note(9, 8, 0, 1, 36, 120);
            return ev;
        }

        /// <summary>Length of the demo including the final crash's tail.</summary>
        public const double DemoLength = 9 * 8 * Eighth + 1.5;

        [Theory]
        [InlineData(ChipOutputMode.Authentic, "chip-demo-authentic")]
        [InlineData(ChipOutputMode.Clean, "chip-demo-clean")]
        public void RenderDemo(ChipOutputMode mode, string file)
        {
            var s = new ChipSynthesizer { OutputMode = mode };
            s.Initialize(48000);
            var (l, r) = ChipTestUtil.RenderEvents(s, DemoEvents(), DemoLength);
            Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r));
            var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
            Assert.True(peak < 1f, $"peak {peak} rms {TestUtil.Rms(l)}");
            Console.WriteLine($"{file}: peak {peak:F3} rms {TestUtil.Rms(l):F3}");
            Assert.True(TestUtil.Rms(l) > 0.05, "demo too quiet");
            TestUtil.SaveWav(file, l, r, 48000);
        }

        [Fact]
        public void RenderDemo_NesVoiceLimits()
        {
            // The same phrase squeezed onto a strict 2 pulse + 1 triangle + 1 noise chip: drums steal
            // the triangle from the bass and the arpeggio competes with the lead, as on the real thing.
            var s = new ChipSynthesizer { OutputMode = ChipOutputMode.Authentic, LimitVoices = true, OutputFilter = ChipOutputFilter.Nes };
            s.Initialize(48000);
            var (l, r) = ChipTestUtil.RenderEvents(s, DemoEvents(), DemoLength);
            Assert.True(TestUtil.AllFinite(l) && Math.Max(TestUtil.Peak(l), TestUtil.Peak(r)) < 1f);
            TestUtil.SaveWav("chip-demo-nes-limited", l, r, 48000);
        }

        [Fact]
        public void RenderGmFallbackDemo()
        {
            // The same notes through plain GM programs (bank 0) to show the fallback map:
            // 80 Square Lead, 81 Saw Lead, 38 Synth Bass 1.
            var s = new ChipSynthesizer { OutputMode = ChipOutputMode.Clean };
            s.Initialize(48000);
            var events = new List<ChipTestUtil.Event>();
            foreach (var e in DemoEvents())
            {
                var m = e.Message;
                if (m.Command == MidiCommand.ControlChange && m.Data1 == MidiController.BankSelectMsb) continue;
                if (m.Command == MidiCommand.ProgramChange)
                {
                    var gm = m.Channel == 0 ? 80 : m.Channel == 1 ? 81 : m.Channel == 2 ? 38 : 102;
                    m = MidiMessage.ProgramChange(m.Channel, gm);
                }
                events.Add(new ChipTestUtil.Event(e.Time, m));
            }
            var (l, r) = ChipTestUtil.RenderEvents(s, events, DemoLength);
            Assert.True(TestUtil.AllFinite(l) && Math.Max(TestUtil.Peak(l), TestUtil.Peak(r)) < 1f);
            TestUtil.SaveWav("chip-demo-gm", l, r, 48000);
        }
    }
}
