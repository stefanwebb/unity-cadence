using System.Collections.Generic;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Tests.Music.Compositions
{
    /// <summary>
    /// "Saltwind Town" — an interactive suite in the style of iMUSE adventure-game scores: four location themes
    /// sharing one tempo (100 BPM, 4/4) and a related key set (F major, B♭ major, D minor, A minor), each 8 bars
    /// with a decision point every 2 bars, plus one-bar composed bridges between neighbouring locations that pivot
    /// to the destination's dominant. Hooks demonstrate each iMUSE hook kind:
    /// <list type="bullet">
    /// <item>Harbour: <c>fog</c> (part-volume hook: the accordion melody recedes) and <c>lift</c> (transpose hook: last phrase up a tone).</item>
    /// <item>Market: <c>suspicious</c> (jump hook: switches to a sneaky variation at the same phrase position and back).</item>
    /// <item>Tavern: <c>bard</c> (part-enable hook: the recorder on ch5 plays while the bard is on screen).</item>
    /// <item>Lighthouse: <c>beam</c> (part-enable hook: glockenspiel beam motif on ch4).</item>
    /// </list>
    /// </summary>
    internal static class TownSuite
    {
        public const double Bpm = 100;
        public const int Bars = 8;

        public static readonly string[] Locations = { "Harbour", "Market", "Tavern", "Lighthouse" };

        private static MidiBuilder NewSong(string title, int key, bool minor)
        {
            Comp.Reset();
            return new MidiBuilder(480).Title(title).Tempo(Bpm).TimeSignature(4, 4).KeySignature(key, minor);
        }

        // ---------------------------------------------------------------------------------------
        public static MidiBuilder Harbour()
        {
            string[] ch = { "F", "C/E", "Dm", "Bb", "F/A", "Bb", "C7", "F" };
            var b = NewSong("Harbour", -1, false);
            b.Marker(0, "h0 decision hook:fog keep volume:2=0.3/2");
            b.Marker(0, "h0clear hook:fog=0 keep volume:2=1/2");
            b.Marker(b.Bar(2), "h2 decision");
            b.Marker(b.Bar(4), "h4 decision hook:fog keep volume:2=0.3/2");
            b.Marker(b.Bar(4), "h4clear hook:fog=0 keep volume:2=1/2");
            b.Marker(b.Bar(6), "h6 decision hook:lift keep transpose:all=2");
            b.Marker(b.Bar(6), "h6b hook:lift=0 keep transpose:all=0");
            b.Marker(b.Bar(8), "h8 transpose:all=0");
            b.LengthBars(Bars);

            var bass = b.Track("Bass", 0, GeneralMidiProgram.AcousticBass).Setup(100, 64, 30);
            var guitar = b.Track("Guitar", 1, GeneralMidiProgram.AcousticGuitarNylon).Setup(86, 40, 50);
            var acc = b.Track("Accordion", 2, GeneralMidiProgram.Accordion).Setup(92, 76, 50);
            var harp = b.Track("Harp", 3, GeneralMidiProgram.OrchestralHarp).Setup(70, 96, 70);
            var perc = b.DrumTrack("Percussion").Setup(80, 64, 40);
            for (var bar = 0; bar < Bars; bar++)
            {
                var x = b.Bar(bar);
                var c = ch[bar];
                bass.Bass(x, c, bar == 7 ? "R:2 5:1 R:1" : "R:1.5 5:0.5 R:1 5:1", Comp.N("F1") + 12, 90);
                // swaying off-beat strums
                foreach (var beat in new[] { 1.0, 3.0 }) guitar.Pad(x + beat, 0.9, c, Comp.N("A3"), Comp.N("F4") + 2, 70, 3);
                guitar.Pad(x + 2.5, 0.4, c, Comp.N("A3"), Comp.N("F4") + 2, 56, 3);
                harp.Arp(x, c, Comp.N("F4"), new[] { 0, 2, 4, 2, 1, 3, 5, 3 }, 0.5, 54);
                perc.At(x, d =>
                {
                    d.Drums("x.x.x.x.x.x.x.x.", GeneralMidiDrum.Shaker, 0, 0.25, 50);
                    d.Drums("....x.......x...", GeneralMidiDrum.Tambourine, 0, 0.25, 64);
                    d.Drums("x.......x.......", GeneralMidiDrum.AcousticBassDrum, 0, 0.25, 70);
                });
            }
            acc.Line(0,
                "C5:1 F5:1 A5:1.5 G5:0.5 | E5:1 G5:1 C5:2 | D5:1 F5:1 A5:1 F5:1 | Bb4:1.5 C5:0.5 D5:1 F5:1 |" +
                "A5:1.5 G5:0.5 F5:1 C5:1 | D5:1 Bb4:1 D5:1 F5:1 | E5:1 G5:1 Bb5:1 E5:1 | F5:3 r:1", 88);
            return b;
        }

        // ---------------------------------------------------------------------------------------
        public static MidiBuilder Market()
        {
            string[] ch = { "Bb", "Gm", "Eb", "F", "Bb", "Eb", "Cm7", "F7" };
            var b = NewSong("Market", -2, false);
            for (var i = 0; i < Bars; i += 2)
            {
                b.Marker(b.Bar(i), $"m{i} decision hook:suspicious keep jump:s{i}");
                b.Marker(b.Bar(Bars + i), $"s{i} decision hook:suspicious=0 keep jump:m{i}");
            }
            b.Marker(b.Bar(2 * Bars), "s8 hook:suspicious keep jump:s0");
            b.Loop(0, b.Bar(Bars));
            b.LengthBars(2 * Bars);

            var bass = b.Track("Bass", 0, GeneralMidiProgram.AcousticBass).Setup(100, 64, 30);
            var marimba = b.Track("Marimba", 1, GeneralMidiProgram.Marimba).Setup(90, 44, 40);
            var clar = b.Track("Clarinet", 2, GeneralMidiProgram.Clarinet).Setup(96, 80, 50);
            var pizz = b.Track("Pizzicato", 3, GeneralMidiProgram.PizzicatoStrings).Setup(84, 90, 40);
            var bassoon = b.Track("Bassoon", 4, GeneralMidiProgram.Bassoon).Setup(98, 70, 50);
            var perc = b.DrumTrack("Percussion").Setup(84, 64, 30);

            // Normal section (bars 0–7): bustling.
            for (var bar = 0; bar < Bars; bar++)
            {
                var x = b.Bar(bar);
                var c = ch[bar];
                bass.Bass(x, c, "R:1 5:1 8:1 5:1", Comp.N("Bb1"), 88);
                var v = Comp.Voice(marimba, c, Comp.N("D4"), Comp.N("D5") + 3, 3);
                int[] pat = { 0, 2, 1, 2, 0, 2, 1, 2 };
                for (var i = 0; i < 8; i++) marimba.Note(x + i * 0.5, 0.3, v[pat[i]] + (i == 6 ? 12 : 0), i % 2 == 0 ? 84 : 64);
                foreach (var beat in new[] { 0.5, 1.5, 2.5, 3.5 }) pizz.Pad(x + beat, 0.3, c, Comp.N("F3"), Comp.N("D4") + 3, 62, 3);
                perc.At(x, d =>
                {
                    d.Drums("x.xxx.xxx.xxx.x.", GeneralMidiDrum.Tambourine, 0, 0.25, 58);
                    d.Drums("....x.......x...", GeneralMidiDrum.HandClap, 0, 0.25, 70);
                    d.Drums("x..x..x.x.......", GeneralMidiDrum.LowConga, 0, 0.25, 72);
                });
            }
            clar.Line(0,
                "F5:0.5 Bb5:0.5 D6:1 C6:0.5 Bb5:0.5 A5:1 | G5:0.5 Bb5:0.5 D6:1 Bb5:1 G5:1 | G5:0.5 Bb5:0.5 Eb6:1 D6:0.5 C6:0.5 Bb5:1 | A5:1.5 Bb5:0.5 C6:2 |" +
                "D6:0.5 C6:0.5 Bb5:0.5 F5:0.5 D5:1 F5:1 | G5:0.5 Bb5:0.5 Eb6:0.5 D6:0.5 C6:1 G5:1 | Eb5:0.5 G5:0.5 C6:0.5 Bb5:0.5 A5:1 Eb6:1 | D6:2 C6:1 A5:1", 90, 0.85);

            // Suspicious variation (bars 8–15): same harmony, minor colours, sneaking bassoon, muted marimba.
            string[] sus = { "Bbm", "Gbmaj7/Bb", "Ebm", "F7", "Bbm", "Ebm", "Gb", "F7" };
            for (var bar = 0; bar < Bars; bar++)
            {
                var x = b.Bar(Bars + bar);
                var c = sus[bar];
                bass.Bass(x, c, "R:0.5 r:0.5 R:0.5 r:0.5 5:0.5 r:0.5 R:0.5 r:0.5", Comp.N("Bb1"), 78, 0.5);
                var v = Comp.Voice(pizz, c, Comp.N("F3"), Comp.N("D4") + 3, 3);
                pizz.Note(x + 1, 0.3, v[0], 60).Note(x + 1, 0.3, v[2], 58).Note(x + 3, 0.3, v[1], 56);
                marimba.Note(x + 2.5, 0.2, Comp.BassNote(c, Comp.N("Bb4")), 46);
                perc.At(x, d =>
                {
                    d.Drums("x.......x.......", GeneralMidiDrum.LowConga, 0, 0.25, 54);
                    d.Drums("......x.......x.", GeneralMidiDrum.SideStick, 0, 0.25, 50);
                });
            }
            bassoon.Line(b.Bar(Bars),
                "Bb2:0.5 r:0.5 Db3:0.5 r:0.5 F3:1 E3:0.5 F3:0.5 | Gb3:1.5 F3:0.5 Db3:2 | Eb3:0.5 r:0.5 Gb3:0.5 r:0.5 Bb3:1 A3:0.5 Bb3:0.5 | C4:1 A3:1 F3:2 |" +
                "Bb2:0.5 Db3:0.5 F3:0.5 Bb3:0.5 A3:1 F3:1 | Gb3:0.5 Eb3:0.5 Bb2:1 r:2 | Db3:0.5 r:0.5 Gb3:0.5 r:0.5 Bb3:1 Db4:1 | C4:2 A3:1 F3:1", 86, 0.8);
            return b;
        }

        // ---------------------------------------------------------------------------------------
        public static MidiBuilder Tavern()
        {
            string[] ch = { "Dm", "C", "Bb", "A", "Dm", "F", "Gm", "A7" };
            var b = NewSong("Tavern", -1, true);
            for (var i = 0; i < Bars; i += 2)
            {
                b.Marker(b.Bar(i), $"t{i} decision hook:bard keep enable:5");
                b.Marker(b.Bar(i), $"t{i}quiet hook:bard=0 keep disable:5");
            }
            b.LengthBars(Bars);

            var bass = b.Track("Bass", 0, GeneralMidiProgram.AcousticBass).Setup(100, 64, 25);
            var gtr = b.Track("Guitar", 1, GeneralMidiProgram.AcousticGuitarSteel).Setup(80, 44, 40);
            var fiddle = b.Track("Fiddle", 2, GeneralMidiProgram.Fiddle).Setup(98, 80, 45);
            var bard = b.Track("Bard", 5, GeneralMidiProgram.Recorder).Setup(92, 30, 60);
            var drums = b.DrumTrack("Bodhran").Setup(90, 64, 30);
            for (var bar = 0; bar < Bars; bar++)
            {
                var x = b.Bar(bar);
                var c = bar == 6 ? "Gm" : ch[bar];
                bass.Bass(x, ch[bar], bar == 6 ? "R:2 A1:2" : "R:1 5:1 R:1 5:1", Comp.N("D2"), 92);
                // down-up strumming
                for (var i = 0; i < 8; i++)
                {
                    var cc = bar == 6 && i >= 4 ? "A7" : c;
                    var v = Comp.Voice(gtr, cc, Comp.N("D3"), Comp.N("D4") + 4, 4);
                    for (var k = 0; k < v.Length; k++) gtr.Note(x + i * 0.5 + (i % 2 == 0 ? k : v.Length - 1 - k) * 0.012, 0.35, v[k], i % 2 == 0 ? 76 : 56);
                }
                drums.At(x, d =>
                {
                    d.Drums("x..x..x.x..x..x.", GeneralMidiDrum.LowFloorTom, 0, 0.25, 84);
                    d.Drums("....x.......x...", GeneralMidiDrum.HighFloorTom, 0, 0.25, 70);
                    d.Drums("x.x.x.x.x.x.x.x.", GeneralMidiDrum.Tambourine, 0, 0.25, 46);
                });
            }
            fiddle.Line(0,
                "D5:0.5 E5:0.5 F5:0.5 D5:0.5 A5:1 F5:1 | G5:0.5 F5:0.5 E5:0.5 C5:0.5 E5:1 G5:1 | F5:0.5 E5:0.5 D5:0.5 Bb4:0.5 D5:1 F5:1 | E5:0.5 F5:0.5 E5:0.5 C#5:0.5 A4:2 |" +
                "D5:0.5 F5:0.5 A5:0.5 D6:0.5 C6:1 A5:1 | C6:0.5 A5:0.5 F5:0.5 A5:0.5 C6:1 F5:1 | G5:0.5 Bb5:0.5 A5:0.5 G5:0.5 E5:0.5 F5:0.5 G5:0.5 C#5:0.5 | D5:2 A4:1 D5:1", 92, 0.85);
            bard.Line(0,
                "F5:2 A5:2 | E5:2 G5:2 | D5:2 F5:2 | C#5:2 E5:2 | A5:4 | A5:2 C6:2 | Bb5:2 A5:2 | F5:4", 80, 0.97);
            return b;
        }

        // ---------------------------------------------------------------------------------------
        public static MidiBuilder Lighthouse()
        {
            string[] ch = { "Am", "Fmaj7", "C", "G", "Am", "Fmaj7", "Dm7", "E7" };
            var b = NewSong("Lighthouse", 0, true);
            for (var i = 0; i < Bars; i += 2)
            {
                b.Marker(b.Bar(i), $"l{i} decision hook:beam keep enable:4");
                b.Marker(b.Bar(i), $"l{i}dark hook:beam=0 keep disable:4");
            }
            b.LengthBars(Bars);

            var bass = b.Track("Cello", 0, GeneralMidiProgram.Cello).Setup(90, 60, 70);
            var pad = b.Track("Pad", 1, GeneralMidiProgram.PadWarm).Setup(76, 50, 90);
            var cel = b.Track("Celesta", 2, GeneralMidiProgram.Celesta).Setup(96, 78, 90);
            var harp = b.Track("Harp", 3, GeneralMidiProgram.OrchestralHarp).Setup(78, 40, 80);
            var beam = b.Track("Beam", 4, GeneralMidiProgram.Glockenspiel).Setup(74, 100, 100);
            for (var bar = 0; bar < Bars; bar++)
            {
                var x = b.Bar(bar);
                var c = ch[bar];
                bass.Bass(x, c, "R:4", Comp.N("A1") + 12, 76, 0.98);
                pad.Pad(x, 4, c, Comp.N("E3"), Comp.N("C5"), 54);
                harp.Arp(x, c, Comp.N("A2"), new[] { 0, 1, 2, 3, 4, 3, 2, 1 }, 0.5, 58, 1.0);
                // the lighthouse beam: a slow sweep of high fifths
                beam.Note(x, 1.5, Comp.BassNote(c, Comp.N("A5")), 70).Note(x + 2, 1.5, Comp.BassNote(c, Comp.N("A5")) + 7, 60);
            }
            cel.Line(0,
                "E5:1 A5:1 B5:1 C6:1 | A5:3 G5:1 | E5:1 G5:1 C6:1 B5:1 | D6:2 B5:2 |" +
                "C6:1 B5:1 A5:1 E5:1 | F5:2 E5:1 C5:1 | D5:1 F5:1 A5:1 C6:1 | B5:2 G#5:2", 84, 0.95);
            return b;
        }

        // ---------------------------------------------------------------------------------------
        private static readonly Dictionary<string, (string Tonic, string Dominant, GeneralMidiProgram Lead)> Keys =
            new Dictionary<string, (string, string, GeneralMidiProgram)>
            {
                { "Harbour", ("F", "C7", GeneralMidiProgram.Accordion) },
                { "Market", ("Bb", "F7", GeneralMidiProgram.Clarinet) },
                { "Tavern", ("Dm", "A7", GeneralMidiProgram.Fiddle) },
                { "Lighthouse", ("Am", "E7", GeneralMidiProgram.Celesta) },
            };

        /// <summary>The neighbouring pairs that get composed bridges (both directions).</summary>
        public static readonly (string A, string B)[] Neighbours =
        {
            ("Harbour", "Market"), ("Market", "Tavern"), ("Harbour", "Lighthouse"), ("Tavern", "Lighthouse"),
        };

        /// <summary>A one-bar bridge: the departure's tonic, then the destination's dominant with a run into its key.</summary>
        public static MidiBuilder Bridge(string from, string to)
        {
            var f = Keys[from];
            var t = Keys[to];
            Comp.Reset();
            var b = new MidiBuilder(480).Title(from + " to " + to).Tempo(Bpm).TimeSignature(4, 4);
            b.LengthBars(1);
            var bass = b.Track("Bass", 0, GeneralMidiProgram.AcousticBass).Setup(96, 64, 30);
            bass.Bass(0, f.Tonic, "R:2", Comp.N("D2") - 2, 90).Bass(2, t.Dominant, "R:1 5:1", Comp.N("D2") - 2, 92);
            var pad = b.Track("Strings", 1, GeneralMidiProgram.StringEnsemble2).Setup(80, 50, 70);
            pad.Pad(0, 2, f.Tonic, Comp.N("F3"), Comp.N("D5"), 64).Pad(2, 2, t.Dominant, Comp.N("F3"), Comp.N("D5"), 70);
            var lead = b.Track("Lead", 2, t.Lead).Setup(92, 72, 60);
            lead.Arp(0, f.Tonic, Comp.N("C5"), new[] { 0, 1, 2, 3 }, 0.5, 80);
            lead.Arp(2, t.Dominant, Comp.N("G4"), new[] { 1, 2, 3, 4 }, 0.5, 84);
            var d = b.DrumTrack().Setup(80);
            d.Drums("x.......x...x.xx", GeneralMidiDrum.LowFloorTom, 0, 0.25, 70).Drums("............x.x.", GeneralMidiDrum.Tambourine, 0, 0.25, 60);
            return b;
        }
    }
}
