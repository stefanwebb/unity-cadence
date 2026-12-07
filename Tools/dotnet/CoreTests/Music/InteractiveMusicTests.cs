using System;
using System.Collections.Generic;
using System.Linq;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using StefanWebb.Cadence.Tests.Midi;
using Xunit;
using static StefanWebb.Cadence.Tests.Midi.MidiTestUtil;

namespace StefanWebb.Cadence.Tests.Music
{
    public class InteractiveMusicTests
    {
        private const int Sr = 48000;
        private const int Bar = 4 * Beat; // frames per 4/4 bar at 120 BPM, 48 kHz

        /// <summary>A 120 BPM 4/4 song: one note per beat on <paramref name="channel"/>, pitch = base + beat index, plus markers (bar, text).</summary>
        internal static MidiSequence Song(int bars, int basePitch, params (int Bar, string Text)[] markers) => Song(bars, basePitch, 0, markers);

        internal static MidiSequence Song(int bars, int basePitch, int channel, params (int Bar, string Text)[] markers)
        {
            var b = new MidiBuilder(480).Tempo(120).TimeSignature(4, 4);
            foreach (var (bar, text) in markers) b.Marker(b.Bar(bar), text);
            var t = b.Track("t", channel, 0);
            for (var i = 0; i < bars * 4; i++) t.Note(i, 0.5, basePitch + i % 40, 100);
            b.LengthBars(bars);
            return b.BuildSequence();
        }

        private static (MidiPlaybackEngine Engine, RecordingSynth Synth, InteractiveMusicEngine Music) Make()
        {
            var synth = new RecordingSynth();
            var engine = new MidiPlaybackEngine(synth, Sr);
            var music = new InteractiveMusicEngine();
            music.Attach(engine);
            return (engine, synth, music);
        }

        private static List<InteractiveMusicEvent> Drain(InteractiveMusicEngine m)
        {
            var list = new List<InteractiveMusicEvent>();
            while (m.Events.TryDequeue(out var e)) list.Add(e);
            return list;
        }

        private static int PitchAt(RecordingSynth s, long frame, int channel = 0) =>
            s.NoteOns.Where(n => n.Frame == frame && n.Message.Channel == channel).Select(n => (int)n.Message.Data1).DefaultIfEmpty(-1).First();

        // ---- Marker syntax ----------------------------------------------------------------------

        [Fact]
        public void MarkerScript_ParsesAllTokens()
        {
            int Parts(string n) => n == "strings" ? 0b110 : -1;
            var s = MarkerScript.Parse("B1 decision:exit hook:combat=2 keep jump:battle enable:strings disable:3,4 volume:0-1=50%/2bar transpose:all=+2 program:5=48 sethook:x=1 tempo:1.5 notify:hello cue:Town goto:Market", Parts);
            Assert.Empty(s.Errors);
            Assert.Equal("B1", s.Label);
            Assert.True(s.IsDecisionPoint);
            Assert.Equal("exit", s.DecisionGroup);
            Assert.Equal("combat", s.HookName);
            Assert.Equal(2, s.HookValue);
            Assert.True(s.KeepHook);
            var a = s.Actions;
            Assert.Equal(new[]
            {
                MusicActionType.Jump, MusicActionType.EnableParts, MusicActionType.DisableParts, MusicActionType.PartVolume,
                MusicActionType.PartTranspose, MusicActionType.PartProgram, MusicActionType.SetHook, MusicActionType.TempoScale,
                MusicActionType.Notify, MusicActionType.PlayCue, MusicActionType.RequestCue,
            }, a.Select(x => x.Type).ToArray());
            Assert.Equal("battle", a[0].Target);
            Assert.Equal(0b110, a[1].Parts);
            Assert.Equal((1 << 3) | (1 << 4), a[2].Parts);
            Assert.Equal(0b11, a[3].Parts);
            Assert.Equal(0.5f, a[3].Amount);
            Assert.Equal(2.0, a[3].Duration);
            Assert.Equal(MusicTimeUnit.Bars, a[3].DurationUnit);
            Assert.Equal(0xFFFF & ~(1 << 9), a[4].Parts); // "all" leaves the drums alone for transpose
            Assert.Equal(2, a[4].Value);
            Assert.Equal(48, a[5].Value);
            Assert.Equal(1.5f, a[7].Amount);
            Assert.Equal("hello", a[8].Target);
        }

