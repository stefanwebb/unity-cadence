// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>
    /// The 128 preset timbres (group A = 0–63, group B = 64–127). The instrument names follow the
    /// MT-32's standard instrument list; every parameter design is original, approximating each
    /// instrument in the LA style (PCM attack transients and loops combined with synth partials).
    /// </summary>
    public static partial class MT32Presets
    {
        /// <summary>The standard MT-32 instrument names, index = program number 0–127.</summary>
        public static readonly string[] Names =
        {
            "AcouPiano1", "AcouPiano2", "AcouPiano3", "ElecPiano1", "ElecPiano2", "ElecPiano3", "ElecPiano4", "Honkytonk",
            "Elec Org 1", "Elec Org 2", "Elec Org 3", "Elec Org 4", "Pipe Org 1", "Pipe Org 2", "Pipe Org 3", "Accordion",
            "Harpsi 1", "Harpsi 2", "Harpsi 3", "Clavi 1", "Clavi 2", "Clavi 3", "Celesta 1", "Celesta 2",
            "Syn Brass1", "Syn Brass2", "Syn Brass3", "Syn Brass4", "Syn Bass 1", "Syn Bass 2", "Syn Bass 3", "Syn Bass 4",
            "Fantasy", "Harmo Pan", "Chorale", "Glasses", "Soundtrack", "Atmosphere", "Warm Bell", "Funny Vox",
            "Echo Bell", "Ice Rain", "Oboe 2001", "Echo Pan", "DoctorSolo", "Schooldaze", "Bellsinger", "SquareWave",
            "Str Sect 1", "Str Sect 2", "Str Sect 3", "Pizzicato", "Violin 1", "Violin 2", "Cello 1", "Cello 2",
            "Contrabass", "Harp 1", "Harp 2", "Guitar 1", "Guitar 2", "Elec Gtr 1", "Elec Gtr 2", "Sitar",
            "Acou Bass1", "Acou Bass2", "Elec Bass1", "Elec Bass2", "Slap Bass1", "Slap Bass2", "Fretless 1", "Fretless 2",
            "Flute 1", "Flute 2", "Piccolo 1", "Piccolo 2", "Recorder", "Pan Pipes", "Sax 1", "Sax 2",
            "Sax 3", "Sax 4", "Clarinet 1", "Clarinet 2", "Oboe", "Engl Horn", "Bassoon", "Harmonica",
            "Trumpet 1", "Trumpet 2", "Trombone 1", "Trombone 2", "Fr Horn 1", "Fr Horn 2", "Tuba", "Brs Sect 1",
            "Brs Sect 2", "Vibe 1", "Vibe 2", "Syn Mallet", "Windbell", "Glock", "Tube Bell", "Xylophone",
            "Marimba", "Koto", "Sho", "Shakuhachi", "Whistle 1", "Whistle 2", "BottleBlow", "BreathPipe",
            "Timpani", "MelodicTom", "Deep Snare", "Elec Perc1", "Elec Perc2", "Taiko", "Taiko Rim", "Cymbal",
            "Castanets", "Triangle", "Orche Hit", "Telephone", "Bird Tweet", "OneNoteJam", "WaterBells", "JungleTune",
        };

        /// <summary>
        /// Closest MT-32 preset (program number 0–127) for each General MIDI program 0–127, used when
        /// <see cref="MT32Synthesizer.TranslateGmPrograms"/> is on.
        /// </summary>
        public static readonly byte[] GmToMT32 =
        {
            0, 1, 2, 7, 3, 4, 16, 19, 22, 101, 23, 97, 104, 103, 102, 105,          // pianos, chromatic percussion
            8, 10, 11, 12, 14, 15, 87, 15, 59, 60, 61, 61, 62, 62, 62, 61,          // organs, guitars
            64, 66, 67, 70, 68, 69, 28, 29, 52, 53, 54, 56, 49, 51, 57, 112,        // basses, strings
            48, 49, 50, 50, 34, 34, 34, 122, 88, 90, 94, 89, 92, 95, 24, 25,        // ensemble, brass
            78, 79, 80, 81, 84, 85, 86, 82, 74, 72, 76, 77, 110, 107, 108, 109,     // reeds, pipes
            47, 44, 111, 75, 62, 39, 33, 28, 32, 36, 26, 34, 49, 35, 46, 33,        // synth lead, synth pad
            41, 36, 100, 37, 38, 39, 40, 43, 63, 60, 105, 105, 45, 106, 52, 84,     // synth effects, ethnic
            101, 126, 126, 120, 117, 113, 115, 119, 62, 111, 119, 124, 123, 116, 119, 114, // percussive, sound effects
        };

        private static readonly object Lock = new object();
        private static byte[][] _bytes;

        /// <summary>The 246 timbre bytes of preset 0–127 (shared; do not modify).</summary>
        public static ReadOnlySpan<byte> GetPresetBytes(int index)
        {
            Ensure();
            return _bytes[index & 127];
        }

        /// <summary>Preset 0–127 as an editable copy.</summary>
        public static MT32Timbre GetPreset(int index) => MT32Timbre.FromBytes(GetPresetBytes(index));

        private static void Ensure()
        {
            if (_bytes != null) return;
            lock (Lock)
            {
                if (_bytes != null) return;
                var defs = new MT32Timbre[128];
                DefineGroupA(defs);
                DefineGroupB(defs);
                var b = new byte[128][];
                for (var i = 0; i < 128; i++)
                {
                    var t = defs[i] ?? Fallback();
                    t.Name = Names[i];
                    b[i] = t.ToBytes();
                }
                _bytes = b;
            }
        }

        private static MT32Timbre Fallback()
        {
            var t = new MT32Timbre { Structure12 = MT32Structure.SS, PartialMask = 1 };
            t[0].Square().Filter(60, 0).Level(80);
            return t;
        }

        // ---- Authoring helpers -------------------------------------------------------------------

        private const int KfFix = MT32KeyFollow.Fixed, KfHalf = MT32KeyFollow.Half, KfOne = MT32KeyFollow.Normal;
        private const int S_SS = MT32Structure.SS, S_SRS = MT32Structure.SRingS, S_PS = MT32Structure.PS, S_PRS = MT32Structure.PRingS;
        private const int S_SP = MT32Structure.SP, S_PP = MT32Structure.PP, S_RSS = MT32Structure.RingSS, S_ST = MT32Structure.SSStereo;
        private const int S_PRP = MT32Structure.PRingP, S_SRP = MT32Structure.SRingP;

        /// <summary>Creates a timbre with two structures and a partial mask.</summary>
        private static MT32Timbre T(int s12, int s34, int mask, bool noSustain = false) =>
            new MT32Timbre { Structure12 = s12, Structure34 = s34, PartialMask = mask, NoSustain = noSustain };

        private static MT32PartialParams Sq(this MT32PartialParams p, int cutoff, int pw = 0, int res = 0, int kf = KfHalf) =>
            p.Square(pw).Filter(cutoff, res, kf);

        private static MT32PartialParams Sw(this MT32PartialParams p, int cutoff, int res = 0, int kf = KfHalf) =>
            p.Saw().Filter(cutoff, res, kf);

        /// <summary>Sustained envelope: attack, decay time to sustain level, release.</summary>
        private static MT32PartialParams Sus(this MT32PartialParams p, int attack, int decay, int sustain, int release, int keyFollow = 1) =>
            p.AmpEnv(attack, decay, decay, decay, release, 100, sustain + (100 - sustain) * 2 / 3, sustain + (100 - sustain) / 3, sustain, keyFollow);

        /// <summary>Organ envelope: instant on, full sustain.</summary>
        private static MT32PartialParams Organ(this MT32PartialParams p, int release = 35) =>
            p.AmpEnv(0, 0, 0, 0, release, 100, 100, 100, 100);

        /// <summary>Percussive envelope decaying to silence over roughly <paramref name="decay"/> (even while held).</summary>
        private static MT32PartialParams Decay(this MT32PartialParams p, int decay, int release = 50, int attack = 0, int keyFollow = 2) =>
            p.AmpEnv(attack, Math.Max(0, decay - 20), decay - 5, decay, release, 100, 70, 35, 0, keyFollow);

        /// <summary>Slowly evolving pad envelope.</summary>
        private static MT32PartialParams Pad(this MT32PartialParams p, int attack, int release, int sustain = 90) =>
            p.AmpEnv(attack, attack, 60, 60, release, 85, 100, 95, sustain);

        /// <summary>Filter envelope opening on the attack then settling at a sustain level.</summary>
        private static MT32PartialParams FDecay(this MT32PartialParams p, int depth, int decay, int sustain, int velSens = 40) =>
            p.FilterEnv(depth, 0, decay, decay + 5, decay + 10, 50, 100, (100 + sustain) / 2, (100 + 2 * sustain) / 3, sustain, velSens);

        /// <summary>Filter envelope that swells open (brass).</summary>
        private static MT32PartialParams FSwell(this MT32PartialParams p, int depth, int attack, int sustain, int velSens = 40) =>
            p.FilterEnv(depth, attack, attack + 10, 55, 60, 50, 100, 90, (90 + sustain) / 2, sustain, velSens);

        private static MT32PartialParams P() => new MT32PartialParams();

        private static MT32PartialParams Pcm(int wave, int level = 90, int velSens = 25, int kf = KfOne) =>
            new MT32PartialParams().Pcm(wave).Pitch(0, 0, kf).Level(level, velSens);

        private static void Set(MT32Timbre t, params MT32PartialParams[] partials)
        {
            for (var i = 0; i < partials.Length && i < 4; i++) partials[i].Data.AsSpan().CopyTo(t.Partials[i].Data);
        }

        private static MT32Timbre Def(int s12, int s34, int mask, bool noSustain, params MT32PartialParams[] partials)
        {
            var t = T(s12, s34, mask, noSustain);
            Set(t, partials);
            return t;
        }

        private static MT32Timbre Def(int s12, int mask, params MT32PartialParams[] partials) => Def(s12, s12, mask, false, partials);
    }
}
