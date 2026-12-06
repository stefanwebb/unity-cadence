// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Sound.Synths.MT32
{
    public static partial class MT32Presets
    {
        /// <summary>Group A (0–63): keyboards, organs, synth brass/bass, effects, strings, guitars.</summary>
        private static void DefineGroupA(MT32Timbre[] d)
        {
            const int Hold = 100; // sustain at full level (one-shot PCM attacks end on their own)

            // ---- Pianos: PCM hammer/string attack + a decaying filtered synth body
            d[0] = Def(S_PS, 3,
                Pcm(MT32Pcm.PianoAttack, 100, 30).AmpEnv(0, 60, 75, 88, 52, 100, 90, 70, 0, 1),
                P().Sw(38, 0, KfOne).FDecay(35, 62, 10, 50).Level(62, 30).AmpEnv(0, 55, 72, 88, 52, 100, 75, 50, 0, 2));
            d[1] = Def(S_PS, S_SS, 7, false,
                Pcm(MT32Pcm.PianoAttack, 100, 30).AmpEnv(0, 60, 75, 88, 52, 100, 90, 70, 0, 1),
                P().Sq(45, 20, 0, KfOne).Pitch(0, 4).FDecay(40, 60, 15, 50).Level(55, 30).AmpEnv(0, 55, 72, 88, 52, 100, 75, 50, 0, 2),
                P().Sw(42, 0, KfOne).Pitch(0, -4).FDecay(35, 60, 10, 50).Level(50, 30).AmpEnv(0, 55, 72, 88, 52, 100, 75, 50, 0, 2));
            d[2] = Def(S_PP, 3,
                Pcm(MT32Pcm.PianoAttack, 100, 30).AmpEnv(0, 60, 75, 88, 52, 100, 90, 70, 0, 1),
                Pcm(MT32Pcm.PianoLoop, 60, 30).AmpEnv(0, 60, 75, 88, 50, 100, 70, 45, 0, 2));

            // ---- Electric pianos
            d[3] = Def(S_PS, 3,
                Pcm(MT32Pcm.EPianoTine, 95, 35).AmpEnv(0, 70, 82, 92, 58, 100, 85, 65, 0, 1),
                P().Sq(38, 0, 0, KfOne).FDecay(22, 58, 0, 60).Level(70, 30).AmpEnv(0, 65, 80, 92, 58, 100, 80, 60, 0, 1));
            d[4] = Def(S_SRS, 3,
                P().Sq(35, 0, 0, KfOne).Level(85, 30).AmpEnv(0, 68, 80, 92, 58, 100, 85, 65, 0, 1),
                P().Sq(40, 0, 0, KfOne).Pitch(24, 5).Level(90, 40).AmpEnv(0, 45, 55, 60, 40, 100, 40, 10, 0));
            d[5] = Def(S_PP, 3,
                Pcm(MT32Pcm.EPianoTine, 95, 35).AmpEnv(0, 70, 82, 92, 58, 100, 85, 65, 0, 1),
                Pcm(MT32Pcm.EPianoLoop, 60, 30).AmpEnv(0, 68, 80, 90, 58, 100, 75, 50, 0, 1));
            d[6] = Def(S_PS, S_SRS, 15, false,
                Pcm(MT32Pcm.EPianoTine, 90, 35).AmpEnv(0, 70, 82, 92, 58, 100, 85, 65, 0, 1),
                P().Sq(35, 0, 0, KfOne).Level(55, 30).AmpEnv(0, 65, 80, 92, 58, 100, 80, 60, 0, 1),
                P().Sq(38, 0, 0, KfOne).Pitch(0, 7).Level(45, 30).AmpEnv(0, 65, 80, 90, 58, 100, 80, 60, 0, 1),
                P().Sq(45, 0, 0, KfOne).Pitch(31, 0).Level(80, 45).AmpEnv(0, 40, 50, 55, 40, 100, 35, 10, 0));
            d[7] = Def(S_PS, S_PS, 15, false,
                Pcm(MT32Pcm.PianoAttack, 85, 30).Pitch(0, -12).AmpEnv(0, 60, 75, 86, 50, 100, 90, 70, 0, 1),
                P().Sw(42, 0, KfOne).Pitch(0, -12).FDecay(35, 60, 10).Level(50, 30).AmpEnv(0, 55, 72, 86, 50, 100, 75, 50, 0, 2),
                Pcm(MT32Pcm.PianoAttack, 85, 30).Pitch(0, 12).AmpEnv(0, 60, 75, 86, 50, 100, 90, 70, 0, 1),
                P().Sw(42, 0, KfOne).Pitch(0, 12).FDecay(35, 60, 10).Level(50, 30).AmpEnv(0, 55, 72, 86, 50, 100, 75, 50, 0, 2));

            // ---- Organs
            d[8] = Def(S_PP, 3,
                Pcm(MT32Pcm.OrganLoop, 90, 0).Organ(35),
                Pcm(MT32Pcm.OrganClick, 60, 20).AmpEnv(0, 30, 30, 30, 30, Hold, Hold, Hold, Hold));
            d[9] = Def(S_SS, 3,
                P().Sq(45, 0, 0, KfOne).Level(85, 0).Organ(35).Lfo(70, 4, 40),
                P().Sq(50, 0, 0, KfOne).Pitch(12).Level(70, 0).Organ(35).Lfo(70, 4, 40));
            d[10] = Def(S_PS, 3,
                Pcm(MT32Pcm.SpecOrgan2, 90, 0).Organ(35),
                P().Sq(55, 0, 0, KfOne).Pitch(19).Level(75, 20).Decay(65, 35));
            d[11] = Def(S_SS, S_SS, 15, false,
                P().Sq(45, 0, 0, KfOne).Pitch(-12).Level(75, 0).Organ(35).Lfo(72, 3, 30),
                P().Sq(45, 0, 0, KfOne).Level(90, 0).Organ(35).Lfo(72, 3, 30),
                P().Sq(50, 0, 0, KfOne).Pitch(7).Level(60, 0).Organ(35).Lfo(72, 3, 30),
                P().Sq(55, 0, 0, KfOne).Pitch(12).Level(65, 0).Organ(35).Lfo(72, 3, 30));
            d[12] = Def(S_PP, 3,
                Pcm(MT32Pcm.PipeOrganLoop, 90, 0).AmpEnv(25, 0, 0, 0, 58, 100, 100, 100, 100),
                Pcm(MT32Pcm.PipeOrganLoop, 70, 0).Pitch(12, 3).AmpEnv(28, 0, 0, 0, 58, 100, 100, 100, 100));
            d[13] = Def(S_PP, S_SS, 15, false,
                Pcm(MT32Pcm.PipeOrganLoop, 85, 0).AmpEnv(25, 0, 0, 0, 58, 100, 100, 100, 100),
                Pcm(MT32Pcm.PipeOrganLoop, 65, 0).Pitch(-12).AmpEnv(25, 0, 0, 0, 58, 100, 100, 100, 100),
                P().Sw(55, 0, KfOne).Pitch(19).Level(35, 0).AmpEnv(30, 0, 0, 0, 58, 100, 100, 100, 100),
                P().Sq(60, 0, 0, KfOne).Pitch(24).Level(35, 0).AmpEnv(30, 0, 0, 0, 58, 100, 100, 100, 100));
            d[14] = Def(S_SS, 3,
                P().Sw(55, 5, KfOne).Level(80, 0).AmpEnv(22, 0, 0, 0, 55, 100, 100, 100, 100),
                P().Sq(50, 30, 0, KfOne).Pitch(0, 6).Level(70, 0).AmpEnv(22, 0, 0, 0, 55, 100, 100, 100, 100));
            d[15] = Def(S_PP, 3,
                Pcm(MT32Pcm.AccordionLoop, 90, 15).AmpEnv(15, 0, 0, 0, 40, 100, 100, 100, 100).Lfo(70, 3, 30),
                Pcm(MT32Pcm.ReedAttack, 65, 20).AmpEnv(0, 40, 40, 40, 40, Hold, Hold, Hold, Hold));

            // ---- Harpsichords and clavinets
            d[16] = Def(S_PS, 3,
                Pcm(MT32Pcm.HarpsiPluck, 95, 15).AmpEnv(0, 70, 80, 88, 40, 100, 90, 70, 0, 1),
                P().Sw(60, 4, KfOne).FDecay(30, 55, 0, 20).Level(55, 15).AmpEnv(0, 55, 70, 85, 40, 100, 60, 35, 0, 2));
            d[17] = Def(S_PP, 3,
                Pcm(MT32Pcm.HarpsiPluck, 95, 15).AmpEnv(0, 70, 80, 88, 40, 100, 90, 70, 0, 1),
                Pcm(MT32Pcm.HarpsiPluck, 65, 15).Pitch(12, 3).AmpEnv(0, 68, 78, 86, 40, 100, 90, 70, 0, 1));
            d[18] = Def(S_SS, 3,
                P().Sq(55, 70, 6, KfOne).FDecay(40, 50, 0).Level(80, 15).Decay(80, 40),
                P().Sw(60, 0, KfOne).Pitch(12, 4).FDecay(35, 50, 0).Level(55, 15).Decay(75, 40));
            d[19] = Def(S_PS, 3,
                Pcm(MT32Pcm.ClavPluck, 90, 35).AmpEnv(0, 60, 70, 80, 30, 100, 80, 50, 0, 1),
                P().Sq(45, 65, 14, KfOne).FDecay(50, 50, 10, 60).Level(70, 35).AmpEnv(0, 55, 70, 80, 30, 100, 70, 40, 0, 1));
            d[20] = Def(S_SS, 3,
                P().Sq(40, 80, 18, KfOne).FDecay(55, 48, 5, 60).Level(85, 40).Decay(75, 30),
                P().Sq(50, 40, 0, KfOne).Pitch(12).Level(45, 40).Decay(70, 30));
            d[21] = Def(S_PRS, 3,
                Pcm(MT32Pcm.ClavPluck, 90, 35).AmpEnv(0, 60, 70, 80, 30, 100, 80, 50, 0, 1),
                P().Sq(70, 50, 0, KfOne).Pitch(12, 7).Level(80, 30).Decay(65, 30));

            // ---- Celestas
            d[22] = Def(S_PP, 3,
                Pcm(MT32Pcm.Celesta, 95, 30).AmpEnv(0, 75, 85, 90, 60, 100, 70, 40, 0, 1),
                Pcm(MT32Pcm.Glockenspiel, 40, 30).AmpEnv(0, 70, 80, 85, 60, 100, 60, 30, 0, 1));
            d[23] = Def(S_SRS, 3,
                P().Sq(38, 0, 0, KfOne).Pitch(12).Level(85, 30).Decay(85, 62),
                P().Sq(45, 0, 0, KfOne).Pitch(48, -8).Level(85, 40).Decay(65, 50));

            // ---- Synth brass
            d[24] = Def(S_SS, 3,
                P().Sw(32, 6).FSwell(55, 40, 55).Level(85, 25).Sus(12, 60, 85, 52),
                P().Sw(32, 6).Pitch(0, 8).FSwell(55, 40, 55).Level(80, 25).Sus(12, 60, 85, 52));
            d[25] = Def(S_PS, S_SS, 7, false,
                Pcm(MT32Pcm.BrassBlat, 75, 30).AmpEnv(0, 60, 60, 60, 40, Hold, Hold, Hold, Hold),
                P().Sw(30, 8).FSwell(60, 45, 50).Level(85, 25).Sus(15, 60, 85, 55),
                P().Sq(35, 40, 4).Pitch(-12, -5).FSwell(45, 45, 40).Level(60, 25).Sus(15, 60, 80, 55));
            d[26] = Def(S_SS, S_SS, 15, false,
                P().Sw(36, 4).FSwell(50, 45, 50).Level(70, 25).Sus(10, 60, 85, 55),
                P().Sw(36, 4).Pitch(0, 7).FSwell(50, 45, 50).Level(70, 25).Sus(10, 60, 85, 55),
                P().Sw(36, 4).Pitch(0, -7).FSwell(50, 45, 50).Level(70, 25).Sus(10, 60, 85, 55),
                P().Sw(34, 4).Pitch(-12, 3).FSwell(45, 45, 45).Level(60, 25).Sus(10, 60, 85, 55));
            d[27] = Def(S_SS, 3,
                P().Sq(30, 50, 10).FSwell(60, 35, 45).Level(85, 25).Sus(5, 55, 80, 45),
                P().Sq(30, 20, 10).Pitch(12, -6).FSwell(55, 35, 40).Level(60, 25).Sus(5, 55, 80, 45));

            // ---- Synth bass
            d[28] = Def(S_SS, 3,
                P().Sw(25, 18, KfOne).FDecay(50, 55, 15, 50).Level(90, 30).Sus(0, 70, 70, 35),
                P().Sq(28, 0, 6, KfOne).Pitch(-12).FDecay(30, 55, 10).Level(70, 30).Sus(0, 70, 70, 35));
            d[29] = Def(S_SS, 1,
                P().Sq(22, 50, 24, KfOne).FDecay(60, 58, 5, 60).Level(95, 30).Sus(0, 72, 65, 35));
            d[30] = Def(S_PS, 3,
                Pcm(MT32Pcm.BassSlap, 85, 30).AmpEnv(0, 70, 80, 85, 40, 100, 80, 50, 0),
                P().Sw(28, 12, KfOne).FDecay(45, 55, 10).Level(80, 30).Sus(0, 72, 60, 38));
            d[31] = Def(S_SRS, 3,
                P().Sq(30, 0, 8, KfOne).FDecay(40, 55, 10).Level(90, 30).Sus(0, 70, 70, 35),
                P().Sq(40, 0, 0, KfOne).Pitch(12, 15).Level(70, 30).Decay(60, 35));

            // ---- Synth effects and pads
            d[32] = Def(S_PS, S_SS, 15, false,
                Pcm(MT32Pcm.BellLoop, 70, 30).AmpEnv(0, 70, 80, 85, 75, 100, 70, 50, 30),
                P().Sw(40, 4).Level(65, 15).Pad(60, 75).Lfo(55, 6),
                P().Sw(40, 4).Pitch(0, 9).Level(60, 15).Pad(62, 75).Lfo(58, 6),
                P().Sq(50, 0).Pitch(12, -6).Level(45, 15).Pad(65, 75));
            d[33] = Def(S_ST, 3,
                P().Sw(45, 6).FSwell(30, 55, 40).Level(80, 15).Pad(50, 70).Lfo(45, 8, 30),
                P().Sw(45, 6).Pitch(0, 10).FSwell(30, 60, 40).Level(80, 15).Pad(55, 70).Lfo(52, 8, 30));
            d[34] = Def(S_PP, 3,
                Pcm(MT32Pcm.ChoirAah, 85, 10).Pad(58, 70).Lfo(60, 5, 30),
                Pcm(MT32Pcm.ChoirOoh, 70, 10).Pitch(0, 6).Pad(62, 72).Lfo(63, 5, 30));
            d[35] = Def(S_PRS, 3,
                Pcm(MT32Pcm.GlassLoop, 85, 30).AmpEnv(0, 75, 85, 92, 70, 100, 70, 50, 20, 1),
                P().Sq(60, 0, 0, KfOne).Pitch(19, 10).Level(70, 30).Decay(70, 60));
            d[36] = Def(S_PP, S_SS, 15, false,
                Pcm(MT32Pcm.Strings, 70, 10).Pad(55, 72),
                Pcm(MT32Pcm.ChoirAah, 55, 10).Pad(60, 72),
                P().Sw(42, 4).Level(50, 10).Pad(55, 72).Lfo(50, 5),
                P().Sq(40, 30).Pitch(-12).Level(45, 10).Pad(60, 72));
            d[37] = Def(S_PS, S_SS, 7, false,
                Pcm(MT32Pcm.BellStrike, 75, 30).AmpEnv(0, 80, 88, 92, 75, 100, 70, 40, 0),
                P().Sw(38, 5).Level(70, 10).Pad(62, 75).Lfo(50, 6),
                P().Sw(42, 5).Pitch(7, 5).Level(45, 10).Pad(66, 75));
            d[38] = Def(S_PS, 3,
                Pcm(MT32Pcm.TubularBell, 85, 30).AmpEnv(0, 80, 88, 92, 72, 100, 80, 55, 0, 1),
                P().Sq(35, 20).Level(65, 15).Pad(55, 72, 80).Lfo(55, 4));
            d[39] = Def(S_PS, 3,
                Pcm(MT32Pcm.SpecVox, 90, 20).Lfo(62, 25, 50).PitchEnv(5, 55, 60, 60, 60, -30, 10, 0, 0, -20).Sus(10, 60, 90, 50),
                P().Sw(48, 18).FSwell(40, 50, 20).Level(55, 20).Lfo(62, 25, 50).Sus(10, 60, 85, 50));
            d[40] = Def(S_PP, 3,
                Pcm(MT32Pcm.BellLoop, 85, 30).AmpEnv(0, 72, 85, 90, 70, 100, 50, 20, 0, 1),
                Pcm(MT32Pcm.BellLoop, 70, 30).Pitch(12, 4).AmpEnv(0, 62, 0, 82, 70, 0, 0, 100, 0, 1));
            d[41] = Def(S_PS, S_SS, 7, false,
                Pcm(MT32Pcm.Glockenspiel, 80, 30).AmpEnv(0, 75, 85, 90, 70, 100, 60, 30, 0),
                P().Sq(65, 70).Pitch(24).Lfo(98, 40, 0).Level(45, 30).Decay(70, 65),
                P().Sw(40, 4).Level(50, 10).Pad(60, 72));
            d[42] = Def(S_SS, 3,
                P().Sw(42, 22).FSwell(25, 45, 40).Level(85, 20).Sus(15, 60, 90, 48).Lfo(65, 6, 40),
                P().Sq(45, 60, 10).Pitch(12, 3).Level(45, 20).Sus(15, 60, 90, 48).Lfo(65, 6, 40));
            d[43] = Def(S_ST, 3,
                P().Sq(55, 40, 6).FDecay(30, 55, 10).Level(85, 30).Decay(75, 60),
                P().Sq(55, 40, 6).FDecay(30, 55, 10).Level(80, 30).AmpEnv(0, 60, 0, 75, 60, 0, 0, 100, 0, 2));
            d[44] = Def(S_SS, 3,
                P().Sw(50, 12).FSwell(30, 40, 50).Level(85, 25).Sus(5, 60, 90, 45).Lfo(66, 10, 60).PitchEnv(3, 45, 50, 50, 50, -50, 0, 0, 0, 0),
                P().Sq(50, 30).Pitch(0, -8).Level(60, 25).Sus(5, 60, 90, 45).Lfo(68, 10, 60).PitchEnv(3, 45, 50, 50, 50, -50, 0, 0, 0, 0));
            d[45] = Def(S_PS, 3,
                Pcm(MT32Pcm.Kalimba, 90, 30).AmpEnv(0, 70, 80, 88, 55, 100, 70, 40, 0, 1),
                P().Sq(45, 50).Pitch(12).Level(50, 30).Decay(68, 50));
            d[46] = Def(S_PP, 3,
                Pcm(MT32Pcm.BellStrike, 80, 30).AmpEnv(0, 78, 86, 90, 70, 100, 70, 40, 0),
                Pcm(MT32Pcm.ChoirAah, 70, 10).Pad(60, 72).Lfo(60, 5));
            d[47] = Def(S_SS, 1,
                P().Sq(75, 0, 0, KfOne).Level(85, 20).Sus(0, 60, 90, 40).Lfo(65, 0, 50));

            // ---- Strings
            d[48] = Def(S_PP, S_SS, 15, false,
                Pcm(MT32Pcm.BowScrape, 60, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.Strings, 85, 15).Sus(48, 60, 92, 62).Lfo(64, 5, 40),
                P().Sw(45, 2).Pitch(0, 7).Level(50, 15).Sus(52, 60, 90, 62).Lfo(60, 5, 40),
                P().Sw(45, 2).Pitch(0, -7).Level(50, 15).Sus(52, 60, 90, 62).Lfo(67, 5, 40));
            d[49] = Def(S_PP, 3,
                Pcm(MT32Pcm.Strings, 85, 10).Sus(58, 60, 92, 68).Lfo(62, 5, 40),
                Pcm(MT32Pcm.StringsBright, 70, 10).Pitch(0, 6).Sus(60, 60, 90, 68).Lfo(66, 5, 40));
            d[50] = Def(S_SS, S_SS, 15, false,
                P().Sw(48, 2).FSwell(20, 55, 50, 30).Level(60, 15).Sus(55, 60, 90, 64).Lfo(58, 4, 40),
                P().Sw(48, 2).Pitch(0, 9).FSwell(20, 55, 50, 30).Level(60, 15).Sus(55, 60, 90, 64).Lfo(62, 4, 40),
                P().Sw(48, 2).Pitch(0, -9).FSwell(20, 55, 50, 30).Level(60, 15).Sus(55, 60, 90, 64).Lfo(66, 4, 40),
                P().Sw(44, 2).Pitch(-12, 4).FSwell(20, 55, 50, 30).Level(50, 15).Sus(55, 60, 90, 64).Lfo(70, 4, 40));
            d[51] = Def(S_PS, 3,
                Pcm(MT32Pcm.Pizzicato, 95, 35).AmpEnv(0, 60, 70, 75, 45, 100, 70, 40, 0, 1),
                P().Sw(42, 0, KfOne).FDecay(35, 50, 0).Level(55, 35).Decay(62, 45));
            d[52] = Def(S_PS, 3,
                Pcm(MT32Pcm.BowScrape, 70, 35).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                P().Sw(52, 6, KfOne).FSwell(20, 45, 60).Level(85, 25).Sus(42, 60, 92, 55).Lfo(66, 14, 50));
            d[53] = Def(S_PP, 3,
                Pcm(MT32Pcm.BowScrape, 60, 30).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.StringsBright, 85, 20).Sus(45, 60, 92, 58).Lfo(66, 12, 50));
            d[54] = Def(S_PS, 3,
                Pcm(MT32Pcm.BowScrape, 70, 35).Pitch(-12).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                P().Sw(42, 8, KfOne).FSwell(20, 45, 55).Level(85, 25).Sus(45, 60, 92, 55).Lfo(62, 10, 50));
            d[55] = Def(S_PP, 3,
                Pcm(MT32Pcm.BowScrape, 65, 35).Pitch(-12).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                Pcm(MT32Pcm.Strings, 85, 20).Sus(48, 60, 92, 58).Lfo(62, 10, 50));
            d[56] = Def(S_PS, 3,
                Pcm(MT32Pcm.BowScrape, 65, 35).Pitch(-24).AmpEnv(0, 50, 50, 50, 40, Hold, Hold, Hold, Hold),
                P().Sw(32, 6, KfOne).FSwell(15, 45, 50).Level(90, 25).Sus(40, 60, 90, 50).Lfo(60, 6, 40));

            // ---- Plucked strings
            d[57] = Def(S_PS, 3,
                Pcm(MT32Pcm.HarpPluck, 95, 30).AmpEnv(0, 75, 85, 90, 65, 100, 80, 55, 0, 1),
                P().Sq(35, 0, 0, KfOne).Level(55, 30).Decay(78, 65));
            d[58] = Def(S_PP, 3,
                Pcm(MT32Pcm.HarpPluck, 95, 30).AmpEnv(0, 75, 85, 90, 65, 100, 80, 55, 0, 1),
                Pcm(MT32Pcm.HarpPluck, 55, 30).Pitch(12, 5).AmpEnv(0, 72, 82, 88, 65, 100, 80, 55, 0, 1));
            d[59] = Def(S_PS, 3,
                Pcm(MT32Pcm.GuitarPluck, 95, 30).AmpEnv(0, 72, 82, 88, 50, 100, 85, 60, 0, 1),
                P().Sw(40, 0, KfOne).FDecay(30, 55, 0).Level(55, 30).Decay(75, 50));
            d[60] = Def(S_PP, 3,
                Pcm(MT32Pcm.GuitarPluck, 90, 30).AmpEnv(0, 72, 82, 88, 50, 100, 85, 60, 0, 1),
                Pcm(MT32Pcm.GuitarPluck, 60, 30).Pitch(12, 6).AmpEnv(0, 70, 80, 86, 50, 100, 85, 60, 0, 1));
            d[61] = Def(S_PS, 3,
                Pcm(MT32Pcm.GuitarPluck, 85, 30).AmpEnv(0, 70, 80, 88, 45, 100, 85, 60, 0, 1),
                P().Sq(45, 30, 6, KfOne).FDecay(30, 60, 20).Level(70, 30).Sus(0, 80, 35, 45, 2));
            d[62] = Def(S_SS, 3,
                P().Sw(50, 14, KfOne).FDecay(40, 50, 10).Level(85, 30).Decay(62, 35),
                P().Sq(50, 50, 10, KfOne).Pitch(12, -5).FDecay(35, 50, 5).Level(50, 30).Decay(60, 35));
            d[63] = Def(S_PP, 3,
                Pcm(MT32Pcm.SitarPluck, 95, 30).AmpEnv(0, 75, 85, 90, 55, 100, 85, 60, 0, 1),
                Pcm(MT32Pcm.SitarDrone, 40, 20).AmpEnv(0, 70, 85, 90, 55, 100, 70, 45, 0).PitchEnv(1, 40, 50, 50, 50, 20, 0, 0, 0, 0));
        }
    }
}
