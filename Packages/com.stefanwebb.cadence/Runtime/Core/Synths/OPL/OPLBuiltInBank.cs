// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>
    /// "Cadence FM-AdLib GM": an original General MIDI bank for the OPL engine, designed from
    /// scratch for this package (no commercial bank data): 128 melodic programs, mostly classic
    /// two-operator patches in the AdLib tradition, with some double-voice (layered/detuned) and
    /// OPL3 four-operator patches, plus a drum kit for GM keys 35–81 played as fixed-note patches.
    /// </summary>
    public static class OPLBuiltInBank
    {
        /// <summary>Display name of the bank.</summary>
        public const string BankName = "Cadence FM-AdLib GM";

        private static OPLBank _instance;

        /// <summary>The shared built-in bank (created on first use; treat as read-only, clone to edit).</summary>
        public static OPLBank Instance => _instance ?? (_instance = Create());

        // Operator flag bits for O(): sustaining EG, vibrato, tremolo, key scale rate.
        private const int E = 1, V = 2, A = 4, K = 8;

        /// <summary>Operator: attack, decay, sustain level, release, multiplier, total level, waveform, flags, KSL.</summary>
        private static OPLOperatorParams O(int ar, int dr, int sl, int rr, int mult, int tl, int ws = 0, int f = E, int ksl = 0) =>
            OPLOperatorParams.Make(ar, dr, sl, rr, mult, tl, ws, (f & E) != 0, ksl, (f & V) != 0, (f & A) != 0, (f & K) != 0);

        private static OPLInstrument P(string name, OPLOperatorParams mod, OPLOperatorParams car, int fb, int con = 0, int offset = 0) =>
            OPLInstrument.TwoOp(name, mod, car, fb, con, offset);

        private static OPLInstrument DV(string name, OPLInstrument a, OPLInstrument b, float detune, int offset2 = 0) =>
            OPLInstrument.DoubleVoice(name, a.Operators[0], a.Operators[1], a.Feedback1, a.Connection1,
                b.Operators[0], b.Operators[1], b.Feedback1, b.Connection1, detune, a.NoteOffset1, offset2);

        private static OPLInstrument F4(string name, OPLOperatorParams o1, OPLOperatorParams o2, OPLOperatorParams o3, OPLOperatorParams o4, int fb, int mode) =>
            OPLInstrument.FourOp(name, o1, o2, o3, o4, fb, mode);

        private static OPLInstrument D(string name, OPLOperatorParams mod, OPLOperatorParams car, int fb, int con, int note) =>
            OPLInstrument.TwoOp(name, mod, car, fb, con).WithFixedNote(note);

        /// <summary>Builds a fresh copy of the bank.</summary>
        public static OPLBank Create()
        {
            var b = new OPLBank { Name = BankName, DeepTremolo = true, DeepVibrato = true };
            var m = b.Melodic;

            // ---- Piano -------------------------------------------------------------------------
            m[0] = P("Acoustic Grand Piano", O(15, 3, 4, 6, 1, 29, 0, E, 2), O(15, 2, 15, 7, 1, 0, 0, E | K), 3);
            m[1] = P("Bright Acoustic Piano", O(15, 3, 3, 6, 1, 23, 0, E, 2), O(15, 2, 15, 7, 1, 0, 0, E | K), 4);
            m[2] = P("Electric Grand Piano", O(15, 4, 5, 6, 3, 30, 0, E, 1), O(15, 2, 15, 7, 1, 0, 0, E | K), 4);
            m[3] = DV("Honky-tonk Piano", P("", O(15, 3, 4, 6, 1, 26, 0, E, 2), O(15, 2, 15, 7, 1, 5, 0, E | K), 4),
                P("", O(15, 3, 4, 6, 1, 26, 0, E, 2), O(15, 2, 15, 7, 1, 5, 0, E | K), 4), 0.14f);
            m[4] = F4("Electric Piano 1", O(15, 5, 8, 6, 1, 30, 0, E), O(15, 3, 15, 6, 1, 3, 0, E | K),
                O(15, 7, 15, 6, 14, 30, 0, E), O(15, 3, 15, 6, 1, 6, 0, E | K), 2, 1);
            m[5] = P("Electric Piano 2", O(15, 6, 8, 7, 4, 31, 0, E), O(15, 3, 15, 6, 1, 0, 0, E | K), 1);
            m[6] = P("Harpsichord", O(15, 4, 4, 8, 1, 17, 0, E), O(15, 3, 15, 8, 1, 0, 0, E | K), 6);
            m[7] = P("Clavinet", O(15, 6, 6, 8, 1, 19, 0, E), O(15, 4, 15, 9, 1, 0, 1, E | K), 5);

            // ---- Chromatic percussion ---------------------------------------------------------------
            m[8] = P("Celesta", O(15, 5, 15, 6, 5, 30, 0, E), O(15, 3, 15, 6, 2, 0, 0, E | K), 0);
            m[9] = P("Glockenspiel", O(15, 5, 15, 5, 9, 27, 0, E), O(15, 2, 15, 5, 4, 0, 0, E | K), 0);
            m[10] = P("Music Box", O(15, 7, 15, 5, 7, 28, 0, E), O(15, 3, 15, 5, 2, 0, 0, E | K), 0);
            m[11] = P("Vibraphone", O(15, 5, 15, 6, 4, 34, 0, E), O(15, 2, 15, 6, 1, 0, 0, E | K | A), 0);
            m[12] = P("Marimba", O(15, 7, 15, 7, 4, 26, 0, E), O(15, 4, 15, 7, 1, 0, 0, E | K), 0);
            m[13] = P("Xylophone", O(15, 7, 15, 7, 6, 24, 0, E), O(15, 5, 15, 7, 2, 0, 0, E | K), 0);
            m[14] = P("Tubular Bells", O(15, 3, 15, 4, 7, 26, 0, E), O(15, 1, 15, 4, 2, 0, 0, E | K), 0);
            m[15] = P("Dulcimer", O(15, 4, 8, 7, 3, 26, 0, E), O(15, 3, 15, 7, 1, 0, 0, E | K), 4);

            // ---- Organ ------------------------------------------------------------------------------
            m[16] = P("Drawbar Organ", O(15, 0, 0, 8, 1, 5, 0, E), O(15, 0, 0, 8, 2, 6, 0, E), 2, 1);
            m[17] = P("Percussive Organ", O(15, 0, 0, 8, 1, 4, 0, E), O(15, 5, 15, 8, 3, 6, 0, E), 1, 1);
            m[18] = P("Rock Organ", O(15, 0, 0, 8, 1, 6, 0, E | V), O(15, 0, 0, 8, 4, 8, 0, E | V), 4, 1);
            m[19] = DV("Church Organ", P("", O(12, 0, 0, 6, 0, 6, 0, E), O(12, 0, 0, 6, 1, 6, 0, E), 1, 1),
                P("", O(12, 0, 0, 6, 2, 9, 0, E), O(12, 0, 0, 6, 4, 10, 0, E), 0, 1), 0.04f);
            m[20] = P("Reed Organ", O(12, 0, 0, 7, 1, 25, 0, E), O(11, 0, 0, 7, 1, 0, 1, E), 3);
            m[21] = DV("Accordion", P("", O(13, 0, 0, 7, 1, 23, 0, E), O(12, 0, 0, 7, 1, 3, 0, E), 4),
                P("", O(13, 0, 0, 7, 1, 23, 0, E), O(12, 0, 0, 7, 1, 3, 0, E), 4), 0.12f);
            m[22] = P("Harmonica", O(12, 0, 0, 7, 1, 20, 1, E), O(11, 0, 0, 7, 1, 0, 0, E | V), 5);
            m[23] = DV("Tango Accordion", P("", O(13, 0, 0, 7, 1, 18, 0, E), O(12, 0, 0, 7, 1, 3, 1, E), 5),
                P("", O(13, 0, 0, 7, 1, 20, 0, E), O(12, 0, 0, 7, 1, 3, 0, E), 4), 0.18f);

            // ---- Guitar -----------------------------------------------------------------------------
            m[24] = P("Acoustic Guitar (nylon)", O(15, 5, 15, 7, 1, 28, 0, E), O(15, 3, 15, 7, 1, 0, 0, E | K), 2);
            m[25] = P("Acoustic Guitar (steel)", O(15, 4, 15, 7, 1, 22, 0, E), O(15, 3, 15, 7, 1, 0, 0, E | K), 5);
            m[26] = P("Electric Guitar (jazz)", O(15, 4, 8, 7, 1, 32, 0, E), O(15, 2, 15, 7, 1, 0, 0, E | K), 2);
            m[27] = P("Electric Guitar (clean)", O(15, 3, 6, 7, 3, 30, 0, E), O(15, 2, 15, 7, 1, 0, 0, E | K), 3);
            m[28] = P("Electric Guitar (muted)", O(15, 6, 15, 9, 1, 24, 0, E), O(15, 6, 15, 9, 1, 0, 0, E | K), 4);
            m[29] = P("Overdriven Guitar", O(15, 1, 2, 8, 1, 13, 0, E), O(15, 1, 3, 8, 1, 0, 0, E), 6);
            m[30] = P("Distortion Guitar", O(15, 1, 2, 8, 1, 10, 0, E), O(15, 1, 3, 8, 1, 0, 1, E), 7);
            m[31] = P("Guitar Harmonics", O(15, 4, 15, 6, 4, 40, 0, E), O(15, 3, 15, 6, 2, 0, 0, E | K), 0);

            // ---- Bass ------------------------------------------------------------------------------
            m[32] = P("Acoustic Bass", O(15, 5, 15, 8, 1, 30, 0, E), O(15, 3, 15, 8, 1, 0, 0, E | K), 3);
            m[33] = P("Electric Bass (finger)", O(15, 4, 6, 8, 1, 24, 0, E), O(15, 2, 15, 8, 1, 0, 0, E | K), 4);
            m[34] = P("Electric Bass (pick)", O(15, 5, 6, 8, 1, 18, 0, E), O(15, 2, 15, 8, 1, 0, 0, E | K), 5);
            m[35] = P("Fretless Bass", O(13, 3, 6, 7, 1, 28, 0, E), O(14, 2, 15, 7, 1, 0, 0, E | K), 2);
            m[36] = P("Slap Bass 1", O(15, 6, 15, 8, 3, 18, 0, E), O(15, 3, 15, 8, 1, 0, 0, E | K), 4);
            m[37] = P("Slap Bass 2", O(15, 6, 15, 8, 5, 20, 0, E), O(15, 3, 15, 8, 1, 0, 0, E | K), 5);
            m[38] = P("Synth Bass 1", O(15, 3, 8, 8, 1, 14, 0, E), O(15, 2, 6, 8, 1, 0, 0, E), 6);
            m[39] = P("Synth Bass 2", O(15, 4, 10, 8, 1, 20, 3, E), O(15, 3, 8, 8, 1, 0, 0, E), 4);

            // ---- Strings ------------------------------------------------------------------------------
            m[40] = P("Violin", O(12, 0, 0, 7, 1, 20, 0, E | V), O(11, 0, 0, 7, 1, 0, 0, E | V), 5);
            m[41] = P("Viola", O(12, 0, 0, 7, 1, 23, 0, E | V), O(11, 0, 0, 7, 1, 0, 0, E | V), 4);
            m[42] = P("Cello", O(11, 0, 0, 7, 1, 22, 0, E | V), O(11, 0, 0, 7, 1, 0, 0, E | V), 5);
            m[43] = P("Contrabass", O(10, 0, 0, 7, 1, 26, 0, E), O(10, 0, 0, 7, 1, 0, 0, E | V), 4);
            m[44] = P("Tremolo Strings", O(12, 0, 0, 7, 1, 24, 0, E), O(11, 0, 0, 7, 1, 0, 0, E | A), 4);
            m[45] = P("Pizzicato Strings", O(15, 6, 15, 8, 1, 24, 0, E), O(15, 5, 15, 8, 1, 0, 0, E | K), 3);
            m[46] = P("Orchestral Harp", O(15, 4, 15, 6, 2, 32, 0, E), O(15, 2, 15, 6, 1, 0, 0, E | K), 1);
            m[47] = P("Timpani", O(15, 4, 15, 6, 1, 26, 0, E), O(15, 2, 15, 6, 1, 0, 0, E | K), 0);

            // ---- Ensemble -----------------------------------------------------------------------------
            m[48] = DV("String Ensemble 1", P("", O(10, 0, 0, 6, 1, 26, 0, E | V), O(9, 0, 0, 6, 1, 3, 0, E | V), 4),
                P("", O(10, 0, 0, 6, 1, 26, 0, E | V), O(9, 0, 0, 6, 1, 3, 0, E | V), 4), 0.1f);
            m[49] = DV("String Ensemble 2", P("", O(8, 0, 0, 5, 1, 27, 0, E | V), O(7, 0, 0, 5, 1, 3, 0, E | V), 3),
                P("", O(8, 0, 0, 5, 1, 27, 0, E | V), O(7, 0, 0, 5, 1, 3, 0, E | V), 3), -0.1f);
            m[50] = P("Synth Strings 1", O(9, 0, 0, 6, 1, 18, 0, E), O(8, 0, 0, 6, 1, 0, 0, E | V), 6);
            m[51] = DV("Synth Strings 2", P("", O(8, 0, 0, 5, 1, 20, 0, E), O(7, 0, 0, 5, 1, 3, 0, E | V), 6),
                P("", O(8, 0, 0, 5, 1, 20, 0, E), O(7, 0, 0, 5, 1, 3, 0, E | V), 6), 0.16f);
            m[52] = P("Choir Aahs", O(9, 0, 0, 6, 2, 32, 0, E | V), O(8, 1, 1, 6, 1, 0, 0, E | V | A), 2);
            m[53] = P("Voice Oohs", O(9, 0, 0, 6, 1, 36, 0, E | V), O(9, 0, 0, 6, 1, 0, 0, E | V), 1);
            m[54] = P("Synth Voice", O(10, 0, 0, 6, 3, 30, 0, E | V), O(10, 0, 0, 6, 1, 0, 0, E | V), 3);
            m[55] = DV("Orchestra Hit", P("", O(15, 3, 15, 6, 1, 12, 0, E), O(15, 3, 15, 6, 1, 3, 0, E | K), 6),
                P("", O(15, 3, 15, 6, 1, 16, 0, E), O(15, 3, 15, 6, 1, 3, 0, E | K), 5), 0f, -12);

            // ---- Brass --------------------------------------------------------------------------------
            m[56] = P("Trumpet", O(11, 2, 2, 7, 1, 18, 0, E), O(13, 0, 0, 7, 1, 0, 0, E | V), 4);
            m[57] = P("Trombone", O(10, 2, 2, 7, 1, 20, 0, E), O(12, 0, 0, 7, 1, 0, 0, E | V), 4);
            m[58] = P("Tuba", O(10, 2, 3, 7, 1, 22, 0, E), O(11, 0, 0, 7, 1, 0, 0, E), 3);
            m[59] = P("Muted Trumpet", O(12, 2, 2, 7, 3, 26, 0, E), O(13, 0, 0, 7, 1, 0, 1, E | V), 3);
            m[60] = P("French Horn", O(9, 2, 3, 6, 1, 26, 0, E), O(10, 0, 0, 6, 1, 0, 0, E | V), 2);
            m[61] = DV("Brass Section", P("", O(11, 2, 2, 7, 1, 18, 0, E), O(12, 0, 0, 7, 1, 3, 0, E | V), 4),
                P("", O(10, 2, 2, 7, 1, 20, 0, E), O(11, 0, 0, 7, 1, 3, 0, E | V), 4), 0.08f);
            m[62] = P("Synth Brass 1", O(13, 3, 4, 7, 1, 14, 0, E), O(15, 1, 2, 7, 1, 0, 0, E), 6);
            m[63] = DV("Synth Brass 2", P("", O(12, 3, 4, 6, 1, 18, 0, E), O(13, 1, 2, 6, 1, 3, 0, E), 5),
                P("", O(12, 3, 4, 6, 1, 18, 0, E), O(13, 1, 2, 6, 1, 3, 0, E), 5), 0.12f);

            // ---- Reed --------------------------------------------------------------------------------
            m[64] = P("Soprano Sax", O(13, 1, 2, 7, 1, 21, 0, E), O(12, 0, 0, 7, 1, 0, 1, E | V), 5);
            m[65] = P("Alto Sax", O(13, 1, 2, 7, 1, 18, 0, E), O(12, 0, 0, 7, 1, 0, 0, E | V), 5);
            m[66] = P("Tenor Sax", O(13, 1, 2, 7, 1, 16, 0, E), O(12, 0, 0, 7, 1, 0, 0, E | V), 4);
            m[67] = P("Baritone Sax", O(13, 1, 2, 7, 1, 16, 0, E), O(12, 0, 0, 7, 1, 0, 1, E), 5);
            m[68] = P("Oboe", O(12, 0, 0, 7, 2, 24, 0, E), O(11, 0, 0, 7, 1, 0, 1, E | V), 3);
            m[69] = P("English Horn", O(12, 0, 0, 7, 2, 28, 0, E), O(11, 0, 0, 7, 1, 0, 1, E | V), 2);
            m[70] = P("Bassoon", O(12, 0, 0, 7, 1, 22, 0, E), O(11, 0, 0, 7, 1, 0, 1, E), 4);
            m[71] = P("Clarinet", O(12, 0, 0, 7, 2, 24, 0, E), O(11, 0, 0, 7, 1, 0, 0, E | V), 0);

            // ---- Pipe ---------------------------------------------------------------------------------
            m[72] = P("Piccolo", O(11, 0, 0, 7, 2, 40, 0, E), O(11, 0, 0, 7, 2, 0, 0, E | V), 3);
            m[73] = P("Flute", O(10, 0, 0, 7, 1, 36, 0, E), O(10, 0, 0, 7, 1, 0, 0, E | V), 4);
            m[74] = P("Recorder", O(12, 0, 0, 7, 2, 40, 0, E), O(12, 0, 0, 7, 1, 0, 0, E), 2);
            m[75] = P("Pan Flute", O(12, 4, 6, 7, 1, 34, 0, E), O(10, 0, 0, 7, 1, 0, 0, E | V), 7);
            m[76] = P("Blown Bottle", O(10, 0, 0, 7, 1, 28, 0, E), O(10, 0, 0, 7, 1, 4, 0, E | V), 7, 1);
            m[77] = P("Shakuhachi", O(11, 3, 4, 7, 1, 30, 0, E), O(9, 0, 0, 7, 1, 0, 0, E | V), 6);
            m[78] = P("Whistle", O(12, 0, 0, 7, 2, 50, 0, E), O(12, 0, 0, 7, 2, 0, 0, E | V), 0);
            m[79] = P("Ocarina", O(12, 0, 0, 7, 1, 44, 0, E), O(12, 0, 0, 7, 1, 0, 0, E | V), 1);

            // ---- Synth lead ------------------------------------------------------------------------------
            m[80] = P("Lead 1 (square)", O(15, 0, 0, 8, 2, 14, 0, E), O(15, 0, 0, 8, 1, 0, 0, E), 0);
            m[81] = P("Lead 2 (sawtooth)", O(15, 0, 0, 8, 1, 12, 0, E), O(15, 0, 0, 8, 1, 0, 0, E), 6);
            m[82] = P("Lead 3 (calliope)", O(12, 0, 0, 7, 1, 34, 0, E), O(11, 0, 0, 7, 2, 2, 0, E | V), 7, 1);
            m[83] = P("Lead 4 (chiff)", O(15, 6, 4, 7, 1, 14, 0, E), O(15, 0, 0, 7, 1, 0, 0, E | V), 5);
            m[84] = P("Lead 5 (charang)", O(15, 1, 1, 8, 1, 10, 0, E), O(15, 0, 0, 8, 1, 0, 1, E), 7);
            m[85] = P("Lead 6 (voice)", O(11, 0, 0, 7, 3, 30, 0, E | V), O(11, 0, 0, 7, 1, 0, 0, E | V), 3);
            m[86] = DV("Lead 7 (fifths)", P("", O(15, 0, 0, 8, 1, 14, 0, E), O(15, 0, 0, 8, 1, 3, 0, E), 6),
                P("", O(15, 0, 0, 8, 1, 16, 0, E), O(15, 0, 0, 8, 1, 6, 0, E), 6), 0f, 7);
            m[87] = DV("Lead 8 (bass + lead)", P("", O(15, 0, 0, 8, 1, 13, 0, E), O(15, 0, 0, 8, 1, 3, 0, E), 6),
                P("", O(15, 2, 6, 8, 1, 16, 0, E), O(15, 1, 4, 8, 1, 3, 0, E), 5), 0f, -12);

            // ---- Synth pad ----------------------------------------------------------------------------
            m[88] = F4("Pad 1 (new age)", O(9, 0, 0, 5, 1, 30, 0, E | V), O(8, 0, 0, 5, 1, 3, 0, E | V),
                O(15, 3, 15, 5, 7, 30, 0, E), O(15, 2, 15, 5, 2, 8, 0, E | K), 3, 1);
            m[89] = DV("Pad 2 (warm)", P("", O(7, 0, 0, 4, 1, 34, 0, E), O(6, 0, 0, 4, 1, 3, 0, E | V), 3),
                P("", O(7, 0, 0, 4, 1, 34, 0, E), O(6, 0, 0, 4, 1, 3, 0, E | V), 3), 0.1f);
            m[90] = DV("Pad 3 (polysynth)", P("", O(13, 3, 4, 6, 1, 15, 0, E), O(13, 3, 4, 6, 1, 3, 0, E), 6),
                P("", O(13, 3, 4, 6, 1, 15, 0, E), O(13, 3, 4, 6, 1, 3, 0, E), 6), 0.12f);
            m[91] = P("Pad 4 (choir)", O(6, 0, 0, 5, 2, 32, 0, E | V), O(6, 0, 0, 5, 1, 0, 0, E | V | A), 2);
            m[92] = P("Pad 5 (bowed)", O(5, 0, 0, 5, 3, 36, 0, E), O(5, 0, 0, 5, 2, 0, 0, E | V), 1);
            m[93] = P("Pad 6 (metallic)", O(7, 0, 0, 5, 7, 30, 0, E), O(7, 0, 0, 5, 1, 0, 0, E | A), 2);
            m[94] = F4("Pad 7 (halo)", O(6, 0, 0, 5, 2, 34, 0, E | V), O(6, 0, 0, 5, 1, 3, 0, E | V),
                O(5, 0, 0, 5, 4, 38, 0, E), O(6, 0, 0, 5, 2, 8, 0, E | A), 2, 1);
            m[95] = P("Pad 8 (sweep)", O(4, 0, 0, 4, 1, 10, 0, E), O(8, 0, 0, 4, 1, 0, 0, E | V), 6);

            // ---- Synth effects --------------------------------------------------------------------------
            m[96] = P("FX 1 (rain)", O(15, 4, 15, 5, 10, 28, 0, E), O(15, 3, 15, 5, 3, 0, 0, E | K | A), 0);
            m[97] = P("FX 2 (soundtrack)", O(6, 0, 0, 4, 2, 30, 0, E), O(6, 0, 0, 4, 1, 0, 0, E | V | A), 4);
            m[98] = P("FX 3 (crystal)", O(15, 4, 15, 5, 7, 28, 0, E), O(15, 2, 15, 5, 4, 0, 0, E | K), 0);
            m[99] = DV("FX 4 (atmosphere)", P("", O(15, 4, 15, 6, 3, 26, 0, E), O(15, 2, 15, 6, 1, 3, 0, E | K), 2),
                P("", O(6, 0, 0, 5, 1, 32, 0, E), O(5, 0, 0, 5, 1, 6, 0, E | V), 3), 0.06f);
            m[100] = P("FX 5 (brightness)", O(10, 0, 0, 6, 1, 18, 0, E | V), O(9, 0, 0, 6, 1, 0, 0, E | V), 5);
            m[101] = P("FX 6 (goblins)", O(4, 0, 0, 5, 0, 20, 0, E), O(5, 0, 0, 5, 1, 0, 0, E | V | A), 5);
            m[102] = P("FX 7 (echoes)", O(9, 2, 4, 3, 2, 30, 0, E), O(9, 2, 15, 3, 1, 0, 0, E), 3);
            m[103] = P("FX 8 (sci-fi)", O(7, 0, 0, 5, 5, 24, 0, E), O(8, 0, 0, 5, 1, 0, 0, E | V | A), 4);

            // ---- Ethnic -------------------------------------------------------------------------------
            m[104] = P("Sitar", O(15, 2, 4, 6, 1, 20, 0, E), O(15, 2, 15, 6, 1, 0, 0, E | K), 6);
            m[105] = P("Banjo", O(15, 5, 15, 7, 3, 20, 0, E), O(15, 4, 15, 7, 1, 0, 0, E | K), 4);
            m[106] = P("Shamisen", O(15, 5, 15, 7, 3, 22, 0, E), O(15, 4, 15, 7, 1, 0, 1, E | K), 5);
            m[107] = P("Koto", O(15, 4, 15, 6, 1, 26, 0, E), O(15, 3, 15, 6, 2, 0, 0, E | K), 3);
            m[108] = P("Kalimba", O(15, 7, 15, 6, 4, 30, 0, E), O(15, 4, 15, 6, 1, 0, 0, E | K), 0);
            m[109] = P("Bagpipe", O(13, 0, 0, 7, 1, 16, 1, E), O(13, 0, 0, 7, 1, 0, 0, E), 6);
            m[110] = P("Fiddle", O(13, 0, 0, 7, 1, 18, 0, E | V), O(13, 0, 0, 7, 1, 0, 0, E | V), 6);
            m[111] = P("Shanai", O(12, 0, 0, 7, 3, 22, 0, E), O(12, 0, 0, 7, 1, 0, 1, E | V), 4);

            // ---- Percussive -----------------------------------------------------------------------------
            m[112] = P("Tinkle Bell", O(15, 4, 15, 5, 9, 26, 0, E), O(15, 3, 15, 5, 4, 0, 0, E | K), 0);
            m[113] = P("Agogo", O(15, 5, 15, 6, 7, 24, 0, E), O(15, 5, 15, 6, 2, 0, 0, E | K), 0);
            m[114] = P("Steel Drums", O(15, 4, 15, 6, 5, 28, 0, E), O(15, 3, 15, 6, 2, 0, 0, E | K), 0);
            m[115] = P("Woodblock", O(15, 8, 15, 9, 7, 20, 0, E), O(15, 9, 15, 9, 3, 0, 0, E | K), 0);
            m[116] = P("Taiko Drum", O(15, 6, 15, 6, 1, 18, 0, E), O(15, 4, 15, 6, 0, 0, 0, E), 7);
            m[117] = P("Melodic Tom", O(15, 6, 15, 7, 1, 30, 0, E), O(15, 5, 15, 7, 1, 0, 0, E), 3);
            m[118] = P("Synth Drum", O(15, 7, 15, 7, 1, 20, 0, E), O(15, 4, 15, 7, 1, 0, 0, E), 4);
            m[119] = P("Reverse Cymbal", O(15, 0, 0, 6, 15, 0, 0, E), O(4, 0, 0, 6, 1, 0, 0, E), 7);

            // ---- Sound effects --------------------------------------------------------------------------
            m[120] = P("Guitar Fret Noise", O(15, 7, 15, 9, 15, 10, 0, E), O(15, 9, 15, 9, 1, 2, 0, E), 7);
            m[121] = P("Breath Noise", O(15, 0, 0, 8, 15, 4, 0, E), O(10, 0, 0, 8, 1, 4, 0, E), 7);
            m[122] = P("Seashore", O(15, 0, 0, 5, 15, 0, 0, E), O(4, 0, 0, 4, 1, 3, 0, E | A), 7);
            m[123] = P("Bird Tweet", O(12, 0, 0, 7, 1, 30, 0, E | V), O(12, 0, 0, 7, 4, 2, 0, E | V | A), 2);
            m[124] = P("Telephone Ring", O(15, 0, 0, 8, 6, 20, 0, E), O(15, 0, 0, 8, 4, 2, 0, E | A), 0);
            m[125] = P("Helicopter", O(15, 0, 0, 7, 1, 0, 0, E | A), O(13, 0, 0, 7, 1, 2, 0, E | A), 7);
            m[126] = P("Applause", O(15, 0, 0, 6, 15, 0, 0, E | A), O(8, 0, 0, 6, 3, 3, 0, E | A), 7);
            m[127] = P("Gunshot", O(15, 4, 15, 6, 15, 0, 0, E), O(15, 5, 15, 6, 1, 0, 0, E), 7);

            BuildDrums(b.Percussion);
            return b;
        }

        private static void BuildDrums(OPLInstrument[] d)
        {
            // Building blocks.
            OPLInstrument Kick(string n, int note, int click) =>
                D(n, O(15, 8, 15, 8, 0, click, 0, E), O(15, 5, 15, 5, 1, 0, 0, E), 5, 0, note);
            OPLInstrument Snare(string n, int note, int dr, int tl = 0) =>
                D(n, O(15, dr - 1, 15, dr - 1, 1, 0, 0, E), O(15, dr, 15, dr, 1, tl, 0, E), 7, 0, note);
            OPLInstrument Tom(string n, int note) =>
                D(n, O(15, 7, 15, 7, 1, 22, 0, E), O(15, 5, 15, 5, 1, 0, 0, E), 4, 0, note);
            OPLInstrument Noise(string n, int note, int dr, int tl, int flags = E) =>
                D(n, O(15, 0, 0, 0, 15, 0, 0, E), O(15, dr, 15, dr, 1, tl, 0, flags), 7, 0, note);
            OPLInstrument Metal(string n, int note, int dr, int tl) =>
                D(n, O(15, dr, 15, dr, 7, 14, 0, E), O(15, dr, 15, dr, 2, tl, 0, E), 5, 0, note);
            OPLInstrument Bell(string n, int note, int dr, int tl) =>
                D(n, O(15, dr, 15, dr, 7, 22, 0, E), O(15, dr, 15, dr, 2, tl, 0, E), 0, 0, note);
            OPLInstrument Wood(string n, int note, int dr, int tl) =>
                D(n, O(15, dr, 15, dr, 3, 28, 0, E), O(15, dr, 15, dr, 1, tl, 0, E), 0, 0, note);

            d[35] = Kick("Acoustic Bass Drum", 30, 14);
            d[36] = Kick("Bass Drum 1", 33, 10);
            d[37] = D("Side Stick", O(15, 9, 15, 9, 7, 12, 0, E), O(15, 9, 15, 9, 3, 0, 0, E), 6, 0, 72);
            d[38] = Snare("Acoustic Snare", 60, 7);
            d[39] = D("Hand Clap", O(15, 0, 0, 0, 15, 0, 0, E), O(15, 7, 15, 7, 1, 0, 0, E | A), 7, 0, 70);
            d[40] = Snare("Electric Snare", 64, 8);
            d[41] = Tom("Low Floor Tom", 41);
            d[42] = Noise("Closed Hi-Hat", 96, 9, 0);
            d[43] = Tom("High Floor Tom", 44);
            d[44] = Noise("Pedal Hi-Hat", 94, 9, 4);
            d[45] = Tom("Low Tom", 47);
            d[46] = Noise("Open Hi-Hat", 96, 6, 2);
            d[47] = Tom("Low-Mid Tom", 50);
            d[48] = Tom("Hi-Mid Tom", 53);
            d[49] = Noise("Crash Cymbal 1", 90, 4, 4);
            d[50] = Tom("High Tom", 57);
            d[51] = Metal("Ride Cymbal 1", 84, 4, 8);
            d[52] = Noise("Chinese Cymbal", 86, 4, 4, E | A);
            d[53] = Bell("Ride Bell", 84, 4, 4);
            d[54] = Noise("Tambourine", 100, 7, 2, E | A);
            d[55] = Noise("Splash Cymbal", 92, 5, 5);
            d[56] = D("Cowbell", O(15, 6, 15, 6, 2, 4, 0, E), O(15, 6, 15, 6, 3, 6, 0, E), 0, 1, 60);
            d[57] = Noise("Crash Cymbal 2", 93, 4, 4);
            d[58] = D("Vibraslap", O(15, 0, 0, 0, 15, 4, 0, E), O(15, 4, 15, 4, 2, 4, 0, E | A), 7, 0, 76);
            d[59] = Metal("Ride Cymbal 2", 86, 4, 8);
            d[60] = Wood("Hi Bongo", 72, 7, 0);
            d[61] = Wood("Low Bongo", 67, 7, 0);
            d[62] = Wood("Mute Hi Conga", 69, 8, 0);
            d[63] = Wood("Open Hi Conga", 69, 6, 0);
            d[64] = Wood("Low Conga", 62, 6, 0);
            d[65] = Metal("High Timbale", 74, 5, 4);
            d[66] = Metal("Low Timbale", 67, 5, 4);
            d[67] = Bell("High Agogo", 84, 5, 4);
            d[68] = Bell("Low Agogo", 79, 5, 4);
            d[69] = Noise("Cabasa", 100, 8, 4);
            d[70] = Noise("Maracas", 102, 8, 4);
            d[71] = D("Short Whistle", O(15, 0, 0, 6, 1, 50, 0, E), O(13, 6, 15, 6, 2, 4, 0, E | V), 0, 0, 84);
            d[72] = D("Long Whistle", O(15, 0, 0, 4, 1, 50, 0, E), O(13, 3, 15, 4, 2, 4, 0, E | V), 0, 0, 84);
            d[73] = Noise("Short Guiro", 88, 7, 2, E | A);
            d[74] = Noise("Long Guiro", 86, 5, 6, E | A);
            d[75] = Wood("Claves", 91, 8, 0);
            d[76] = Wood("Hi Wood Block", 84, 8, 0);
            d[77] = Wood("Low Wood Block", 77, 8, 0);
            d[78] = D("Mute Cuica", O(15, 8, 15, 8, 1, 30, 0, E), O(14, 8, 15, 8, 1, 2, 0, E | V), 2, 0, 79);
            d[79] = D("Open Cuica", O(15, 5, 15, 5, 1, 30, 0, E), O(14, 5, 15, 5, 1, 2, 0, E | V), 2, 0, 74);
            d[80] = Bell("Mute Triangle", 96, 7, 2);
            d[81] = Bell("Open Triangle", 96, 3, 2);
        }
    }
}
