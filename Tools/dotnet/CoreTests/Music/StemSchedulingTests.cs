using System;
using System.Collections.Generic;
using System.Linq;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using Xunit;

namespace StefanWebb.Cadence.Tests.Music
{
    public class StemSchedulingTests
    {
        private static List<SegmentEvent> Drain(SegmentScheduler s)
        {
            var list = new List<SegmentEvent>();
            while (s.TryDequeue(out var e)) list.Add(e);
            return list;
        }

        [Fact]
        public void BeatGrid_BoundariesForBpmAndMeter()
        {
            var g = new BeatGrid(120, 4, 10.0);
            Assert.Equal(0.5, g.SecondsPerBeat, 12);
            Assert.Equal(2.0, g.SecondsPerBar, 12);
            Assert.Equal(10.5, g.NextBeat(10.2), 9);
            Assert.Equal(10.5, g.NextBeat(10.5), 9);       // on the beat counts
            Assert.Equal(11.0, g.NextBeat(10.5, true), 9); // unless strict
            Assert.Equal(12.0, g.NextBar(10.01), 9);
            Assert.Equal(10.0, g.NextBar(3.0), 9);          // before the start: the first bar
            Assert.Equal(18.0, g.NextBars(10.5, 4), 9);

            var waltz = new BeatGrid(90, 3, 0, 4);         // 3/4 at 90 BPM: bar = 2 s
            Assert.Equal(2.0, waltz.SecondsPerBar, 9);
            Assert.Equal(4.0, waltz.NextBar(2.5), 9);
            var p = waltz.PositionAt(5.0);                  // 7.5 beats in
            Assert.Equal(2, p.Bar);
            Assert.Equal(1, p.Beat);
            Assert.Equal(0.5, p.BeatFraction, 9);
            Assert.Equal(7.5, p.TotalBeats, 9);

            var sixEight = new BeatGrid(180, 6, 0, 8);     // eighths at 180
            Assert.Equal(2.0, sixEight.SecondsPerBar, 9);
        }

        [Fact]
        public void MusicPosition_FromTicks_AndTimeToBoundaries()
        {
            var b = new MidiBuilder(480).Tempo(120).TimeSignature(4, 4).TimeSignature(3, 4, 2);
            b.Track("t", 0).Note(0, 1, 60);
            b.LengthBars(4);
            var seq = b.BuildSequence();
            var p = MusicPositionMath.FromTicks(seq.TempoMap, 480 * 5 + 240, 1.0);
            Assert.Equal(1, p.Bar);
            Assert.Equal(1, p.Beat);
            Assert.Equal(0.5, p.BeatFraction, 9);
            Assert.Equal(120, p.Bpm, 6);
            Assert.Equal(0.25, p.TimeToNextBeat, 9);
            Assert.Equal(1.25, p.TimeToNextBar, 9);
            var q = MusicPositionMath.FromTicks(seq.TempoMap, 480 * 9, 2.0); // bar 2 in 3/4 + 1 beat
            Assert.Equal(2, q.Bar);
            Assert.Equal(1, q.Beat);
            Assert.Equal(3, q.BeatsPerBar);
            Assert.Equal(240, q.Bpm, 6);
            Assert.Equal(9, q.TotalBeats, 9);
        }

        [Fact]
        public void MapTick_KeepPositionAndSameBar()
        {
            var a = InteractiveMusicTests.Song(8, 40);
            var c = InteractiveMusicTests.Song(4, 40);
            Assert.Equal(0, MusicPositionMath.MapTick(a, 5000, c, PositionMapping.Start, 0, true));
            Assert.Equal(5000, MusicPositionMath.MapTick(a, 5000, c, PositionMapping.KeepPosition, 0, true));
            Assert.Equal(1920 * 5 + 100 - 1920 * 4, MusicPositionMath.MapTick(a, 1920 * 5 + 100, c, PositionMapping.KeepPosition, 0, true)); // wrapped
            Assert.Equal(1920 + 100, MusicPositionMath.MapTick(a, 1920 * 5 + 100, c, PositionMapping.SameBar, 0, true));
        }

