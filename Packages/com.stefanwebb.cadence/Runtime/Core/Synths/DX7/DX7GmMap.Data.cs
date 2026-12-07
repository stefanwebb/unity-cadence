// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.DX7
{
    public static partial class DX7GmMap
    {
        // Built-in voice indices. Bank 0 = "Cadence FM 1", bank 1 = "Cadence FM 2".
        private const byte TineEp = 0, BellEp = 1, FmPiano = 2, Harpsichord = 3, Clavinet = 4, PipeOrgan = 5,
            RockOrgan = 6, Marimba = 7, Vibes = 8, Glocken = 9, TubeBells = 10, Crystal = 11, Kalimba = 12,
            SteelDrum = 13, Harp = 14, Koto = 15, SlapBass = 16, SynthBass = 17, BrassSect = 18, SoloBrass = 19,
            Strings = 20, ChoirPad = 21, SweepPad = 22, Flute = 23, Reed = 24, SynthLead = 25, SyncLead = 26,
            LogDrum = 27, FmKick = 28, MetalHit = 29, LaserZap = 30, ElecBass = 31;

        private const byte B2 = 32; // bank 1 offset (bank << 5)
        private const byte NylonGtr = B2 + 0, CleanGtr = B2 + 1, DistGtr = B2 + 2, Fretless = B2 + 3, Pizzicato = B2 + 4,
            OrchHit = B2 + 5, Accordion = B2 + 6, PanFlute = B2 + 7, Sax = B2 + 8, Timpani = B2 + 9, MusicBox = B2 + 10,
            SquareLead = B2 + 11, PolySynth = B2 + 12, WarmPad = B2 + 13, SpacePad = B2 + 14, Sitar = B2 + 15,
            PowerUp = B2 + 16, Coin = B2 + 17, Explosion = B2 + 18, Alarm = B2 + 19, Wind = B2 + 20, Bubbles = B2 + 21,
            Kick = B2 + 22, Snare = B2 + 23, ClosedHat = B2 + 24, OpenHat = B2 + 25, Tom = B2 + 26, Clap = B2 + 27,
            Crash = B2 + 28, Ride = B2 + 29, Cowbell = B2 + 30, Woodblock = B2 + 31;

        // bank << 5 | voice, indexed by GM program 0–127
        private static readonly byte[] Melodic =
        {
            // Piano
            FmPiano, FmPiano, FmPiano, FmPiano, TineEp, BellEp, Harpsichord, Clavinet,
            // Chromatic percussion
            MusicBox, Glocken, MusicBox, Vibes, Marimba, Marimba, TubeBells, Koto,
            // Organ
            RockOrgan, RockOrgan, RockOrgan, PipeOrgan, Accordion, Accordion, Reed, Accordion,
            // Guitar
            NylonGtr, CleanGtr, CleanGtr, CleanGtr, CleanGtr, DistGtr, DistGtr, CleanGtr,
            // Bass
            ElecBass, ElecBass, ElecBass, Fretless, SlapBass, SlapBass, SynthBass, SynthBass,
            // Strings
            Strings, Strings, Strings, Strings, Strings, Pizzicato, Harp, Timpani,
            // Ensemble
            Strings, Strings, WarmPad, WarmPad, ChoirPad, ChoirPad, ChoirPad, OrchHit,
            // Brass
            SoloBrass, SoloBrass, SoloBrass, SoloBrass, BrassSect, BrassSect, PolySynth, PolySynth,
            // Reed
            Sax, Sax, Sax, Sax, Reed, Reed, Reed, Reed,
            // Pipe
            Flute, Flute, Flute, PanFlute, PanFlute, PanFlute, Flute, Flute,
            // Synth lead
            SquareLead, SynthLead, Flute, PanFlute, SyncLead, ChoirPad, SynthLead, SynthLead,
            // Synth pad
            SpacePad, WarmPad, PolySynth, ChoirPad, SweepPad, SweepPad, SpacePad, SweepPad,
            // Synth effects
            Crystal, SpacePad, Crystal, SpacePad, Crystal, Wind, SpacePad, LaserZap,
            // Ethnic
            Sitar, Koto, Koto, Koto, Kalimba, Accordion, Strings, Reed,
            // Percussive
            Crystal, SteelDrum, SteelDrum, Woodblock, Tom, Tom, Tom, Crash,
            // Sound effects
            ClosedHat, Wind, Wind, Bubbles, Alarm, Explosion, Wind, Explosion,
        };

        private static ushort D(byte patch, int pitch) =>
            (ushort)(0x8000 | ((patch >> 5) << 13) | ((patch & 31) << 8) | (pitch & 127));

        // 0 = none, else 0x8000 | bank << 13 | voice << 8 | pitch note; indexed by GM percussion key
        private static readonly ushort[] Drums = BuildDrums();

        private static ushort[] BuildDrums()
        {
            var d = new ushort[128];
            d[35] = D(Kick, 36); d[36] = D(Kick, 36);
            d[37] = D(Woodblock, 81);                       // side stick
            d[38] = D(Snare, 60); d[40] = D(Snare, 60);
            d[39] = D(Clap, 60);
            d[41] = D(Tom, 43); d[43] = D(Tom, 46); d[45] = D(Tom, 50);
            d[47] = D(Tom, 53); d[48] = D(Tom, 57); d[50] = D(Tom, 60);
            d[42] = D(ClosedHat, 60); d[44] = D(ClosedHat, 60); d[46] = D(OpenHat, 60);
            d[49] = D(Crash, 60); d[52] = D(Crash, 60); d[55] = D(Crash, 60); d[57] = D(Crash, 60);
            d[51] = D(Ride, 60); d[53] = D(Ride, 60); d[59] = D(Ride, 60);
            d[54] = D(ClosedHat, 60);                       // tambourine
            d[56] = D(Cowbell, 60);
            d[60] = D(Tom, 72); d[61] = D(Tom, 67);         // bongos
            d[62] = D(Tom, 69); d[63] = D(Tom, 66); d[64] = D(Tom, 62); // congas
            d[65] = D(Tom, 74); d[66] = D(Tom, 70);         // timbales
            d[67] = D(Woodblock, 91); d[68] = D(Woodblock, 86); // agogo
            d[69] = D(ClosedHat, 60); d[70] = D(ClosedHat, 60); // cabasa, maracas
            d[75] = D(Woodblock, 96);                       // claves
            d[76] = D(Woodblock, 84); d[77] = D(Woodblock, 79);
            d[80] = D(Glocken, 96); d[81] = D(Glocken, 96); // triangle
            return d;
        }
    }
}
