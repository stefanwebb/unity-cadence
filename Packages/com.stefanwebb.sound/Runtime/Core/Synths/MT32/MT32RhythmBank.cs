// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>
    /// The rhythm timbres (group R, selected by rhythm setup timbre numbers 64 and up) and the
    /// default drum kit key map. R-1..R-30 follow the order of the drum sounds on the MT-32's
    /// default key map (so game rhythm setups pick a similar instrument); R-31 and up are extras.
    /// All are original designs playing the procedural PCM bank.
    /// </summary>
    public static class MT32RhythmBank
    {
        private static readonly object Lock = new object();
        private static byte[][] _timbres;
        private static string[] _names;

        /// <summary>Number of rhythm timbres.</summary>
        public static int Count { get { Ensure(); return _timbres.Length; } }

        /// <summary>Name of rhythm timbre <paramref name="index"/> (0-based: R-1 = 0).</summary>
        public static string GetName(int index) { Ensure(); return _names[Math.Abs(index) % _names.Length]; }

        /// <summary>The 246 bytes of rhythm timbre <paramref name="index"/> (wrapped into range).</summary>
        public static ReadOnlySpan<byte> GetTimbreBytes(int index) { Ensure(); return _timbres[Math.Abs(index) % _timbres.Length]; }

        /// <summary>Rhythm timbre <paramref name="index"/> as an editable copy.</summary>
        public static MT32Timbre GetTimbre(int index) => MT32Timbre.FromBytes(GetTimbreBytes(index));

        /// <summary>A display name for a rhythm setup timbre value (0–63 = "I-n" memory, 64+ = rhythm timbre name).</summary>
        public static string DescribeKeyTimbre(int timbre) => timbre < 64 ? "Memory I-" + (timbre + 1) : GetName(timbre - 64);

        // Index constants (R-1 = 0)
        private const int AcouBD = 0, RimShot = 1, AcouSD = 2, HandClap = 3, ElecSD = 4, AcouLowTom = 5, ClosedHH = 6, OpenHH2 = 7;
        private const int AcouMidTom = 8, OpenHH1 = 9, AcouHiTom = 10, Crash = 11, Ride = 12, Tambourine = 13, Cowbell = 14;
        private const int HighBongo = 15, LowBongo = 16, MuteHiConga = 17, HighConga = 18, LowConga = 19, HighTimbale = 20, LowTimbale = 21;
        private const int HighAgogo = 22, LowAgogo = 23, Cabasa = 24, Maracas = 25, WhistleShort = 26, WhistleLong = 27, Quijada = 28, Claves = 29;
        private const int Kick2 = 30, LowTom2 = 31, MidTom2 = 32, HiTom2 = 33, RideBell = 34, Splash = 35, Castanets = 36, Triangle = 37;
        private const int WoodBlockHi = 38, WoodBlockLo = 39, ElecTom = 40, OrchHit = 41, Timpani = 42, Taiko = 43, ElecKick = 44, PedalHH = 45;

        private static void Ensure()
        {
            if (_timbres != null) return;
            lock (Lock)
            {
                if (_timbres != null) return;
                var defs = new MT32Timbre[46];
                defs[AcouBD] = Drum("Acou BD", MT32Pcm.Kick1, 0, 100);
                defs[RimShot] = Drum("Rim Shot", MT32Pcm.RimShot, 0, 85);
                defs[AcouSD] = Drum("Acou SD", MT32Pcm.Snare1, 0, 95);
                defs[HandClap] = Drum("Hand Clap", MT32Pcm.HandClap, 0, 90);
                defs[ElecSD] = Layer("Elec SD", MT32Pcm.Snare2, 0, 95, MT32Pcm.NoiseBurst, 5, 55);
                defs[AcouLowTom] = Drum("Acou Low Tom", MT32Pcm.Tom, -5, 95);
                defs[ClosedHH] = Drum("Closed HH", MT32Pcm.HiHatClosed, 0, 80);
                defs[OpenHH2] = Drum("Open HH 2", MT32Pcm.HiHatOpen, 0, 75, 70);
                defs[AcouMidTom] = Drum("Acou Mid Tom", MT32Pcm.Tom, 0, 95);
                defs[OpenHH1] = Drum("Open HH 1", MT32Pcm.HiHatOpen, 0, 80);
                defs[AcouHiTom] = Drum("Acou Hi Tom", MT32Pcm.Tom, 5, 95);
                defs[Crash] = Drum("Crash Cym", MT32Pcm.Crash, 0, 85);
                defs[Ride] = Drum("Ride Cym", MT32Pcm.Ride, 0, 80);
                defs[Tambourine] = Drum("Tambourine", MT32Pcm.Tambourine, 0, 80);
                defs[Cowbell] = Drum("Cowbell", MT32Pcm.Cowbell, 0, 80);
                defs[HighBongo] = Drum("High Bongo", MT32Pcm.Bongo, 3, 85);
                defs[LowBongo] = Drum("Low Bongo", MT32Pcm.Bongo, -3, 85);
                defs[MuteHiConga] = Drum("Mt Hi Conga", MT32Pcm.CongaSlap, 2, 85);
                defs[HighConga] = Drum("High Conga", MT32Pcm.CongaOpen, 2, 85);
                defs[LowConga] = Drum("Low Conga", MT32Pcm.CongaOpen, -3, 85);
                defs[HighTimbale] = Drum("Hi Timbale", MT32Pcm.Timbale, 2, 85);
                defs[LowTimbale] = Drum("Lo Timbale", MT32Pcm.Timbale, -4, 85);
                defs[HighAgogo] = Drum("High Agogo", MT32Pcm.Agogo, 0, 75);
                defs[LowAgogo] = Drum("Low Agogo", MT32Pcm.Agogo, -5, 75);
                defs[Cabasa] = Drum("Cabasa", MT32Pcm.Cabasa, 0, 75);
                defs[Maracas] = Drum("Maracas", MT32Pcm.Maracas, 0, 75);
                defs[WhistleShort] = Whistle("Smba Whis S", 50);
                defs[WhistleLong] = Whistle("Smba Whis L", 72);
                defs[Quijada] = Drum("Quijada", MT32Pcm.Quijada, 0, 85);
                defs[Claves] = Drum("Claves", MT32Pcm.Claves, 0, 80);
                defs[Kick2] = Drum("Kick 2", MT32Pcm.Kick2, 0, 100);
                defs[LowTom2] = Drum("Low Tom 2", MT32Pcm.Tom, -8, 95);
                defs[MidTom2] = Drum("Mid Tom 2", MT32Pcm.Tom, -2, 95);
                defs[HiTom2] = Drum("Hi Tom 2", MT32Pcm.Tom, 3, 95);
                defs[RideBell] = Drum("Ride Bell", MT32Pcm.RideBell, 0, 80);
                defs[Splash] = Drum("Splash Cym", MT32Pcm.Splash, 0, 80);
                defs[Castanets] = Drum("Castanets", MT32Pcm.Castanets, 0, 80);
                defs[Triangle] = Drum("Triangle", MT32Pcm.Triangle, 0, 70);
                defs[WoodBlockHi] = Drum("Wood Blk Hi", MT32Pcm.WoodBlock, 3, 80);
                defs[WoodBlockLo] = Drum("Wood Blk Lo", MT32Pcm.WoodBlock, -3, 80);
                defs[ElecTom] = Drum("Elec Tom", MT32Pcm.ElecTom, 0, 90);
                defs[OrchHit] = Drum("Orche Hit", MT32Pcm.OrchHit, 0, 85);
                defs[Timpani] = Drum("Timpani", MT32Pcm.Timpani, 0, 90);
                defs[Taiko] = Drum("Taiko", MT32Pcm.Taiko, 0, 95);
                defs[ElecKick] = ElecKickDrum();
                defs[PedalHH] = Drum("Pedal HH", MT32Pcm.HiHatPedal, 0, 75);

                var t = new byte[defs.Length][];
                var n = new string[defs.Length];
                for (var i = 0; i < defs.Length; i++) { t[i] = defs[i].ToBytes(); n[i] = defs[i].Name; }
                _names = n;
                _timbres = t;
            }
        }

        /// <summary>A one-shot PCM drum: fixed pitch (key follow 0), no-sustain envelope that lets the wave ring out.</summary>
        private static MT32Timbre Drum(string name, int pcm, int semitones, int level, int decayTime = 85)
        {
            var t = new MT32Timbre(name) { Structure12 = MT32Structure.PP, Structure34 = MT32Structure.PP, PartialMask = 1, NoSustain = true };
            t[0].Pcm(pcm).Pitch(semitones, 0, MT32KeyFollow.Fixed, false).Level(level, 30)
                .AmpEnv(0, decayTime, decayTime, decayTime, 70, 100, 100, 100, 100);
            return t;
        }

        private static MT32Timbre Layer(string name, int pcm1, int semis1, int level1, int pcm2, int semis2, int level2)
        {
            var t = Drum(name, pcm1, semis1, level1);
            t.PartialMask = 3;
            t[1].Pcm(pcm2).Pitch(semis2, 0, MT32KeyFollow.Fixed, false).Level(level2, 30).AmpEnv(0, 50, 50, 50, 40, 100, 70, 40, 0);
            return t;
        }

        private static MT32Timbre Whistle(string name, int length)
        {
            var t = new MT32Timbre(name) { Structure12 = MT32Structure.PP, Structure34 = MT32Structure.PP, PartialMask = 1, NoSustain = true };
            t[0].Pcm(MT32Pcm.Whistle).Pitch(-7, 0, MT32KeyFollow.Fixed, false).Level(80, 25)
                .Lfo(80, 12, 0)
                .AmpEnv(20, length, 0, 0, 40, 100, 100, 100, 100);
            return t;
        }

        private static MT32Timbre ElecKickDrum()
        {
            // A synth "808" style kick: a square through a closed filter with a pitch drop, plus a PCM click.
            var t = new MT32Timbre("Elec Kick") { Structure12 = MT32Structure.SP, Structure34 = MT32Structure.PP, PartialMask = 3, NoSustain = true };
            t[0].Square().Pitch(-29, 0, MT32KeyFollow.Fixed, false).Filter(28, 0, MT32KeyFollow.Fixed).Level(100, 20)
                .PitchEnv(8, 0, 45, 60, 50, 30, 0, 0, 0, 0)
                .AmpEnv(0, 60, 70, 75, 60, 100, 70, 30, 0);
            t[1].Pcm(MT32Pcm.Click).Pitch(0, 0, MT32KeyFollow.Fixed, false).Level(70, 20).AmpEnv(0, 40, 40, 40, 40, 100, 100, 100, 100);
            return t;
        }

        /// <summary>The default rhythm setup entry for a key (24–108).</summary>
        public static MT32RhythmKey DefaultKey(int key)
        {
            const bool on = true, off = false;
            switch (key)
            {
                case 27: return R(Kick2, 90, 7, off);
                case 28: return R(ElecKick, 95, 7, off);
                case 29: return R(PedalHH, 70, 6, on);
                case 31: return R(Claves, 70, 8, on);
                case 33: return R(Castanets, 75, 6, on);
                case 34: return R(OrchHit, 80, 7, on);
                case 35: return R(AcouBD, 100, 7, off);
                case 36: return R(AcouBD, 100, 7, off);
                case 37: return R(RimShot, 85, 6, on);
                case 38: return R(AcouSD, 95, 7, on);
                case 39: return R(HandClap, 90, 8, on);
                case 40: return R(ElecSD, 95, 7, on);
                case 41: return R(AcouLowTom, 95, 10, on);
                case 42: return R(ClosedHH, 80, 5, on);
                case 43: return R(AcouLowTom, 95, 9, on);
                case 44: return R(OpenHH2, 75, 5, on);
                case 45: return R(AcouMidTom, 95, 8, on);
                case 46: return R(OpenHH1, 80, 5, on);
                case 47: return R(AcouMidTom, 95, 7, on);
                case 48: return R(AcouHiTom, 95, 6, on);
                case 49: return R(Crash, 85, 4, on);
                case 50: return R(AcouHiTom, 95, 5, on);
                case 51: return R(Ride, 80, 10, on);
                case 52: return R(Splash, 75, 3, on);
                case 53: return R(RideBell, 80, 10, on);
                case 54: return R(Tambourine, 80, 4, on);
                case 55: return R(Splash, 80, 4, on);
                case 56: return R(Cowbell, 80, 9, on);
                case 57: return R(Crash, 85, 10, on);
                case 58: return R(Quijada, 80, 8, on);
                case 59: return R(Ride, 75, 4, on);
                case 60: return R(HighBongo, 85, 4, on);
                case 61: return R(LowBongo, 85, 5, on);
                case 62: return R(MuteHiConga, 85, 9, on);
                case 63: return R(HighConga, 85, 9, on);
                case 64: return R(LowConga, 85, 10, on);
                case 65: return R(HighTimbale, 85, 5, on);
                case 66: return R(LowTimbale, 85, 6, on);
                case 67: return R(HighAgogo, 75, 3, on);
                case 68: return R(LowAgogo, 75, 4, on);
                case 69: return R(Cabasa, 75, 10, on);
                case 70: return R(Maracas, 75, 11, on);
                case 71: return R(WhistleShort, 75, 8, on);
                case 72: return R(WhistleLong, 75, 8, on);
                case 73: return R(Quijada, 80, 6, on);
                case 75: return R(Claves, 80, 7, on);
                case 76: return R(WoodBlockHi, 80, 5, on);
                case 77: return R(WoodBlockLo, 80, 9, on);
                case 80: return R(Triangle, 65, 4, on);
                case 81: return R(Triangle, 70, 4, on);
                case 82: return R(ElecTom, 90, 7, on);
                case 83: return R(Timpani, 85, 7, on);
                case 84: return R(Taiko, 90, 7, on);
                default: return new MT32RhythmKey(64 + AcouBD, 0, 7, false); // unassigned: silent
            }
        }

        private static MT32RhythmKey R(int index, int level, int pan, bool reverb) => new MT32RhythmKey(64 + index, level, pan, reverb);
    }
}
