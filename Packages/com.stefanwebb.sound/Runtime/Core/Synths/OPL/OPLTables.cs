// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.OPL
{
    /// <summary>
    /// Constants, lookup tables and pure helper functions of the OPL-style FM engine.
    /// <para>
    /// The engine works like the Yamaha YM3812/YMF262 family as described in their public data
    /// sheets: an operator looks up the logarithm of a quarter sine wave, adds its (logarithmic)
    /// envelope and level attenuation, and converts back to linear with an exponent table. A
    /// 10-bit phase covers one waveform cycle; attenuation is measured in 1/256 of an octave
    /// (≈ 0.0235 dB) "log units", and the envelope generator works in 0.1875 dB steps (8 log units).
    /// </para>
    /// <para>All tables here are computed from those definitions; no chip ROM is included.</para>
    /// </summary>
    public static class OPLTables
    {
        /// <summary>The native output rate of an OPL2/OPL3 clocked from a 14.31818 MHz crystal: 14318180 / 288 ≈ 49716 Hz.</summary>
        public const double ChipRate = 14318180.0 / 288.0;

        /// <summary>Attenuation of the envelope generator at full silence (9 bits, 0.1875 dB per step ≈ 96 dB).</summary>
        public const int MaxAttenuation = 511;

        /// <summary>Largest linear operator output (13-bit signed range).</summary>
        public const int MaxOutput = 4085;

        /// <summary>
        /// −log2(sin(x)) for the first quarter of a sine wave, 256 entries, in log units (1/256 octave).
        /// Entry i is the value at phase (i + 0.5) / 1024 of a cycle.
        /// </summary>
        public static readonly ushort[] LogSin = new ushort[256];

        /// <summary>
        /// Exponent table: 2^((255 − i) / 256) × 2048, 256 entries (2048..4085). A total attenuation t
        /// in log units converts to <c>Exp[t &amp; 255] &gt;&gt; (t &gt;&gt; 8)</c>.
        /// </summary>
        public static readonly ushort[] Exp = new ushort[256];

        /// <summary>
        /// The frequency multiplier table, doubled so it stays integral: MULT 0 = ×0.5, 1 = ×1 … 10 = ×10,
        /// and the chip's quirk where 11 plays as ×10, 13 as ×12 and 14 as ×15.
        /// </summary>
        public static readonly byte[] MultiplierX2 = { 1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 20, 24, 24, 30, 30 };

        /// <summary>
        /// Key scale level base attenuation by the top 4 bits of the F-number, in 0.75 dB units for
        /// block 7 at the 6 dB/octave setting. Follows 6 dB per octave of F-number (32 + 8·log2(i)).
        /// </summary>
        public static readonly byte[] KslBase = new byte[16];

        /// <summary>Envelope increment patterns for the four fractional rate steps (rates up to 12).</summary>
        private static readonly byte[,] EgPatternLow =
        {
            { 0, 1, 0, 1, 0, 1, 0, 1 },
            { 0, 1, 0, 1, 1, 1, 0, 1 },
            { 0, 1, 1, 1, 0, 1, 1, 1 },
            { 0, 1, 1, 1, 1, 1, 1, 1 },
        };

        /// <summary>Envelope increment patterns for rates 13 and above (doubled per rate).</summary>
        private static readonly byte[,] EgPatternHigh =
        {
            { 1, 1, 1, 1, 1, 1, 1, 1 },
            { 1, 1, 1, 2, 1, 1, 1, 2 },
            { 1, 2, 1, 2, 1, 2, 1, 2 },
            { 1, 2, 2, 2, 1, 2, 2, 2 },
        };

        static OPLTables()
        {
            for (var i = 0; i < 256; i++)
            {
                var s = Math.Sin((i + 0.5) * Math.PI / 512.0);
                LogSin[i] = (ushort)Math.Round(-Math.Log(s, 2.0) * 256.0);
                Exp[i] = (ushort)Math.Round(Math.Pow(2.0, (255 - i) / 256.0) * 2048.0);
            }
            Exp[0] = MaxOutput;
            KslBase[0] = 0;
            for (var i = 1; i < 16; i++) KslBase[i] = (byte)Math.Min(64, Math.Round(32.0 + 8.0 * Math.Log(i, 2.0)));
        }

        /// <summary>The effective frequency multiplier for a 4-bit MULT value (0.5, 1, 2 … 10, 10, 12, 12, 15, 15).</summary>
        public static double Multiplier(int mult) => MultiplierX2[mult & 15] * 0.5;

        /// <summary>
        /// Frequency in Hz produced by an F-number (0–1023) and block (octave, 0–7) at the chip rate:
        /// <c>fnum × 49716 / 2^(20 − block)</c>.
        /// </summary>
        public static double BlockFnumToHz(int block, int fnum, double chipRate = ChipRate) =>
            fnum * chipRate / (1 << (20 - (block & 7)));

        /// <summary>
        /// Chooses the block and F-number that play <paramref name="hz"/> most precisely (the lowest
        /// block whose F-number fits in 10 bits, so the F-number sits in 512–1023 where possible).
        /// </summary>
        public static void HzToBlockFnum(double hz, out int block, out int fnum, double chipRate = ChipRate)
        {
            if (!(hz > 0)) { block = 0; fnum = 0; return; }
            for (block = 0; block < 8; block++)
            {
                var f = hz * (1 << (20 - block)) / chipRate;
                var r = (int)Math.Round(f);
                if (r <= 1023) { fnum = r; return; }
            }
            block = 7;
            fnum = 1023;
        }

        /// <summary>Exact (fractional) F-number for <paramref name="hz"/> in a given block.</summary>
        public static double HzToFnumExact(double hz, int block, double chipRate = ChipRate) =>
            hz * (1 << (20 - block)) / chipRate;

        /// <summary>
        /// The 4-bit key scale number used for rate scaling: block × 2 plus the F-number's top bit
        /// (bit 9, or bit 8 when the note-select flag NTS is set).
        /// </summary>
        public static int KeyScaleNumber(int block, int fnum, bool noteSelect = false) =>
            ((block & 7) << 1) | ((fnum >> (noteSelect ? 8 : 9)) & 1);

        /// <summary>
        /// Key scale level attenuation in envelope units (0.1875 dB) for a KSL setting
        /// (0 = off, 1 = 3 dB/oct, 2 = 1.5 dB/oct, 3 = 6 dB/oct).
        /// </summary>
        public static int KslAttenuation(int ksl, int block, int fnum)
        {
            ksl &= 3;
            if (ksl == 0) return 0;
            var a = KslBase[(fnum >> 6) & 15] - 8 * (7 - (block & 7));
            if (a <= 0) return 0;
            // a is in 0.75 dB units (= 4 envelope units) at 6 dB/oct.
            switch (ksl)
            {
                case 1: return a << 1; // 3 dB/oct
                case 2: return a;      // 1.5 dB/oct
                default: return a << 2; // 6 dB/oct
            }
        }

        /// <summary>
        /// Effective envelope rate 0–63 for a 4-bit rate and key scale number, with key scale rate
        /// (KSR) off (+ksn/4) or on (+ksn). A 4-bit rate of 0 means "never changes".
        /// </summary>
        public static int EffectiveRate(int rate, int ksn, bool ksr)
        {
            if (rate == 0) return 0;
            var r = (rate << 2) + (ksr ? ksn : ksn >> 2);
            return r > 63 ? 63 : r;
        }

        /// <summary>
        /// The envelope increment for an effective rate at a given global envelope counter value.
        /// Rates up to 12 step every 2^(12−rate) samples using a fractional pattern; rates 13–15 step
        /// every sample by doubling amounts. Each rate is twice as fast as the previous one.
        /// </summary>
        public static int EnvelopeIncrement(int effectiveRate, uint counter)
        {
            if (effectiveRate == 0) return 0;
            var r = effectiveRate >> 2;
            var lo = effectiveRate & 3;
            if (r < 13)
            {
                var shift = 12 - r;
                if ((counter & ((1u << shift) - 1)) != 0) return 0;
                return EgPatternLow[lo, (int)(counter >> shift) & 7];
            }
            return EgPatternHigh[lo, (int)(counter & 7)] << (r - 13);
        }

        /// <summary>
        /// Linear output (signed, about ±4085) of one operator waveform at a 10-bit phase index with
        /// a total attenuation in log units (envelope units × 8).
        /// </summary>
        /// <param name="waveform">0 sine, 1 half-sine, 2 absolute sine, 3 quarter (pulse) sine,
        /// 4 alternating sine, 5 camel sine, 6 square, 7 logarithmic sawtooth.</param>
        /// <param name="phase">Phase index; only the low 10 bits are used.</param>
        /// <param name="attenuation">Attenuation in log units (1/256 octave).</param>
        public static int WaveSample(int waveform, int phase, int attenuation)
        {
            phase &= 1023;
            int level;
            var negative = false;
            switch (waveform & 7)
            {
                case 0: // sine
                    level = SineLevel(phase);
                    negative = phase >= 512;
                    break;
                case 1: // half-sine
                    if (phase >= 512) return 0;
                    level = SineLevel(phase);
                    break;
                case 2: // absolute sine
                    level = SineLevel(phase);
                    break;
                case 3: // quarter sine ("pulse sine"): rising quarters only
                    if ((phase & 256) != 0) return 0;
                    level = LogSin[phase & 255];
                    break;
                case 4: // alternating sine: double-speed sine in the first half, silence in the second
                    if (phase >= 512) return 0;
                    level = SineLevel((phase << 1) & 1023);
                    negative = (phase & 256) != 0;
                    break;
                case 5: // camel sine: double-speed absolute sine in the first half
                    if (phase >= 512) return 0;
                    level = SineLevel((phase << 1) & 1023);
                    break;
                case 6: // square
                    level = 0;
                    negative = phase >= 512;
                    break;
                default: // logarithmic sawtooth: exponential decay from each half's start
                    if (phase < 512) level = phase << 3;
                    else { level = (1023 - phase) << 3; negative = true; }
                    break;
            }
            var t = level + attenuation;
            if (t >= 13 << 8) return 0;
            var v = Exp[t & 255] >> (t >> 8);
            return negative ? -v : v;
        }

        private static int SineLevel(int phase) =>
            (phase & 256) != 0 ? LogSin[255 - (phase & 255)] : LogSin[phase & 255];

        /// <summary>Converts a gain (0..1] to OPL total-level steps (0.75 dB each), clamped to 0–63.</summary>
        public static int GainToTotalLevel(double gain)
        {
            if (gain <= 0) return 63;
            var tl = (int)Math.Round(-20.0 * Math.Log10(gain) / 0.75);
            return tl < 0 ? 0 : tl > 63 ? 63 : tl;
        }
    }
}
