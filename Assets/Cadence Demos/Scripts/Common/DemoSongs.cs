// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;

namespace Cadence.Demos
{
    /// <summary>
    /// Original demo compositions written in code with <see cref="MidiBuilder"/> (positions in beats,
    /// channels zero-based, channel 9 = drums). All General MIDI, so every synthesizer can play them.
    /// </summary>
    public static class DemoSongs
    {
        /// <summary>A song recipe.</summary>
        public sealed class Recipe
        {
            /// <summary>Title.</summary>
            public string Title;
            /// <summary>Style line.</summary>
            public string Style;
            /// <summary>Label of the synth it was written for (see the demo synth list).</summary>
            public string Synth;
            /// <summary>Builds the song.</summary>
            public Func<MidiBuilder> Build;
        }

        /// <summary>The library, in jukebox order.</summary>
        public static readonly Recipe[] Library =
        {
            new Recipe { Title = "Nebula Drift", Style = "Ambient pads and celesta, 76 bpm", Synth = "SoundFont", Build = NebulaDrift },
            new Recipe { Title = "Pixel Parade", Style = "Chiptune march, 140 bpm", Synth = "Chip", Build = PixelParade },
            new Recipe { Title = "Velvet Circuit", Style = "FM funk: slap bass, e-piano, brass, 104 bpm", Synth = "DX7", Build = VelvetCircuit },
            new Recipe { Title = "The Lighthouse Keeper", Style = "Adventure-game theme in 3/4, 92 bpm", Synth = "LA-like", Build = LighthouseKeeper },
            new Recipe { Title = "Overdrive Alley", Style = "AdLib-era rock, 150 bpm", Synth = "OPL3", Build = OverdriveAlley },
        };

        // ---- helpers -------------------------------------------------------------------------------

        private static int[] N(string notes)
        {
            var parts = notes.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var r = new int[parts.Length];
            for (var i = 0; i < parts.Length; i++) r[i] = NoteName.Parse(parts[i]);
            return r;
        }

        private static void Notes(MidiTrackBuilder t, double beat, double length, int[] notes, int velocity, int transpose = 0)
        {
            foreach (var n in notes) t.Note(beat, length, n + transpose, velocity);
        }

        // ---- Nebula Drift ----------------------------------------------------------------------------

        /// <summary>Slow ambient loop (8 bars) used in the hub.</summary>
        public static MidiBuilder NebulaDrift()
        {
            var s = new MidiBuilder().Title("Nebula Drift").Tempo(76).TimeSignature(4, 4).KeySignature(0);
            s.Marker(0, "Drift").Loop(0, s.Bar(8)).LengthBars(8);
            string[] voicings =
            {
                "F3 A3 C4 E4", "E3 G3 B3 D4", "D3 F3 A3 C4", "C3 E3 G3 B3",
                "A#2 D3 F3 A3", "A2 C3 E3 G3", "G2 A#2 D3 F3", "C3 F3 G3 A#3",
            };
            string[] bass = { "F2", "E2", "D2", "C2", "A#1", "A1", "G1", "C2" };

            var pad = s.Track("Warm Pad", 0, GeneralMidiProgram.PadWarm).Volume(0, 78).Reverb(0, 90).Chorus(0, 60);
            var ep = s.Track("E.Piano", 1, GeneralMidiProgram.ElectricPiano1).Volume(0, 80).Pan(0, 44).Reverb(0, 80);
            var bells = s.Track("Celesta", 2, GeneralMidiProgram.Celesta).Volume(0, 70).Pan(0, 84).Reverb(0, 110);
            var bs = s.Track("Fretless", 3, GeneralMidiProgram.FretlessBass).Volume(0, 92);
            var lead = s.Track("Vibes", 4, GeneralMidiProgram.Vibraphone).Volume(0, 76).Reverb(0, 100).Pan(0, 70);

            for (var bar = 0; bar < 8; bar++)
            {
                var b = s.Bar(bar);
                var v = N(voicings[bar]);
                pad.Chord(b, 3.95, v, 58);
                ep.Chord(b, 1.4, v, 52);
                ep.Chord(b + 2.5, 1.3, new[] { v[1], v[2], v[3] }, 44);
                bs.Note(b, 3.8, NoteName.Parse(bass[bar]), 80);
                var tones = new[] { v[0] + 24, v[1] + 24, v[2] + 24, v[3] + 24, v[0] + 36, v[3] + 24, v[2] + 24, v[1] + 24 };
                for (var i = 0; i < 8; i++) bells.Note(b + i * 0.5, 0.9, tones[i], i == 0 ? 56 : 40);
            }
            // A sparse vibraphone melody in the second half.
            lead.Melody(s.Bar(4), "D5:1.5 F5:0.5 A5:2 | C5:1.5 E5:0.5 G5:2 | A#4:1.5 D5:0.5 F5:1 G5:1 | E5:4", 66);
            return s;
        }

