// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>
    /// SoundFont 2 generator operators (SF2.04 section 8.1.2). The numeric values are the file encoding.
    /// Units: timecents (tc, seconds = 2^(tc/1200)), absolute cents (Hz = 8.176·2^(c/1200)),
    /// centibels (cB, 1/10 dB) and 0.1 % steps, as noted on each member.
    /// </summary>
    public enum GeneratorType : ushort
    {
        /// <summary>Offset in sample points added to the sample start.</summary>
        StartAddrsOffset = 0,
        /// <summary>Offset in sample points added to the sample end.</summary>
        EndAddrsOffset = 1,
        /// <summary>Offset in sample points added to the loop start.</summary>
        StartloopAddrsOffset = 2,
        /// <summary>Offset in sample points added to the loop end.</summary>
        EndloopAddrsOffset = 3,
        /// <summary>Offset in 32768-sample units added to the sample start.</summary>
        StartAddrsCoarseOffset = 4,
        /// <summary>Modulation LFO to pitch, cents at full excursion.</summary>
        ModLfoToPitch = 5,
        /// <summary>Vibrato LFO to pitch, cents at full excursion.</summary>
        VibLfoToPitch = 6,
        /// <summary>Modulation envelope to pitch, cents at peak.</summary>
        ModEnvToPitch = 7,
        /// <summary>Low-pass filter cutoff, absolute cents (1500–13500; 13500 ≈ 20 kHz = open).</summary>
        InitialFilterFc = 8,
        /// <summary>Low-pass filter resonance peak height in cB (0–960).</summary>
        InitialFilterQ = 9,
        /// <summary>Modulation LFO to filter cutoff, cents.</summary>
        ModLfoToFilterFc = 10,
        /// <summary>Modulation envelope to filter cutoff, cents at peak.</summary>
        ModEnvToFilterFc = 11,
        /// <summary>Offset in 32768-sample units added to the sample end.</summary>
        EndAddrsCoarseOffset = 12,
        /// <summary>Modulation LFO to volume, cB at full excursion.</summary>
        ModLfoToVolume = 13,
        /// <summary>Unused.</summary>
        Unused1 = 14,
        /// <summary>Chorus send in 0.1 % (0–1000).</summary>
        ChorusEffectsSend = 15,
        /// <summary>Reverb send in 0.1 % (0–1000).</summary>
        ReverbEffectsSend = 16,
        /// <summary>Pan in 0.1 % (−500 = left, +500 = right).</summary>
        Pan = 17,
        /// <summary>Unused.</summary>
        Unused2 = 18,
        /// <summary>Unused.</summary>
        Unused3 = 19,
        /// <summary>Unused.</summary>
        Unused4 = 20,
        /// <summary>Modulation LFO delay, timecents.</summary>
        DelayModLfo = 21,
        /// <summary>Modulation LFO frequency, absolute cents.</summary>
        FreqModLfo = 22,
        /// <summary>Vibrato LFO delay, timecents.</summary>
        DelayVibLfo = 23,
        /// <summary>Vibrato LFO frequency, absolute cents.</summary>
        FreqVibLfo = 24,
        /// <summary>Modulation envelope delay, timecents.</summary>
        DelayModEnv = 25,
        /// <summary>Modulation envelope attack, timecents.</summary>
        AttackModEnv = 26,
        /// <summary>Modulation envelope hold, timecents.</summary>
        HoldModEnv = 27,
        /// <summary>Modulation envelope decay, timecents.</summary>
        DecayModEnv = 28,
        /// <summary>Modulation envelope sustain, decrease in 0.1 % of peak (0–1000).</summary>
        SustainModEnv = 29,
        /// <summary>Modulation envelope release, timecents.</summary>
        ReleaseModEnv = 30,
        /// <summary>Key number to modulation envelope hold, tc per key (relative to key 60).</summary>
        KeynumToModEnvHold = 31,
        /// <summary>Key number to modulation envelope decay, tc per key (relative to key 60).</summary>
        KeynumToModEnvDecay = 32,
        /// <summary>Volume envelope delay, timecents.</summary>
        DelayVolEnv = 33,
        /// <summary>Volume envelope attack, timecents.</summary>
        AttackVolEnv = 34,
        /// <summary>Volume envelope hold, timecents.</summary>
        HoldVolEnv = 35,
        /// <summary>Volume envelope decay, timecents (time for a full 96 dB fall).</summary>
        DecayVolEnv = 36,
        /// <summary>Volume envelope sustain, attenuation in cB (0–1440).</summary>
        SustainVolEnv = 37,
        /// <summary>Volume envelope release, timecents (time for a full 96 dB fall).</summary>
        ReleaseVolEnv = 38,
        /// <summary>Key number to volume envelope hold, tc per key (relative to key 60).</summary>
        KeynumToVolEnvHold = 39,
        /// <summary>Key number to volume envelope decay, tc per key (relative to key 60).</summary>
        KeynumToVolEnvDecay = 40,
        /// <summary>Preset zone terminal: index of the instrument.</summary>
        Instrument = 41,
        /// <summary>Reserved.</summary>
        Reserved1 = 42,
        /// <summary>Key range: low byte = lowest key, high byte = highest key.</summary>
        KeyRange = 43,
        /// <summary>Velocity range: low byte = lowest, high byte = highest.</summary>
        VelRange = 44,
        /// <summary>Offset in 32768-sample units added to the loop start.</summary>
        StartloopAddrsCoarseOffset = 45,
        /// <summary>Forces the MIDI key number (−1 = off).</summary>
        Keynum = 46,
        /// <summary>Forces the MIDI velocity (−1 = off).</summary>
        Velocity = 47,
        /// <summary>Attenuation in cB (0–1440).</summary>
        InitialAttenuation = 48,
        /// <summary>Reserved.</summary>
        Reserved2 = 49,
        /// <summary>Offset in 32768-sample units added to the loop end.</summary>
        EndloopAddrsCoarseOffset = 50,
        /// <summary>Pitch offset in semitones.</summary>
        CoarseTune = 51,
        /// <summary>Pitch offset in cents.</summary>
        FineTune = 52,
        /// <summary>Instrument zone terminal: index of the sample header.</summary>
        SampleId = 53,
        /// <summary>0 = no loop, 1 = loop continuously, 3 = loop until release then play to end.</summary>
        SampleModes = 54,
        /// <summary>Reserved.</summary>
        Reserved3 = 55,
        /// <summary>Cents per key (100 = equal temperament, 0 = every key plays the root pitch).</summary>
        ScaleTuning = 56,
        /// <summary>Exclusive class (0 = none). A new note terminates sounding notes of the same class on the channel.</summary>
        ExclusiveClass = 57,
        /// <summary>Overrides the sample's root key (−1 = use the sample's).</summary>
        OverridingRootKey = 58,
        /// <summary>Unused.</summary>
        Unused5 = 59,
        /// <summary>End marker (never stored in zones).</summary>
        EndOper = 60,
    }

    /// <summary>Static metadata about generators: defaults, legal ranges and which levels they apply to.</summary>
    public static class Generators
    {
        /// <summary>Number of generator operators defined by the spec (0–60).</summary>
        public const int Count = 61;

        private static readonly short[] Defaults = new short[Count];
        private static readonly short[] Min = new short[Count];
        private static readonly short[] Max = new short[Count];

        static Generators()
        {
            for (var i = 0; i < Count; i++) { Min[i] = short.MinValue; Max[i] = short.MaxValue; }
            Set(GeneratorType.ModLfoToPitch, 0, -12000, 12000);
            Set(GeneratorType.VibLfoToPitch, 0, -12000, 12000);
            Set(GeneratorType.ModEnvToPitch, 0, -12000, 12000);
            Set(GeneratorType.InitialFilterFc, 13500, 1500, 13500);
            Set(GeneratorType.InitialFilterQ, 0, 0, 960);
            Set(GeneratorType.ModLfoToFilterFc, 0, -12000, 12000);
            Set(GeneratorType.ModEnvToFilterFc, 0, -12000, 12000);
            Set(GeneratorType.ModLfoToVolume, 0, -960, 960);
            Set(GeneratorType.ChorusEffectsSend, 0, 0, 1000);
            Set(GeneratorType.ReverbEffectsSend, 0, 0, 1000);
            Set(GeneratorType.Pan, 0, -500, 500);
            Set(GeneratorType.DelayModLfo, -12000, -12000, 5000);
            Set(GeneratorType.FreqModLfo, 0, -16000, 4500);
            Set(GeneratorType.DelayVibLfo, -12000, -12000, 5000);
            Set(GeneratorType.FreqVibLfo, 0, -16000, 4500);
            Set(GeneratorType.DelayModEnv, -12000, -12000, 5000);
            Set(GeneratorType.AttackModEnv, -12000, -12000, 8000);
            Set(GeneratorType.HoldModEnv, -12000, -12000, 5000);
            Set(GeneratorType.DecayModEnv, -12000, -12000, 8000);
            Set(GeneratorType.SustainModEnv, 0, 0, 1000);
            Set(GeneratorType.ReleaseModEnv, -12000, -12000, 8000);
            Set(GeneratorType.KeynumToModEnvHold, 0, -1200, 1200);
            Set(GeneratorType.KeynumToModEnvDecay, 0, -1200, 1200);
            Set(GeneratorType.DelayVolEnv, -12000, -12000, 5000);
            Set(GeneratorType.AttackVolEnv, -12000, -12000, 8000);
            Set(GeneratorType.HoldVolEnv, -12000, -12000, 5000);
            Set(GeneratorType.DecayVolEnv, -12000, -12000, 8000);
            Set(GeneratorType.SustainVolEnv, 0, 0, 1440);
            Set(GeneratorType.ReleaseVolEnv, -12000, -12000, 8000);
            Set(GeneratorType.KeynumToVolEnvHold, 0, -1200, 1200);
            Set(GeneratorType.KeynumToVolEnvDecay, 0, -1200, 1200);
            Set(GeneratorType.KeyRange, 127 << 8, short.MinValue, short.MaxValue);
            Set(GeneratorType.VelRange, 127 << 8, short.MinValue, short.MaxValue);
            Set(GeneratorType.Keynum, -1, -1, 127);
            Set(GeneratorType.Velocity, -1, -1, 127);
            Set(GeneratorType.InitialAttenuation, 0, 0, 1440);
            Set(GeneratorType.CoarseTune, 0, -120, 120);
            Set(GeneratorType.FineTune, 0, -99, 99);
            Set(GeneratorType.SampleModes, 0, 0, 3);
            Set(GeneratorType.ScaleTuning, 100, 0, 1200);
            Set(GeneratorType.ExclusiveClass, 0, 0, 127);
            Set(GeneratorType.OverridingRootKey, -1, -1, 127);
        }

        private static void Set(GeneratorType g, int def, int min, int max)
        {
            Defaults[(int)g] = (short)def;
            Min[(int)g] = (short)min;
            Max[(int)g] = (short)max;
        }

        /// <summary>The spec default of a generator (the value used when no zone sets it).</summary>
        public static short GetDefault(GeneratorType type) => (int)type < Count ? Defaults[(int)type] : (short)0;

        /// <summary>Clamps a (summed) generator value to the spec's legal range.</summary>
        public static float Clamp(int index, float value)
        {
            if (index < 0 || index >= Count) return value;
            if (value < Min[index]) return Min[index];
            if (value > Max[index]) return Max[index];
            return value;
        }

        /// <summary>
        /// True if the generator may appear at preset level, where it is an additive offset. Sample
        /// addresses, key/velocity overrides, sample modes, exclusive class and root key are
        /// instrument-only (SF2.04 8.5) and are ignored in preset zones.
        /// </summary>
        public static bool IsValidAtPresetLevel(GeneratorType type)
        {
            switch (type)
            {
                case GeneratorType.StartAddrsOffset:
                case GeneratorType.EndAddrsOffset:
                case GeneratorType.StartloopAddrsOffset:
                case GeneratorType.EndloopAddrsOffset:
                case GeneratorType.StartAddrsCoarseOffset:
                case GeneratorType.EndAddrsCoarseOffset:
                case GeneratorType.StartloopAddrsCoarseOffset:
                case GeneratorType.EndloopAddrsCoarseOffset:
                case GeneratorType.Keynum:
                case GeneratorType.Velocity:
                case GeneratorType.SampleModes:
                case GeneratorType.ExclusiveClass:
                case GeneratorType.OverridingRootKey:
                case GeneratorType.SampleId:
                    return false;
                default:
                    return (int)type < Count;
            }
        }

        /// <summary>True for generators that hold a lo/hi byte range rather than a signed value.</summary>
        public static bool IsRange(GeneratorType type) => type == GeneratorType.KeyRange || type == GeneratorType.VelRange;
    }
}
