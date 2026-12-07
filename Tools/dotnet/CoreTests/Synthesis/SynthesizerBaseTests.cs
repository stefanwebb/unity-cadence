using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using Xunit;

namespace StefanWebb.Cadence.Tests.Synthesis
{
    public class SynthesizerBaseTests
    {
        [Fact]
        public void SineSynth_PlaysA440_AtCorrectPitch()
        {
            var s = new SineSynthesizer();
            s.Initialize(48000);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (l, r) = TestUtil.Render(s, 0.5);
            Assert.True(TestUtil.AllFinite(l));
            Assert.InRange(TestUtil.EstimatePitch(l, 48000, 4800, 4800), 435, 445);
            TestUtil.SaveWav("sine-a440", l, r, 48000);
        }

        [Fact]
        public void SustainPedal_DefersNoteOff()
        {
            var s = new SineSynthesizer();
            s.Initialize(48000);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Sustain, 127));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 60));
            TestUtil.Render(s, 0.5);
            Assert.Equal(1, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Sustain, 0));
            TestUtil.Render(s, 0.5);
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void Rpn_SetsPitchBendRange_AndBendShiftsPitch()
        {
            var s = new SineSynthesizer();
            s.Initialize(48000);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.RpnMsb, 0));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.RpnLsb, 0));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.DataEntryMsb, 12));
            Assert.Equal(12f, s.Channels[0].PitchBendRange);
            s.ProcessMidiMessage(MidiMessage.PitchBend(0, 16383));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100)); // A3 bent up ~an octave -> ~440
            var (l, _) = TestUtil.Render(s, 0.3);
            Assert.InRange(TestUtil.EstimatePitch(l, 48000, 4800, 4800), 430, 445);
        }
    }
}