        // ---- Pixel Parade ----------------------------------------------------------------------------

        /// <summary>Chiptune march: 2-bar intro then an A/B loop with markers Intro, A, B.</summary>
        public static MidiBuilder PixelParade()
        {
            var s = new MidiBuilder().Title("Pixel Parade").Tempo(140).TimeSignature(4, 4).KeySignature(0);
            s.Marker(0, "Intro").Marker(s.Bar(2), "A").Marker(s.Bar(10), "B").Loop(s.Bar(2), s.Bar(18)).LengthBars(18);

            var lead = s.Track("Square Lead", 0, GeneralMidiProgram.LeadSquare).Volume(0, 100);
            var harm = s.Track("Pulse Chords", 1, GeneralMidiProgram.LeadSawtooth).Volume(0, 70).Pan(0, 40);
            var bass = s.Track("Triangle Bass", 2, GeneralMidiProgram.SynthBass1).Volume(0, 110);
            var arp = s.Track("Arp", 3, GeneralMidiProgram.Glockenspiel).Volume(0, 64).Pan(0, 88);
            var dr = s.DrumTrack();

            lead.Melody(s.Bar(2),
                "G4:0.5 C5:0.5 E5:0.5 G5:0.5 E5:1 C5:1 | D5:0.5 B4:0.5 D5:0.5 G5:0.5 F5:1 D5:1 | " +
                "C5:0.5 E5:0.5 A5:1 G5:0.5 E5:0.5 C5:1 | F5:0.75 E5:0.25 D5:0.5 C5:0.5 A4:2 | " +
                "G4:0.5 C5:0.5 E5:0.5 G5:0.5 C6:1 B5:0.5 A5:0.5 | G5:0.5 F5:0.5 E5:0.5 D5:0.5 B4:1 G4:1 | " +
                "A4:0.5 C5:0.5 F5:1 G4:0.5 B4:0.5 D5:1 | C5:1 G4:0.5 E4:0.5 C4:2");
            lead.Melody(s.Bar(10),
                "A5:1.5 G5:0.5 F5:1 C5:1 | E5:1.5 D5:0.5 C5:1 G4:1 | F5:0.5 E5:0.5 D5:0.5 E5:0.5 F5:1 A5:1 | G5:2 D5:1 B4:1 | " +
                "A5:1.5 G5:0.5 F5:1 A5:1 | C6:1.5 B5:0.5 G5:1 E5:1 | F5:1 D5:1 B4:1 D5:1 | C5:3 r:1");

            string[][] chords =
            {
                new[] { "C" }, new[] { "G" }, new[] { "Am" }, new[] { "F" }, new[] { "C" }, new[] { "G" }, new[] { "F", "G" }, new[] { "C" },
                new[] { "F" }, new[] { "C" }, new[] { "Dm" }, new[] { "G" }, new[] { "F" }, new[] { "C" }, new[] { "Dm", "G" }, new[] { "C" },
            };
            for (var i = 0; i < 16; i++)
            {
                var bar = s.Bar(2 + i);
                var seg = 4.0 / chords[i].Length;
                for (var c = 0; c < chords[i].Length; c++)
                {
                    var start = bar + c * seg;
                    var tones = Chord.Parse(chords[i][c], 4);
                    var root = Chord.Parse(chords[i][c], 2)[0];
                    for (var q = 0.0; q < seg - 0.01; q += 2)
                    {
                        bass.Note(start + q, 0.5, root, 110);
                        bass.Note(start + q + 1, 0.5, root + 7, 96);
                    }
                    for (var q = 0.5; q < seg; q += 1) Notes(harm, start + q, 0.25, tones, 64);
                    if (i >= 8)
                    {
                        var up = new[] { tones[0] + 12, tones[1] + 12, tones[2] + 12, tones[0] + 24 };
                        for (var k = 0; k < seg * 4; k++) arp.Note(start + k * 0.25, 0.2, up[k % 4], k % 4 == 0 ? 60 : 44);
                    }
                }
            }

            // Drums: snare-roll intro, march groove, fills every 4 bars.
            dr.Drums("x.x.x.x.x.x.xxxx", GeneralMidiDrum.AcousticSnare, 0, 0.25, 70);
            dr.Drums("xxxxxxxxXXXXXXXX", GeneralMidiDrum.AcousticSnare, s.Bar(1), 0.25, 90);
            dr.Drums("x...x...x...x...", GeneralMidiDrum.BassDrum1, s.Bar(1), 0.25, 100);
            for (var i = 0; i < 16; i++)
            {
                var b = s.Bar(2 + i);
                if (i % 8 == 0) dr.Hit(b, GeneralMidiDrum.CrashCymbal1, 110);
                dr.Drums("x...x...x...x...", GeneralMidiDrum.BassDrum1, b, 0.25, 105);
                dr.Drums("x.x.x.x.x.x.x.x.", GeneralMidiDrum.ClosedHiHat, b, 0.25, 70);
                if (i % 4 == 3) dr.Drums("....x...x.x.xxxx", GeneralMidiDrum.AcousticSnare, b, 0.25, 96);
                else dr.Drums("....x..o....x.oo", GeneralMidiDrum.AcousticSnare, b, 0.25, 96);
            }
            return s;
        }

