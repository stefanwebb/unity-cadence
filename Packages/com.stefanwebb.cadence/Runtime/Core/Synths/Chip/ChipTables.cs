// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>
    /// Hardware-style lookup tables and helpers shared by the chip synthesizer: pulse duty sequences,
    /// the 32-step triangle sequence, the noise period table and console-style pitch quantisation.
    /// Values follow the publicly documented behaviour of the NES 2A03 APU and Game Boy wave channel.
    /// </summary>
    public static class ChipTables
    {
        /// <summary>NTSC NES CPU clock in Hz; the pulse, triangle and noise timers count CPU cycles.</summary>
        public const double NesCpuClock = 1789773.0;

        /// <summary>The 8-step pulse sequences for each <see cref="ChipDuty"/> (1 = high).</summary>
        public static readonly byte[][] DutySequences =
        {
            new byte[] { 0, 1, 0, 0, 0, 0, 0, 0 }, // 12.5%
            new byte[] { 0, 1, 1, 0, 0, 0, 0, 0 }, // 25%
            new byte[] { 0, 1, 1, 1, 1, 0, 0, 0 }, // 50%
            new byte[] { 1, 0, 0, 1, 1, 1, 1, 1 }, // 75% (25% inverted)
        };

        /// <summary>Duty cycle as a fraction for each <see cref="ChipDuty"/>.</summary>
        public static readonly float[] DutyFractions = { 0.125f, 0.25f, 0.5f, 0.75f };

        /// <summary>The 32-step, 4-bit triangle sequence: 15 down to 0, then 0 up to 15.</summary>
        public static readonly byte[] TriangleSequence =
        {
            15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0,
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
        };

        /// <summary>NTSC noise timer periods in CPU cycles, index 0 (highest pitch) to 15 (lowest).</summary>
        public static readonly int[] NoisePeriods = { 4, 8, 16, 32, 64, 96, 128, 160, 202, 254, 380, 508, 762, 1016, 2034, 4068 };

        /// <summary>
        /// Maps a (fractional) MIDI note to a noise period index: note 36 → 15 (lowest), rising one
        /// index every 4 semitones to note 96 → 0 (highest). Clamped to 0–15.
        /// </summary>
        public static int NoiseIndexForNote(float note)
        {
            var idx = 15 - (int)Math.Round((note - 36f) / 4f);
            return idx < 0 ? 0 : idx > 15 ? 15 : idx;
        }

        /// <summary>The MIDI note that selects a given noise period index (inverse of <see cref="NoiseIndexForNote"/>).</summary>
        public static int NoteForNoiseIndex(int index) => 36 + (15 - Math.Max(0, Math.Min(15, index))) * 4;

        /// <summary>LFSR clock rate in Hz for a noise period index.</summary>
        public static double NoiseClockHz(int index) => NesCpuClock / NoisePeriods[Math.Max(0, Math.Min(15, index))];

        /// <summary>
        /// Quantises a pulse frequency to what the NES pulse timer can produce
        /// (f = CPU / (16 × (t + 1)), 11-bit t clamped to 8..2047).
        /// </summary>
        public static double QuantizePulse(double hz)
        {
            if (hz <= 0) return 0;
            var t = Math.Round(NesCpuClock / (16.0 * hz)) - 1.0;
            if (t < 8) t = 8; else if (t > 2047) t = 2047;
            return NesCpuClock / (16.0 * (t + 1.0));
        }

        /// <summary>Quantises a triangle frequency to the NES triangle timer (f = CPU / (32 × (t + 1)), t clamped to 2..2047).</summary>
        public static double QuantizeTriangle(double hz)
        {
            if (hz <= 0) return 0;
            var t = Math.Round(NesCpuClock / (32.0 * hz)) - 1.0;
            if (t < 2) t = 2; else if (t > 2047) t = 2047;
            return NesCpuClock / (32.0 * (t + 1.0));
        }

        /// <summary>Quantises a wavetable frequency to the Game Boy wave channel (f = 65536 / (2048 − x), x clamped to 0..2047).</summary>
        public static double QuantizeWave(double hz)
        {
            if (hz <= 0) return 0;
            var x = Math.Round(2048.0 - 65536.0 / hz);
            if (x < 0) x = 0; else if (x > 2047) x = 2047;
            return 65536.0 / (2048.0 - x);
        }

        /// <summary>Game Boy wave-channel style volume: only 0, 25%, 50% and 100% exist. Maps 0–15 to 0, 4, 8 or 15 (in 15ths).</summary>
        public static int QuantizeWaveVolume(int level)
        {
            if (level <= 1) return 0;
            if (level <= 5) return 4;
            if (level <= 11) return 8;
            return 15;
        }

        /// <summary>
        /// Two-sample polynomial band-limited step residual. Add <c>h/2 × PolyBlep(t, dt)</c> for a
        /// discontinuity of height <c>h</c> at phase 0, where <c>t</c> is the phase (0..1) relative to it.
        /// </summary>
        public static float PolyBlep(float t, float dt)
        {
            if (t < dt)
            {
                t /= dt;
                return t + t - t * t - 1f;
            }
            if (t > 1f - dt)
            {
                t = (t - 1f) / dt;
                return t * t + t + t + 1f;
            }
            return 0f;
        }

        /// <summary>
        /// Two-sample polynomial band-limited ramp residual for a slope discontinuity at phase 0.
        /// Multiply by the slope change per sample.
        /// </summary>
        public static float PolyBlamp(float t, float dt)
        {
            if (t < dt)
            {
                t = t / dt - 1f;
                return -1f / 3f * t * t * t;
            }
            if (t > 1f - dt)
            {
                t = (t - 1f) / dt + 1f;
                return 1f / 3f * t * t * t;
            }
            return 0f;
        }
    }

    /// <summary>
    /// The 15-bit linear-feedback shift register of a console noise channel. Each clock shifts right and
    /// feeds back bit 0 XOR bit 1 (long mode, period 32767) or bit 0 XOR bit 6 (short mode, period 93).
    /// The output is high when bit 0 is clear.
    /// </summary>
    public struct ChipLfsr
    {
        /// <summary>The 15-bit register (power-on value 1).</summary>
        public int State;

        /// <summary>A register with the power-on value 1.</summary>
        public static ChipLfsr PowerOn => new ChipLfsr { State = 1 };

        /// <summary>Clocks the register once.</summary>
        public void Clock(bool shortMode)
        {
            var s = State == 0 ? 1 : State;
            var tap = shortMode ? (s >> 6) & 1 : (s >> 1) & 1;
            var feedback = (s & 1) ^ tap;
            State = (s >> 1) | (feedback << 14);
        }

        /// <summary>True when the channel output is high (bit 0 clear).</summary>
        public bool High => (State & 1) == 0;

        /// <summary>Counts clocks until the register returns to its starting state (the sequence period).</summary>
        public static int MeasurePeriod(bool shortMode, int seed = 1)
        {
            var r = new ChipLfsr { State = seed & 0x7FFF };
            if (r.State == 0) r.State = 1;
            var start = r.State;
            for (var i = 1; i <= 40000; i++)
            {
                r.Clock(shortMode);
                if (r.State == start) return i;
            }
            return -1;
        }
    }

    /// <summary>Ready-made 32-step × 4-bit wavetables.</summary>
    public static class ChipWavetables
    {
        /// <summary>A sine wave.</summary>
        public static int[] Sine() => Generate(p => Math.Sin(2 * Math.PI * p));

        /// <summary>A rising sawtooth.</summary>
        public static int[] Saw() => Generate(p => 2 * p - 1);

        /// <summary>A square wave.</summary>
        public static int[] Square() => Generate(p => p < 0.5 ? 1 : -1);

        /// <summary>A smooth triangle.</summary>
        public static int[] Triangle() => Generate(p => p < 0.5 ? 4 * p - 1 : 3 - 4 * p);

        /// <summary>Organ: fundamental plus octave and twelfth drawbars.</summary>
        public static int[] Organ() => Generate(p => (Math.Sin(2 * Math.PI * p) + 0.6 * Math.Sin(4 * Math.PI * p) + 0.4 * Math.Sin(6 * Math.PI * p)) / 1.6);

        /// <summary>A soft, flute-like wave (sine with a little second harmonic).</summary>
        public static int[] Soft() => Generate(p => (Math.Sin(2 * Math.PI * p) + 0.25 * Math.Sin(4 * Math.PI * p)) / 1.15);

        /// <summary>A buzzy, distorted wave (folded saw), good for gritty leads.</summary>
        public static int[] Buzz() => Generate(p => Math.Tanh(3 * Math.Sin(2 * Math.PI * p) + 1.5 * Math.Sin(6 * Math.PI * p)));

        /// <summary>A hollow bass wave (saw blended with a sub-pulse).</summary>
        public static int[] Bass() => Generate(p => 0.6 * (2 * p - 1) + 0.4 * (p < 0.5 ? 1 : -1));

        /// <summary>A bright, bell-ish wave with inharmonic-sounding partial emphasis.</summary>
        public static int[] Bell() => Generate(p => (Math.Sin(2 * Math.PI * p) + 0.5 * Math.Sin(2 * Math.PI * 3 * p) + 0.35 * Math.Sin(2 * Math.PI * 5 * p)) / 1.5);

        /// <summary>Samples a function of phase (0..1, returning −1..1) into 32 four-bit steps.</summary>
        public static int[] Generate(Func<double, double> f)
        {
            var w = new int[ChipInstrument.WavetableLength];
            double min = double.MaxValue, max = double.MinValue;
            var raw = new double[w.Length];
            for (var i = 0; i < w.Length; i++)
            {
                raw[i] = f((i + 0.5) / w.Length);
                min = Math.Min(min, raw[i]);
                max = Math.Max(max, raw[i]);
            }
            var range = Math.Max(1e-9, max - min);
            for (var i = 0; i < w.Length; i++) w[i] = (int)Math.Round((raw[i] - min) / range * 15.0);
            return w;
        }
    }
}
