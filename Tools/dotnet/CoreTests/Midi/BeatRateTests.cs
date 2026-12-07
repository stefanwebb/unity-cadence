using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    /// <summary>
    /// Beat/Bar events over many seconds of rendering, drained the way <c>MidiPlayer.Update</c> drains them
    /// (once per ~16 ms "frame", audio rendered in 1024-frame blocks). Guards the MidiBeat rate seen through
    /// the event bus bridge: a 140 BPM song must give 140 beats per minute, including across the loop point.
    /// </summary>
    public class BeatRateTests
    {
        private const int Sr = 48000;
        private const int Block = 1024;

        /// <summary>A song shaped like the Event Bus demo's "Pixel Parade": 140 BPM 4/4, 18 bars, loop bars 3–18.</summary>
        private static MidiSequence MarchLike(double bpm)
        {
            var s = new MidiBuilder().Tempo(bpm).TimeSignature(4, 4);
            s.Marker(0, "Intro").Marker(s.Bar(2), "A").Marker(s.Bar(10), "B").Loop(s.Bar(2), s.Bar(18)).LengthBars(18);
            var t = s.Track("lead", 0);
            for (var b = 0; b < 18 * 4; b++) t.Note(b, 0.5, 60 + b % 12, 100);
            var d = s.DrumTrack();
            for (var b = 0; b < 18 * 4; b++) d.Note(b + 0.5, 0.1, 42, 80);
            return s.BuildSequence();
        }

        private struct Seen
        {
            public SequencerEventType Type;
            public int Bar, Beat;
            public long Frame;
        }

        private static List<Seen> Play(MidiSequence seq, double seconds, bool loop)
        {
            var engine = new MidiPlaybackEngine(new RecordingSynth(), Sr);
            engine.SetLoop(loop);
            engine.SetUseSongLoopPoints(true);
            engine.Load(seq);
            engine.Play();
            var seen = new List<Seen>();
            var buf = new float[Block];
            var total = (long)(seconds * Sr);
            long rendered = 0, nextUpdate = 0;
            const int updateFrames = Sr / 60;
            while (rendered < total)
            {
                engine.Render(buf, buf);
                rendered += Block;
                while (nextUpdate <= rendered)
                {
                    nextUpdate += updateFrames;
                    var guard = 0;
                    while (guard++ < 512 && engine.Events.TryDequeue(out var e))
                        if (e.Type == SequencerEventType.Beat || e.Type == SequencerEventType.Bar)
                            seen.Add(new Seen { Type = e.Type, Bar = e.Bar, Beat = e.Beat, Frame = rendered });
                }
            }
            Assert.Equal(0, engine.Events.DroppedCount);
            return seen;
        }

        private static int Count(List<Seen> seen, SequencerEventType type)
        {
            var n = 0;
            foreach (var s in seen) if (s.Type == type) n++;
            return n;
        }

        [Theory]
        [InlineData(140.0, 16.0)]
        [InlineData(140.0, 6.0)]
        [InlineData(97.3, 10.0)]
        public void BeatsArriveAtTheSongTempo(double bpm, double seconds)
        {
            var seen = Play(MarchLike(bpm), seconds, true);
            // A beat at time 0 plus one per beat period that fully elapsed (the last block may be partial).
            var expected = (int)Math.Floor(seconds * bpm / 60.0) + 1;
            var beats = Count(seen, SequencerEventType.Beat);
            Assert.InRange(beats, expected - 1, expected);
            var bars = Count(seen, SequencerEventType.Bar);
            Assert.Equal((beats + 3) / 4, bars); // beat 0 of every bar also raises Bar, and still raises Beat
        }

        [Fact]
        public void SixSecondsAt140_IsBarFourBeatTwo()
        {
            // The Event Bus demo screenshot: the scene had run ~6 s (the log clock is Time.time since the
            // smoke-test session began, ~12 s earlier) and showed 14 MidiBeat raises at "bar 4 · beat 2".
            var seen = Play(MarchLike(140), 5.7, true);
            Assert.Equal(14, Count(seen, SequencerEventType.Beat));
            var last = seen[seen.Count - 1];
            Assert.Equal(3, last.Bar); // zero-based: bar 4
            Assert.Equal(1, last.Beat); // zero-based: beat 2
        }

        [Fact]
        public void BeatSpacing_IsSteady_AcrossTheLoopPoint()
        {
            const double bpm = 140;
            var seen = Play(MarchLike(bpm), 45, true); // the song is 30.9 s long; loops back to bar 3 at 30.9 s
            var period = 60.0 / bpm * Sr;
            long prev = -1;
            int prevBar = -1, prevBeat = -1, beats = 0;
            var looped = false;
            foreach (var s in seen)
            {
                if (s.Type != SequencerEventType.Beat) continue;
                beats++;
                if (prev >= 0)
                {
                    // Drained once per 1024-frame block / 800-frame update: within two blocks of the ideal spacing.
                    Assert.InRange(s.Frame - prev, period - 2 * Block, period + 2 * Block);
                    var sequential = (s.Bar == prevBar && s.Beat == prevBeat + 1) || (s.Bar == prevBar + 1 && s.Beat == 0 && prevBeat == 3);
                    if (!sequential)
                    {
                        Assert.False(looped, "more than one discontinuity");
                        Assert.Equal(17, prevBar); // last bar before the loop end (bar 18)
                        Assert.Equal(3, prevBeat);
                        Assert.Equal(2, s.Bar); // loop start: bar 3
                        Assert.Equal(0, s.Beat);
                        looped = true;
                    }
                }
                prev = s.Frame;
                prevBar = s.Bar;
                prevBeat = s.Beat;
            }
            Assert.True(looped, "never looped");
            Assert.InRange(beats, (int)(45 * bpm / 60), (int)(45 * bpm / 60) + 1);
        }
    }
}
