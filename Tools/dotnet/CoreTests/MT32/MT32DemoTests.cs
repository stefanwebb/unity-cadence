using System;
using System.Collections.Generic;
using System.Diagnostics;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;
using Xunit;
using Xunit.Abstractions;
using static StefanWebb.Sound.Tests.MT32.MT32TestUtil;

namespace StefanWebb.Sound.Tests.MT32
{
    /// <summary>Renders an original demo passage and checks real-time properties.</summary>
    public class MT32DemoTests
    {
        private readonly ITestOutputHelper _out;
        public MT32DemoTests(ITestOutputHelper output) { _out = output; }

        private const double Bpm = 108;
        private const double Beat = 60.0 / Bpm;

        private sealed class Ev
        {
            public double Time;
            public int Order;
            public Action<MT32Synthesizer> Act;
        }

        private readonly List<Ev> _events = new List<Ev>();
        private int _order;

        private void At(double beat, Action<MT32Synthesizer> a) => _events.Add(new Ev { Time = beat * Beat, Order = _order++, Act = a });

        private void Play(int ch, double beat, int note, double beats, int vel)
        {
            At(beat, s => s.ProcessMidiMessage(MidiMessage.NoteOn(ch, note, vel)));
            At(beat + beats * 0.95, s => s.ProcessMidiMessage(MidiMessage.NoteOff(ch, note)));
        }

        // Chords of the 8-bar progression (D minor): bass note and pad voicing.
        private static readonly int[] Bass = { 38, 46, 41, 36, 38, 43, 45, 45 };
        private static readonly int[][] Pad =
        {
            new[] { 62, 65, 69 }, new[] { 62, 65, 70 }, new[] { 60, 65, 69 }, new[] { 60, 64, 67 },
            new[] { 62, 65, 69 }, new[] { 62, 67, 70 }, new[] { 61, 64, 69 }, new[] { 61, 64, 67, 69 },
        };

        // Melody: (beat in bar, note, length) per bar.
        private static readonly double[][] Melody =
        {
            new double[] { 0, 69, 1.5, 1.5, 70, 0.5, 2, 69, 1, 3, 65, 1 },
            new double[] { 0, 67, 1.5, 1.5, 65, 0.5, 2, 62, 2 },
            new double[] { 0, 65, 1, 1, 69, 1, 2, 72, 1.5, 3.5, 70, 0.5 },
            new double[] { 0, 69, 2, 2, 67, 1, 3, 64, 1 },
            new double[] { 0, 65, 1.5, 1.5, 67, 0.5, 2, 69, 1, 3, 74, 1 },
            new double[] { 0, 72, 1, 1, 70, 1, 2, 67, 2 },
            new double[] { 0, 69, 1, 1, 73, 1, 2, 76, 1, 3, 73, 1 },
            new double[] { 0, 69, 4 },
        };