        [Fact]
        public void MarkerScript_PlainNamesAreLabels_AndErrorsAreReported()
        {
            var plain = MarkerScript.Parse("Verse");
            Assert.Equal("Verse", plain.Label);
            Assert.False(plain.IsInteractive);
            Assert.True(MarkerScript.Parse("loopStart").IsLoopMarker);
            Assert.True(MarkerScript.Parse("dp").IsDecisionPoint);
            Assert.Equal(MarkerScript.AnyValue, MarkerScript.Parse("hook:x jump:a").HookValue);

            var bad = MarkerScript.Parse("A frobnicate:3 volume:2=5 enable:nobody keep");
            Assert.Equal(4, bad.Errors.Count);
        }

        [Fact]
        public void Cue_ExtraMarkersAreMergedIntoTheSequence()
        {
            var seq = Song(4, 60, (1, "A decision"));
            var cue = new InteractiveCue("x", seq, null, new[] { CueMarker.AtBar(seq, 2, 0, "B decision:g"), CueMarker.AtBar(seq, 3, 2, "C") });
            Assert.Equal(3, cue.Markers.Count);
            Assert.Equal(new long[] { 1920, 3840 }, cue.DecisionPoints.ToArray());
            Assert.Equal(3 * 1920 + 2 * 480, cue.FindLabel("C"));
            Assert.Equal(1920, cue.NextDecisionTick(0));
            Assert.Equal(3840, cue.NextDecisionTick(1920, "g"));
            Assert.Equal(seq.NoteCount, cue.Sequence.NoteCount);
        }

        // ---- Hooks ------------------------------------------------------------------------------

