using System;
using System.Threading;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;
using Xunit;

namespace StefanWebb.Sound.Tests.MT32
{
    /// <summary>
    /// The part indicators (<see cref="MT32Synthesizer.GetPartActivity"/>) driven the way the Unity hosts drive the
    /// synth: MIDI posted to a <see cref="MidiPlaybackEngine"/>, rendered in audio-sized blocks, read back from
    /// another thread.
    /// </summary>
    public class MT32PartActivityTests
    {
        private const int Rate = 48000;
        private const int Block = 1024; // a typical Unity DSP buffer

        private static (MT32Synthesizer synth, MidiPlaybackEngine engine) CreateEngine(MT32ChannelMapping mapping = MT32ChannelMapping.Standard)
        {
            var s = new MT32Synthesizer { ChannelMapping = mapping };
            var e = new MidiPlaybackEngine(s, Rate);
            e.SetEmitBeatEvents(false);
            return (s, e);
        }

        private static void Render(MidiPlaybackEngine e, double seconds)
        {
            var l = new float[Block];
            var r = new float[Block];
            var blocks = (int)Math.Ceiling(seconds * Rate / Block);
            for (var b = 0; b < blocks; b++)
            {
                Array.Clear(l, 0, Block);
                Array.Clear(r, 0, Block);
                e.Render(l, r);
            }
        }

        [Fact]
        public void EveryPart_LightsWhenItsChannelPlays()
        {
            var (s, e) = CreateEngine();
            Render(e, 2.0); // past the power-up message
            for (var part = 0; part < MT32Synthesizer.PartCount; part++)
            {
                var channel = s.GetPartChannel(part); // 1..8 for the melodic parts, 9 for rhythm (zero-based)
                var key = part == 8 ? 38 : 60;
                e.SendMessage(MidiMessage.NoteOn(channel, key, 100));
                Render(e, Block / (double)Rate);
                Assert.True(s.GetPartActivity(part) > 0.5f, $"part {part} (channel {channel}) dark after a note: {s.GetPartActivity(part)}");
                for (var other = 0; other < MT32Synthesizer.PartCount; other++)
                    if (other > part) Assert.True(s.GetPartActivity(other) < 0.05f, $"part {other} lit by a note for part {part}");
                e.SendMessage(MidiMessage.NoteOff(channel, key));
                Render(e, 1.0);
                Assert.True(s.GetPartActivity(part) < 0.05f, $"part {part} still lit 1 s after its note ended");
            }
        }

        [Fact]
        public void AlternateMapping_PartOneIsChannelOne()
        {
            var (s, e) = CreateEngine(MT32ChannelMapping.Alternate);
            e.SendMessage(MidiMessage.NoteOn(0, 60, 100));
            Render(e, 0.05);
            Assert.True(s.GetPartActivity(0) > 0.5f);
            Assert.True(s.GetPartActivity(1) < 0.05f);
        }

        [Fact]
        public void HeldNotes_KeepThePartLit_ReleasedNotesLetItFade()
        {
            // The Synth Playground's demo phrase holds chords for ~1.2 s; the indicator must not go dark
            // ~200 ms into a held chord, as it did when activity only flashed on note-on.
            var (s, e) = CreateEngine();
            e.SendMessage(MidiMessage.ProgramChange(1, 48)); // a sustaining string pad
            foreach (var k in new[] { 50, 57, 62, 65 }) e.SendMessage(MidiMessage.NoteOn(1, k, 84));
            for (var i = 0; i < 12; i++)
            {
                Render(e, 0.1);
                Assert.True(s.GetPartActivity(0) > 0.9f, $"part 1 dark {0.1 * (i + 1):0.0} s into a held chord: {s.GetPartActivity(0)}");
            }
            foreach (var k in new[] { 50, 57, 62, 65 }) e.SendMessage(MidiMessage.NoteOff(1, k));
            Render(e, 0.6);
            Assert.True(s.GetPartActivity(0) < 0.05f, $"part 1 still lit after release: {s.GetPartActivity(0)}");

            // The sustain pedal counts as holding.
            e.SendMessage(MidiMessage.ControlChange(1, MidiController.Sustain, 127));
            e.SendMessage(MidiMessage.NoteOn(1, 60, 100));
            e.SendMessage(MidiMessage.NoteOff(1, 60));
            Render(e, 0.5);
            Assert.True(s.GetPartActivity(0) > 0.9f);
            e.SendMessage(MidiMessage.ControlChange(1, MidiController.Sustain, 0));
            Render(e, 0.6);
            Assert.True(s.GetPartActivity(0) < 0.05f);
        }

        [Fact]
        public void ShortNotes_StillFlash()
        {
            var (s, e) = CreateEngine();
            e.SendMessage(MidiMessage.NoteOn(1, 60, 100));
            e.SendMessage(MidiMessage.NoteOff(1, 60)); // on and off in the same block
            Render(e, Block / (double)Rate);
            Assert.True(s.GetPartActivity(0) > 0.5f);
        }

        [Fact]
        public void Activity_IsVisibleToAnotherThread()
        {
            var (s, e) = CreateEngine();
            e.SendMessage(MidiMessage.ProgramChange(1, 48));
            e.SendMessage(MidiMessage.NoteOn(1, 60, 100));
            using var stop = new ManualResetEventSlim();
            var audio = new Thread(() =>
            {
                var l = new float[Block];
                var r = new float[Block];
                while (!stop.IsSet)
                {
                    Array.Clear(l, 0, Block);
                    Array.Clear(r, 0, Block);
                    e.Render(l, r);
                    Thread.Sleep(1);
                }
            }) { IsBackground = true };
            audio.Start();
            var seen = 0f;
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline && seen < 0.9f)
            {
                seen = Math.Max(seen, s.GetPartActivity(0));
                Thread.Sleep(1);
            }
            stop.Set();
            audio.Join();
            Assert.True(seen > 0.9f, $"main thread never saw part 1 light up (max {seen})");
        }
    }
}
