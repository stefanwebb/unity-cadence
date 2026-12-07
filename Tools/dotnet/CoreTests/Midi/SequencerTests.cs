using System;
using System.Collections.Generic;
using System.Linq;
using StefanWebb.Cadence.Midi;
using Xunit;
using static StefanWebb.Cadence.Tests.Midi.MidiTestUtil;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class SequencerTests
    {
        private const int Sr = 48000;

        private static (MidiPlaybackEngine Engine, RecordingSynth Synth) Make(MidiSequence seq, int sampleRate = Sr)
        {
            var synth = new RecordingSynth();
            var engine = new MidiPlaybackEngine(synth, sampleRate);
            engine.Load(seq);
            engine.Play();
            return (engine, synth);
        }

        private static List<SequencerEvent> Drain(MidiPlaybackEngine e)
        {
            var list = new List<SequencerEvent>();
            while (e.Events.TryDequeue(out var ev)) list.Add(ev);
            return list;
        }

        // ---- Timing ----------------------------------------------------------------------------

        public static IEnumerable<object[]> BlockPatterns => new[]
        {
            new object[] { new[] { 1 } },
            new object[] { new[] { 7 } },
            new object[] { new[] { 64 } },
            new object[] { new[] { 333 } },
            new object[] { new[] { 512 } },
            new object[] { new[] { 4096 } },
            new object[] { new[] { 100, 1, 2047, 17, 512, 3, 999 } },
        };

        [Theory]
        [MemberData(nameof(BlockPatterns))]
        public void NoteOns_ArriveAtExactFrame_RegardlessOfBlockSize(int[] blocks)
        {
            // Awkward tempos and an odd sample rate so frames are fractional.
            var b = new MidiBuilder(480).Tempo(0, 97.3).Tempo(3, 131).Tempo(5.5, 61.7).Tempo(9, 200);
            var t = b.Track("t", 0);
            var rng = new Random(1234);
            for (var i = 0; i < 60; i++) t.Note(i * 0.2 + rng.NextDouble() * 0.1, 0.13, 40 + i, 100);
            var seq = b.BuildSequence();
            const int rate = 44100;
            var (engine, synth) = Make(seq, rate);
            Run(engine, (long)(seq.DurationSeconds * rate) + rate, blocks);

            var expected = Enumerable.Range(0, seq.EventCount).Select(seq.GetEvent).Where(e => e.IsNoteOn)
                .Select(e => seq.TempoMap.TicksToFrame(e.Tick, rate)).ToArray();
            var actual = synth.NoteOns.Select(m => m.Frame).ToArray();
            Assert.Equal(expected, actual);

            var expectedOff = Enumerable.Range(0, seq.EventCount).Select(seq.GetEvent).Where(e => e.IsNoteOff)
                .Select(e => seq.TempoMap.TicksToFrame(e.Tick, rate)).ToArray();
            Assert.Equal(expectedOff, synth.NoteOffs.Select(m => m.Frame).ToArray());
        }

        [Fact]
        public void TempoScale_HalvesTimes()
        {
            var seq = Scale(8).BuildSequence();
            var (engine, synth) = Make(seq);
            engine.TempoScale = 2;
            Run(engine, 4 * Beat, 512);
            Assert.Equal(Enumerable.Range(0, 8).Select(i => (long)i * Beat / 2).ToArray(), synth.NoteOns.Select(n => n.Frame).ToArray());
        }

        [Fact]
        public void PlaysToEnd_ThenFinishes_WithEvents()
        {
            var b = Scale(4);
            b.Marker(1, "Verse").Lyric(2, "la");
            var (engine, synth) = Make(b.BuildSequence());
            Run(engine, 5 * Beat, 1000);
            Assert.Equal(SequencerState.Finished, engine.State);
            Assert.Equal(4, synth.NoteOns.Count);
            Assert.Equal(4, synth.NoteOffs.Count);
            var ev = Drain(engine);
            Assert.Equal(SequencerEventType.Started, ev[0].Type);
            Assert.Contains(ev, e => e.Type == SequencerEventType.Marker && e.Text == "Verse" && e.Tick == 480 && e.Frame == Beat);
            Assert.Contains(ev, e => e.Type == SequencerEventType.Lyric && e.Text == "la");
            Assert.Equal(4, ev.Count(e => e.Type == SequencerEventType.Beat));
            Assert.Single(ev, e => e.Type == SequencerEventType.Bar);
            var beats = ev.Where(e => e.Type == SequencerEventType.Beat).ToList();
            Assert.Equal(new[] { 0, 1, 2, 3 }, beats.Select(e => e.Beat).ToArray());
            Assert.Equal(new long[] { 0, Beat, 2 * Beat, 3 * Beat }, beats.Select(e => e.Frame).ToArray());
            Assert.Equal(SequencerEventType.Finished, ev.Last().Type);
        }

        // ---- Looping ---------------------------------------------------------------------------

        [Fact]
        public void LoopMarkers_JumpBackSampleAccurately()
        {
            var b = Scale(12);
            b.LoopStart(4).LoopEnd(8);
            var seq = b.BuildSequence();
            var (engine, synth) = Make(seq);
            engine.SetLoop(true);
            Run(engine, 20 * Beat, 777);
            var ons = synth.NoteOns;
            // Beats 0..7, then the loop region 4..7 repeats: note at beat 8 (pitch 68) never plays.
            Assert.DoesNotContain(ons, n => n.Message.Data1 == 68);
            Assert.Equal(20, ons.Count);
            for (var i = 0; i < ons.Count; i++)
            {
                Assert.Equal((long)i * Beat, ons[i].Frame);
                var expectedPitch = i < 8 ? 60 + i : 64 + (i - 8) % 4;
                Assert.Equal(expectedPitch, ons[i].Message.Data1);
            }
            var loops = Drain(engine).Where(e => e.Type == SequencerEventType.Looped).ToList();
            Assert.Equal(3, loops.Count);
            Assert.All(loops, l => { Assert.Equal(4 * 480, l.Tick); Assert.Equal(8 * 480, l.FromTick); });
            Assert.Equal(new long[] { 8 * Beat, 12 * Beat, 16 * Beat }, loops.Select(l => l.Frame).ToArray());
            // The note that ends exactly at the loop end got its note-off; nothing is left hanging.
            Assert.Equal(synth.NoteOns.Count(n => n.Frame < 19 * Beat), synth.NoteOffs.Count(n => n.Frame < 19 * Beat + Beat / 2));
        }

        [Fact]
        public void LoopCount_PlaysOnAfterLastLoop()
        {
            var b = Scale(8);
            b.Loop(2, 4);
            var (engine, synth) = Make(b.BuildSequence());
            engine.SetLoop(true, 2);
            Run(engine, 14 * Beat, 512);
            Assert.Equal(new[] { 60, 61, 62, 63, 62, 63, 62, 63, 64, 65, 66, 67 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(SequencerState.Finished, engine.State);
        }

        [Fact]
        public void WholeSongLoop_AndCc111Loop()
        {
            var (engine, synth) = Make(Scale(4).BuildSequence());
            engine.SetLoop(true);
            Run(engine, 10 * Beat, 512);
            Assert.Equal(new[] { 60, 61, 62, 63, 60, 61, 62, 63, 60, 61 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());

            var b = Scale(6);
            b.Tracks[0].CC(2, 111, 0); // RPG Maker loop start
            var seq = b.BuildSequence();
            Assert.Equal(2 * 480, seq.LoopStartTick);
            (engine, synth) = Make(seq);
            engine.SetLoop(true);
            Run(engine, 12 * Beat, 512);
            Assert.Equal(new[] { 60, 61, 62, 63, 64, 65, 62, 63, 64, 65, 62, 63 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(6 * Beat, synth.NoteOns[6].Frame);
        }

        [Fact]
        public void ExplicitLoopRegion_OverridesSong()
        {
            var b = Scale(8);
            b.Loop(4, 8);
            var (engine, synth) = Make(b.BuildSequence());
            engine.SetLoop(true);
            engine.SetLoopRegion(1 * 480, 3 * 480);
            Run(engine, 7 * Beat, 512);
            Assert.Equal(new[] { 60, 61, 62, 61, 62, 61, 62 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
        }

        // ---- Seek and chase ---------------------------------------------------------------------

        [Fact]
        public void Seek_ChasesControllers_AndReleasesNotes()
        {
            var b = new MidiBuilder(480);
            var t = b.Track("t", 2);
            t.Program(10).Volume(0, 80).Bank(1, 3, 2).Program(20, 2).PitchBend(3, 10000).CC(3, 91, 99).PitchBendRange(1, 12).Sustain(3.5, true);
            t.Note(0, 8, 50).Note(5, 1, 55);
            b.LengthBeats(10);
            var (engine, synth) = Make(b.BuildSequence());
            Run(engine, Beat / 2, 128); // note 50 is now sounding
            Assert.Single(synth.NoteOns);
            synth.Clear();
            engine.SeekBar(1, 0); // beat 4
            Run(engine, 128, 128);

            var msgs = synth.Messages.Select(m => m.Message).ToList();
            Assert.Contains(MidiMessage.NoteOff(2, 50), msgs);
            Assert.Contains(MidiMessage.ControlChange(2, 0, 1), msgs);
            Assert.Contains(MidiMessage.ControlChange(2, 32, 3), msgs);
            Assert.Contains(MidiMessage.ProgramChange(2, 20), msgs);
            Assert.Contains(MidiMessage.PitchBend(2, 10000), msgs);
            Assert.Contains(MidiMessage.ControlChange(2, 91, 99), msgs);
            Assert.Contains(MidiMessage.ControlChange(2, 64, 127), msgs);
            Assert.Contains(MidiMessage.ControlChange(2, 6, 12), msgs); // bend range RPN re-sent
            // Bank select comes before the program change.
            Assert.True(msgs.IndexOf(MidiMessage.ControlChange(2, 0, 1)) < msgs.IndexOf(MidiMessage.ProgramChange(2, 20)));
            // Already-sent CC7=80 is not repeated (state unchanged).
            Assert.DoesNotContain(msgs, m => m.Command == MidiCommand.ControlChange && m.Data1 == 7);
            // The long note started before the seek is not re-triggered, and its note-off is swallowed.
            Run(engine, 6 * Beat, 128);
            Assert.DoesNotContain(synth.NoteOns, n => n.Message.Data1 == 50);
            Assert.Equal(1, synth.NoteOns.Count(n => n.Message.Data1 == 55));
            Assert.Equal(1, synth.Messages.Count(m => m.Message.IsNoteOff && m.Message.Data1 == 50));
        }

        [Fact]
        public void Seek_SendsUnsentSysEx_FirstThenControllers()
        {
            var b = new MidiBuilder(480);
            var t = b.Track("t", 0);
            t.SysEx(0, new byte[] { 0xF0, 0x41, 0x10, 0x16, 0x12, 0x00, 0x00, 0x00, 0x01, 0x7F, 0xF7 }).Program(7, 0.5).Note(4, 1, 60);
            var (engine, synth) = Make(b.BuildSequence());
            engine.Stop();
            engine.Seek(2 * 480);
            Run(engine, 64, 64);
            Assert.Single(synth.SysEx);
            Assert.Contains(synth.Messages, m => m.Message == MidiMessage.ProgramChange(0, 7));
            engine.Seek(3 * 480); // already sent: not repeated
            Run(engine, 64, 64);
            Assert.Single(synth.SysEx);
        }

        [Fact]
        public void PlayFromStart_ResetsControllersChangedByEarlierPlayback()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 1).Note(0, 1, 60).Volume(1, 30).Program(40, 1).PitchBend(1.5, 0);
            b.LengthBeats(2);
            var (engine, synth) = Make(b.BuildSequence());
            Run(engine, 3 * Beat, 512);
            Assert.Equal(SequencerState.Finished, engine.State);
            synth.Clear();
            engine.Play();
            Run(engine, 10, 10);
            var msgs = synth.Messages.Select(m => m.Message).ToList();
            Assert.Contains(MidiMessage.ControlChange(1, 7, 100), msgs);
            Assert.Contains(MidiMessage.ProgramChange(1, 0), msgs);
            Assert.Contains(MidiMessage.PitchBend(1, 8192), msgs);
            Assert.Contains(MidiMessage.NoteOn(1, 60, 100), msgs);
        }

        // ---- Jumps and swaps -------------------------------------------------------------------

        [Fact]
        public void ScheduledJump_AtTick_IsSampleAccurate()
        {
            var seq = Scale(12).BuildSequence();
            var (engine, synth) = Make(seq);
            var id = engine.ScheduleJump(2 * 480, 8 * 480);
            Run(engine, 5 * Beat, 300);
            Assert.Equal(new[] { 60, 61, 68, 69, 70 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(2L * Beat, synth.NoteOns[2].Frame);
            var j = Drain(engine).Single(e => e.Type == SequencerEventType.Jumped);
            Assert.Equal(8 * 480, j.Tick);
            Assert.Equal(2 * 480, j.FromTick);
            Assert.Equal(id, j.Data);
        }

        [Fact]
        public void ScheduledJump_NextBar_AndCancel()
        {
            var seq = Scale(16).BuildSequence();
            var (engine, synth) = Make(seq);
            Run(engine, Beat / 2, 100);
            engine.ScheduleJump(TransitionTiming.NextBar, 12 * 480); // at beat 4
            var cancelled = engine.ScheduleJump(5 * 480, 0);
            engine.CancelJump(cancelled);
            Run(engine, 6 * Beat, 100);
            Assert.Equal(new[] { 60, 61, 62, 63, 72, 73, 74 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(4L * Beat, synth.NoteOns[4].Frame);
        }

        private sealed class MarkerJumper : SequencerListener
        {
            public readonly List<(long Tick, int Bar, int Beat)> Beats = new List<(long, int, int)>();
            public override void OnMetaEvent(MidiSequencer sequencer, in MidiEvent metaEvent, string text)
            {
                if (metaEvent.MetaType == MetaEventType.Marker && text == "A") sequencer.JumpToMarker("B");
            }
            public override void OnBeat(MidiSequencer sequencer, long tick, int bar, int beat) => Beats.Add((tick, bar, beat));
        }

        [Fact]
        public void ListenerJump_InsideMarkerCallback_HappensAtMarkerFrame()
        {
            var b = Scale(12);
            b.Marker(3, "A").Marker(9, "B");
            var (engine, synth) = Make(b.BuildSequence());
            var listener = new MarkerJumper();
            engine.Invoke(s => s.Listener = listener);
            Run(engine, 6 * Beat, 4096);
            Assert.Equal(new[] { 60, 61, 62, 69, 70, 71 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(3L * Beat, synth.NoteOns[3].Frame);
            // Beats 0-3 (the beat callback precedes the marker at beat 3), then beat 9 = bar 2 beat 1 at the same frame.
            Assert.Equal(new[] { 0, 1, 2, 3, 1, 2 }, listener.Beats.Take(6).Select(x => x.Beat).ToArray());
            Assert.Equal(9 * 480, listener.Beats[4].Tick);
            Assert.Equal(2, listener.Beats[4].Bar);
        }

        [Fact]
        public void QueueSequence_NextBar_SwapsSampleAccurately_AndChasesNewSong()
        {
            var a = Scale(16).BuildSequence();
            var bb = new MidiBuilder(480).Tempo(60);
            bb.Track("b", 0, 33).Volume(0, 70).Note(0, 1, 40).Note(1, 1, 41);
            bb.LengthBeats(2);
            var b = bb.BuildSequence();

            var (engine, synth) = Make(a);
            Run(engine, (long)(1.2 * Beat), 256);
            var id = engine.QueueSequence(b, TransitionTiming.NextBar);
            Run(engine, 8 * Beat, 256);
            var ons = synth.NoteOns;
            Assert.Equal(new[] { 60, 61, 62, 63, 40, 41 }, ons.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(4L * Beat, ons[4].Frame);
            Assert.Equal(4L * Beat + 48000, ons[5].Frame); // new song is at 60 BPM
            var ev = Drain(engine);
            var change = ev.Single(e => e.Type == SequencerEventType.SequenceChanged);
            Assert.Same(b, change.Sequence);
            Assert.Equal(id, change.Data);
            Assert.Equal(4 * 480, change.FromTick);
            Assert.Same(b, engine.CurrentSequence);
            Assert.Contains(synth.Messages, m => m.Message == MidiMessage.ProgramChange(0, 33) && m.Frame == 4L * Beat);
        }

        [Fact]
        public void QueueSequence_AtSongEnd_ChainsSongs()
        {
            var a = Scale(2).BuildSequence();
            var b = Scale(3).BuildSequence();
            var (engine, synth) = Make(a);
            engine.QueueSequence(b, TransitionTiming.SongEnd);
            Run(engine, 6 * Beat, 512);
            Assert.Equal(new[] { 60, 61, 60, 61, 62 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(2L * Beat, synth.NoteOns[2].Frame);
            Assert.Equal(SequencerState.Finished, engine.State);
        }

        [Fact]
        public void HeldNote_AcrossJump_IsReleased()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 0).Note(0, 8, 50).Note(6, 1, 52);
            var (engine, synth) = Make(b.BuildSequence());
            engine.ScheduleJump(2 * 480, 6 * 480);
            Run(engine, 4 * Beat, 512);
            var off = synth.NoteOffs.First(n => n.Message.Data1 == 50);
            Assert.Equal(2L * Beat, off.Frame);
        }

        // ---- Channels --------------------------------------------------------------------------

        [Fact]
        public void ChannelVolume_ComposesWithSongCC7()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 0).Volume(0, 100).Note(0, 1, 60).Volume(2, 64);
            b.LengthBeats(4);
            var (engine, synth) = Make(b.BuildSequence());
            engine.SetChannelVolume(0, 0.25f); // sqrt(0.25) = 0.5 -> CC7 halves
            Run(engine, Beat, 512);
            Assert.Equal(50, synth.CCs(7, 0).Last().Message.Data2);
            Run(engine, 2 * Beat, 512);
            Assert.Equal(32, synth.CCs(7, 0).Last().Message.Data2); // song's 64 scaled by 0.5
            engine.SetChannelVolume(0, 1f);
            Run(engine, 64, 64);
            Assert.Equal(64, synth.CCs(7, 0).Last().Message.Data2);
        }

        [Fact]
        public void ChannelFade_RampsCC7OverTime()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 3).Volume(0, 127).Note(0, 16, 60);
            var (engine, synth) = Make(b.BuildSequence());
            Run(engine, 64, 64);
            synth.Clear();
            engine.FadeChannel(3, 0f, 1.0);
            Run(engine, 2 * Sr, 500);
            var cc = synth.CCs(7, 3);
            Assert.True(cc.Count > 20);
            for (var i = 1; i < cc.Count; i++) Assert.True(cc[i].Message.Data2 <= cc[i - 1].Message.Data2);
            Assert.Equal(0, cc.Last().Message.Data2);
            Assert.InRange(cc.Last().Frame, Sr - 1000, Sr + 1000);
            // Half-way, gain 0.5 -> CC7 = 127 * sqrt(0.5) ≈ 90.
            var mid = cc.Last(c => c.Frame <= 64 + Sr / 2).Message.Data2;
            Assert.InRange(mid, 86, 94);
            Assert.Equal(0f, engine.GetChannelVolume(3));

            // Fade back in over 2 beats.
            synth.Clear();
            var start = synth.Frame;
            engine.FadeChannelBeats(3, 1f, 2);
            Run(engine, 2 * Beat + 1000, 500);
            Assert.Equal(127, synth.CCs(7, 3).Last().Message.Data2);
            Assert.InRange(synth.CCs(7, 3).Last().Frame - start, 2 * Beat - 600, 2 * Beat + 600);
        }

        [Fact]
        public void MuteAndSolo()
        {
            var b = new MidiBuilder(480);
            for (var c = 0; c < 3; c++) b.Track("t" + c, c).Note(0, 4, 60 + c);
            var (engine, synth) = Make(b.BuildSequence());
            engine.SetChannelMute(1, true);
            Run(engine, 64, 64);
            Assert.Equal(0, synth.CCs(7, 1).Last().Message.Data2);
            engine.SetChannelSolo(2, true);
            Run(engine, 64, 64);
            Assert.Equal(0, synth.CCs(7, 0).Last().Message.Data2);
            Assert.Empty(synth.CCs(7, 2));
            engine.SetChannelSolo(2, false);
            engine.SetChannelMute(1, false);
            Run(engine, 64, 64);
            Assert.Equal(100, synth.CCs(7, 0).Last().Message.Data2);
            Assert.Equal(100, synth.CCs(7, 1).Last().Message.Data2);
            Assert.Equal(3, synth.NoteOns.Count); // notes kept playing while muted
        }

        [Fact]
        public void Transpose_SkipsDrums_AndNoteOffsMatch()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 0).Note(0, 2, 60);
            b.DrumTrack().Note(0, 2, 36);
            var (engine, synth) = Make(b.BuildSequence());
            engine.Transpose = 5;
            Run(engine, Beat, 256);
            engine.Transpose = -3; // change while the notes are held
            Run(engine, 3 * Beat, 256);
            Assert.Contains(synth.NoteOns, n => n.Message == MidiMessage.NoteOn(0, 65, 100));
            Assert.Contains(synth.NoteOns, n => n.Message == MidiMessage.NoteOn(9, 36, 100));
            Assert.Contains(synth.NoteOffs, n => n.Message.Channel == 0 && n.Message.Data1 == 65);
            Assert.Contains(synth.NoteOffs, n => n.Message.Channel == 9 && n.Message.Data1 == 36);
        }

        // ---- Transport ------------------------------------------------------------------------

        [Fact]
        public void PauseResume_KeepsPosition_StopRewinds()
        {
            var seq = Scale(8).BuildSequence();
            var (engine, synth) = Make(seq);
            Run(engine, (long)(2.25 * Beat), 512);
            engine.Pause();
            Run(engine, 5 * Beat, 512);
            Assert.Equal(SequencerState.Paused, engine.State);
            Assert.Equal(3, synth.NoteOns.Count);
            engine.Play();
            Run(engine, Beat, 512);
            Assert.Equal(4, synth.NoteOns.Count);
            Assert.Equal((long)(2.25 * Beat) + 5 * Beat + (long)(0.75 * Beat), synth.NoteOns[3].Frame);
            engine.Stop();
            Run(engine, 64, 64);
            Assert.Equal(SequencerState.Stopped, engine.State);
            Assert.Equal(0, engine.PositionTicks);
            Assert.Equal(synth.NoteOns.Count, synth.NoteOffs.Count);
        }

        [Fact]
        public void Router_FansOutChannels_AndRemapsPrograms()
        {
            var a = new RecordingSynth();
            var bSynth = new RecordingSynth();
            var router = new MidiRouter(a);
            router.RouteChannels(1, 2, bSynth, channelOffset: 4);
            router.AddRoute(0, bSynth, 15);
            router.RemapProgram(0, 5, 99);
            Assert.Equal(2, router.Synthesizers.Count);
            var song = new MidiBuilder(480);
            song.Track("0", 0, 5).Note(0, 1, 60);
            song.Track("1", 1).Note(0, 1, 61);
            var engine = new MidiPlaybackEngine(router, Sr);
            Assert.Equal(Sr, a.SampleRate);
            Assert.Equal(Sr, bSynth.SampleRate);
            engine.Load(song.BuildSequence());
            engine.Play();
            Run(engine, Beat, 512);
            Assert.Contains(a.Messages, m => m.Message == MidiMessage.ProgramChange(0, 99));
            Assert.Contains(a.Messages, m => m.Message == MidiMessage.NoteOn(0, 60, 100));
            Assert.DoesNotContain(a.Messages, m => m.Message.Channel == 1 && m.Message.IsNoteOn);
            Assert.Contains(bSynth.Messages, m => m.Message == MidiMessage.NoteOn(5, 61, 100));
            Assert.Contains(bSynth.Messages, m => m.Message == MidiMessage.NoteOn(15, 60, 100));
            Assert.Equal(a.Frame, bSynth.Frame); // both rendered
        }

        [Fact]
        public void ActivityMonitor_TracksNotesAndPrograms()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 4, 19).Note(0, 2, 64, 127);
            var (engine, _) = Make(b.BuildSequence());
            Run(engine, Beat, 512);
            Assert.True(engine.Activity.IsNoteOn(4, 64));
            Assert.Equal(1, engine.Activity.GetNoteCount(4));
            Assert.Equal(19, engine.Activity.GetProgram(4));
            Assert.True(engine.Activity.GetLevel(4) > 0.05f);
            var snap = new MidiActivitySnapshot();
            engine.Activity.CopyTo(snap);
            Assert.True(snap.IsNoteOn(4, 64));
            Run(engine, 2 * Beat, 512);
            Assert.False(engine.Activity.IsNoteOn(4, 64));
        }

        [Fact]
        public void PublishedPosition_FollowsPlayback()
        {
            var seq = Scale(16).BuildSequence();
            var (engine, _) = Make(seq);
            Run(engine, 6 * Beat, 480);
            Assert.Equal(6 * 480, engine.PositionTicks);
            Assert.Equal(3.0, engine.PositionSeconds, 6);
            Assert.Equal(new MusicalPosition(1, 2, 0), engine.MusicalPosition);
            Assert.Equal(8.0, engine.DurationSeconds, 6);
        }
    }
}
