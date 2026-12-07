using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Tests.Music.Compositions
{
    /// <summary>
    /// "Below the Old Well" — dungeon theme. A minor with Phrygian colour (B♭), 76 BPM, 4/4, 16 bars, loops.
    /// Layers: base (ch0 drone bass, ch1 dark pad, ch3 low harp ostinato), melody (ch2 bell fragments),
    /// tension (ch5 tremolo cluster, ch6 timpani heartbeat, ch9 taiko/toms) — driven by a "tension" parameter.
    /// Decision points every 4 bars.
    /// </summary>
    internal static class DungeonTheme
    {
        public const double Bpm = 76;
        public const int Bars = 16;
        public static readonly string[] Chords = { "Am", "Am", "Bbmaj7/A", "Am", "Dm/A", "Am", "Bb", "E", "Am", "Am", "Bbmaj7/A", "Am", "Fmaj7", "Dm", "Bb", "E7" };

        public static MidiBuilder Build()
        {
            Comp.Reset();
            var b = new MidiBuilder(480).Title("Below the Old Well").Tempo(Bpm).TimeSignature(4, 4).KeySignature(0, true);
            for (var i = 0; i < Bars; i += 4) b.Marker(b.Bar(i), "d" + i + " decision");
            b.Loop(0, b.Bar(Bars));
            b.LengthBars(Bars);

            var drone = b.Track("Drone", 0, GeneralMidiProgram.Contrabass).Setup(96, 64, 80);
            var pad = b.Track("Pad", 1, GeneralMidiProgram.PadBowed).Setup(80, 52, 100);
            var bells = b.Track("Bells", 2, GeneralMidiProgram.TubularBells).Setup(80, 84, 110);
            var harp = b.Track("Harp", 3, GeneralMidiProgram.OrchestralHarp).Setup(84, 40, 80);
            var trem = b.Track("Tremolo", 5, GeneralMidiProgram.TremoloStrings).Setup(84, 76, 80);
            var timp = b.Track("Timpani", 6, GeneralMidiProgram.Timpani).Setup(100, 64, 70);
            var drums = b.DrumTrack("Taiko").Setup(90, 64, 60);

            for (var bar = 0; bar < Bars; bar++)
            {
                var x = b.Bar(bar);
                var c = Chords[bar];
                if (bar % 2 == 0) drone.Note(x, 7.9, Comp.BassNote(c, Comp.N("E1")), 84).Note(x, 7.9, Comp.BassNote(c, Comp.N("E1")) + 12, 60);
                pad.Pad(x, 4, c, Comp.N("C3"), Comp.N("A4"), 50, 3);
                pad.CCRamp(x, x + 3.9, MidiController.Expression, 80, bar % 2 == 0 ? 110 : 90, 6);
                // the well's ostinato: root, fifth, flat six, fifth (Phrygian sigh)
                var r = Comp.BassNote(c, Comp.N("A2"));
                harp.Line(x, $"{NoteName.ToName(r)}:0.5 {NoteName.ToName(r + 7)}:0.5 {NoteName.ToName(r + 8)}:1 {NoteName.ToName(r + 7)}:0.5 {NoteName.ToName(r + 3 + (c.StartsWith("E") || c.StartsWith("Bb") || c.StartsWith("F") ? 1 : 0))}:0.5 {NoteName.ToName(r)}:1", 70);

                // tension layer
                var v = Comp.Voice(trem, c, Comp.N("E4"), Comp.N("C5") + 2, 3);
                foreach (var n in v) trem.Note(x, 4, n, 64);
                trem.Note(x + 2, 2, v[v.Length - 1] + 1, 50); // a rubbing semitone
                trem.CCRamp(x, x + 3.9, MidiController.Expression, 50, 120, 8);
                timp.Note(x, 0.4, Comp.N("A1"), 96).Note(x + 0.75, 0.3, Comp.N("A1"), 72).Note(x + 2, 0.4, Comp.N("A1"), 90).Note(x + 2.75, 0.3, Comp.N("A1"), 66);
                drums.At(x, d =>
                {
                    d.Drums("x.......x.x.....", GeneralMidiDrum.LowFloorTom, 0, 0.25, 92);
                    d.Drums(bar % 4 == 3 ? "............xxxx" : "............x...", GeneralMidiDrum.LowTom, 0, 0.25, 76);
                    if (bar % 8 == 7) d.Hit(3, GeneralMidiDrum.ChineseCymbal, 70);
                });
            }
            // Distant bell fragments: sparse, echoing.
            bells.Line(b.Bar(0), "E5:3 r:1 | r:2 F5:1 E5:1 | D5:4 | r:4 | A4:3 r:1 | r:2 C5:1 B4:1 | Bb4:4 | G#4:2 r:2", 70, 0.98);
            bells.Line(b.Bar(8), "E5:2 A5:2 | G5:2 F5:1 E5:1 | F5:4 | r:4 | C5:2 E5:2 | F5:1 E5:1 D5:2 | D5:2 C5:1 Bb4:1 | B4:2 G#4:2", 74, 0.98);
            return b;
        }
    }

    /// <summary>Short musical one-shots (stingers) in the overworld's key family, 120 BPM.</summary>
    internal static class Stingers
    {
        private static MidiBuilder New(string title, double bars)
        {
            Comp.Reset();
            var b = new MidiBuilder(480).Title(title).Tempo(120).TimeSignature(4, 4);
            b.LengthBeats(bars * 4);
            return b;
        }

        /// <summary>Item get: a bright rising flourish that blooms into a held D major chord (~2.5 s).</summary>
        public static MidiBuilder ItemGet()
        {
            var b = New("Item Get", 1.25);
            var glock = b.Track("Glockenspiel", 0, GeneralMidiProgram.Glockenspiel).Setup(90, 80, 80);
            glock.Line(0, "A5:0.25 D6 F#6 A6 B6:0.5 A6:0.5 D7:2", 90);
            var brass = b.Track("Brass", 1, GeneralMidiProgram.BrassSection).Setup(96, 56, 70);
            brass.Line(0, "r:1 G4+B4+D5:0.5 r:0.5 F#4+A4+D5:3", 96, 0.98);
            var str = b.Track("Strings", 2, GeneralMidiProgram.StringEnsemble1).Setup(84, 40, 80);
            str.Line(0, "D4:0.25 F#4 A4 D5 E5:1 F#5+A5:3", 84, 0.98);
            var bass = b.Track("Bass", 3, GeneralMidiProgram.Contrabass).Setup(90);
            bass.Line(0, "D2:1 G2:1 D2:3", 92, 0.98);
            var d = b.DrumTrack().Setup(90);
            d.Hit(2, GeneralMidiDrum.CrashCymbal1, 80).Hit(2, GeneralMidiDrum.BassDrum1, 90);
            return b;
        }

        /// <summary>Secret found: a shimmering, unresolved ascent that settles on a luminous major-ninth chord (~3 s).</summary>
        public static MidiBuilder SecretFound()
        {
            var b = New("Secret Found", 1.5);
            var cel = b.Track("Celesta", 0, GeneralMidiProgram.Celesta).Setup(96, 80, 100);
            cel.Line(0, "G5:0.25 B5 D6 F#6 A5 C#6 E6 G#6 B5:0.25 D#6 F#6 A#6 D6:3", 84, 1.4);
            var harp = b.Track("Harp", 1, GeneralMidiProgram.OrchestralHarp).Setup(84, 40, 90);
            harp.Arp(0, "Gmaj7", Comp.N("G3"), new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, 0.125, 70, 3);
            harp.Arp(1, "A/C#", Comp.N("C#3"), new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, 0.125, 72, 3);
            harp.Arp(2, "Dmaj9", Comp.N("D3"), new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, 0.125, 76, 4);
            var pad = b.Track("Choir", 2, GeneralMidiProgram.ChoirAahs).Setup(76, 64, 110);
            pad.Pad(0, 2, "Gmaj7", Comp.N("D4"), Comp.N("D5"), 50).Pad(2, 4, "Dmaj9", Comp.N("D4"), Comp.N("E5"), 60, 4);
            return b;
        }

        /// <summary>Danger: a low brass cluster stab over a timpani roll and a cymbal swell (~1.5 s).</summary>
        public static MidiBuilder Danger()
        {
            var b = New("Danger", 0.75);
            var brass = b.Track("Low brass", 0, GeneralMidiProgram.Trombone).Setup(110, 54, 50);
            brass.Line(0, "D2+A2+Eb3+D3:0.5 r:0.5 D2+Ab2+Eb3:2", 110, 0.95);
            var tuba = b.Track("Tuba", 1, GeneralMidiProgram.Tuba).Setup(104);
            tuba.Line(0, "D1:0.5 r:0.5 D1:2", 108);
            var str = b.Track("Strings", 2, GeneralMidiProgram.TremoloStrings).Setup(96, 80, 60);
            str.Line(0, "Eb5+D6:3", 90, 0.98);
            str.CCRamp(0, 2.8, MidiController.Expression, 50, 127, 10);
            var timp = b.Track("Timpani", 3, GeneralMidiProgram.Timpani).Setup(110);
            for (var i = 0; i < 10; i++) timp.Note(1 + i * 0.125, 0.12, Comp.N("D2"), 60 + i * 5);
            var d = b.DrumTrack().Setup(100);
            d.Hit(0, GeneralMidiDrum.BassDrum1, 120).Hit(0, GeneralMidiDrum.ChineseCymbal, 90).Hit(2.25, GeneralMidiDrum.CrashCymbal2, 100);
            return b;
        }

        /// <summary>Victory fanfare: two bars of brass and timpani in D major, ending on a held chord (~5 s).</summary>
        public static MidiBuilder VictoryFanfare()
        {
            var b = New("Victory Fanfare", 2.75);
            var tpt = b.Track("Trumpet", 0, GeneralMidiProgram.Trumpet).Setup(104, 70, 60);
            tpt.Line(0, "A4:0.5 D5:0.5 E5:0.5 F#5:0.5 A5:1.5 F#5:0.5 | G5:0.5 F#5:0.5 E5:0.5 G5:0.5 B5:1 A5:1 | D6:3", 104, 0.9);
            var horns = b.Track("Horns", 1, GeneralMidiProgram.FrenchHorn).Setup(96, 44, 70);
            horns.Line(0, "F#4:1 A4:1 D5:2 | E5:1 D5:1 C#5+E5:2 | D4+F#4+A4+D5:3", 92, 0.95);
            var tbn = b.Track("Trombones", 2, GeneralMidiProgram.Trombone).Setup(96, 84, 60);
            tbn.Line(0, "D3:2 A3:2 | G3:2 A3:2 | D3+A3:3", 92, 0.95);
            var timp = b.Track("Timpani", 3, GeneralMidiProgram.Timpani).Setup(104);
            timp.Line(0, "D2:1 A1:1 D2:1 A1:0.5 A1:0.5 | G1:1 A1:1 A1:0.25 A1 A1 A1 A1:1 | D2:3", 100, 0.6);
            var str = b.Track("Strings", 4, GeneralMidiProgram.StringEnsemble1).Setup(84, 40, 80);
            str.Pad(0, 4, "D", Comp.N("F#3"), Comp.N("D5"), 70).Pad(4, 2, "G", Comp.N("F#3"), Comp.N("D5"), 70).Pad(6, 2, "A7", Comp.N("F#3"), Comp.N("D5"), 74).Pad(8, 3, "D", Comp.N("F#3"), Comp.N("D5"), 80);
            var d = b.DrumTrack().Setup(96);
            d.Hit(0, GeneralMidiDrum.CrashCymbal1, 100).Hit(8, GeneralMidiDrum.CrashCymbal2, 110).Hit(8, GeneralMidiDrum.BassDrum1, 110);
            d.Drums("....x.x.x.x.xxxx", GeneralMidiDrum.AcousticSnare, 4, 0.25, 70);
            return b;
        }
    }
}