        private static SegmentScheduler Scheduler(TransitionTable table = null)
        {
            var segs = new[]
            {
                new MusicSegment("Intro", 120, 4, 2) { Loop = false, Next = "LoopA", LeadInSeconds = 0.5 },
                new MusicSegment("LoopA", 120, 4, 8) { DecisionBars = new[] { 0, 4 }, TailSeconds = 2 },
                new MusicSegment("LoopB", 120, 4, 4),
                new MusicSegment("Bridge", 120, 4, 1) { Loop = false },
                new MusicSegment("Waltz", 90, 3, 4),
            };
            return new SegmentScheduler(segs, table) { MinLeadTime = 0.05, ScheduleAhead = 0.25 };
        }

        [Fact]
        public void Start_SchedulesPickupBeforeDownbeat_AndFollowUps()
        {
            var s = Scheduler();
            s.Start("Intro", 100.0, 101.0);
            var e = Drain(s).Single();
            Assert.Equal(SegmentEventType.Play, e.Type);
            Assert.Equal(100.5, e.Time, 9);   // 0.5 s pickup before the downbeat at 101
            Assert.Equal(0, e.ClipOffset, 9);
            Assert.Equal(-1, s.CurrentSegmentAt(100.9)); // still in the pickup
            Assert.Equal(0, s.CurrentSegmentAt(101.1));
            s.Update(104.8);                 // within ScheduleAhead of the intro's end (105)
            var follow = Drain(s).Single();
            Assert.Equal(1, follow.Segment);
            Assert.Equal(105.0, follow.Time, 9);
            s.Update(105 + 16 - 0.2);        // LoopA (16 s) loops
            var loop = Drain(s).Single();
            Assert.Equal(1, loop.Segment);
            Assert.Equal(121.0, loop.Time, 9);
            var pos = s.PositionAt(122.25);
            Assert.Equal(0, pos.Bar);
            Assert.Equal(2, pos.Beat);
            Assert.Equal(0.5, pos.BeatFraction, 6);
            Assert.Equal(8 + 32 + 2.5, pos.TotalBeats, 6); // intro 2 bars + one LoopA pass + 2.5 beats
        }

        [Fact]
        public void LatePickup_IsSkippedWithClipOffset()
        {
            var s = Scheduler();
            s.Start("Intro", 10.0);          // starts at 10.05; the 0.5 s pickup can't fit
            var e = Drain(s).Single();
            Assert.Equal(10.05, e.Time, 9);
            Assert.Equal(0.5, e.ClipOffset, 9);
        }

        [Fact]
        public void Transition_NextBar_HardCut()
        {
            var s = Scheduler(new TransitionTable().Add("LoopA", "LoopB", MusicTiming.NextBar));
            s.Start("LoopA", 0, 1.0);
            Drain(s);
            var t = s.Request("LoopB", 4.3); // bars at 1, 3, 5...
            Assert.Equal(5.0, t, 9);
            var ev = Drain(s);
            Assert.Contains(ev, x => x.Type == SegmentEventType.Stop && x.Segment == 1 && Math.Abs(x.Time - 5.0) < 1e-9 && x.FadeSeconds == 0);
            Assert.Contains(ev, x => x.Type == SegmentEventType.Play && x.Segment == 2 && Math.Abs(x.Time - 5.0) < 1e-9);
            Assert.Equal(2, s.PendingSegment);
            s.Update(5.1);
            Assert.Equal(-1, s.PendingSegment);
            Assert.Equal(2, s.CurrentSegmentAt(5.1));
        }

