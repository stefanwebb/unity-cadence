// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Sound.Synths.MT32
{
    public static partial class MT32Presets
    {
        /// <summary>Group B (64–127): basses, winds, brass, mallets, ethnic, percussion and effects.</summary>
        private static void DefineGroupB(MT32Timbre[] d)
        {
            const int Hold = 100;
            const int KfQuarter = 5;

            // ---- Basses
            d[64] = Def(S_PS, 3,
                Pcm(MT32Pcm.BassFinger, 95, 30).AmpEnv(0, 75, 85, 90, 40, 100, 85, 60, 0, 1),
                P().Sq(28, 0, 0, KfOne).Level(60, 30).Sus(0, 80, 30, 40, 2));
            d[65] = Def(S_PP, 3,
                Pcm(MT32Pcm.BassFinger, 95, 30).AmpEnv(0, 75, 85, 90, 40, 100, 85, 60, 0, 1),
                Pcm(MT32Pcm.Thump, 60, 40, KfFix).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold));
            d[66] = Def(S_PS, 3,
                Pcm(MT32Pcm.BassFinger, 85, 30).AmpEnv(0, 75, 85, 90, 40, 100, 85, 60, 0, 1),
                P().Sw(30, 4, KfOne).FDecay(25, 60, 10).Level(75, 30).Sus(0, 82, 40, 40, 2));
            d[67] = Def(S_PS, 3,
                Pcm(MT32Pcm.BassSlap, 70, 30).AmpEnv(0, 65, 75, 82, 40, 100, 80, 50, 0, 1),
                P().Sq(32, 40, 6, KfOne).FDecay(35, 55, 10).Level(80, 30).Sus(0, 80, 35, 38, 2));
            d[68] = Def(S_PS, 3,
                Pcm(MT32Pcm.BassSlap, 95, 40).AmpEnv(0, 70, 80, 88, 40, 100, 80, 55, 0, 1),
                P().Sw(35, 14, KfOne).FDecay(55, 50, 10, 60).Level(70, 40).Sus(0, 72, 30, 38, 2));
            d[69] = Def(S_PP, 3,
                Pcm(MT32Pcm.BassSlap, 95, 40).AmpEnv(0, 70, 80, 88, 40, 100, 80, 55, 0, 1),
                Pcm(MT32Pcm.Click, 60, 40, KfFix).AmpEnv(0, 40, 40, 40, 40, Hold, Hold, Hold, Hold));
            d[70] = Def(S_SS, 3,
                P().Sq(30, 0, 0, KfOne).Level(85, 25).Sus(5, 80, 60, 40, 2).PitchEnv(2, 50, 50, 50, 50, -30, 0, 0, 0, 0),
                P().Sw(25, 10, KfOne).FSwell(30, 55, 30).Level(60, 25).Sus(8, 80, 55, 40, 2));
            d[71] = Def(S_PS, 3,
                Pcm(MT32Pcm.BassFinger, 55, 30).AmpEnv(0, 75, 85, 90, 40, 100, 85, 60, 0, 1),
                P().Sw(28, 8, KfOne).FSwell(25, 58, 30).Level(85, 25).Sus(10, 80, 60, 40, 2));

            // ---- Flutes
            d[72] = Def(S_PP, 3,
                Pcm(MT32Pcm.FluteChiff, 75, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.FluteLoop, 85, 20).Sus(30, 60, 92, 48).Lfo(66, 8, 50));
            d[73] = Def(S_PP, S_SS, 7, false,
                Pcm(MT32Pcm.FluteChiff, 70, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.FluteLoop, 75, 20).Sus(32, 60, 90, 48).Lfo(64, 8, 50),
                P().Sq(40, 0, 0, KfOne).Pitch(0, 5).Level(50, 20).Sus(35, 60, 90, 48).Lfo(64, 8, 50));
            d[74] = Def(S_PP, 3,
                Pcm(MT32Pcm.FluteChiff, 70, 30).Pitch(12).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.FluteLoop, 85, 20).Pitch(12).Sus(28, 60, 92, 45).Lfo(68, 8, 50));
            d[75] = Def(S_SS, 3,
                P().Sq(55, 0, 0, KfOne).Pitch(12).Level(85, 20).Sus(25, 60, 92, 45).Lfo(68, 8, 50),
                P().Sw(60, 0, KfOne).Pitch(24, 4).Level(25, 20).Sus(25, 60, 92, 45));
            d[76] = Def(S_PS, 3,
                Pcm(MT32Pcm.FluteChiff, 60, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                P().Sq(38, 25, 0, KfOne).Level(85, 20).Sus(28, 60, 95, 45));
            d[77] = Def(S_PP, 3,
                Pcm(MT32Pcm.BreathNoise, 70, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.FluteLoop, 85, 20).Sus(40, 60, 90, 55).Lfo(60, 5, 40).PitchEnv(1, 50, 50, 50, 50, -40, 0, 0, 0, 0));

            // ---- Reeds
            d[78] = Def(S_PP, 3,
                Pcm(MT32Pcm.ReedAttack, 70, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.SaxLoop, 85, 25).Sus(22, 60, 90, 45).Lfo(65, 8, 50));
            d[79] = Def(S_PP, 3,
                Pcm(MT32Pcm.ReedAttack, 70, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.ReedLoop, 85, 25).Sus(25, 60, 90, 45).Lfo(64, 10, 50));
            d[80] = Def(S_SS, 3,
                P().Sw(45, 18, KfOne).FSwell(30, 40, 45).Level(85, 25).Sus(20, 60, 90, 45).Lfo(65, 9, 50),
                P().Sq(45, 70, 8, KfOne).Pitch(0, 6).Level(50, 25).Sus(20, 60, 90, 45).Lfo(66, 9, 50));
            d[81] = Def(S_PP, S_SS, 7, false,
                Pcm(MT32Pcm.ReedAttack, 60, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.SaxLoop, 75, 25).Sus(20, 60, 90, 45).Lfo(64, 8, 50),
                P().Sw(40, 16, KfOne).Level(55, 25).Sus(20, 60, 90, 45).Lfo(64, 8, 50));
            d[82] = Def(S_PP, 3,
                Pcm(MT32Pcm.ReedAttack, 60, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.SpecClarinet, 85, 20).Sus(25, 60, 92, 45).Lfo(64, 4, 50));
            d[83] = Def(S_SS, 1,
                P().Sq(42, 0, 4, KfOne).FSwell(20, 45, 50).Level(90, 20).Sus(25, 60, 92, 45).Lfo(64, 4, 50));
            d[84] = Def(S_PP, 3,
                Pcm(MT32Pcm.ReedAttack, 60, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.SpecOboe, 85, 20).Sus(22, 60, 92, 45).Lfo(66, 8, 50));
            d[85] = Def(S_PS, 3,
                Pcm(MT32Pcm.ReedAttack, 55, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                P().Sw(38, 20, KfOne).FSwell(20, 50, 50).Level(85, 20).Sus(28, 60, 90, 48).Lfo(62, 7, 50));
            d[86] = Def(S_PS, 3,
                Pcm(MT32Pcm.ReedAttack, 50, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                P().Sq(33, 60, 12, KfOne).FSwell(20, 50, 50).Level(90, 20).Sus(25, 60, 90, 45).Lfo(60, 5, 50));
            d[87] = Def(S_PP, 3,
                Pcm(MT32Pcm.ReedAttack, 55, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.HarmonicaLoop, 85, 25).Sus(20, 60, 90, 42).Lfo(70, 10, 60));

            // ---- Brass
            d[88] = Def(S_PS, 3,
                Pcm(MT32Pcm.BrassBlat, 80, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                P().Sw(42, 8, KfOne).FSwell(45, 42, 45, 50).Level(85, 25).Sus(18, 60, 88, 45).Lfo(66, 6, 50));
            d[89] = Def(S_PP, 3,
                Pcm(MT32Pcm.BrassBlat, 75, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.BrassLoop, 85, 25).Sus(20, 60, 88, 45).Lfo(66, 6, 50));
            d[90] = Def(S_PS, 3,
                Pcm(MT32Pcm.BrassBlat, 70, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                P().Sw(34, 6, KfOne).FSwell(45, 48, 40).Level(88, 25).Sus(25, 60, 88, 48).Lfo(62, 5, 50));
            d[91] = Def(S_PP, 3,
                Pcm(MT32Pcm.BrassBlat, 65, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.BrassLoop, 85, 25).Sus(28, 60, 88, 48).PitchEnv(1, 50, 50, 50, 50, -40, 0, 0, 0, 0).Lfo(62, 5, 50));
            d[92] = Def(S_PS, 3,
                Pcm(MT32Pcm.BrassBlat, 45, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                P().Sw(30, 4, KfOne).FSwell(35, 52, 35).Level(90, 20).Sus(35, 60, 90, 55).Lfo(60, 4, 40));
            d[93] = Def(S_SS, 3,
                P().Sw(30, 4, KfOne).Pitch(0, 5).FSwell(30, 55, 35).Level(85, 20).Sus(40, 60, 90, 58).Lfo(60, 4, 40),
                P().Sw(30, 4, KfOne).Pitch(0, -5).FSwell(30, 55, 35).Level(85, 20).Sus(40, 60, 90, 58).Lfo(63, 4, 40));
            d[94] = Def(S_PS, 3,
                Pcm(MT32Pcm.BrassBlat, 60, 30).Pitch(-12).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                P().Sw(26, 6, KfOne).FSwell(35, 50, 35).Level(92, 20).Sus(25, 60, 88, 45));
            d[95] = Def(S_PP, S_SS, 15, false,
                Pcm(MT32Pcm.BrassBlat, 70, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.BrassLoop, 75, 25).Sus(18, 60, 88, 48),
                P().Sw(40, 6).Pitch(0, 8).FSwell(45, 42, 45).Level(55, 25).Sus(18, 60, 88, 48),
                P().Sw(40, 6).Pitch(0, -8).FSwell(45, 42, 45).Level(55, 25).Sus(18, 60, 88, 48));
            d[96] = Def(S_SS, S_SS, 15, false,
                P().Sw(38, 6).FSwell(50, 45, 45).Level(65, 25).Sus(15, 60, 88, 48),
                P().Sw(38, 6).Pitch(0, 6).FSwell(50, 45, 45).Level(65, 25).Sus(15, 60, 88, 48),
                P().Sw(38, 6).Pitch(0, -6).FSwell(50, 45, 45).Level(65, 25).Sus(15, 60, 88, 48),
                P().Sw(36, 6).Pitch(-12).FSwell(45, 45, 40).Level(55, 25).Sus(15, 60, 88, 48));

            // ---- Mallets and bells
            d[97] = Def(S_PP, 3,
                Pcm(MT32Pcm.Vibraphone, 95, 30).AmpEnv(0, 80, 88, 92, 65, 100, 80, 55, 0, 1),
                Pcm(MT32Pcm.VibesLoop, 55, 30).AmpEnv(0, 78, 86, 92, 65, 100, 70, 45, 0, 1));
            d[98] = Def(S_PS, 3,
                Pcm(MT32Pcm.Vibraphone, 90, 30).AmpEnv(0, 80, 88, 92, 65, 100, 80, 55, 0, 1),
                P().Sq(35, 0, 0, KfOne).Pitch(12).Level(45, 30).Decay(80, 65).Lfo(72, 6, 0));
            d[99] = Def(S_SRS, 3,
                P().Sq(45, 30, 0, KfOne).Level(85, 35).Decay(75, 55),
                P().Sq(55, 0, 0, KfOne).Pitch(31, 4).Level(85, 40).Decay(55, 40));
            d[100] = Def(S_PRS, 3,
                Pcm(MT32Pcm.BellLoop, 85, 30).AmpEnv(0, 80, 90, 95, 75, 100, 70, 45, 0, 1),
                P().Sq(60, 0, 0, KfOne).Pitch(28, 15).Level(70, 30).Decay(80, 72).Lfo(40, 10, 0));
            d[101] = Def(S_PS, 3,
                Pcm(MT32Pcm.Glockenspiel, 95, 30).AmpEnv(0, 78, 86, 92, 62, 100, 75, 45, 0, 1),
                P().Sq(50, 0, 0, KfOne).Pitch(24).Level(30, 30).Decay(70, 55));
            d[102] = Def(S_PRS, 3,
                Pcm(MT32Pcm.TubularBell, 90, 30).AmpEnv(0, 82, 90, 95, 72, 100, 75, 50, 0, 1),
                P().Sq(45, 0, 0, KfOne).Pitch(12, 20).Level(55, 30).Decay(80, 70));
            d[103] = Def(S_PP, 1,
                Pcm(MT32Pcm.Xylophone, 95, 35).AmpEnv(0, 65, 75, 80, 50, 100, 70, 40, 0, 1));
            d[104] = Def(S_PP, 3,
                Pcm(MT32Pcm.Marimba, 95, 35).AmpEnv(0, 70, 80, 85, 55, 100, 75, 45, 0, 1),
                Pcm(MT32Pcm.MalletWood, 50, 35).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold));

            // ---- Ethnic and blown
            d[105] = Def(S_PS, 3,
                Pcm(MT32Pcm.KotoPluck, 95, 30).AmpEnv(0, 72, 82, 88, 55, 100, 80, 55, 0, 1),
                P().Sq(45, 60, 6, KfOne).FDecay(30, 50, 0).Level(45, 30).Decay(70, 50));
            d[106] = Def(S_PP, 3,
                Pcm(MT32Pcm.ShoLoop, 85, 10).Pad(60, 68, 95),
                Pcm(MT32Pcm.ShoLoop, 50, 10).Pitch(12, 4).Pad(65, 68, 90));
            d[107] = Def(S_PP, 3,
                Pcm(MT32Pcm.BreathNoise, 75, 30).AmpEnv(0, 60, 60, 60, 45, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.ShakuhachiLoop, 85, 25).Sus(42, 60, 90, 52).Lfo(58, 10, 50).PitchEnv(2, 55, 55, 55, 50, -30, 0, 0, 0, -10));
            d[108] = Def(S_PP, 1,
                Pcm(MT32Pcm.Whistle, 85, 20).Sus(25, 60, 95, 45).Lfo(70, 14, 50));
            d[109] = Def(S_SS, 1,
                P().Sq(40, 0, 0, KfOne).Pitch(12).Level(85, 20).Sus(28, 60, 95, 45).Lfo(70, 16, 50));
            d[110] = Def(S_PP, 3,
                Pcm(MT32Pcm.BreathNoise, 65, 30).AmpEnv(0, 60, 60, 60, 45, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.BottleLoop, 85, 25).Sus(50, 60, 90, 55).Lfo(55, 8, 40));
            d[111] = Def(S_PP, 3,
                Pcm(MT32Pcm.BreathLoop, 55, 20).Sus(40, 60, 80, 55),
                Pcm(MT32Pcm.FluteLoop, 80, 20).Sus(48, 60, 90, 55).Lfo(60, 6, 40));

            // ---- Pitched percussion
            d[112] = Def(S_PP, 1,
                Pcm(MT32Pcm.Timpani, 100, 35).AmpEnv(0, 80, 90, 95, 72, 100, 90, 70, 0, 1));
            d[113] = Def(S_PP, 1,
                Pcm(MT32Pcm.Tom, 95, 35).PitchEnv(4, 0, 60, 60, 60, 20, 0, 0, 0, 0).AmpEnv(0, 70, 80, 85, 60, Hold, Hold, Hold, Hold));
            d[114] = Def(S_PP, 3,
                Pcm(MT32Pcm.Snare2, 100, 35, KfHalf).AmpEnv(0, 70, 80, 85, 60, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.Snare1, 60, 35, KfHalf).AmpEnv(0, 70, 80, 85, 60, Hold, Hold, Hold, Hold));
            d[115] = Def(S_SS, 1,
                P().Sq(50, 0, 6, KfOne).PitchEnv(9, 0, 60, 60, 50, 45, 0, 0, 0, 0).FDecay(40, 55, 0).Level(90, 35).Decay(68, 50));
            d[116] = Def(S_RSS, 3,
                P().Sq(55, 0, 0, KfOne).PitchEnv(6, 0, 58, 58, 50, 40, 0, 0, 0, 0).Level(95, 35).Decay(66, 50),
                P().Sq(60, 30, 0, KfOne).Pitch(17, 20).PitchEnv(8, 0, 60, 60, 50, 50, 0, 0, 0, 0).Level(95, 35).Decay(66, 50));
            d[117] = Def(S_PP, 1,
                Pcm(MT32Pcm.Taiko, 100, 35).AmpEnv(0, 80, 85, 90, 65, Hold, Hold, Hold, Hold));
            d[118] = Def(S_PP, 3,
                Pcm(MT32Pcm.RimShot, 90, 35).AmpEnv(0, 60, 60, 60, 50, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.Taiko, 50, 35).AmpEnv(0, 75, 80, 85, 60, Hold, Hold, Hold, Hold));
            d[119] = Def(S_PP, 1,
                Pcm(MT32Pcm.Crash, 95, 30, KfQuarter).AmpEnv(0, 85, 90, 95, 75, Hold, Hold, Hold, Hold));
            d[120] = Def(S_PP, 1,
                Pcm(MT32Pcm.Castanets, 95, 35, KfQuarter).AmpEnv(0, 60, 60, 60, 50, Hold, Hold, Hold, Hold));
            d[121] = Def(S_PP, 1,
                Pcm(MT32Pcm.Triangle, 85, 30, KfQuarter).AmpEnv(0, 85, 90, 95, 72, Hold, Hold, Hold, Hold));
            d[122] = Def(S_PP, 3,
                Pcm(MT32Pcm.OrchHit, 95, 30).AmpEnv(0, 75, 80, 85, 60, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.OrchHit, 60, 30).Pitch(-12, 6).AmpEnv(0, 75, 80, 85, 60, Hold, Hold, Hold, Hold));

            // ---- Effects
            d[123] = Def(S_SRS, 3,
                P().Sq(70, 50, 0, KfOne).Pitch(24).Lfo(96, 30, 0).Level(80, 10).Organ(40),
                P().Sq(70, 0, 0, KfOne).Pitch(31, 30).Lfo(96, 30, 0).Level(80, 10).Organ(40));
            d[124] = Def(S_PS, 3,
                Pcm(MT32Pcm.BirdChirp, 85, 20, KfHalf).AmpEnv(0, 60, 60, 60, 50, Hold, Hold, Hold, Hold),
                P().Sq(80, 0, 0, KfOne).Pitch(36).Lfo(98, 50, 0).PitchEnv(7, 45, 50, 55, 55, -30, 30, 0, 10, -40).Level(65, 20).Decay(65, 50));
            d[125] = Def(S_PS, S_SS, 7, false,
                Pcm(MT32Pcm.BassSlap, 85, 30).AmpEnv(0, 70, 80, 88, 40, 100, 80, 55, 0, 1),
                P().Sq(40, 50, 12).FDecay(50, 52, 5).Level(70, 30).Decay(64, 45),
                P().Sw(50, 10).Pitch(7).FDecay(50, 52, 5).Level(55, 30).Decay(64, 45));
            d[126] = Def(S_PRS, 3,
                Pcm(MT32Pcm.SteelDrum, 90, 30).AmpEnv(0, 75, 85, 90, 65, 100, 75, 50, 0, 1),
                P().Sq(50, 0, 0, KfOne).Pitch(19, 7).Level(65, 30).Decay(75, 60).Lfo(60, 15, 0));
            d[127] = Def(S_PS, 3,
                Pcm(MT32Pcm.Bongo, 85, 30, KfHalf).AmpEnv(0, 60, 60, 60, 50, Hold, Hold, Hold, Hold),
                P().Sq(55, 40, 10, KfOne).Pitch(12).PitchEnv(6, 0, 50, 55, 50, -40, 20, 0, 0, 0).Lfo(85, 20, 0).Level(70, 30).Decay(66, 50));
        }
    }
}
