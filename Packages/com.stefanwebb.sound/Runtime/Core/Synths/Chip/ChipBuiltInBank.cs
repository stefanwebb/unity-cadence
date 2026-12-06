// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;

namespace StefanWebb.Sound.Synths.Chip
{
    /// <summary>
    /// The built-in "Sonority Chip" instrument set: 33 original tracker-style instruments (leads, arps,
    /// basses, pads, keys, bells, effects), a noise/triangle drum kit covering the General MIDI
    /// percussion keys 35–81, and a GM program map so any General MIDI file plays sensibly.
    /// All instruments were designed for this package.
    /// </summary>
    public static class ChipBuiltInBank
    {
        /// <summary>Name of the built-in set.</summary>
        public const string SetName = "Sonority Chip";

        /// <summary>Instrument indices of the built-in set, in order.</summary>
        public static class Index
        {
            /// <summary>50% pulse lead with delayed vibrato.</summary>
            public const int SquareLead = 0;
            /// <summary>25% pulse lead.</summary>
            public const int PulseLead = 1;
            /// <summary>12.5% pulse lead.</summary>
            public const int ThinLead = 2;
            /// <summary>Duty-sweeping (PWM-style) lead.</summary>
            public const int PwmLead = 3;
            /// <summary>Lead with a volume-macro echo.</summary>
            public const int EchoLead = 4;
            /// <summary>Sawtooth wavetable lead.</summary>
            public const int WaveLead = 5;
            /// <summary>Gritty wavetable lead.</summary>
            public const int BuzzLead = 6;
            /// <summary>Triangle flute with vibrato.</summary>
            public const int Flute = 7;
            /// <summary>Fast major-chord arpeggio (0, 4, 7).</summary>
            public const int MajorArp = 8;
            /// <summary>Fast minor-chord arpeggio (0, 3, 7).</summary>
            public const int MinorArp = 9;
            /// <summary>Octave arpeggio (0, 12).</summary>
            public const int OctaveArp = 10;
            /// <summary>Power-chord arpeggio (0, 7, 12).</summary>
            public const int PowerArp = 11;
            /// <summary>Triangle bass.</summary>
            public const int TriangleBass = 12;
            /// <summary>25% pulse bass.</summary>
            public const int PulseBass = 13;
            /// <summary>Plucked, decaying pulse bass.</summary>
            public const int PluckBass = 14;
            /// <summary>Wavetable bass.</summary>
            public const int WaveBass = 15;
            /// <summary>Bass with an octave "slap" on the first tick.</summary>
            public const int SlapBass = 16;
            /// <summary>Slow pulse pad with release tail.</summary>
            public const int SoftPad = 17;
            /// <summary>Slow wavetable string pad.</summary>
            public const int WavePad = 18;
            /// <summary>Wavetable organ.</summary>
            public const int Organ = 19;
            /// <summary>Twinkling pulse bell.</summary>
            public const int ChimeBell = 20;
            /// <summary>Sine glockenspiel.</summary>
            public const int Glockenspiel = 21;
            /// <summary>Bell-wave music box.</summary>
            public const int MusicBox = 22;
            /// <summary>Pulse piano (duty 50% → 25%).</summary>
            public const int Piano = 23;
            /// <summary>12.5% harpsichord.</summary>
            public const int Harpsichord = 24;
            /// <summary>Guitar pluck with duty sweep.</summary>
            public const int GuitarPluck = 25;
            /// <summary>Brass stab with a pitch scoop.</summary>
            public const int BrassStab = 26;
            /// <summary>Short pizzicato.</summary>
            public const int Pizzicato = 27;
            /// <summary>Falling laser zap.</summary>
            public const int Laser = 28;
            /// <summary>Looping siren sweep.</summary>
            public const int SweepFx = 29;
            /// <summary>Swelling noise wind.</summary>
            public const int NoiseWind = 30;
            /// <summary>Explosion / noise burst.</summary>
            public const int NoiseBurst = 31;
            /// <summary>Short-mode metallic noise hiss.</summary>
            public const int MetalHiss = 32;
        }