        // ---- Velvet Circuit --------------------------------------------------------------------------

        /// <summary>FM funk groove: 8-bar A groove and an 8-bar B section with a brass melody.</summary>
        public static MidiBuilder VelvetCircuit()
        {
            var s = new MidiBuilder().Title("Velvet Circuit").Tempo(104).TimeSignature(4, 4).KeySignature(1, true);
            s.Marker(0, "Groove").Marker(s.Bar(8), "Bridge").Loop(0, s.Bar(16)).LengthBars(16);

            var ep = s.Track("E.Piano", 0, GeneralMidiProgram.ElectricPiano1).Volume(0, 92).Pan(0, 50).Chorus(0, 70).Reverb(0, 50);
            var bass = s.Track("Slap Bass", 1, GeneralMidiProgram.SlapBass1).Volume(0, 108);
            var brass = s.Track("Brass", 2, GeneralMidiProgram.BrassSection).Volume(0, 88).Pan(0, 76).Reverb(0, 60);
            var pad = s.Track("Pad", 3, GeneralMidiProgram.PadPolysynth).Volume(0, 60).Reverb(0, 90);
            var dr = s.DrumTrack();

            string[] voicings =
            {
                "E3 G3 B3 D4 F#4", "A2 G3 C#4 F#4", "E3 G3 B3 D4 F#4", "A2 G3 C#4 F#4",
                "C3 G3 B3 E4", "B2 D#3 A3 D4", "E3 G3 B3 D4 F#4", "A2 G3 C#4 F#4",
                "C3 G3 B3 E4", "D3 A3 D4 F#4", "B2 F#3 A3 D4", "E3 B3 D4 G4",
                "C3 G3 B3 E4", "D3 A3 D4 F#4", "B2 D#3 A3 F#4", "B2 D#3 A3 F#4",
            };
            string[] roots = { "E2", "A1", "E2", "A1", "C2", "B1", "E2", "A1", "C2", "D2", "B1", "E2", "C2", "D2", "B1", "B1" };
            // (offset, length, interval, velocity) of the slap pattern.
            double[,] slap =
            {
                { 0, 0.4, 0, 115 }, { 0.75, 0.2, 12, 92 }, { 1, 0.2, 0, 100 }, { 1.5, 0.2, 0, 70 }, { 1.75, 0.2, 10, 92 },
                { 2, 0.4, 0, 112 }, { 2.75, 0.2, 12, 100 }, { 3, 0.2, 7, 90 }, { 3.25, 0.2, 10, 88 }, { 3.5, 0.4, 12, 104 },
            };
            double[,] comp = { { 0, 0.4, 82 }, { 0.75, 0.2, 64 }, { 1.5, 0.4, 76 }, { 2.5, 0.2, 62 }, { 2.75, 0.5, 78 }, { 3.5, 0.3, 66 } };

            for (var bar = 0; bar < 16; bar++)
            {
                var b = s.Bar(bar);
                var v = N(voicings[bar]);
                var root = NoteName.Parse(roots[bar]);
                for (var i = 0; i < comp.GetLength(0); i++) Notes(ep, b + comp[i, 0], comp[i, 1], v, (int)comp[i, 2]);
                for (var i = 0; i < slap.GetLength(0); i++) bass.Note(b + slap[i, 0], slap[i, 1], root + (int)slap[i, 2], (int)slap[i, 3]);
                if (bar < 8 && bar % 2 == 1)
                {
                    var top = new[] { v[v.Length - 3] + 12, v[v.Length - 2] + 12, v[v.Length - 1] + 12 };
                    Notes(brass, b + 2.5, 0.25, top, 96);
                    Notes(brass, b + 3.5, 0.45, top, 110);
                }
                if (bar >= 8) pad.Chord(b, 3.9, v, 56);

                dr.Drums("x..x..x...x..x..", GeneralMidiDrum.BassDrum1, b, 0.25, 108);
                dr.Drums("....x..o.o..x..o", GeneralMidiDrum.AcousticSnare, b, 0.25, 104);
                dr.Drums("x.x.x.x.x.x.x...", GeneralMidiDrum.ClosedHiHat, b, 0.25, 86);
                dr.Drums(".o.o.o.o.o.o.o..", GeneralMidiDrum.ClosedHiHat, b, 0.25, 96);
                dr.Drums("..............x.", GeneralMidiDrum.OpenHiHat, b, 0.25, 80);
                if (bar % 8 == 0) dr.Hit(b, GeneralMidiDrum.CrashCymbal1, 100);
            }
            brass.Melody(s.Bar(8),
                "B4:0.5 G4:0.5 E4:1 r:0.5 G4:0.5 A4:0.5 B4:0.5 | A4:1.5 F#4:0.5 D4:1 r:1 | " +
                "F#4:0.5 A4:0.5 D5:1 C#5:0.5 B4:0.5 A4:1 | G4:2 r:2 | " +
                "B4:0.5 G4:0.5 E5:1 r:0.5 D5:0.5 C5:0.5 B4:0.5 | A4:1 B4:0.5 C5:0.5 D5:2 | " +
                "D#5:1 C5:0.5 B4:0.5 A4:1 F#4:1 | B4:2 r:2", 104);
            return s;
        }

