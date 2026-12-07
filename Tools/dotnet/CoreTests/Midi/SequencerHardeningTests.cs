using System.Collections.Generic;
using System.Linq;
using StefanWebb.Cadence.Midi;
using Xunit;
using static StefanWebb.Cadence.Tests.Midi.MidiTestUtil;

namespace StefanWebb.Cadence.Tests.Midi
{
    /// <summary>Regression tests for issues found while documenting the sequencer / engine API.</summary>
    public class SequencerHardeningTests
    {
        private static (MidiPlaybackEngine Engine, RecordingSynth Synth) Make(MidiSequence seq)
        {
            var synth = new RecordingSynth();
            var engine = new MidiPlaybackEngine(synth, 48000);
            engine.Load(seq);
            engine.Play();
            return (engine, synth);
        }

        // ---- Seek backwards resets controllers first set later -----------------------------------

        [Fact]
        public void SeekBackwards_ResetsControllersTheSongOnlySetsLater()
        {
            var b = new MidiBuilder(480);
            var t = b.Track("t", 3);
            t.Note(0, 1, 60).Volume(0, 90);
            t.CC(2, MidiController.ModulationWheel, 100).Program(30, 2).PitchBend(2, 12000).PitchBendRange(2, 12);
            t.CC(2, MidiController.Expression, 50).Note(3, 1, 62);
            b.LengthBeats(6);
            var (engine, synth) = Make(b.BuildSequence());
            Run(engine, 4 * Beat, 256); // past beat 2: everything is set
            synth.Clear();

            engine.Seek(240); // half a beat in: only CC7 = 90 is set there
            Run(engine, 128, 128);
            var msgs = synth.Messages.Select(m => m.Message).ToList();
            Assert.Contains(MidiMessage.ControlChange(3, MidiController.ModulationWheel, 0), msgs);
            Assert.Contains(MidiMessage.ControlChange(3, MidiController.Expression, 127), msgs);
            Assert.Contains(MidiMessage.ProgramChange(3, 0), msgs);
            Assert.Contains(MidiMessage.PitchBend(3, 8192), msgs);
            Assert.Contains(MidiMessage.ControlChange(3, MidiController.DataEntryMsb, 2), msgs); // bend range back to 2
            // Volume is set before the target and was not changed since: not re-sent.
            Assert.DoesNotContain(msgs, m => m.Command == MidiCommand.ControlChange && m.Data1 == MidiController.Volume);
            // Controllers the song never touches are left alone (no needless messages).
            Assert.DoesNotContain(msgs, m => m.Command == MidiCommand.ControlChange && m.Data1 == MidiController.ReverbSend);
            Assert.DoesNotContain(msgs, m => m.Command == MidiCommand.ControlChange && m.Data1 == MidiController.Pan);
            // Other channels are untouched.
            Assert.All(msgs, m => Assert.Equal(3, m.Channel));
        }

        [Fact]
        public void SeekForward_StillDoesNotResetControllersSetBeforeTheTarget()
        {
            var b = new MidiBuilder(480);
            b.Track("t", 0).CC(1, MidiController.ModulationWheel, 70).Note(0, 1, 60).Note(4, 1, 62);
            b.LengthBeats(6);
            var (engine, synth) = Make(b.BuildSequence());
            Run(engine, Beat / 4, 128);
            synth.Clear();
            engine.Seek(3 * 480);
            Run(engine, 128, 128);
            Assert.Equal(new[] { 70 }, synth.CCs(MidiController.ModulationWheel).Select(m => (int)m.Message.Data2).ToArray());
        }

        // ---- ScheduleJump parameter order and drop reporting -------------------------------------

        [Fact]
        public void Sequencer_ScheduleJump_UsesEngineParameterOrder()
        {
            var seq = Scale(12).BuildSequence();
            var synth = new RecordingSynth();
            var engine = new MidiPlaybackEngine(synth, 48000);
            engine.Load(seq);
            engine.Play();
            int id = 0;
            engine.Invoke(s => id = s.ScheduleJump(TransitionTiming.AtTick, 8 * 480, null, 2 * 480, true));
            Run(engine, 5 * Beat, 300);
            Assert.True(id > 0);
            Assert.Equal(new[] { 60, 61, 68, 69, 70 }, synth.NoteOns.Select(n => (int)n.Message.Data1).ToArray());
        }

        [Fact]
        public void Sequencer_ScheduleJump_AtTickWithoutTick_ReturnsMinusOne()
        {
            var seq = Scale(4).BuildSequence();
            var s = new MidiSequencer(new RecordingSynth(), 48000);
            s.Load(seq);
            s.Play();
            Assert.Equal(-1, s.ScheduleJump(TransitionTiming.AtTick, 0));
            Assert.Equal(0, s.PendingTransitionCount);
        }

        [Fact]
        public void Engine_ScheduleJumpAndQueueSequence_ReturnMinusOne_WhenDropped()
        {
            var seq = Scale(4).BuildSequence();
            var engine = new MidiPlaybackEngine(new RecordingSynth(), 48000);
            Assert.Equal(-1, engine.ScheduleJump(TransitionTiming.AtTick, 0));       // AtTick needs a tick
            Assert.Equal(-1, engine.QueueSequence(seq, TransitionTiming.AtTick));
            Assert.Equal(-1, engine.ScheduleJump(-5, 0));

            // Nobody renders: the command queue fills up and further requests are reported as dropped.
            var ids = new List<int>();
            for (var i = 0; i < 5000; i++) ids.Add(engine.ScheduleJump(i, 0));
            Assert.True(ids[0] > 0);
            Assert.Equal(-1, ids[ids.Count - 1]);
            Assert.Equal(-1, engine.QueueSequence(seq, TransitionTiming.NextBar));
            var firstDropped = ids.IndexOf(-1);
            Assert.True(firstDropped > 100);
            Assert.All(ids.Skip(firstDropped), id => Assert.Equal(-1, id));
        }
    }
}
