using System;
using System.Linq;
using StefanWebb.Cadence.Midi;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class MidiBuilderTests
    {
        [Fact]
        public void NoteNames_Parse()
        {
            Assert.Equal(60, NoteName.Parse("C4"));
            Assert.Equal(54, NoteName.Parse("F#3"));
            Assert.Equal(46, NoteName.Parse("Bb2"));
            Assert.Equal(0, NoteName.Parse("C-1"));
            Assert.Equal(127, NoteName.Parse("G9"));
            Assert.Equal(69, NoteName.Parse("a4"));
            Assert.Equal(62, NoteName.Parse("C##4"));
            Assert.Equal(61, NoteName.Parse("61"));
            Assert.False(NoteName.TryParse("H2", out _));
            Assert.False(NoteName.TryParse("C", out _));
            Assert.False(NoteName.TryParse("G#9", out _));
            Assert.Equal("C#", NoteName.PitchClass(61));
        }

        [Fact]
        public void ScalesAndChords()
        {
            Assert.Equal(new[] { 60, 64, 67 }, Chord.Major("C4"));
            Assert.Equal(new[] { 57, 60, 64 }, Chord.Minor("A3"));
            Assert.Equal(new[] { 67, 71, 74, 77 }, Chord.Dominant7("G4"));
            Assert.Equal(new[] { 64, 67, 72 }, Chord.Build(60, ChordQuality.Major, 1));
            Assert.Equal(new[] { 69, 72, 76, 79 }, Chord.Parse("Am7"));
            Assert.Equal(new[] { 66, 70, 73, 77 }, Chord.Parse("F#maj7"));
            Assert.Equal(new[] { 70, 74, 77 }, Chord.Parse("Bb"));
            Assert.Equal(new[] { 52, 60, 64, 67 }, Chord.Parse("C/E"));
            Assert.Equal(new[] { 62, 67, 69 }, Chord.Parse("Dsus4"));
            Assert.Throws<FormatException>(() => Chord.Parse("Cxyz"));

            Assert.Equal(72, Scale.Degree(60, Scale.Major, 7));
            Assert.Equal(59, Scale.Degree(60, Scale.Major, -1));
            Assert.Equal(new[] { 57, 59, 60, 62, 64, 65, 67, 69 }, Scale.Notes(57, Scale.Minor));
            Assert.Equal(new[] { 67, 71, 74 }, Scale.DiatonicChord(60, Scale.Major, 4));
            Assert.Equal(62, Scale.Quantize(63, 60, Scale.Major)); // ties go down
            Assert.Equal(65, Scale.Quantize(66, 60, Scale.Major));
            Assert.Equal(71, Scale.Quantize(71, 60, Scale.Major));
        }

        [Fact]
        public void GeneralMidiTables_AreComplete()
        {
            Assert.Equal(128, GeneralMidi.ProgramNames.Count);
            Assert.Equal(16, GeneralMidi.FamilyNames.Count);
            Assert.Equal("Acoustic Grand Piano", GeneralMidi.GetProgramName(0));
            Assert.Equal("Gunshot", GeneralMidi.GetProgramName(127));
            Assert.Equal("Flute", GeneralMidi.GetProgramName(GeneralMidiProgram.Flute));
            Assert.Equal(73, (int)GeneralMidiProgram.Flute);
            Assert.Equal(127, (int)GeneralMidiProgram.Gunshot);
            Assert.Equal("Bass", GeneralMidi.GetFamilyName(33));
            Assert.Equal(GeneralMidiFamily.SynthLead, GeneralMidi.GetFamily(80));
            Assert.Equal("Bass Drum 1", GeneralMidi.GetDrumName(36));
            Assert.Equal("Open Triangle", GeneralMidi.GetDrumName(81));
            Assert.Equal("Open Surdo", GeneralMidi.GetDrumName(87));
            Assert.Null(GeneralMidi.GetDrumName(20));
            for (var k = GeneralMidi.FirstDrumKey; k <= GeneralMidi.LastDrumKey; k++)
                Assert.Equal(k, (int)Enum.Parse<GeneralMidiDrum>(Enum.GetName(typeof(GeneralMidiDrum), k)));
            Assert.Equal(42, GeneralMidi.GetDrumKey("hat"));
            Assert.Equal(46, GeneralMidi.GetDrumKey("Open Hi-Hat"));
            Assert.Equal(49, GeneralMidi.GetDrumKey("CrashCymbal1"));
            Assert.Equal(36, GeneralMidi.GetDrumKey("C2"));
            Assert.Equal(73, GeneralMidi.FindProgram("flute"));
            Assert.Equal("Acoustic Snare", GeneralMidi.GetNoteDisplayName(9, 38));
            Assert.Equal("D2", GeneralMidi.GetNoteDisplayName(0, 38));
        }

        [Fact]
        public void Build_ProducesConductorAndTracks()
        {
            var b = new MidiBuilder(480).Title("Test").Tempo(140).TimeSignature(3, 4).KeySignature(2).Marker(0, "Intro").Loop(3, 9);
            b.Track("Lead", 0, GeneralMidiProgram.Flute).Note(0, 1, "C5", 90).Note(1, 0.5, 74);
            b.DrumTrack().Drums("x.x.X.o.", "kick");
            var f = b.Build();

            Assert.Equal(1, f.Format);
            Assert.Equal(3, f.Tracks.Count);
            Assert.Equal("Test", f.Name);
            Assert.Equal("Lead", f.Tracks[1].Name);
            Assert.Equal("Drums", f.Tracks[2].Name);

            var map = f.CreateTempoMap();
            Assert.Equal(140, map.BpmAt(0), 1);
            Assert.Equal(new TimeSignature(3, 4), map.TimeSignatureAt(0));

            var lead = f.Tracks[1].Events;
            Assert.Contains(lead, e => e.Kind == MidiEventKind.Channel && e.Message.Command == MidiCommand.ProgramChange && e.Message.Data1 == 73);
            var on = lead.First(e => e.IsNoteOn);
            Assert.Equal(72, on.Message.Data1);
            Assert.Equal(90, on.Message.Data2);
            Assert.Equal(0, on.Message.Channel);
            Assert.Equal(480, lead.First(e => e.IsNoteOff && e.Message.Data1 == 72).Tick);

            var drums = f.Tracks[2].Events.Where(e => e.IsNoteOn).ToList();
            Assert.Equal(4, drums.Count);
            Assert.All(drums, d => Assert.Equal(9, d.Message.Channel));
            Assert.Equal(new long[] { 0, 240, 480, 720 }, drums.Select(d => d.Tick).ToArray());
            Assert.Equal(127, drums[2].Message.Data2);
            Assert.Equal(50, drums[3].Message.Data2);

            var seq = f.ToSequence();
            Assert.Equal(3 * 480, seq.LoopStartTick);
            Assert.Equal(9 * 480, seq.LoopEndTick);
            Assert.Equal(9 * 480, seq.LengthTicks); // loop end marker is the last event
            Assert.Equal("Test", seq.Name);
            Assert.Equal(2, seq.Markers.Count(m => m.Name.StartsWith("loop")));
        }

        [Fact]
        public void SameTick_NoteOffBeforeNoteOn_ProgramBeforeNote()
        {
            var b = new MidiBuilder(96);
            b.Track("t", 0).Note(0, 1, 60).Note(1, 1, 60).Program(5, 1);
            var ev = b.Build().Tracks[1].Events.Where(e => e.Tick == 96).ToList();
            Assert.True(ev[0].IsNoteOff);
            Assert.Equal(MidiCommand.ProgramChange, ev[1].Message.Command);
            Assert.True(ev[2].IsNoteOn);
        }

        [Fact]
        public void Melody_Notation()
        {
            var b = new MidiBuilder(480);
            var t = b.Track("m", 2);
            t.Gate = 1.0;
            t.Melody(4, "C4:0.5 D4 E4:1/3 r:1 | G4+B4:2:77");
            var notes = b.Build().Tracks[1].Events.Where(e => e.IsNoteOn).ToList();
            Assert.Equal(new[] { 60, 62, 64, 67, 71 }, notes.Select(n => (int)n.Message.Data1).ToArray());
            Assert.Equal(new long[] { 1920, 2160, 2400, 2400 + 160 + 480, 3040 }, notes.Select(n => n.Tick).ToArray());
            Assert.Equal(77, notes[3].Message.Data2);
            Assert.All(notes, n => Assert.Equal(2, n.Message.Channel));
        }

        [Fact]
        public void Bars_RepeatAndTranspose()
        {
            var b = new MidiBuilder(480).TimeSignature(4, 4).TimeSignature(3, 4, atBar: 2);
            Assert.Equal(8, b.Bar(2));
            Assert.Equal(11, b.Bar(3));
            Assert.Equal(3, b.BarLength(5));
            var t = b.Track("r", 0);
            t.RepeatBars(1, 1, 3, x => x.Note(0, 0.5, 60).Note(1, 0.5, 62));
            t.Transposed(12, x => x.Repeat(2, 0.5, y => y.Note(20, 0.25, 60)));
            t.At(30, x => x.Chord(0, 1, "C").Chord(1, 1, "D4 F#4 A4").Chord(2, 1, 50, ChordQuality.Minor7));
            var notes = b.Build().Tracks[1].Events.Where(e => e.IsNoteOn).ToList();
            var c4 = notes.Where(n => n.Message.Data1 == 60 && n.Tick < 20 * 480).Select(n => n.Tick).ToArray();
            Assert.Equal(new long[] { 4 * 480, 8 * 480, 11 * 480 }, c4);
            var c5 = notes.Where(n => n.Message.Data1 == 72 && n.Tick >= 20 * 480 && n.Tick < 30 * 480).Select(n => n.Tick).ToArray();
            Assert.Equal(new long[] { 20 * 480, 20 * 480 + 240 }, c5);
            Assert.Equal(3 + 3 + 4, notes.Count(n => n.Tick >= 30 * 480));
        }

        [Fact]
        public void Controllers_RampsAndPitchBend()
        {
            var b = new MidiBuilder(480);
            b.Track("c", 3).CCRamp(0, 4, MidiController.Expression, 0, 127, 4).PitchBendSemitones(1, 1).PitchBendRange(2, 12).Volume(0, 90).Pan(0, 0).Sustain(1, true);
            var ev = b.Build().Tracks[1].Events.Where(e => e.Kind == MidiEventKind.Channel).ToList();
            var expr = ev.Where(e => e.Message.Data1 == 11 && e.Message.Command == MidiCommand.ControlChange).Select(e => (int)e.Message.Data2).ToArray();
            Assert.Equal(new[] { 0, 32, 64, 95, 127 }, expr);
            var bend = ev.First(e => e.Message.Command == MidiCommand.PitchBend);
            Assert.Equal(8192 + 4096, bend.Message.PitchBendValue);
            Assert.Contains(ev, e => e.Message.Data1 == 6 && e.Message.Data2 == 12);
        }

        [Fact]
        public void LengthBars_SetsEndOfTrack()
        {
            var f = new MidiBuilder(480).TimeSignature(3, 4).LengthBars(4).Build();
            Assert.Equal(12 * 480, f.LengthTicks);
            Assert.All(f.Tracks, t => Assert.Equal(12 * 480, t.Events.Last().Tick));
        }
    }
}