        // ---- The Lighthouse Keeper ------------------------------------------------------------------

        /// <summary>A gentle adventure-game theme in 3/4 (flute, harp, strings, horn, timpani).</summary>
        public static MidiBuilder LighthouseKeeper()
        {
            var s = new MidiBuilder().Title("The Lighthouse Keeper").Tempo(92).TimeSignature(3, 4).KeySignature(-1, true);
            s.Marker(0, "Theme").Marker(s.Bar(8), "Bridge").Loop(0, s.Bar(16)).LengthBars(16);

            var flute = s.Track("Flute", 0, GeneralMidiProgram.Flute).Volume(0, 100).Reverb(0, 70).Pan(0, 72);
            var harp = s.Track("Harp", 1, GeneralMidiProgram.OrchestralHarp).Volume(0, 90).Reverb(0, 80).Pan(0, 44);
            var strings = s.Track("Strings", 2, GeneralMidiProgram.StringEnsemble1).Volume(0, 82).Reverb(0, 90);
            var horn = s.Track("Horn", 3, GeneralMidiProgram.FrenchHorn).Volume(0, 86).Reverb(0, 80).Pan(0, 56);
            var bass = s.Track("Pizzicato", 4, GeneralMidiProgram.PizzicatoStrings).Volume(0, 96);
            var timp = s.Track("Timpani", 5, GeneralMidiProgram.Timpani).Volume(0, 100);

            string[] chords = { "Dm", "A#", "F", "C", "Dm", "A#", "Gm", "A", "F", "C", "Dm", "A#", "Gm", "C", "A", "A7" };
            for (var bar = 0; bar < 16; bar++)
            {
                var b = s.Bar(bar);
                var c = Chord.Parse(chords[bar], 3);
                var root = c[0];
                var third = c[1] - c[0];
                var arp = new[] { root, root + 7, root + 12, root + 12 + third, root + 19, root + 12 + third };
                for (var i = 0; i < 6; i++) harp.Note(b + i * 0.5, 1.2, arp[i], i == 0 ? 84 : 66);
                bass.Note(b, 0.5, root - 12, 92);
                bass.Note(b + 2, 0.5, root - 5, 76);
                if (bar >= 4) strings.Chord(b, 2.95, new[] { root, c[1] + 12, c[2] + 12 }, bar >= 8 ? 76 : 64);
            }
            flute.Melody(0,
                "A4:1.5 D5:0.5 E5:0.5 F5:0.5 | F5:1 E5:0.5 D5:0.5 C5:1 | C5:1.5 A4:0.5 C5:0.5 F5:0.5 | E5:2 r:1 | " +
                "A4:1.5 D5:0.5 E5:0.5 F5:0.5 | G5:1 F5:0.5 E5:0.5 D5:1 | D5:1 A#4:0.5 C5:0.5 D5:1 | C#5:3 | " +
                "A5:1.5 G5:0.5 F5:1 | G5:1.5 F5:0.5 E5:1 | F5:1 E5:0.5 D5:0.5 A4:1 | D5:1.5 C5:0.5 A#4:1 | " +
                "A#4:1 D5:1 G5:1 | E5:1.5 F5:0.5 G5:1 | A5:2 G5:0.5 E5:0.5 | C#5:2 r:1", 96);
            horn.Melody(s.Bar(8), "F4:3 | E4:3 | D4:3 | D4:3 | D4:1.5 A#3:1.5 | C4:3 | C#4:3 | E4:3", 80);
            foreach (var bar in new[] { 0, 4, 8, 12 }) timp.Note(s.Bar(bar), 1.5, NoteName.Parse("D2"), 104);
            foreach (var bar in new[] { 7, 15 })
                for (var i = 0; i < 12; i++) timp.Note(s.Bar(bar) + i * 0.25, 0.25, NoteName.Parse("A1"), 50 + i * 5);
            return s;
        }

