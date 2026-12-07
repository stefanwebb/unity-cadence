using StefanWebb.Cadence.Midi;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class TempoMapTests
    {
        private static TempoMap Map(params MidiEvent[] events) => new TempoMap(480, events);

        [Fact]
        public void Default_Is120Bpm_44()
        {
            var m = Map();
            Assert.Equal(120, m.BpmAt(0), 9);
            Assert.Equal(0.5, m.TicksToSeconds(480), 12);
            Assert.Equal(new TimeSignature(4, 4), m.TimeSignatureAt(100000));
            Assert.Equal(24000, m.TicksToFrame(480, 48000));
        }

        [Fact]
        public void TempoChanges_TicksSecondsBothWays()
        {
            // 120 BPM for 4 beats (2 s), then 60 BPM for 2 beats (2 s), then 240 BPM.
            var m = Map(MidiEvent.TempoBpm(0, 120), MidiEvent.TempoBpm(1920, 60), MidiEvent.TempoBpm(2880, 240));
            Assert.Equal(3, m.TempoCount);
            Assert.Equal(2.0, m.TicksToSeconds(1920), 12);
            Assert.Equal(3.0, m.TicksToSeconds(2400), 12);
            Assert.Equal(4.0, m.TicksToSeconds(2880), 12);
            Assert.Equal(4.125, m.TicksToSeconds(3120), 12);
            foreach (var t in new[] { 0.0, 1.0, 479.5, 1920.0, 2000.0, 2880.0, 10000.0 })
                Assert.Equal(t, m.SecondsToTicks(m.TicksToSeconds(t)), 6);
            Assert.Equal(60, m.BpmAt(2000), 9);
            Assert.Equal(1000000, m.MicrosecondsPerQuarterAt(1920));
            Assert.Equal(192000, m.TicksToFrame(2880, 48000));
            Assert.Equal(2880, m.FrameToTicks(192000, 48000), 6);
        }

        [Fact]
        public void TicksToFrame_RoundsUpToFirstFrameAtOrAfter()
        {
            // 44.1 kHz at 120 BPM / 480 PPQ: 45.9375 samples per tick.
            var m = Map();
            Assert.Equal(46, m.TicksToFrame(1, 44100));
            Assert.Equal(45938, m.TicksToFrame(1000, 44100)); // 45937.5 -> 45938
            Assert.Equal(45937.5, m.TicksToFrameExact(1000, 44100), 6);
        }

        [Fact]
        public void MusicalPosition_WithMeterChanges()
        {
            // 4/4 for 2 bars, then 3/4, then 6/8 from bar 4.
            var m = Map(MidiEvent.TimeSignature(0, 4, 4), MidiEvent.TimeSignature(3840, 3, 4), MidiEvent.TimeSignature(3840 + 2 * 1440, 6, 8));
            Assert.Equal(new MusicalPosition(0, 0, 0), m.TicksToMusicalPosition(0));
            Assert.Equal(new MusicalPosition(1, 2, 100), m.TicksToMusicalPosition(1920 + 960 + 100));
            Assert.Equal(new MusicalPosition(2, 0, 0), m.TicksToMusicalPosition(3840));
            Assert.Equal(new MusicalPosition(3, 1, 0), m.TicksToMusicalPosition(3840 + 1440 + 480));
            Assert.Equal(new MusicalPosition(4, 0, 0), m.TicksToMusicalPosition(6720));
            // 6/8: beat = eighth = 240 ticks
            Assert.Equal(new MusicalPosition(4, 5, 10), m.TicksToMusicalPosition(6720 + 5 * 240 + 10));
            Assert.Equal(new MusicalPosition(5, 0, 0), m.TicksToMusicalPosition(6720 + 1440));

            foreach (var t in new long[] { 0, 5, 2000, 3840, 4000, 6720, 7000, 9999 })
                Assert.Equal(t, m.MusicalPositionToTicks(m.TicksToMusicalPosition(t)));
            Assert.Equal(6720, m.BarToTicks(4));
            Assert.Equal(6720 + 1440 * 2, m.BarToTicks(6));
            Assert.Equal("5.6.010", m.TicksToMusicalPosition(6720 + 5 * 240 + 10).ToString());
        }

        [Fact]
        public void NextBarAndBeat()
        {
            var m = Map(MidiEvent.TimeSignature(0, 4, 4), MidiEvent.TimeSignature(1920, 3, 4));
            Assert.Equal(1920, m.NextBarTick(0));
            Assert.Equal(1920, m.NextBarTick(1919));
            Assert.Equal(1920 + 1440, m.NextBarTick(1920));
            Assert.Equal(480, m.NextBeatTick(0));
            Assert.Equal(480, m.NextBeatTick(10));
            Assert.Equal(1920, m.NextBeatTick(1440));
            Assert.Equal(0, m.CeilingBeatTick(0));
            Assert.Equal(480, m.CeilingBeatTick(1));
            Assert.Equal(1920, m.CeilingBarTick(1920));
            Assert.Equal(2, m.BarCount(1920 + 1440));
            Assert.Equal(3, m.BarCount(1920 + 1441));
        }

        [Fact]
        public void MidBarMeterChange_StartsNewBar()
        {
            // 4/4, but 3/4 starts after 1.5 bars: the partial bar counts as bar 1.
            var m = Map(MidiEvent.TimeSignature(2880, 3, 4));
            Assert.Equal(new MusicalPosition(1, 1, 479), m.TicksToMusicalPosition(2879));
            Assert.Equal(new MusicalPosition(2, 0, 0), m.TicksToMusicalPosition(2880));
            Assert.Equal(2880, m.NextBeatTick(2879));
            Assert.Equal(2880, m.NextBarTick(2000));
            Assert.Equal(1920, m.BarToTicks(1));
            Assert.Equal(2880, m.BarToTicks(2));
            Assert.Equal(2880 + 1440, m.BarToTicks(3));
        }

        [Fact]
        public void Sequence_TempoMapMatchesFile()
        {
            var f = new MidiBuilder(96).Tempo(90).Tempo(8, 180).TimeSignature(3, 4).Build();
            var s = f.ToSequence();
            Assert.Equal(f.CreateTempoMap().TicksToSeconds(1000), s.TempoMap.TicksToSeconds(1000), 12);
            Assert.Equal(180, s.TempoMap.BpmAt(8 * 96), 1);
        }
    }
}
