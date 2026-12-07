// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>General MIDI Level 1 instrument families (8 programs each).</summary>
    public enum GeneralMidiFamily
    {
        /// <summary>Programs 0–7.</summary>
        Piano,
        /// <summary>Programs 8–15.</summary>
        ChromaticPercussion,
        /// <summary>Programs 16–23.</summary>
        Organ,
        /// <summary>Programs 24–31.</summary>
        Guitar,
        /// <summary>Programs 32–39.</summary>
        Bass,
        /// <summary>Programs 40–47.</summary>
        Strings,
        /// <summary>Programs 48–55.</summary>
        Ensemble,
        /// <summary>Programs 56–63.</summary>
        Brass,
        /// <summary>Programs 64–71.</summary>
        Reed,
        /// <summary>Programs 72–79.</summary>
        Pipe,
        /// <summary>Programs 80–87.</summary>
        SynthLead,
        /// <summary>Programs 88–95.</summary>
        SynthPad,
        /// <summary>Programs 96–103.</summary>
        SynthEffects,
        /// <summary>Programs 104–111.</summary>
        Ethnic,
        /// <summary>Programs 112–119.</summary>
        Percussive,
        /// <summary>Programs 120–127.</summary>
        SoundEffects,
    }

    /// <summary>General MIDI Level 1 programs (zero-based program numbers).</summary>
    public enum GeneralMidiProgram : byte
    {
#pragma warning disable CS1591 // names are self-describing; see GeneralMidi.ProgramNames for display strings
        AcousticGrandPiano, BrightAcousticPiano, ElectricGrandPiano, HonkyTonkPiano, ElectricPiano1, ElectricPiano2, Harpsichord, Clavinet,
        Celesta, Glockenspiel, MusicBox, Vibraphone, Marimba, Xylophone, TubularBells, Dulcimer,
        DrawbarOrgan, PercussiveOrgan, RockOrgan, ChurchOrgan, ReedOrgan, Accordion, Harmonica, TangoAccordion,
        AcousticGuitarNylon, AcousticGuitarSteel, ElectricGuitarJazz, ElectricGuitarClean, ElectricGuitarMuted, OverdrivenGuitar, DistortionGuitar, GuitarHarmonics,
        AcousticBass, ElectricBassFinger, ElectricBassPick, FretlessBass, SlapBass1, SlapBass2, SynthBass1, SynthBass2,
        Violin, Viola, Cello, Contrabass, TremoloStrings, PizzicatoStrings, OrchestralHarp, Timpani,
        StringEnsemble1, StringEnsemble2, SynthStrings1, SynthStrings2, ChoirAahs, VoiceOohs, SynthVoice, OrchestraHit,
        Trumpet, Trombone, Tuba, MutedTrumpet, FrenchHorn, BrassSection, SynthBrass1, SynthBrass2,
        SopranoSax, AltoSax, TenorSax, BaritoneSax, Oboe, EnglishHorn, Bassoon, Clarinet,
        Piccolo, Flute, Recorder, PanFlute, BlownBottle, Shakuhachi, Whistle, Ocarina,
        LeadSquare, LeadSawtooth, LeadCalliope, LeadChiff, LeadCharang, LeadVoice, LeadFifths, LeadBassAndLead,
        PadNewAge, PadWarm, PadPolysynth, PadChoir, PadBowed, PadMetallic, PadHalo, PadSweep,
        FxRain, FxSoundtrack, FxCrystal, FxAtmosphere, FxBrightness, FxGoblins, FxEchoes, FxSciFi,
        Sitar, Banjo, Shamisen, Koto, Kalimba, Bagpipe, Fiddle, Shanai,
        TinkleBell, Agogo, SteelDrums, Woodblock, TaikoDrum, MelodicTom, SynthDrum, ReverseCymbal,
        GuitarFretNoise, BreathNoise, Seashore, BirdTweet, TelephoneRing, Helicopter, Applause, Gunshot,
#pragma warning restore CS1591
    }

    /// <summary>General MIDI percussion keys on channel 10 (GM Level 1 range 35–81 plus common GM2/GS extensions).</summary>
    public enum GeneralMidiDrum : byte
    {
#pragma warning disable CS1591
        HighQ = 27, Slap = 28, ScratchPush = 29, ScratchPull = 30, Sticks = 31, SquareClick = 32, MetronomeClick = 33, MetronomeBell = 34,
        AcousticBassDrum = 35, BassDrum1 = 36, SideStick = 37, AcousticSnare = 38, HandClap = 39, ElectricSnare = 40,
        LowFloorTom = 41, ClosedHiHat = 42, HighFloorTom = 43, PedalHiHat = 44, LowTom = 45, OpenHiHat = 46,
        LowMidTom = 47, HiMidTom = 48, CrashCymbal1 = 49, HighTom = 50, RideCymbal1 = 51, ChineseCymbal = 52,
        RideBell = 53, Tambourine = 54, SplashCymbal = 55, Cowbell = 56, CrashCymbal2 = 57, Vibraslap = 58,
        RideCymbal2 = 59, HiBongo = 60, LowBongo = 61, MuteHiConga = 62, OpenHiConga = 63, LowConga = 64,
        HighTimbale = 65, LowTimbale = 66, HighAgogo = 67, LowAgogo = 68, Cabasa = 69, Maracas = 70,
        ShortWhistle = 71, LongWhistle = 72, ShortGuiro = 73, LongGuiro = 74, Claves = 75, HiWoodBlock = 76,
        LowWoodBlock = 77, MuteCuica = 78, OpenCuica = 79, MuteTriangle = 80, OpenTriangle = 81,
        Shaker = 82, JingleBell = 83, Belltree = 84, Castanets = 85, MuteSurdo = 86, OpenSurdo = 87,
#pragma warning restore CS1591
    }

    /// <summary>
    /// General MIDI name tables: the 128 program names, the 16 families and the percussion key map,
    /// plus short drum aliases ("kick", "snare", "hat"...) for <see cref="MidiBuilder"/> drum patterns.
    /// </summary>
    public static class GeneralMidi
    {
        /// <summary>The GM percussion channel (zero-based; "channel 10").</summary>
        public const int PercussionChannel = 9;

        /// <summary>Lowest key with a drum name in <see cref="GetDrumName"/>.</summary>
        public const int FirstDrumKey = 27;

        /// <summary>Highest key with a drum name in <see cref="GetDrumName"/>.</summary>
        public const int LastDrumKey = 87;

        private static readonly string[] Programs =
        {
            "Acoustic Grand Piano", "Bright Acoustic Piano", "Electric Grand Piano", "Honky-tonk Piano",
            "Electric Piano 1", "Electric Piano 2", "Harpsichord", "Clavinet",
            "Celesta", "Glockenspiel", "Music Box", "Vibraphone", "Marimba", "Xylophone", "Tubular Bells", "Dulcimer",
            "Drawbar Organ", "Percussive Organ", "Rock Organ", "Church Organ", "Reed Organ", "Accordion", "Harmonica", "Tango Accordion",
            "Acoustic Guitar (nylon)", "Acoustic Guitar (steel)", "Electric Guitar (jazz)", "Electric Guitar (clean)",
            "Electric Guitar (muted)", "Overdriven Guitar", "Distortion Guitar", "Guitar Harmonics",
            "Acoustic Bass", "Electric Bass (finger)", "Electric Bass (pick)", "Fretless Bass",
            "Slap Bass 1", "Slap Bass 2", "Synth Bass 1", "Synth Bass 2",
            "Violin", "Viola", "Cello", "Contrabass", "Tremolo Strings", "Pizzicato Strings", "Orchestral Harp", "Timpani",
            "String Ensemble 1", "String Ensemble 2", "Synth Strings 1", "Synth Strings 2",
            "Choir Aahs", "Voice Oohs", "Synth Voice", "Orchestra Hit",
            "Trumpet", "Trombone", "Tuba", "Muted Trumpet", "French Horn", "Brass Section", "Synth Brass 1", "Synth Brass 2",
            "Soprano Sax", "Alto Sax", "Tenor Sax", "Baritone Sax", "Oboe", "English Horn", "Bassoon", "Clarinet",
            "Piccolo", "Flute", "Recorder", "Pan Flute", "Blown Bottle", "Shakuhachi", "Whistle", "Ocarina",
            "Lead 1 (square)", "Lead 2 (sawtooth)", "Lead 3 (calliope)", "Lead 4 (chiff)",
            "Lead 5 (charang)", "Lead 6 (voice)", "Lead 7 (fifths)", "Lead 8 (bass + lead)",
            "Pad 1 (new age)", "Pad 2 (warm)", "Pad 3 (polysynth)", "Pad 4 (choir)",
            "Pad 5 (bowed)", "Pad 6 (metallic)", "Pad 7 (halo)", "Pad 8 (sweep)",
            "FX 1 (rain)", "FX 2 (soundtrack)", "FX 3 (crystal)", "FX 4 (atmosphere)",
            "FX 5 (brightness)", "FX 6 (goblins)", "FX 7 (echoes)", "FX 8 (sci-fi)",
            "Sitar", "Banjo", "Shamisen", "Koto", "Kalimba", "Bagpipe", "Fiddle", "Shanai",
            "Tinkle Bell", "Agogo", "Steel Drums", "Woodblock", "Taiko Drum", "Melodic Tom", "Synth Drum", "Reverse Cymbal",
            "Guitar Fret Noise", "Breath Noise", "Seashore", "Bird Tweet", "Telephone Ring", "Helicopter", "Applause", "Gunshot",
        };

        private static readonly string[] Families =
        {
            "Piano", "Chromatic Percussion", "Organ", "Guitar", "Bass", "Strings", "Ensemble", "Brass",
            "Reed", "Pipe", "Synth Lead", "Synth Pad", "Synth Effects", "Ethnic", "Percussive", "Sound Effects",
        };

        private static readonly string[] Drums =
        {
            "High Q", "Slap", "Scratch Push", "Scratch Pull", "Sticks", "Square Click", "Metronome Click", "Metronome Bell",
            "Acoustic Bass Drum", "Bass Drum 1", "Side Stick", "Acoustic Snare", "Hand Clap", "Electric Snare",
            "Low Floor Tom", "Closed Hi-Hat", "High Floor Tom", "Pedal Hi-Hat", "Low Tom", "Open Hi-Hat",
            "Low-Mid Tom", "Hi-Mid Tom", "Crash Cymbal 1", "High Tom", "Ride Cymbal 1", "Chinese Cymbal",
            "Ride Bell", "Tambourine", "Splash Cymbal", "Cowbell", "Crash Cymbal 2", "Vibraslap",
            "Ride Cymbal 2", "Hi Bongo", "Low Bongo", "Mute Hi Conga", "Open Hi Conga", "Low Conga",
            "High Timbale", "Low Timbale", "High Agogo", "Low Agogo", "Cabasa", "Maracas",
            "Short Whistle", "Long Whistle", "Short Guiro", "Long Guiro", "Claves", "Hi Wood Block",
            "Low Wood Block", "Mute Cuica", "Open Cuica", "Mute Triangle", "Open Triangle",
            "Shaker", "Jingle Bell", "Belltree", "Castanets", "Mute Surdo", "Open Surdo",
        };

        private static readonly Dictionary<string, int> DrumAliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "kick", 36 }, { "bd", 36 }, { "bass", 36 }, { "kick2", 35 },
            { "snare", 38 }, { "sd", 38 }, { "snare2", 40 }, { "rim", 37 }, { "sidestick", 37 }, { "clap", 39 },
            { "hat", 42 }, { "hh", 42 }, { "closedhat", 42 }, { "chh", 42 }, { "openhat", 46 }, { "ohh", 46 }, { "pedalhat", 44 }, { "phh", 44 },
            { "crash", 49 }, { "crash2", 57 }, { "ride", 51 }, { "ride2", 59 }, { "ridebell", 53 }, { "china", 52 }, { "splash", 55 },
            { "tom1", 50 }, { "hightom", 50 }, { "tom2", 48 }, { "midtom", 47 }, { "tom3", 45 }, { "lowtom", 45 },
            { "floortom", 41 }, { "tom4", 43 },
            { "tambourine", 54 }, { "cowbell", 56 }, { "shaker", 82 }, { "maracas", 70 }, { "cabasa", 69 }, { "claves", 75 },
            { "woodblock", 76 }, { "triangle", 81 }, { "mutetriangle", 80 }, { "bongo", 60 }, { "lowbongo", 61 },
            { "conga", 63 }, { "lowconga", 64 }, { "timbale", 65 }, { "agogo", 67 }, { "guiro", 74 }, { "whistle", 72 },
            { "vibraslap", 58 }, { "castanets", 85 }, { "sticks", 31 }, { "click", 33 },
        };

        /// <summary>The 128 program names, index = zero-based program number.</summary>
        public static IReadOnlyList<string> ProgramNames => Programs;

        /// <summary>The 16 family names, index = program / 8.</summary>
        public static IReadOnlyList<string> FamilyNames => Families;

        /// <summary>Name of a zero-based program, e.g. 0 → "Acoustic Grand Piano". Out-of-range values give "Program N".</summary>
        public static string GetProgramName(int program) =>
            program >= 0 && program < 128 ? Programs[program] : $"Program {program}";

        /// <summary>Name of a program enum value.</summary>
        public static string GetProgramName(GeneralMidiProgram program) => Programs[(int)program];

        /// <summary>Family of a zero-based program.</summary>
        public static GeneralMidiFamily GetFamily(int program) => (GeneralMidiFamily)((program & 127) / 8);

        /// <summary>Family name of a zero-based program, e.g. 33 → "Bass".</summary>
        public static string GetFamilyName(int program) => Families[(program & 127) / 8];

        /// <summary>Name of a percussion key (27–87), e.g. 36 → "Bass Drum 1"; null outside the table.</summary>
        public static string GetDrumName(int key) =>
            key >= FirstDrumKey && key <= LastDrumKey ? Drums[key - FirstDrumKey] : null;

        /// <summary>
        /// A display name for a note: the drum name on the percussion channel (if known), otherwise the
        /// note name ("C4").
        /// </summary>
        public static string GetNoteDisplayName(int channel, int note)
        {
            if (channel == PercussionChannel)
            {
                var d = GetDrumName(note);
                if (d != null) return d;
            }
            return MidiNote.ToName(note);
        }

        /// <summary>
        /// Resolves a drum by alias ("kick", "snare", "hat", "openhat", "crash", "ride", "tom1"…), by GM name
        /// ("Closed Hi-Hat", case-insensitive), by note name ("F#2") or by number ("42").
        /// </summary>
        public static bool TryGetDrumKey(string name, out int key)
        {
            key = 0;
            if (string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            if (DrumAliases.TryGetValue(name, out key)) return true;
            for (var i = 0; i < Drums.Length; i++)
            {
                if (string.Equals(Drums[i], name, StringComparison.OrdinalIgnoreCase)) { key = i + FirstDrumKey; return true; }
            }
            if (Enum.TryParse<GeneralMidiDrum>(name.Replace(" ", "").Replace("-", ""), true, out var d)) { key = (int)d; return true; }
            return NoteName.TryParse(name, out key);
        }

        /// <summary>Resolves a drum key or throws <see cref="ArgumentException"/>.</summary>
        public static int GetDrumKey(string name)
        {
            if (!TryGetDrumKey(name, out var k)) throw new ArgumentException($"Unknown drum '{name}'.", nameof(name));
            return k;
        }

        /// <summary>
        /// Finds a program by name: exact match first, then the first program whose name contains
        /// <paramref name="name"/> (case-insensitive). Returns −1 if none.
        /// </summary>
        public static int FindProgram(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return -1;
            for (var i = 0; i < 128; i++) if (string.Equals(Programs[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            for (var i = 0; i < 128; i++) if (Programs[i].IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return i;
            return -1;
        }
    }
}