        /// <summary>Creates a fresh copy of the built-in set (safe to edit).</summary>
        public static ChipInstrumentSet Create()
        {
            var set = new ChipInstrumentSet
            {
                Name = SetName,
                Instruments = CreateInstruments(),
                ProgramMap = CreateGmProgramMap(),
                DrumKit = CreateDrumKit(),
            };
            return set;
        }

        private static ChipMacro M(params int[] steps) => new ChipMacro(steps);
        private static ChipMacro Loop(int loop, params int[] steps) => new ChipMacro(steps, loop);

        private static ChipInstrument Make(string name, ChipWaveform wave, ChipDuty duty, ChipMacro vol, float gain = 1f)
        {
            return new ChipInstrument(name, wave) { Duty = duty, VolumeMacro = vol ?? new ChipMacro(), Gain = gain };
        }

        /// <summary>Creates the 33 melodic instruments in <see cref="Index"/> order.</summary>
        public static List<ChipInstrument> CreateInstruments()
        {
            var list = new List<ChipInstrument>();
            var leadVol = M(15, 14, 13, 12, 11, 11, 10);

            // 0 Square Lead
            var i0 = Make("Square Lead", ChipWaveform.Pulse, ChipDuty.Half, leadVol.Clone());
            i0.VibratoDepth = 20f; i0.VibratoRate = 5.5f; i0.VibratoDelay = 18;
            list.Add(i0);

            // 1 Pulse Lead
            var i1 = Make("Pulse Lead", ChipWaveform.Pulse, ChipDuty.Quarter, leadVol.Clone());
            i1.VibratoDepth = 18f; i1.VibratoDelay = 20;
            list.Add(i1);

            // 2 Thin Lead
            var i2 = Make("Thin Lead", ChipWaveform.Pulse, ChipDuty.Eighth, M(14, 13, 12, 12, 11), 1.1f);
            i2.VibratoDepth = 15f; i2.VibratoDelay = 24;
            list.Add(i2);

            // 3 PWM Lead: duty cycles 12.5 → 25 → 50 → 25 and round again
            var i3 = Make("PWM Lead", ChipWaveform.Pulse, ChipDuty.Quarter, M(13, 13, 12, 12, 11));
            i3.DutyMacro = new ChipMacro(new[] { 0, 1, 2, 1 }, 0, -1, 4);
            i3.VibratoDepth = 12f; i3.VibratoDelay = 20;
            list.Add(i3);

            // 4 Echo Lead: the volume macro plays a hit plus two quieter repeats
            var i4 = Make("Echo Lead", ChipWaveform.Pulse, ChipDuty.Quarter,
                M(15, 13, 11, 9, 7, 5, 4, 3, 2, 1, 0, 0, 0, 8, 7, 5, 4, 3, 2, 1, 0, 0, 0, 4, 3, 2, 2, 1, 1, 0));
            list.Add(i4);

            // 5 Wave Lead (saw)
            var i5 = Make("Wave Lead", ChipWaveform.Wavetable, ChipDuty.Half, M(15, 15, 14, 13, 12), 0.9f);
            i5.Wavetable = ChipWavetables.Saw();
            i5.VibratoDepth = 18f; i5.VibratoDelay = 16;
            list.Add(i5);

            // 6 Buzz Lead
            var i6 = Make("Buzz Lead", ChipWaveform.Wavetable, ChipDuty.Half, M(15, 14, 13, 12), 0.85f);
            i6.Wavetable = ChipWavetables.Buzz();
            i6.VibratoDepth = 25f; i6.VibratoRate = 6f; i6.VibratoDelay = 12;
            i6.PitchMacro = M(-40, -20, -10, 0);
            list.Add(i6);

            // 7 Flute (triangle)
            var i7 = Make("Flute", ChipWaveform.Triangle, ChipDuty.Half, M(9, 12, 14, 15, 15, 14), 0.8f);
            i7.VibratoDepth = 16f; i7.VibratoRate = 5f; i7.VibratoDelay = 20;
            i7.PitchMacro = M(-25, -10, 0);
            list.Add(i7);

            // 8–11 Arpeggios: the classic one-step-per-frame chord arpeggio
            var arpVol = M(14, 13, 12, 12, 11, 11, 10);
            var i8 = Make("Major Arp", ChipWaveform.Pulse, ChipDuty.Quarter, arpVol.Clone(), 0.9f);
            i8.ArpeggioMacro = Loop(0, 0, 4, 7);
            list.Add(i8);
            var i9 = Make("Minor Arp", ChipWaveform.Pulse, ChipDuty.Quarter, arpVol.Clone(), 0.9f);
            i9.ArpeggioMacro = Loop(0, 0, 3, 7);
            list.Add(i9);
            var i10 = Make("Octave Arp", ChipWaveform.Pulse, ChipDuty.Eighth, arpVol.Clone(), 0.95f);
            i10.ArpeggioMacro = Loop(0, 0, 12);
            list.Add(i10);
            var i11 = Make("Power Arp", ChipWaveform.Pulse, ChipDuty.Half, arpVol.Clone(), 0.9f);
            i11.ArpeggioMacro = Loop(0, 0, 7, 12);
            list.Add(i11);

            // 12 Triangle Bass
            var i12 = Make("Triangle Bass", ChipWaveform.Triangle, ChipDuty.Half, M(15), 0.85f);
            i12.ReleaseTicks = 3;
            list.Add(i12);

            // 13 Pulse Bass
            var i13 = Make("Pulse Bass", ChipWaveform.Pulse, ChipDuty.Quarter, M(15, 14, 13, 12, 12, 11), 0.95f);
            i13.ReleaseTicks = 3;
            list.Add(i13);

            // 14 Pluck Bass
            var i14 = Make("Pluck Bass", ChipWaveform.Pulse, ChipDuty.Half,
                M(15, 13, 12, 11, 10, 9, 8, 8, 7, 7, 6, 6, 5, 5, 5, 4), 1f);
            i14.DutyMacro = M(1, 1, 2);
            i14.ReleaseTicks = 3;
            list.Add(i14);

            // 15 Wave Bass
            var i15 = Make("Wave Bass", ChipWaveform.Wavetable, ChipDuty.Half, M(15, 15, 14, 13, 13, 12), 1f);
            i15.Wavetable = ChipWavetables.Bass();
            i15.ReleaseTicks = 3;
            list.Add(i15);

            // 16 Slap Bass: an octave blip on the first tick, then the note
            var i16 = Make("Slap Bass", ChipWaveform.Pulse, ChipDuty.Eighth, M(15, 14, 12, 11, 10, 9, 9, 8, 8, 7), 1.05f);
            i16.ArpeggioMacro = M(12, 12, 0);
            i16.DutyMacro = M(2, 1, 0);
            i16.ReleaseTicks = 3;
            list.Add(i16);

            // 17 Soft Pad: slow attack held at the release point, then a tail on key-up
            var i17 = Make("Soft Pad", ChipWaveform.Pulse, ChipDuty.Half,
                new ChipMacro(new[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, 9, 2), 0.8f);
            i17.VibratoDepth = 10f; i17.VibratoRate = 4.5f;
            i17.DutyMacro = new ChipMacro(new[] { 2, 1 }, 0, -1, 30);
            list.Add(i17);

            // 18 Wave Pad (strings)
            var i18 = Make("Wave Pad", ChipWaveform.Wavetable, ChipDuty.Half,
                new ChipMacro(new[] { 3, 5, 7, 9, 11, 12, 13, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, 7, 2), 0.85f);
            i18.Wavetable = ChipWavetables.Soft();
            i18.VibratoDepth = 12f; i18.VibratoRate = 5f; i18.VibratoDelay = 10;
            list.Add(i18);

            // 19 Organ
            var i19 = Make("Organ", ChipWaveform.Wavetable, ChipDuty.Half, M(13), 0.9f);
            i19.Wavetable = ChipWavetables.Organ();
            i19.ReleaseTicks = 2;
            list.Add(i19);

            var bellVol = new ChipMacro(new[] { 15, 13, 12, 11, 10, 9, 8, 8, 7, 7, 6, 6, 5, 5, 5, 4, 4, 4, 3, 3, 3, 2, 2, 2, 2, 1, 1, 1, 1, 0 }, -1, -1, 2);

            // 20 Chime Bell
            var i20 = Make("Chime Bell", ChipWaveform.Pulse, ChipDuty.Eighth, bellVol.Clone(), 0.9f);
            i20.ArpeggioMacro = M(12, 0, 12, 0, 0);
            i20.ReleaseTicks = 20;
            list.Add(i20);

            // 21 Glockenspiel
            var i21 = Make("Glockenspiel", ChipWaveform.Wavetable, ChipDuty.Half,
                new ChipMacro(new[] { 15, 12, 10, 8, 7, 6, 5, 4, 3, 3, 2, 2, 1, 1, 0 }, -1, -1, 2), 1f);
            i21.Wavetable = ChipWavetables.Sine();
            i21.ReleaseTicks = 12;
            list.Add(i21);

            // 22 Music Box
            var i22 = Make("Music Box", ChipWaveform.Wavetable, ChipDuty.Half, bellVol.Clone(), 1f);
            i22.Wavetable = ChipWavetables.Bell();
            i22.ReleaseTicks = 20;
            list.Add(i22);

            // 23 Piano
            var i23 = Make("Piano", ChipWaveform.Pulse, ChipDuty.Half,
                new ChipMacro(new[] { 15, 13, 12, 11, 10, 10, 9, 9, 8, 8, 8, 7, 7, 7, 6, 6, 6, 5, 5, 5, 4 }, -1, -1, 2), 0.95f);
            i23.DutyMacro = M(2, 2, 2, 1);
            i23.ReleaseTicks = 5;
            list.Add(i23);

            // 24 Harpsichord
            var i24 = Make("Harpsichord", ChipWaveform.Pulse, ChipDuty.Eighth,
                new ChipMacro(new[] { 15, 12, 10, 9, 8, 7, 6, 6, 5, 5, 4, 4, 3 }, -1, -1, 2), 1.05f);
            i24.ReleaseTicks = 3;
            list.Add(i24);

            // 25 Guitar Pluck
            var i25 = Make("Guitar Pluck", ChipWaveform.Pulse, ChipDuty.Half,
                new ChipMacro(new[] { 15, 13, 11, 10, 9, 8, 7, 6, 6, 5, 5, 4 }, -1, -1, 2), 1f);
            i25.DutyMacro = M(0, 1, 1, 2);
            i25.ReleaseTicks = 4;
            list.Add(i25);

            // 26 Brass Stab: a quick pitch scoop into the note
            var i26 = Make("Brass Stab", ChipWaveform.Pulse, ChipDuty.Quarter, M(11, 14, 15, 14, 13, 12, 12, 11), 0.95f);
            i26.PitchMacro = M(-150, -90, -50, -20, -5, 0);
            i26.DutyMacro = M(2, 1);
            i26.VibratoDepth = 10f; i26.VibratoDelay = 24;
            list.Add(i26);

            // 27 Pizzicato
            list.Add(Make("Pizzicato", ChipWaveform.Pulse, ChipDuty.Half, M(15, 12, 9, 7, 5, 4, 3, 2, 1, 0), 1f));

            // 28 Laser: relative pitch macro falls 120 cents per tick
            var i28 = Make("Laser", ChipWaveform.Pulse, ChipDuty.Eighth, M(15, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0), 0.9f);
            i28.PitchMacro = Loop(1, 0, -120);
            i28.PitchMacroRelative = true;
            list.Add(i28);

            // 29 Sweep FX: looping one-octave siren sweep
            var i29 = Make("Sweep FX", ChipWaveform.Pulse, ChipDuty.Quarter, M(12), 0.85f);
            i29.PitchMacro = Loop(0, 0, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 1100, 1200);
            list.Add(i29);

            // 30 Noise Wind
            var i30 = Make("Noise Wind", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, 8, 3), 1.25f);
            i30.VibratoDepth = 300f; i30.VibratoRate = 0.7f;
            list.Add(i30);

            // 31 Noise Burst (explosion)
            var i31 = Make("Noise Burst", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 15, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, -1, 3), 0.9f);
            i31.PitchMacro = Loop(1, 0, -60);
            i31.PitchMacroRelative = true;
            list.Add(i31);

            // 32 Metal Hiss (short-mode noise)
            var i32 = Make("Metal Hiss", ChipWaveform.Noise, ChipDuty.Half, new ChipMacro(new[] { 12, 10, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, -1, 2), 1.1f);
            i32.NoiseShortMode = true;
            list.Add(i32);

            return list;
        }

        /// <summary>
        /// The General MIDI fallback map: for each GM program 0–127 the index of the closest built-in instrument
        /// (see <see cref="Index"/>).
        /// </summary>
        public static int[] CreateGmProgramMap()
        {
            return new[]
            {
                // 0–7 pianos
                Index.Piano, Index.Piano, Index.Piano, Index.Piano, Index.ChimeBell, Index.ChimeBell, Index.Harpsichord, Index.Harpsichord,
                // 8–15 chromatic percussion
                Index.MusicBox, Index.Glockenspiel, Index.MusicBox, Index.Glockenspiel, Index.Glockenspiel, Index.Glockenspiel, Index.ChimeBell, Index.Harpsichord,
                // 16–23 organs, accordion, harmonica
                Index.Organ, Index.Organ, Index.Organ, Index.Organ, Index.Organ, Index.PwmLead, Index.ThinLead, Index.PwmLead,
                // 24–31 guitars
                Index.GuitarPluck, Index.GuitarPluck, Index.GuitarPluck, Index.GuitarPluck, Index.Pizzicato, Index.BuzzLead, Index.BuzzLead, Index.ChimeBell,
                // 32–39 basses
                Index.TriangleBass, Index.TriangleBass, Index.PulseBass, Index.WaveBass, Index.SlapBass, Index.SlapBass, Index.PulseBass, Index.WaveBass,
                // 40–47 strings, harp, timpani
                Index.WaveLead, Index.WaveLead, Index.WaveLead, Index.WaveBass, Index.WavePad, Index.Pizzicato, Index.GuitarPluck, Index.TriangleBass,
                // 48–55 ensembles, choirs, orchestra hit
                Index.WavePad, Index.WavePad, Index.SoftPad, Index.SoftPad, Index.SoftPad, Index.SoftPad, Index.SoftPad, Index.BrassStab,
                // 56–63 brass
                Index.PulseLead, Index.PulseLead, Index.PulseBass, Index.ThinLead, Index.WaveLead, Index.BrassStab, Index.BrassStab, Index.BrassStab,
                // 64–71 reeds (a clarinet is square-ish, so it gets the square lead)
                Index.PwmLead, Index.PwmLead, Index.PwmLead, Index.PwmLead, Index.ThinLead, Index.ThinLead, Index.ThinLead, Index.SquareLead,
                // 72–79 pipes
                Index.Flute, Index.Flute, Index.Flute, Index.Flute, Index.Flute, Index.Flute, Index.Flute, Index.Flute,
                // 80–87 synth leads
                Index.SquareLead, Index.WaveLead, Index.Flute, Index.ThinLead, Index.BuzzLead, Index.SoftPad, Index.PowerArp, Index.PulseBass,
                // 88–95 synth pads
                Index.WavePad, Index.SoftPad, Index.PwmLead, Index.SoftPad, Index.WavePad, Index.ChimeBell, Index.SoftPad, Index.WavePad,
                // 96–103 synth effects
                Index.NoiseWind, Index.WavePad, Index.ChimeBell, Index.WavePad, Index.ChimeBell, Index.SweepFx, Index.EchoLead, Index.SweepFx,
                // 104–111 ethnic
                Index.GuitarPluck, Index.GuitarPluck, Index.GuitarPluck, Index.GuitarPluck, Index.MusicBox, Index.PwmLead, Index.WaveLead, Index.ThinLead,
                // 112–119 percussive
                Index.ChimeBell, Index.Glockenspiel, Index.Glockenspiel, Index.Pizzicato, Index.TriangleBass, Index.TriangleBass, Index.Laser, Index.NoiseWind,
                // 120–127 sound effects
                Index.MetalHiss, Index.NoiseWind, Index.NoiseWind, Index.SweepFx, Index.OctaveArp, Index.MetalHiss, Index.NoiseWind, Index.NoiseBurst,
            };
        }

        /// <summary>Drum sound indices in the built-in kit.</summary>
        private static class D
        {
            public const int Kick = 0, KickClick = 1, SnareNoise = 2, SnareBody = 3, ClosedHat = 4, OpenHat = 5, PedalHat = 6,
                Crash = 7, Ride = 8, Tom = 9, Clap = 10, Rim = 11, Cowbell = 12, Shaker = 13, Bongo = 14, Whistle = 15,
                Woodblock = 16, MetalTriangle = 17, Guiro = 18, Cuica = 19, Vibraslap = 20, Splash = 21, Agogo = 22;
        }

        private static int N(int noiseIndex) => ChipTables.NoteForNoiseIndex(noiseIndex);

        /// <summary>Creates the built-in noise/triangle drum kit with GM key map 35–81.</summary>
        public static ChipDrumKit CreateDrumKit()
        {
            var kit = new ChipDrumKit { Name = "Sonority Chip Kit" };
            var s = kit.Sounds;

            var kick = Make("Kick", ChipWaveform.Triangle, ChipDuty.Half, M(15, 15, 15, 15, 14, 12, 10, 8, 0), 1.2f);
            kick.PitchMacro = M(0, -500, -900, -1300, -1700, -2000, -2200, -2400);
            s.Add(kick);
            s.Add(Make("Kick Click", ChipWaveform.Noise, ChipDuty.Half, M(15, 7, 0), 0.8f));
            s.Add(Make("Snare Noise", ChipWaveform.Noise, ChipDuty.Half, M(15, 13, 11, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0), 1f));
            var snareBody = Make("Snare Body", ChipWaveform.Triangle, ChipDuty.Half, M(15, 15, 10, 0), 0.9f);
            snareBody.PitchMacro = M(0, -300, -600, -900);
            s.Add(snareBody);
            s.Add(Make("Closed Hat", ChipWaveform.Noise, ChipDuty.Half, M(12, 8, 5, 3, 1, 0), 0.7f));
            s.Add(Make("Open Hat", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 12, 11, 10, 9, 8, 7, 6, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0 }, -1, -1, 2), 0.7f));
            s.Add(Make("Pedal Hat", ChipWaveform.Noise, ChipDuty.Half, M(9, 6, 3, 1, 0), 0.7f));
            s.Add(Make("Crash", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, -1, 4), 0.75f));
            var ride = Make("Ride", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 10, 9, 8, 7, 7, 6, 6, 5, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0 }, -1, -1, 3), 0.7f);
            ride.NoiseShortMode = true;
            s.Add(ride);
            var tom = Make("Tom", ChipWaveform.Triangle, ChipDuty.Half, M(15, 15, 15, 15, 15, 14, 12, 10, 0), 1f);
            tom.PitchMacro = M(0, -100, -200, -300, -400, -500, -600, -700, -800);
            s.Add(tom);
            s.Add(Make("Clap", ChipWaveform.Noise, ChipDuty.Half, M(15, 0, 14, 0, 13, 10, 8, 6, 4, 3, 2, 1, 0), 0.9f));
            var rim = Make("Rim", ChipWaveform.Noise, ChipDuty.Half, M(14, 6, 0), 0.9f);
            rim.NoiseShortMode = true;
            s.Add(rim);
            var cowbell = Make("Cowbell", ChipWaveform.Pulse, ChipDuty.Half, M(13, 12, 10, 8, 6, 5, 4, 3, 2, 1, 0), 0.7f);
            cowbell.ArpeggioMacro = Loop(0, 0, 7);
            s.Add(cowbell);
            s.Add(Make("Shaker", ChipWaveform.Noise, ChipDuty.Half, M(8, 6, 10, 7, 5, 3, 2, 1, 0), 0.7f));
            var bongo = Make("Bongo", ChipWaveform.Triangle, ChipDuty.Half, M(15, 15, 15, 0), 0.9f);
            bongo.PitchMacro = M(0, -150, -300);
            s.Add(bongo);
            var whistle = Make("Whistle", ChipWaveform.Pulse, ChipDuty.Half,
                new ChipMacro(new[] { 10, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 10, 6, 0 }, -1, -1, 2), 0.6f);
            whistle.VibratoDepth = 30f; whistle.VibratoRate = 9f;
            s.Add(whistle);
            var wood = Make("Woodblock", ChipWaveform.Triangle, ChipDuty.Half, M(15, 15, 0), 0.9f);
            s.Add(wood);
            s.Add(Make("Metal Triangle", ChipWaveform.Pulse, ChipDuty.Eighth,
                new ChipMacro(new[] { 11, 10, 9, 8, 7, 6, 6, 5, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0 }, -1, -1, 3), 0.55f));
            s.Add(Make("Guiro", ChipWaveform.Noise, ChipDuty.Half, M(10, 3, 10, 3, 10, 3, 10, 3, 8, 2, 6, 0), 0.7f));
            var cuica = Make("Cuica", ChipWaveform.Triangle, ChipDuty.Half, M(15, 15, 15, 15, 15, 0), 0.8f);
            cuica.PitchMacro = M(0, 200, 400, 500, 400);
            s.Add(cuica);
            var vibraslap = Make("Vibraslap", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 12, 4, 11, 4, 10, 3, 9, 3, 8, 2, 7, 2, 6, 1, 5, 1, 4, 0 }, -1, -1, 2), 0.7f);
            vibraslap.NoiseShortMode = true;
            s.Add(vibraslap);
            s.Add(Make("Splash", ChipWaveform.Noise, ChipDuty.Half,
                new ChipMacro(new[] { 13, 12, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, -1, -1, 2), 0.7f));
            s.Add(Make("Agogo", ChipWaveform.Pulse, ChipDuty.Quarter, M(13, 10, 6, 3, 0), 0.65f));

            var k = kit.Keys;
            k.Add(new ChipDrumKey(35, D.Kick, 45, D.KickClick, N(9)));
            k.Add(new ChipDrumKey(36, D.Kick, 50, D.KickClick, N(9)));
            k.Add(new ChipDrumKey(37, D.Rim, N(3)));
            k.Add(new ChipDrumKey(38, D.SnareNoise, N(5), D.SnareBody, 55));
            k.Add(new ChipDrumKey(39, D.Clap, N(4), -1, 60, 0.1f));
            k.Add(new ChipDrumKey(40, D.SnareNoise, N(4), D.SnareBody, 58));
            k.Add(new ChipDrumKey(41, D.Tom, 43, -1, 60, -0.4f));
            k.Add(new ChipDrumKey(42, D.ClosedHat, N(1), -1, 60, 0.3f));
            k.Add(new ChipDrumKey(43, D.Tom, 47, -1, 60, -0.3f));
            k.Add(new ChipDrumKey(44, D.PedalHat, N(2), -1, 60, 0.3f));
            k.Add(new ChipDrumKey(45, D.Tom, 50, -1, 60, -0.15f));
            k.Add(new ChipDrumKey(46, D.OpenHat, N(1), -1, 60, 0.3f));
            k.Add(new ChipDrumKey(47, D.Tom, 53));
            k.Add(new ChipDrumKey(48, D.Tom, 57, -1, 60, 0.15f));
            k.Add(new ChipDrumKey(49, D.Crash, N(3), -1, 60, -0.3f));
            k.Add(new ChipDrumKey(50, D.Tom, 60, -1, 60, 0.3f));
            k.Add(new ChipDrumKey(51, D.Ride, N(2), -1, 60, 0.35f));
            k.Add(new ChipDrumKey(52, D.Splash, N(4), -1, 60, -0.35f));
            k.Add(new ChipDrumKey(53, D.MetalTriangle, 84, -1, 60, 0.35f, 0.9f));
            k.Add(new ChipDrumKey(54, D.Shaker, N(0), -1, 60, 0.2f));
            k.Add(new ChipDrumKey(55, D.Splash, N(2), -1, 60, -0.25f));
            k.Add(new ChipDrumKey(56, D.Cowbell, 79, -1, 60, 0.2f));
            k.Add(new ChipDrumKey(57, D.Crash, N(2), -1, 60, 0.3f));
            k.Add(new ChipDrumKey(58, D.Vibraslap, N(3)));
            k.Add(new ChipDrumKey(59, D.Ride, N(3), -1, 60, 0.35f));
            k.Add(new ChipDrumKey(60, D.Bongo, 72, -1, 60, 0.25f));
            k.Add(new ChipDrumKey(61, D.Bongo, 67, -1, 60, 0.25f));
            k.Add(new ChipDrumKey(62, D.Bongo, 66, -1, 60, -0.25f, 0.8f));
            k.Add(new ChipDrumKey(63, D.Bongo, 64, -1, 60, -0.25f));
            k.Add(new ChipDrumKey(64, D.Bongo, 59, -1, 60, -0.25f));
            k.Add(new ChipDrumKey(65, D.Agogo, 72, -1, 60, 0.2f));
            k.Add(new ChipDrumKey(66, D.Agogo, 65, -1, 60, 0.2f));
            k.Add(new ChipDrumKey(67, D.Agogo, 84, -1, 60, -0.2f));
            k.Add(new ChipDrumKey(68, D.Agogo, 79, -1, 60, -0.2f));
            k.Add(new ChipDrumKey(69, D.Shaker, N(0), -1, 60, 0.3f, 0.7f));
            k.Add(new ChipDrumKey(70, D.ClosedHat, N(0), -1, 60, -0.3f, 0.8f));
            k.Add(new ChipDrumKey(71, D.Whistle, 84));
            k.Add(new ChipDrumKey(72, D.Whistle, 81));
            k.Add(new ChipDrumKey(73, D.Guiro, N(4)));
            k.Add(new ChipDrumKey(74, D.Guiro, N(5)));
            k.Add(new ChipDrumKey(75, D.Woodblock, 84, -1, 60, 0.3f));
            k.Add(new ChipDrumKey(76, D.Woodblock, 79, -1, 60, 0.2f));
            k.Add(new ChipDrumKey(77, D.Woodblock, 72, -1, 60, -0.2f));
            k.Add(new ChipDrumKey(78, D.Cuica, 70));
            k.Add(new ChipDrumKey(79, D.Cuica, 65));
            k.Add(new ChipDrumKey(80, D.Agogo, 100, -1, 60, 0.3f, 0.7f));
            k.Add(new ChipDrumKey(81, D.MetalTriangle, 96, -1, 60, 0.3f));
            return kit;
        }
    }
}