        [Fact]
        public void Transition_DecisionPoint_Crossfade_AndBridge()
        {
            var table = new TransitionTable();
            table.Add(new TransitionRule("LoopA", "LoopB", MusicTiming.NextDecisionPoint) { CrossfadeSeconds = 1f });
            table.Add(new TransitionRule("LoopB", "LoopA", MusicTiming.EndOfCue, bridge: "Bridge"));
            var s = Scheduler(table);
            s.Start("LoopA", -1, 0);
            Drain(s);
            var t = s.Request("LoopB", 2.0); // decision bars 0 and 4 → 8 s
            Assert.Equal(8.0, t, 9);
            var ev = Drain(s);
            var stop = ev.Single(x => x.Type == SegmentEventType.Stop);
            Assert.Equal(1.0, stop.FadeSeconds, 9);
            Assert.Equal(1.0, ev.Single(x => x.Type == SegmentEventType.Play).FadeSeconds, 9);

            s.Update(9);
            var t2 = s.Request("LoopA", 9);  // LoopB (8 s) ends at 16 → bridge (2 s) → LoopA at 18
            Assert.Equal(18.0, t2, 9);
            ev = Drain(s);
            Assert.DoesNotContain(ev, x => x.Type == SegmentEventType.Stop); // ends naturally at its end
            Assert.Equal(new[] { 3, 1 }, ev.Where(x => x.Type == SegmentEventType.Play).Select(x => x.Segment).ToArray());
            Assert.Equal(16.0, ev.First(x => x.Type == SegmentEventType.Play).Time, 9);
            s.Update(15.9);
            Assert.Empty(Drain(s)); // LoopB does not loop again; the bridge does not loop
        }

        [Fact]
        public void Transition_CancelsAlreadyScheduledLoop()
        {
            var s = Scheduler(new TransitionTable().Add("LoopB", "*", MusicTiming.EndOfCue));
            s.Start("LoopB", -1, 0);
            s.Update(7.9);                    // schedules LoopB's second pass at 8
            Drain(s);
            s.Request("Waltz", 7.9);
            var ev = Drain(s);
            Assert.Contains(ev, x => x.Type == SegmentEventType.Cancel && x.Segment == 2);
            Assert.Contains(ev, x => x.Type == SegmentEventType.Play && x.Segment == 4 && Math.Abs(x.Time - 8) < 1e-9);
            var p = s.PositionAt(8 + 2.5);   // waltz: 90 BPM 3/4, bar = 2 s
            Assert.Equal(1, p.Bar);
            Assert.Equal(0, p.Beat);
            Assert.Equal(0.75, p.BeatFraction, 6);
        }

        [Fact]
        public void KeepPosition_StartsDestinationAtSameOffset()
        {
            var s = Scheduler(new TransitionTable().Add(new TransitionRule("LoopA", "LoopB", MusicTiming.NextBar) { Mapping = PositionMapping.KeepPosition }));
            s.Start("LoopA", -1, 0);
            Drain(s);
            s.Request("LoopB", 10.5); // next bar 12 s = 6 bars into LoopA → LoopB (4 bars) offset 2 bars = 4 s
            var play = Drain(s).Single(x => x.Type == SegmentEventType.Play);
            Assert.Equal(12.0, play.Time, 9);
            Assert.Equal(4.0, play.ClipOffset, 9);
            Assert.Equal(2, s.PositionAt(12.1).Bar);
        }

        [Fact]
        public void CancelPending_ContinuesCurrentSeamlessly()
        {
            var s = Scheduler(new TransitionTable().Add(new TransitionRule("LoopA", "LoopB", MusicTiming.NextDecisionPoint) { CrossfadeSeconds = 0.5f }));
            s.Start("LoopA", -1, 0);
            Drain(s);
            s.Request("LoopB", 1.0);
            Drain(s);
            s.Request("LoopA", 2.0); // changed our mind
            var ev = Drain(s);
            Assert.Contains(ev, x => x.Type == SegmentEventType.Cancel && x.Segment == 2);
            var hard = ev.Single(x => x.Type == SegmentEventType.Stop);
            Assert.Equal(0, hard.FadeSeconds);
            var cont = ev.Single(x => x.Type == SegmentEventType.Play);
            Assert.Equal(1, cont.Segment);
            Assert.Equal(8.0, cont.Time, 9);
            Assert.Equal(8.0, cont.ClipOffset, 9);
            Assert.Equal(-1, s.PendingSegment);
            Assert.Equal(1, s.CurrentSegmentAt(9));
        }

        [Fact]
        public void NextBoundary_ForStingers()
        {
            var s = Scheduler();
            s.Start("LoopB", -1, 0);
            Assert.Equal(1.5, s.NextBoundary(1.2, MusicTiming.NextBeat), 9);
            Assert.Equal(2.0, s.NextBoundary(1.2, MusicTiming.NextBar), 9);
            Assert.Equal(1.25, s.NextBoundary(1.2, MusicTiming.Immediate), 9);
        }
    }
}