        private void Compose()
        {
            // Channels (standard MT-32 mapping): parts 1–8 on MIDI channels 2–9 = indices 1–8, rhythm on index 9.
            const int strings = 1, bass = 2, lead = 3, harp = 4, brass = 5, timp = 6, vibes = 7, drums = 9;

            At(0, s =>
            {
                s.ProcessSysEx(MT32SysEx.DisplayMessage(" Sonority LA demo"));
                s.ProcessSysEx(MT32SysEx.Reverb(MT32ReverbMode.Hall, 4, 4));
                // Like a game's setup file: share the 32 partials out to suit the arrangement.
                s.ProcessSysEx(MT32SysEx.PartialReserve(new byte[] { 6, 3, 6, 5, 6, 1, 1, 0, 4 }));
                void Prog(int ch, int p) => s.ProcessMidiMessage(MidiMessage.ProgramChange(ch, p));
                Prog(strings, 49); Prog(bass, 64); Prog(lead, 72); Prog(harp, 57);
                Prog(brass, 88); Prog(timp, 112); Prog(vibes, 97);
                void Vol(int ch, int v) => s.ProcessMidiMessage(MidiMessage.ControlChange(ch, MidiController.Volume, v));
                void Pan(int ch, int v) => s.ProcessMidiMessage(MidiMessage.ControlChange(ch, MidiController.Pan, v));
                Vol(strings, 88); Vol(bass, 110); Vol(lead, 104); Vol(harp, 92); Vol(brass, 92); Vol(timp, 100); Vol(vibes, 80);
                Pan(strings, 80); Pan(harp, 40); Pan(vibes, 96); Pan(brass, 52);
            });

            for (var pass = 0; pass < 2; pass++)
            {
                var full = pass == 1;
                for (var bar = 0; bar < 8; bar++)
                {
                    var b0 = (pass * 8 + bar) * 4.0;
                    var pad = Pad[bar];

                    // String pad
                    foreach (var n in pad) Play(strings, b0, n - (full ? 0 : 12), 4, full ? 80 : 70);

                    // Harp arpeggio in eighths
                    for (var i = 0; i < 8; i++)
                    {
                        var idx = i < 4 ? i : 7 - i;
                        var note = (idx < pad.Length ? pad[idx] : pad[0] + 12) - 12 + (i >= 3 && i <= 4 ? 12 : 0);
                        Play(harp, b0 + i * 0.5, note, 0.9, 60 + (i == 0 ? 25 : 0));
                    }

                    // Melody
                    var m = Melody[bar];
                    for (var i = 0; i + 2 < m.Length; i += 3)
                        Play(lead, b0 + m[i], (int)m[i + 1] + (full ? 0 : 0), m[i + 2], 96 + (i == 0 ? 10 : 0));

                    if (!full)
                    {
                        if (bar >= 4) foreach (var n in pad) Play(vibes, b0 + 2, n + 12, 1.5, 70);
                        if (bar == 0) Play(timp, b0, 38, 2, 110);
                        continue;
                    }

                    // Bass
                    Play(bass, b0, Bass[bar], 1.4, 112);
                    Play(bass, b0 + 1.5, Bass[bar] + 7, 0.5, 90);
                    Play(bass, b0 + 2, Bass[bar] + 12, 1, 100);
                    Play(bass, b0 + 3, Bass[bar] + 7, 1, 92);

                    // Drums
                    for (var e = 0; e < 8; e++) Play(drums, b0 + e * 0.5, 42, 0.4, e % 2 == 0 ? 90 : 60);
                    Play(drums, b0, 36, 0.5, 115); Play(drums, b0 + 2.5, 36, 0.5, 95);
                    Play(drums, b0 + 1, 38, 0.5, 105); Play(drums, b0 + 3, 38, 0.5, 108);
                    if (bar == 0) Play(drums, b0, 49, 1, 110);
                    if (bar == 3) Play(drums, b0 + 3.5, 46, 0.5, 90);
                    if (bar == 5) { Play(drums, b0 + 2, 63, 0.5, 90); Play(drums, b0 + 2.5, 64, 0.5, 90); Play(drums, b0 + 3.5, 56, 0.5, 80); }

                    // Brass stabs on the last four bars
                    if (bar >= 4)
                    {
                        foreach (var n in pad) Play(brass, b0, n, 0.9, 100);
                        foreach (var n in pad) Play(brass, b0 + 2.5, n, 1.2, 90);
                    }

                    // Tom fill and timpani roll into the end
                    if (bar == 7)
                    {
                        int[] toms = { 50, 48, 47, 45, 43, 41, 43, 41 };
                        for (var t = 0; t < 8; t++) Play(drums, b0 + 2 + t * 0.25, toms[t], 0.25, 90 + t * 3);
                        for (var t = 0; t < 16; t++) Play(timp, b0 + t * 0.25, 45, 0.25, 60 + t * 3);
                    }
                }
            }

            // Mid-song: a game-style custom timbre upload into the lead part's timbre temp, plus an LCD message.
            At(32 - 0.25, s =>
            {
                var t = new MT32Timbre("DemoLead") { Structure12 = MT32Structure.PS, Structure34 = MT32Structure.SS, PartialMask = 7 };
                t[0].Pcm(MT32Pcm.BrassBlat).Pitch(0).Level(70, 30).AmpEnv(0, 60, 60, 60, 40, 100, 100, 100, 100);
                t[1].Saw().Filter(45, 12, MT32KeyFollow.Half).FilterEnv(45, 30, 55, 60, 65, 50, 100, 80, 70, 60, 40)
                    .Level(85, 25).Lfo(66, 10, 50).AmpEnv(10, 60, 60, 60, 50, 100, 95, 92, 90);
                t[2].Square(40).Pitch(0, 8).Filter(50, 6).Level(55, 25).Lfo(68, 10, 50).AmpEnv(10, 60, 60, 60, 50, 100, 95, 92, 90);
                s.ProcessSysEx(MT32SysEx.TimbreTemp(3 - 1, t));
                s.ProcessSysEx(MT32SysEx.DisplayMessage("   ~ Part Two ~"));
            });

            // Final chord
            var end = 64.0;
            foreach (var n in Pad[0]) { Play(strings, end, n, 6, 90); Play(brass, end, n, 3, 105); }
            Play(bass, end, 38, 6, 115);
            Play(timp, end, 38, 4, 120);
            Play(drums, end, 49, 1, 120);
            Play(drums, end, 36, 1, 120);
            Play(lead, end, 74, 6, 100);
        }

