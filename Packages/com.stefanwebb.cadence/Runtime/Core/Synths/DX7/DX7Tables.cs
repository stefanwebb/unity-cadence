// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// Lookup tables and parameter-to-physical-unit conversions of the FM engine. These are this
    /// project's own approximations of the DX7's published behaviour (0.75 dB level steps,
    /// exponential rates doubling every few steps, ±4 octave pitch EG, 0.06–47 Hz LFO), not data
    /// copied from any ROM or emulator.
    /// </summary>
    public static class DX7Tables
    {
        /// <summary>log2 of the sine table size (16384 entries, nearest-sample lookup: ~-84 dB phase noise).</summary>
        public const int SineBits = 14;
        /// <summary>Sine table size (one full cycle).</summary>
        public const int SineSize = 1 << SineBits;
        /// <summary>Shift from a 32-bit phase to a sine table index.</summary>
        public const int SineShift = 32 - SineBits;
        /// <summary>Half a table step in phase units; added before the shift to round to the nearest entry.</summary>
        public const uint SineHalfStep = 1u << (SineShift - 1);

        /// <summary>One sine cycle (plus one guard sample).</summary>
        public static readonly float[] Sine = new float[SineSize + 1];

        /// <summary>Attenuation resolution of <see cref="DbToGainTable"/>: entries per dB.</summary>
        public const int DbSteps = 32;
        /// <summary>Largest attenuation in dB that is not treated as silence.</summary>
        public const float MaxAttenuationDb = 100f;
        /// <summary>Linear gain for attenuations 0 … <see cref="MaxAttenuationDb"/> dB in 1/32 dB steps.</summary>
        public static readonly float[] DbToGainTable = new float[(int)(MaxAttenuationDb * DbSteps) + 2];

        /// <summary>dB per output level step.</summary>
        public const float DbPerLevelStep = 0.75f;

        // DX7-style scaling of levels below 20 onto the 0–127 internal range (levels >= 20 map to level + 28).
        private static readonly byte[] LowLevels = { 0, 5, 9, 13, 17, 20, 23, 25, 27, 29, 31, 33, 35, 37, 39, 41, 42, 43, 45, 46 };

        // LFO speed (0..99) breakpoints → Hz, interpolated linearly.
        private static readonly float[] LfoSpeedPoints = { 0.062f, 0.6f, 1.6f, 3.0f, 5.0f, 7.0f, 9.5f, 13f, 19f, 30f, 47f };

        /// <summary>Pitch modulation sensitivity 0–7 → peak vibrato depth in semitones at full depth.</summary>
        public static readonly float[] PitchModSensitivitySemitones = { 0f, 0.082f, 0.16f, 0.26f, 0.42f, 0.72f, 1.4f, 3.0f };

        /// <summary>Amplitude modulation sensitivity 0–3 → fraction of <see cref="AmpModRangeDb"/>.</summary>
        public static readonly float[] AmpModSensitivityScale = { 0f, 0.26f, 0.43f, 1f };

        /// <summary>Attenuation in dB at full LFO amplitude-modulation depth and sensitivity 3.</summary>
        public const float AmpModRangeDb = 36f;

        /// <summary>
        /// EG speed constant: an envelope segment moves K × 2^(q/4) dB per second, where
        /// q = rate × 41/64 (+ rate scaling), 0–63. Rate 99 crosses the full 96 dB range in ~11 ms,
        /// rate 60 in ~0.8 s, rate 40 in ~7 s.
        /// </summary>
        public const double EgSpeedConstant = 0.155;

        /// <summary>Attack-curve constant in dB: rising segments move faster the quieter they are (×(1 + att/AttackCurveDb)).</summary>
        public const float AttackCurveDb = 6.02f;

        /// <summary>A rising segment that starts quieter than this (dB) first jumps up to it, like the hardware.</summary>
        public const float AttackJumpDb = 72f;

        static DX7Tables()
        {
            for (var i = 0; i <= SineSize; i++) Sine[i] = (float)Math.Sin(2.0 * Math.PI * i / SineSize);
            for (var i = 0; i < DbToGainTable.Length; i++)
                DbToGainTable[i] = (float)Math.Pow(10.0, -(i / (double)DbSteps) / 20.0);
            DbToGainTable[DbToGainTable.Length - 1] = 0f;
        }

        /// <summary>Forces the static constructor to run (call from Initialize so the audio thread never builds tables).</summary>
        public static void Warm() { var _ = Sine[0]; }

        /// <summary>Converts an attenuation in dB (≥ 0) to linear gain via the table; ≥ 100 dB returns 0.</summary>
        public static float DbToGain(float db)
        {
            if (db <= 0f) return 1f;
            if (db >= MaxAttenuationDb) return 0f;
            return DbToGainTable[(int)(db * DbSteps + 0.5f)];
        }

        /// <summary>Scales a 0–99 level (output level or EG level) onto the internal 0–127 range.</summary>
        public static int ScaleLevel(int level)
        {
            if (level < 0) level = 0;
            if (level > 99) level = 99;
            return level >= 20 ? level + 28 : LowLevels[level];
        }

        /// <summary>Attenuation in dB of a 0–99 level: 99 → 0 dB, 0 → about 95 dB.</summary>
        public static float LevelToAttenuationDb(int level) => (127 - ScaleLevel(level)) * DbPerLevelStep;

        /// <summary>EG speed in dB per second for an effective rate q (0–63).</summary>
        public static double EgDbPerSecond(double q)
        {
            if (q < 0) q = 0;
            if (q > 63) q = 63;
            return EgSpeedConstant * Math.Pow(2.0, q / 4.0);
        }

        /// <summary>The effective rate q (0–63, before rate scaling) of a 0–99 EG rate.</summary>
        public static double RateToQ(int rate) => Math.Max(0, Math.Min(99, rate)) * 41.0 / 64.0;

        /// <summary>Rate scaling: the amount added to q for a MIDI note and a 0–7 rate scaling depth.</summary>
        public static double RateScalingQ(int note, int rateScaling)
        {
            var group = note / 3 - 7;
            if (group < 0) group = 0;
            if (group > 31) group = 31;
            return rateScaling * group / 8.0;
        }

        /// <summary>
        /// Keyboard level scaling attenuation in dB (negative = boost) for a note.
        /// </summary>
        public static float KeyboardScalingDb(DX7Operator op, int note)
        {
            var bp = op.BreakPoint + 21;
            int depth;
            DX7ScalingCurve curve;
            int distance;
            if (note < bp) { depth = op.LeftDepth; curve = op.LeftCurve; distance = bp - note; }
            else { depth = op.RightDepth; curve = op.RightCurve; distance = note - bp; }
            if (depth == 0 || distance == 0) return 0f;
            var group = (distance + 2) / 3;
            double units;
            if (curve == DX7ScalingCurve.NegativeLinear || curve == DX7ScalingCurve.PositiveLinear)
                units = group * depth / 32.0;
            else
                units = depth * 0.073 * (Math.Pow(2.0, group / 5.0) - 1.0);
            if (units > 127) units = 127;
            var db = (float)(units * DbPerLevelStep);
            return curve == DX7ScalingCurve.NegativeLinear || curve == DX7ScalingCurve.NegativeExponential ? db : -db;
        }

        /// <summary>Velocity attenuation in dB for a velocity 1–127 and a 0–7 sensitivity (127 → 0 dB).</summary>
        public static float VelocityDb(int velocity, int sensitivity)
        {
            if (sensitivity <= 0) return 0f;
            var v = Math.Max(1, Math.Min(127, velocity)) / 127.0;
            return (float)(sensitivity / 7.0 * 40.0 * (1.0 - Math.Sqrt(v)));
        }

        /// <summary>Detune 0–14 (7 = centre) → frequency multiplier (one cent per step).</summary>
        public static double DetuneRatio(int detune) => Math.Pow(2.0, (detune - 7) / 1200.0);

        /// <summary>LFO speed 0–99 → frequency in Hz (about 0.06 Hz to 47 Hz).</summary>
        public static float LfoSpeedHz(int speed)
        {
            speed = Math.Max(0, Math.Min(99, speed));
            var x = speed / 9.9f;
            var i = Math.Min(9, (int)x);
            var t = x - i;
            return LfoSpeedPoints[i] + (LfoSpeedPoints[i + 1] - LfoSpeedPoints[i]) * t;
        }

        /// <summary>LFO delay 0–99 → seconds before the LFO starts fading in (0 → none, 99 → ~4.5 s).</summary>
        public static float LfoDelaySeconds(int delay)
        {
            var d = Math.Max(0, Math.Min(99, delay)) / 99f;
            return 4.5f * d * d;
        }

        /// <summary>Pitch EG level 0–99 → pitch offset in semitones (50 = 0, extremes = ±48).</summary>
        public static float PitchEgSemitones(float level)
        {
            var x = (level - 50f) / 49.5f;
            if (x > 1f) x = 1f; else if (x < -1f) x = -1f;
            var a = Math.Abs(x);
            var s = 48f * (0.2f * a + 0.8f * a * a * a);
            return x < 0 ? -s : s;
        }

        /// <summary>Pitch EG rate 0–99 → speed in level units per second.</summary>
        public static float PitchEgLevelsPerSecond(int rate)
        {
            rate = Math.Max(0, Math.Min(99, rate));
            return (float)(1.5 * Math.Pow(2.0, rate / 8.3));
        }

        /// <summary>Feedback 0–7 → phase deviation in cycles per unit of the summed last two outputs.</summary>
        public static float FeedbackScale(int feedback)
        {
            if (feedback <= 0) return 0f;
            // FB 7: the average of the last two outputs deviates the phase by up to ±0.5 cycle (π rad).
            return 0.25f * (float)Math.Pow(2.0, Math.Min(7, feedback) - 7);
        }

        /// <summary>Portamento time 0–99 → glide time in seconds (0 = off, 99 ≈ 2.5 s).</summary>
        public static float PortamentoSeconds(int time)
        {
            if (time <= 0) return 0f;
            var t = Math.Min(99, time) / 99f;
            return 0.004f + 2.5f * t * t * t;
        }
    }
}