        [Theory]
        [InlineData(64)]
        [InlineData(333)]
        [InlineData(4096)]
        public void ArmedJumpHook_FiresAtExactFrame(int block)
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(8, 40, (2, "h hook:combat jump:target"), (6, "target")), music.Hooks));
            music.Play("A");
            music.SetHook("combat", 1);
            Run(engine, 3 * Bar, block);

            // Beat 8 (bar 2) would play pitch 48; the jump plays beat 24's pitch 64 at that frame instead.
            Assert.Equal(64, PitchAt(synth, 2 * Bar));
            Assert.DoesNotContain(synth.NoteOns, n => n.Message.Data1 == 48);
            Assert.Equal(65, PitchAt(synth, 2 * Bar + Beat));
            Assert.Equal(0, music.GetHook("combat")); // consumed
            Assert.Contains(Drain(music), e => e.Type == InteractiveMusicEventType.HookFired && e.Text == "combat");
        }

        [Fact]
        public void UnarmedHook_DoesNotFire()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(8, 40, (2, "h hook:combat jump:target"), (6, "target")), music.Hooks));
            music.Play("A");
            Run(engine, 3 * Bar, 512);
            Assert.Equal(48, PitchAt(synth, 2 * Bar));
            Assert.DoesNotContain(Drain(music), e => e.Type == InteractiveMusicEventType.HookFired);
        }

        [Fact]
        public void HookValueCondition_AndKeep()
        {
            var (engine, synth, music) = Make();
            // Two-bar loop; the marker at bar 1 transposes part 0 while hook mood == 2 (kept armed).
            music.AddCue(new InteractiveCue("A", Song(2, 40, (1, "m hook:mood=2 keep transpose:0=12")), music.Hooks));
            music.Play("A");
            music.SetHook("mood", 1);
            Run(engine, 2 * Bar, 512);
            Assert.Equal(44, PitchAt(synth, Bar)); // mood == 1: no match
            music.SetHook("mood", 2);
            Run(engine, 2 * Bar, 512);            // second loop pass
            Assert.Equal(44 + 12, PitchAt(synth, 3 * Bar));
            Assert.Equal(2, music.GetHook("mood"));  // kept
        }

        [Fact]
        public void ConsumedHook_FiresOnlyOnce()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(2, 40, (1, "m hook:up transpose:0=+1")), music.Hooks));
            music.Play("A");
            music.SetHook("up", 1);
            Run(engine, 4 * Bar, 512);
            var fired = Drain(music).Count(e => e.Type == InteractiveMusicEventType.HookFired);
            Assert.Equal(1, fired);
            Assert.Equal(1, music.GetPartTranspose(0));
        }

        // ---- Transitions ------------------------------------------------------------------------

        private static InteractiveMusicEngine TwoCues(InteractiveMusicEngine music, TransitionTable table, bool bridge = false)
        {
            music.Transitions = table;
            music.AddCue(new InteractiveCue("A", Song(8, 40, (2, "a2 decision"), (4, "a4 decision"), (6, "a6 decision:exit")), music.Hooks));
            music.AddCue(new InteractiveCue("B", Song(8, 90, 1, (0, "b0"), (4, "b4 decision")), music.Hooks));
            if (bridge) music.AddCue(new InteractiveCue("AB", Song(1, 20, 2), music.Hooks) { IsBridge = true });
            music.RebuildTransitions();
            return music;
        }

        [Fact]
        public void Transition_LandsOnNextDecisionPoint()
        {
            var (engine, synth, music) = Make();
            TwoCues(music, new TransitionTable().Add("A", "B", MusicTiming.NextDecisionPoint));
            music.Play("A");
            Run(engine, Bar / 2 + 123, 512);
            music.RequestCue("B");
            Run(engine, 3 * Bar, 512);

            Assert.Equal(-1, PitchAt(synth, 2 * Bar)); // A's bar 2 never plays
            Assert.Equal(90, PitchAt(synth, 2 * Bar, 1)); // B starts at the decision point
            Assert.Equal(47, PitchAt(synth, 2 * Bar - Beat));
            Assert.Equal("B", music.CurrentCue.Name);
            var ev = Drain(music);
            var sched = ev.First(e => e.Type == InteractiveMusicEventType.TransitionScheduled);
            Assert.Equal(1920 * 2, sched.AtTick);
            Assert.Contains(ev, e => e.Type == InteractiveMusicEventType.CueChanged && e.CueId == 1 && e.TargetCueId == 0);
        }

        [Fact]
        public void Transition_RespectsDecisionGroup_AndNextBar()
        {
            var (engine, synth, music) = Make();
            var table = new TransitionTable().Add(new TransitionRule("A", "B", MusicTiming.NextDecisionPoint) { DecisionGroup = "exit" });
            TwoCues(music, table);
            music.Play("A");
            Run(engine, 100, 512);
            music.RequestCue("B");
            Run(engine, 7 * Bar, 512);
            Assert.Equal(90, PitchAt(synth, 6 * Bar, 1)); // only "a6 decision:exit" qualifies

            var (engine2, synth2, music2) = Make();
            TwoCues(music2, new TransitionTable().Add("*", "B", MusicTiming.NextBar));
            music2.Play("A");
            Run(engine2, Bar + 5000, 512);
            music2.RequestCue("B");
            Run(engine2, 2 * Bar, 512);
            Assert.Equal(90, PitchAt(synth2, 2 * Bar, 1));
        }

        [Fact]
        public void Transition_WrapsToFirstDecisionPointAfterLoop()
        {
            var (engine, synth, music) = Make();
            TwoCues(music, new TransitionTable().Add("A", "B", MusicTiming.NextDecisionPoint));
            music.Play("A");
            Run(engine, 7 * Bar, 512); // past the last decision point (bar 6)
            music.RequestCue("B");
            Run(engine, 4 * Bar, 512);
            // Loops at bar 8 (frame 8 bars), then switches at bar 2 of the next pass.
            Assert.Equal(90, PitchAt(synth, 10 * Bar, 1));
        }

        [Fact]
        public void Bridge_PlaysBetweenCues()
        {
            var (engine, synth, music) = Make();
            TwoCues(music, new TransitionTable().Add("A", "B", MusicTiming.NextDecisionPoint, bridge: "AB", entryMarker: "b4"), bridge: true);
            music.Play("A");
            Run(engine, 1000, 512);
            music.RequestCue("B");
            Run(engine, 2 * Bar - 1000 + 10, 512);
            Assert.True(music.IsInBridge);
            Assert.Equal("AB", music.CurrentCue.Name);
            Run(engine, 2 * Bar, 512);

            Assert.Equal(20, PitchAt(synth, 2 * Bar, 2));            // bridge at the decision point
            Assert.Equal(23, PitchAt(synth, 2 * Bar + 3 * Beat, 2));
            Assert.Equal(90 + 16, PitchAt(synth, 3 * Bar, 1));       // then B at its entry marker b4 (beat 16)
            Assert.False(music.IsInBridge);
            Assert.Equal("B", music.CurrentCue.Name);
            var ev = Drain(music);
            Assert.Contains(ev, e => e.Type == InteractiveMusicEventType.BridgeStarted && e.TargetCueId == 1);
        }

        [Fact]
        public void Transition_EndOfCue_AndImmediate_AndCancel()
        {
            var (engine, synth, music) = Make();
            TwoCues(music, new TransitionTable().Add("A", "B", MusicTiming.EndOfCue));
            music.Play("A");
            Run(engine, Bar, 512);
            music.RequestCue("B");
            Run(engine, 8 * Bar, 512);
            Assert.Equal(90, PitchAt(synth, 8 * Bar, 1));

            var (e2, s2, m2) = Make();
            TwoCues(m2, new TransitionTable());
            m2.Play("A");
            Run(e2, Bar + 7, 512);
            m2.RequestCue("B", MusicTiming.Immediate);
            Run(e2, 1024, 512);
            Assert.Equal(Bar + 7, s2.NoteOns.First(n => n.Message.Channel == 1).Frame); // at the start of the next block
            Assert.Equal("B", m2.CurrentCue.Name);

            var (e3, s3, m3) = Make();
            TwoCues(m3, new TransitionTable().Add("A", "B", MusicTiming.NextDecisionPoint));
            m3.Play("A");
            Run(e3, 1000, 512);
            m3.RequestCue("B");
            Run(e3, 1000, 512);
            Assert.Equal("B", m3.PendingCue?.Name);
            m3.RequestCue("A"); // asking for the playing cue cancels
            Run(e3, 3 * Bar, 512);
            Assert.DoesNotContain(s3.NoteOns, n => n.Message.Channel == 1);
            Assert.Null(m3.PendingCue);
        }

        [Fact]
        public void KeepPosition_MapsIntoDestination()
        {
            var (engine, synth, music) = Make();
            TwoCues(music, new TransitionTable().Add(new TransitionRule("A", "B", MusicTiming.NextBar) { Mapping = PositionMapping.KeepPosition }));
            music.Play("A");
            Run(engine, 2 * Bar + 100, 512);
            music.RequestCue("B");
            Run(engine, 2 * Bar, 512);
            Assert.Equal(90 + 12, PitchAt(synth, 3 * Bar, 1)); // B continues at bar 3 (beat 12)
        }

        [Fact]
        public void MarkerGotoAtDecisionPoint_TransitionsRightThere()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(8, 40, (3, "x decision hook:leave goto:B")), music.Hooks));
            music.AddCue(new InteractiveCue("B", Song(8, 90, 1), music.Hooks));
            music.Play("A");
            music.SetHook("leave", 1);
            Run(engine, 4 * Bar, 256);
            Assert.Equal(90, PitchAt(synth, 3 * Bar, 1));
            Assert.Equal(-1, PitchAt(synth, 3 * Bar, 0));
        }

        // ---- Parts ------------------------------------------------------------------------------

        [Fact]
        public void PartEnable_SuppressesAndRestoresNotes()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(8, 40), music.Hooks));
            music.Play("A");
            Run(engine, Bar + 100, 512);
            music.SetPartEnabled(0, false);
            Run(engine, Bar, 512);
            Assert.False(music.IsPartEnabled(0));
            Assert.Equal(-1, PitchAt(synth, 2 * Bar));
            Assert.Contains(synth.CCs(MidiController.AllNotesOff, 0), m => m.Frame <= Bar + 1024);
            music.SetPartEnabled(0, true);
            Run(engine, Bar, 512);
            Assert.Equal(52, PitchAt(synth, 3 * Bar));
        }

        [Fact]
        public void PartTranspose_ShiftsNotes_WithoutStuckNotes()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(4, 40), music.Hooks));
            music.Play("A");
            Run(engine, Beat / 4, 512); // first note sounding
            music.SetPartTranspose(0, 5);
            Run(engine, 2 * Bar, 512);
            Assert.Equal(40, PitchAt(synth, 0));
            Assert.Equal(46, PitchAt(synth, Beat));
            // Every note-on has a matching note-off with the same (sent) pitch.
            var on = synth.NoteOns.GroupBy(n => n.Message.Data1).ToDictionary(g => g.Key, g => g.Count());
            var off = synth.NoteOffs.GroupBy(n => n.Message.Data1).ToDictionary(g => g.Key, g => g.Count());
            foreach (var kv in off) Assert.True(on.ContainsKey(kv.Key), "note-off without note-on " + kv.Key);
            var open = on.Sum(kv => kv.Value - (off.TryGetValue(kv.Key, out var c) ? c : 0));
            Assert.InRange(open, 0, 1); // at most the note sounding at the end of the render
            Assert.Equal(40, synth.NoteOffs.First().Message.Data1); // the note started before the change ends at its own pitch
        }

        [Fact]
        public void PartProgram_OverridesSongProgram_AndSurvivesJumps()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(2, 40), music.Hooks));
            music.Play("A");
            Run(engine, 100, 64);
            music.SetPartProgram(0, 48);
            Run(engine, 3 * Bar, 512); // loops twice: chase re-sends program 0, the override follows
            var last = synth.Messages.Last(m => m.Message.Command == MidiCommand.ProgramChange && m.Message.Channel == 0);
            Assert.Equal(48, last.Message.Data1);
            music.SetPartProgram(0, -1);
            Run(engine, 512, 512);
            Assert.Equal(0, synth.Messages.Last(m => m.Message.Command == MidiCommand.ProgramChange && m.Message.Channel == 0).Message.Data1);
        }

        [Fact]
        public void PartVolume_FadesChannel()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(4, 40), music.Hooks));
            music.Play("A");
            music.SetPartVolume(0, 0f, 2, MusicTimeUnit.Beats);
            Run(engine, Beat, 512);
            Assert.InRange(engine.GetChannelVolume(0), 0.4f, 0.6f);
            Run(engine, Beat + 1024, 512);
            Assert.Equal(0f, engine.GetChannelVolume(0));
        }

        // ---- Command queue ----------------------------------------------------------------------

        [Fact]
        public void Command_OnMarker_StartsCueAtThatMarker()
        {
            var (engine, synth, music) = Make();
            TwoCues(music, new TransitionTable());
            music.Play("A");
            music.Enqueue(new MusicCommand("toB", MusicCommandCondition.Marker, "a4", MusicAction.PlayCue("B")));
            Run(engine, 5 * Bar, 512);
            Assert.Equal(90, PitchAt(synth, 4 * Bar, 1));
            Assert.Contains(Drain(music), e => e.Type == InteractiveMusicEventType.CommandExecuted && e.Text == "toB");
        }

        [Fact]
        public void Command_NextBar_FadesPart_AndParsedScriptsWork()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("A", Song(8, 40), music.Hooks));
            music.Play("A");
            Run(engine, 1000, 512);
            var cmd = MusicCommand.Parse("mute", MusicCommandCondition.NextBar, null, "volume:0=0 notify:done", null, out var err);
            Assert.Null(err);
            music.Enqueue(cmd);
            Run(engine, Bar - 1000 - 1, 1);
            Assert.Equal(1f, engine.GetChannelVolume(0));
            Run(engine, 2, 1);
            Assert.Equal(0f, engine.GetChannelVolume(0));
            Assert.Contains(Drain(music), e => e.Type == InteractiveMusicEventType.Notify && e.Text == "done");
        }

        [Fact]
        public void NonLoopingCue_FollowsWithNextCue()
        {
            var (engine, synth, music) = Make();
            music.AddCue(new InteractiveCue("Intro", Song(1, 30), music.Hooks) { Loop = false, NextCue = "Main" });
            music.AddCue(new InteractiveCue("Main", Song(2, 90, 1), music.Hooks));
            music.Play("Intro");
            Run(engine, 2 * Bar, 512);
            Assert.Equal(90, PitchAt(synth, Bar, 1));
            Assert.Equal("Main", music.CurrentCue.Name);
        }

        // ---- Engine plumbing --------------------------------------------------------------------

        [Fact]
        public void Sequencer_SchedulingInsideOnTransition_IsRelativeToTheDestination()
        {
            // Regression test for the MidiSequencer fix: after a jump inside a callback, the "current event"
            // tick is the destination, so a NextBar jump scheduled from OnTransition lands one bar after it.
            var seq = Scale(32).BuildSequence();
            var synth = new RecordingSynth();
            var engine = new MidiPlaybackEngine(synth, Sr);
            var listener = new ChainListener();
            engine.Sequencer.Listener = listener;
            engine.Load(seq);
            engine.Play();
            engine.ScheduleJump(480 * 2, 480 * 16); // at beat 2 jump to beat 16
            Run(engine, 6 * Beat + 512, 512);
            // From beat 16 the listener asks for "next bar" → tick 480*20 → jump to 480*8.
            Assert.Equal(60 + 16, synth.NoteOns.Single(n => n.Frame == 2L * Beat).Message.Data1);
            Assert.Equal(60 + 8, synth.NoteOns.Single(n => n.Frame == 6L * Beat).Message.Data1);
        }

        private sealed class ChainListener : SequencerListener
        {
            private bool _done;

            public override void OnTransition(MidiSequencer s, SequencerEventType kind, long fromTick, long toTick)
            {
                if (_done || kind != SequencerEventType.Jumped) return;
                _done = true;
                s.ScheduleJump(TransitionTiming.NextBar, 480 * 8);
            }
        }

        [Fact]
        public void Rendering_WithHooksAndTransitions_DoesNotAllocate()
        {
            var (engine, synth, music) = Make();
            synth.Messages.Capacity = 100000;
            TwoCues(music, new TransitionTable().Add("A", "B", MusicTiming.NextDecisionPoint).Add("B", "A", MusicTiming.NextDecisionPoint), bridge: true);
            music.AddCue(new InteractiveCue("C", Song(4, 40, (1, "c1 hook:h jump:c3 transpose:0=2"), (3, "c3 decision")), music.Hooks));
            music.Play("C");
            var buf = new float[512];
            for (var i = 0; i < 200; i++) engine.Render(buf, buf);
            music.SetHook("h", 1);
            music.RequestCue("A");
            while (music.Events.TryDequeue(out _)) { }
            for (var i = 0; i < 4; i++) engine.Render(buf, buf); // let the commands execute (they carry delegates)
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 2000; i++) engine.Render(buf, buf);
            var after = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0, after - before);
        }
    }
}
