using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Tests.Music.Compositions
{
    /// <summary>
    /// "Wide Fields" — the overworld theme, written for vertical layering in the spirit of late-90s 3D
    /// adventure games: every layer plays all the time on its own channels and the game fades layers in and out.
    /// D major, 120 BPM, 4/4, 16 bars (32 s), loops seamlessly.
    /// <list type="bullet">
    /// <item>base: ch0 bass, ch1 strings pad, ch3 harp arpeggios</item>
    /// <item>melody: ch2 flute lead</item>
    /// <item>riding: ch4 galloping pizzicato, ch9 march drums</item>
    /// <item>danger: ch5 low horns, ch6 tremolo strings</item>
    /// <item>night: ch7 celesta, ch8 soft choir</item>
    /// </list>
    /// Decision points every 4 bars (A, A2, B, B2).
    /// </summary>
    internal static class OverworldTheme
    {
        public const double Bpm = 120;
        public const int Bars = 16;

        public static readonly string[] Chords =
        {
            "D", "A/C#", "Bm", "G", "D/F#", "G", "Em7", "A7",
            "Gmaj7", "A", "F#m7", "Bm7", "Em7", "F#7", "G", "A7",
        };

        public static MidiBuilder Build()
        {
            Comp.Reset();
            var b = new MidiBuilder(480).Title("Wide Fields").Tempo(Bpm).TimeSignature(4, 4).KeySignature(2);
            b.Marker(b.Bar(0), "A decision");
            b.Marker(b.Bar(4), "A2 decision");
            b.Marker(b.Bar(8), "B decision");
            b.Marker(b.Bar(12), "B2 decision");
            b.Loop(0, b.Bar(Bars));
            b.LengthBars(Bars);

            // ---- base ----
            var bass = b.Track("Bass", 0, GeneralMidiProgram.AcousticBass).Setup(100, 64, 30);
            var pad = b.Track("Strings", 1, GeneralMidiProgram.StringEnsemble2).Setup(78, 52, 70);
            var harp = b.Track("Harp", 3, GeneralMidiProgram.OrchestralHarp).Setup(80, 84, 60);
            for (var bar = 0; bar < Bars; bar++)
            {
                var c = Chords[bar];
                var x = b.Bar(bar);
                var cadence = bar == 7 || bar == 15;
                bass.Bass(x, c, cadence ? "R:1.5 5:0.5 R:1 8:1" : bar % 2 == 0 ? "R:1.5 5:0.5 R:1.5 5:0.5" : "R:1.5 8:0.5 5:1 R:1", Comp.N("D2"), 92);
                pad.Pad(x, 4, c, Comp.N("F#3"), Comp.N("D5"), 58 + (bar % 4 == 0 ? 6 : 0));
                pad.Expression(x, bar >= 8 ? 110 : 100);
                var up = new[] { 0, 1, 2, 3, 4, 5, 4, 3 };
                var wave = new[] { 0, 2, 1, 3, 2, 4, 3, 5 };
                harp.Arp(x, c, Comp.N("D3"), bar % 2 == 0 ? up : wave, 0.5, 64);
            }

            // ---- melody ----
            var flute = b.Track("Flute", 2, GeneralMidiProgram.Flute).Setup(104, 70, 60);
            flute.Line(b.Bar(0),
                "A4:1.5 D5:0.5 F#5:1 E5:0.5 D5:0.5 | E5:1.5 A4:0.5 C#5:2 | D5:1 F#5:1 B5:1.5 A5:0.5 | G5:1 F#5:0.5 E5:0.5 D5:2 |" +
                "A4:1.5 D5:0.5 F#5:1 A5:1 | B5:1.5 A5:0.5 G5:1 F#5:0.5 E5:0.5 | G5:1 F#5:1 E5:1 D5:0.5 E5:0.5 | E5:3 r:1", 92);
            flute.Line(b.Bar(8),
                "B5:2 A5:0.5 G5:0.5 F#5:1 | E5:1.5 F#5:0.5 G5:1 A5:1 | A5:2 C#6:1 A5:1 | B5:3 F#5:1 |" +
                "G5:1.5 F#5:0.5 E5:1 B4:1 | A#4:1 C#5:1 E5:1 F#5:1 | G5:1.5 F#5:0.5 E5:1 D5:1 | E5:1.5 D5:0.5 C#5:1 r:1", 96);
            flute.Modulation(b.Bar(3, 2), 30).Modulation(b.Bar(4), 0).Modulation(b.Bar(11), 40).Modulation(b.Bar(12), 0);

            // ---- riding ----
            var pizz = b.Track("Gallop", 4, GeneralMidiProgram.PizzicatoStrings).Setup(92, 40, 40);
            var drums = b.DrumTrack("Drums").Setup(96, 64, 30);
            for (var bar = 0; bar < Bars; bar++)
            {
                var c = Chords[bar];
                var x = b.Bar(bar);
                var root = Comp.BassNote(c, Comp.N("D3"));
                var tones = Comp.Voice(pizz, c, Comp.N("A3"), Comp.N("A4"), 3);
                for (var beat = 0; beat < 4; beat++)
                {
                    // gallop: 8th + two 16ths
                    var top = tones[(beat + bar) % 3];
                    pizz.Note(x + beat, 0.4, beat % 2 == 0 ? root : top, 92);
                    pizz.Note(x + beat + 0.5, 0.2, top, 70);
                    pizz.Note(x + beat + 0.75, 0.2, tones[(beat + 1) % 3], 74);
                }
                drums.At(x, d =>
                {
                    d.Drums("x.......x.......", "kick", 0, 0.25, 96);
                    d.Drums(bar % 4 == 3 ? "....x.xo....xxxx" : "....x..o....x..o", GeneralMidiDrum.AcousticSnare, 0, 0.25, 84);
                    d.Drums("x.x.x.x.x.x.x.x.", "hat", 0, 0.25, 62);
                    if (bar % 8 == 0) d.Hit(0, GeneralMidiDrum.CrashCymbal1, 90);
                });
            }

            // ---- danger ----
            var horns = b.Track("Horns", 5, GeneralMidiProgram.FrenchHorn).Setup(96, 44, 60);
            var trem = b.Track("Tremolo", 6, GeneralMidiProgram.TremoloStrings).Setup(84, 80, 60);
            for (var bar = 0; bar < Bars; bar++)
            {
                var c = Chords[bar];
                var x = b.Bar(bar);
                var r = Comp.BassNote(c, Comp.N("D2"));
                // ominous neighbour-note motif on the root: R, b6 above the fifth, fifth
                horns.Note(x, 1.4, r, 88).Note(x, 1.4, r + 7, 80);
                horns.Note(x + 1.5, 0.5, r + 8, 84).Note(x + 2, 1.8, r + 7, 86);
                if (bar % 2 == 1) horns.Note(x + 3, 0.9, r + 12, 90);
                foreach (var n in Comp.Voice(trem, c, Comp.N("D3"), Comp.N("A4"), 3)) trem.Note(x, 4, n, 70);
                trem.CCRamp(x, x + 3.9, MidiController.Expression, bar % 2 == 0 ? 60 : 85, bar % 2 == 0 ? 100 : 120, 8);
            }

            // ---- night ----
            var celesta = b.Track("Celesta", 7, GeneralMidiProgram.Celesta).Setup(80, 96, 90);
            var choir = b.Track("Choir", 8, GeneralMidiProgram.VoiceOohs).Setup(72, 30, 100);
            for (var bar = 0; bar < Bars; bar++)
            {
                var c = Chords[bar];
                var x = b.Bar(bar);
                // twinkling high arpeggio on offbeats
                celesta.Arp(x + 0.5, c, Comp.N("F#5"), bar % 2 == 0 ? new[] { 2, -1, 1, -1, 3, -1, 0 } : new[] { 3, -1, 2, -1, 1, -1, 2 }, 0.5, 66, 0.98);
                foreach (var n in Comp.Voice(choir, c, Comp.N("F#4"), Comp.N("E5"), 2)) choir.Note(x, 3.9, n, bar % 2 == 0 ? 62 : 54);
            }
            return b;
        }
    }
}