        // ---- Overdrive Alley ---------------------------------------------------------------------------

        /// <summary>Rock tune: riff, verse with lead, chorus (markers Riff, Verse, Chorus).</summary>
        public static MidiBuilder OverdriveAlley()
        {
            var s = new MidiBuilder().Title("Overdrive Alley").Tempo(150).TimeSignature(4, 4).KeySignature(0, true);
            s.Marker(0, "Riff").Marker(s.Bar(4), "Verse").Marker(s.Bar(8), "Chorus").Loop(0, s.Bar(16)).LengthBars(16);

            var gtr = s.Track("Rhythm Guitar", 0, GeneralMidiProgram.DistortionGuitar).Volume(0, 96).Pan(0, 40);
            var lead = s.Track("Lead Guitar", 1, GeneralMidiProgram.OverdrivenGuitar).Volume(0, 100).Pan(0, 84).Reverb(0, 50);
            var bass = s.Track("Bass", 2, GeneralMidiProgram.ElectricBassPick).Volume(0, 104);
            var organ = s.Track("Organ", 3, GeneralMidiProgram.RockOrgan).Volume(0, 70).Pan(0, 64);
            var dr = s.DrumTrack();

            for (var bar = 0; bar < 8; bar++)
            {
                var b = s.Bar(bar);
                if (bar % 2 == 0)
                {
                    gtr.Melody(b, "A2+E3+A3:0.5 A2+E3+A3:0.5 r:0.5 A2+E3+A3:0.5 C3+G3+C4:0.5 r:0.5 D3+A3+D4:1", 104);
                    bass.Drums("xxxx", NoteName.Parse("A1"), b, 0.5, 108);
                    bass.Drums("xx", NoteName.Parse("C2"), b + 2, 0.5, 104);
                    bass.Drums("xx", NoteName.Parse("D2"), b + 3, 0.5, 104);
                }
                else
                {
                    gtr.Melody(b, "F2+C3+F3:1 F2+C3+F3:0.5 G2+D3+G3:1 G2+D3+G3:0.5 G2+D3+G3:1", 104);
                    bass.Drums("xxx", NoteName.Parse("F1"), b, 0.5, 108);
                    bass.Drums("xxxxx", NoteName.Parse("G1"), b + 1.5, 0.5, 104);
                }
                dr.Drums("x.....x.x.x.....", GeneralMidiDrum.BassDrum1, b, 0.25, 112);
                dr.Drums("....x.......x...", GeneralMidiDrum.AcousticSnare, b, 0.25, 112);
                dr.Drums("x.x.x.x.x.x.x.x.", GeneralMidiDrum.ClosedHiHat, b, 0.25, 84);
            }
            dr.Hit(0, GeneralMidiDrum.CrashCymbal1, 110);
            dr.Drums("............xxxx", GeneralMidiDrum.AcousticSnare, s.Bar(7), 0.25, 100);
            lead.Melody(s.Bar(4),
                "E5:0.5 D5:0.5 C5:0.5 D5:0.5 E5:1 A5:1 | G5:0.5 F5:0.5 E5:0.5 D5:0.5 E5:2 | " +
                "C5:0.5 D5:0.5 E5:0.5 G5:0.5 A5:1.5 G5:0.5 | F5:1 E5:1 D5:1 B4:1", 104);

            string[] chorus = { "F", "C", "G", "Am", "F", "C", "G", "E" };
            for (var i = 0; i < 8; i++)
            {
                var b = s.Bar(8 + i);
                var c = Chord.Parse(chorus[i], 2);
                var root = c[0];
                if (root < 40) root += 12;
                var power = new[] { root, root + 7, root + 12 };
                foreach (var off in new[] { 0.0, 0.5, 1.0, 1.5, 2.0, 2.5, 3.0, 3.5 }) Notes(gtr, b + off, off % 1 == 0 ? 0.45 : 0.3, power, off % 1 == 0 ? 108 : 86);
                bass.Drums("xxxxxxxx", c[0] - 12 < 28 ? c[0] : c[0] - 12, b, 0.5, 106);
                organ.Chord(b, 3.9, Chord.Parse(chorus[i], 4), 64);
                dr.Drums("x...x...x...x...", GeneralMidiDrum.BassDrum1, b, 0.25, 112);
                dr.Drums("....x.......x...", GeneralMidiDrum.AcousticSnare, b, 0.25, 114);
                dr.Drums("x.x.x.x.x.x.x.x.", GeneralMidiDrum.RideCymbal1, b, 0.25, 80);
                if (i % 2 == 0) dr.Hit(b, GeneralMidiDrum.CrashCymbal1, 108);
            }
            dr.Drums("........xxxxXXXX", GeneralMidiDrum.AcousticSnare, s.Bar(15), 0.25, 104);
            lead.Melody(s.Bar(8),
                "A4:1 C5:1 F5:1.5 E5:0.5 | E5:1 D5:0.5 C5:0.5 G4:2 | B4:1 D5:1 G5:1.5 F5:0.5 | E5:3 r:1 | " +
                "A5:1 G5:0.5 F5:0.5 E5:1 C5:1 | G5:1.5 E5:0.5 C5:1 E5:1 | D5:1 B4:0.5 G4:0.5 B4:1 D5:1 | " +
                "E5:0.5 F5:0.5 E5:0.5 D5:0.5 B4:1 G#4:1", 108);
            return s;
        }
    }
}
