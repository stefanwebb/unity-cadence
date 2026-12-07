using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Tests.Music.Compositions
{
    /// <summary>
    /// "Steel on the Plains" — battle theme in the overworld's tempo and key family (D minor, 120 BPM, 4/4,
    /// 8 bars = 16 s loop), using the same channel layout as the overworld so a layered player can switch songs
    /// and keep its layer mix: base (ch0 bass, ch1 string ostinato, ch3 timpani), melody (ch2 trumpets),
    /// riding (ch4 low strings, ch9 drums), danger (ch5 horns, ch6 tremolo). Decision points every 2 bars.
    /// Plus a one-bar transition into battle and a two-bar transition back to the field.
    /// </summary>
    internal static class BattleTheme
    {
        public const double Bpm = 120;
        public const int Bars = 8;
        public static readonly string[] Chords = { "Dm", "Bb", "Gm", "A", "Dm", "Bb", "C", "A7" };

        public static MidiBuilder Build()
        {
            Comp.Reset();
            var b = new MidiBuilder(480).Title("Steel on the Plains").Tempo(Bpm).TimeSignature(4, 4).KeySignature(-1, true);
            for (var i = 0; i < Bars; i += 2) b.Marker(b.Bar(i), "b" + i + " decision");
            b.Loop(0, b.Bar(Bars));
            b.LengthBars(Bars);

            var bass = b.Track("Bass", 0, GeneralMidiProgram.ElectricBassFinger).Setup(104, 64, 20);
            var ost = b.Track("Ostinato", 1, GeneralMidiProgram.StringEnsemble1).Setup(84, 48, 50);
            var lead = b.Track("Trumpets", 2, GeneralMidiProgram.BrassSection).Setup(100, 72, 50);
            var timp = b.Track("Timpani", 3, GeneralMidiProgram.Timpani).Setup(100, 64, 60);
            var low = b.Track("Low strings", 4, GeneralMidiProgram.Cello).Setup(90, 36, 40);
            var drums = b.DrumTrack("Drums").Setup(100, 64, 30);
            var horns = b.Track("Horns", 5, GeneralMidiProgram.FrenchHorn).Setup(96, 40, 60);
            var trem = b.Track("Tremolo", 6, GeneralMidiProgram.TremoloStrings).Setup(80, 88, 60);

            for (var bar = 0; bar < Bars; bar++)
            {
                var c = Chords[bar];
                var x = b.Bar(bar);
                bass.Bass(x, c, "R:0.5 R:0.5 8:0.5 R:0.5 R:0.5 5:0.5 8:0.5 5:0.5", Comp.N("D2"), 96, 0.7);
                // driving 16th-note string ostinato on the chord's root, third and fifth
                var v = Comp.Voice(ost, c, Comp.N("D4"), Comp.N("D5"), 3);
                int[] order = { 0, 1, 2, 1, 0, 1, 2, 1, 0, 2, 1, 2, 0, 1, 2, 1 };
                for (var i = 0; i < 16; i++) ost.Note(x + i * 0.25, 0.18, v[order[i]] + (i == 15 && bar % 2 == 1 ? 12 : 0), i % 4 == 0 ? 92 : 70);
                timp.Note(x, 0.5, Comp.BassNote(c, Comp.N("A1")), 104).Note(x + 2.5, 0.5, Comp.BassNote(c, Comp.N("A1")) + 7, 88);
                if (bar % 2 == 1) for (var i = 0; i < 4; i++) timp.Note(x + 3 + i * 0.25, 0.2, Comp.BassNote(c, Comp.N("A1")), 70 + i * 10);
                low.Bass(x, c, "R:1.5 R:0.5 8:1 5:1", Comp.N("D3"), 88);
                drums.At(x, d =>
                {
                    d.Drums("x..x..x.x..x....", "kick", 0, 0.25, 104);
                    d.Drums(bar % 2 == 1 ? "....X.......x.xx" : "....X.......X...", GeneralMidiDrum.AcousticSnare, 0, 0.25, 96);
                    d.Drums("x.xxx.xxx.xxx.xx", "hat", 0, 0.25, 70);
                    if (bar % 4 == 0) d.Hit(0, GeneralMidiDrum.CrashCymbal1, 100);
                });
                var r = Comp.BassNote(c, Comp.N("D3"));
                horns.Note(x, 0.9, r, 92).Note(x + 1.5, 0.4, r + 3 + (c.StartsWith("A") || c == "Bb" || c == "C" ? 1 : 0), 88).Note(x + 2, 1.8, r + 7, 92);
                foreach (var n in Comp.Voice(trem, c, Comp.N("D5"), Comp.N("A5") + 2, 2)) trem.Note(x, 4, n, 66);
                trem.CCRamp(x, x + 3.9, MidiController.Expression, 70, 115, 8);
            }

            lead.Line(b.Bar(0),
                "D5:1.5 A4:0.5 D5:0.5 E5:0.5 F5:1 | F5:1 D5:0.5 Bb4:0.5 F5:2 | G5:1.5 F5:0.5 E5:0.5 D5:0.5 Bb4:1 | A4:1 C#5:1 E5:1 A5:1 |" +
                "F5:1.5 E5:0.5 D5:1 A5:1 | Bb5:2 A5:0.5 G5:0.5 F5:1 | G5:1 E5:1 C5:1 E5:1 | A5:2 G5:0.5 F5:0.5 E5:0.5 C#5:0.5", 100, 0.88);
            return b;
        }

        /// <summary>One bar: timpani roll and brass build ending on the dominant — plays between the field and the battle.</summary>
        public static MidiBuilder BuildTransitionIn()
        {
            Comp.Reset();
            var b = new MidiBuilder(480).Title("To Battle").Tempo(Bpm).TimeSignature(4, 4);
            b.LengthBars(1);
            var timp = b.Track("Timpani", 3, GeneralMidiProgram.Timpani).Setup(110, 64, 60);
            for (var i = 0; i < 16; i++) timp.Note(i * 0.25, 0.22, Comp.N("A1"), 50 + i * 3);
            var brass = b.Track("Brass", 2, GeneralMidiProgram.BrassSection).Setup(92, 70, 60);
            brass.Line(0, "D4+F4+A4:1 r:0.5 D4+F4+A4:0.5 E4+G4+Bb4:1 E4+A4+C#5:1", 90, 0.8);
            var str = b.Track("Strings", 1, GeneralMidiProgram.StringEnsemble1).Setup(90, 48, 60);
            str.Line(0, "D5:0.25 E5 F5 G5 A5 Bb5 A5 G5 F5 G5 A5 Bb5 C#6:1", 86, 0.9);
            var bass = b.Track("Bass", 0, GeneralMidiProgram.ElectricBassFinger).Setup(100);
            bass.Line(0, "D2:1 D2:0.5 D2:0.5 Bb1:1 A1:1", 100);
            var d = b.DrumTrack().Setup(100);
            d.Drums("x.......x.x.x.xx", "kick", 0, 0.25, 100).Drums("........xxxxXXXX", GeneralMidiDrum.AcousticSnare, 0, 0.25, 80);
            return b;
        }

        /// <summary>Two bars: the battle winds down and resolves (D minor → D major) back into the field theme.</summary>
        public static MidiBuilder BuildTransitionOut()
        {
            Comp.Reset();
            var b = new MidiBuilder(480).Title("Back to the Fields").Tempo(Bpm).TimeSignature(4, 4);
            b.LengthBars(2);
            var brass = b.Track("Horns", 5, GeneralMidiProgram.FrenchHorn).Setup(96, 44, 70);
            brass.Line(0, "D4+F4+A4:2 Bb3+D4+F4:2 | G3+B3+E4:1 A3+C#4+E4:1 A3+D4+F#4:2", 88, 0.95);
            var flute = b.Track("Flute", 2, GeneralMidiProgram.Flute).Setup(100, 70, 70);
            flute.Line(0, "A5:1.5 F5:0.5 D5:1 F5:1 | E5:1 C#5:1 D5:1 A4:1", 86);
            var str = b.Track("Strings", 1, GeneralMidiProgram.StringEnsemble2).Setup(80, 52, 80);
            str.Pad(0, 2, "Dm", Comp.N("F3"), Comp.N("D5"), 64).Pad(2, 2, "Bb", Comp.N("F3"), Comp.N("D5"), 60)
               .Pad(4, 1, "Em7", Comp.N("F3"), Comp.N("D5"), 58).Pad(5, 1, "A7", Comp.N("F3"), Comp.N("D5"), 56).Pad(6, 2, "D", Comp.N("F3"), Comp.N("D5"), 60);
            var bass = b.Track("Bass", 0, GeneralMidiProgram.AcousticBass).Setup(96);
            bass.Line(0, "D2:2 Bb1:2 | E2:1 A1:1 D2:2", 90);
            var timp = b.Track("Timpani", 3, GeneralMidiProgram.Timpani).Setup(96);
            timp.Note(0, 1, Comp.N("D2"), 96).Note(6, 1, Comp.N("D2"), 70);
            return b;
        }
    }
}