        [Fact]
        public void RenderDemo_ToToolsOut()
        {
            Compose();
            _events.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Order.CompareTo(b.Order));
            var s = Create();
            var seconds = 70 * Beat + 3.5;
            var next = 0;
            var maxPartials = 0;
            var sw = Stopwatch.StartNew();
            var (l, r) = TestUtil.Render(s, seconds, 64, pos =>
            {
                var t = pos / (double)Rate;
                while (next < _events.Count && _events[next].Time <= t) _events[next++].Act(s);
                maxPartials = Math.Max(maxPartials, s.ActivePartialCount);
            });
            sw.Stop();
            var path = TestUtil.SaveWav("mt32-demo", l, r, Rate);
            _out.WriteLine($"{path}: {seconds:F1} s rendered in {sw.ElapsedMilliseconds} ms, peak {Math.Max(TestUtil.Peak(l), TestUtil.Peak(r)):F3}, " +
                           $"rms {TestUtil.Rms(l):F3}, max partials {maxPartials}, dropped {s.DroppedNoteCount}");
            Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r));
            Assert.True(Math.Max(TestUtil.Peak(l), TestUtil.Peak(r)) < 1f);
            Assert.True(TestUtil.Rms(l) > 0.03);
            Assert.True(maxPartials <= 32);
            Assert.True(s.DroppedNoteCount < 5, $"{s.DroppedNoteCount} notes dropped");
            Assert.Equal("   ~ Part Two ~     ", s.DisplayText);
        }

        [Fact]
        public void RenderAndMidi_DoNotAllocate()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 48));
            var display = MT32SysEx.DisplayMessage("No alloc");
            var timbre = MT32SysEx.TimbreTemp(1, MT32Presets.GetPreset(3));
            var request = MT32SysEx.Request(MT32Address.System, 0x17);
            var l = new float[512];
            var r = new float[512];
            // Warm up every code path once.
            void Cycle(int i)
            {
                s.ProcessMidiMessage(MidiMessage.NoteOn(1, 40 + i % 40, 100));
                s.ProcessMidiMessage(MidiMessage.NoteOn(9, 35 + i % 20, 100));
                s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.Volume, i % 128));
                s.ProcessMidiMessage(MidiMessage.PitchBend(1, (i * 300) % 16384));
                if (i % 7 == 0) s.ProcessMidiMessage(MidiMessage.ProgramChange(2, i % 128));
                if (i % 5 == 0) s.ProcessSysEx(display);
                if (i % 9 == 0) s.ProcessSysEx(timbre);
                if (i % 11 == 0) s.ProcessSysEx(request);
                s.Render(l, r);
                if (i % 3 == 0) s.ProcessMidiMessage(MidiMessage.NoteOff(1, 40 + (i - 9) % 40));
            }
            for (var i = 0; i < 400; i++) Cycle(i);
            while (s.TryDequeueReply(out _)) { }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 400; i < 1400; i++)
            {
                Cycle(i);
                if (i % 11 == 0) { /* replies queue up; dequeuing allocates by design and happens on the reader */ }
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(allocated < 1024, $"allocated {allocated} bytes on the audio path");
        }

        [Fact]
        public void FullPolyphony_RendersFasterThanRealTime()
        {
            var s = Create(x => x.PartialLimitEnabled = false);
            for (var ch = 1; ch <= 8; ch++) s.ProcessMidiMessage(MidiMessage.ProgramChange(ch, 11)); // 4-partial organ
            for (var ch = 1; ch <= 8; ch++)
                for (var n = 0; n < 2; n++) Note(s, ch, 48 + ch * 2 + n * 7);
            Assert.Equal(64, s.ActivePartialCount);
            var sw = Stopwatch.StartNew();
            TestUtil.Render(s, 5.0);
            sw.Stop();
            _out.WriteLine($"64 partials, 5 s: {sw.ElapsedMilliseconds} ms");
            Assert.True(sw.ElapsedMilliseconds < 2500, $"{sw.ElapsedMilliseconds} ms for 5 s of 64 partials");
        }
    }
}
