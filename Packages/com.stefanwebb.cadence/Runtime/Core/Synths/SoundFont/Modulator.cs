// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>General controller palette indices used when the CC flag of a modulator source is clear (SF2.04 8.2.1).</summary>
    public enum ModulatorController : byte
    {
        /// <summary>No controller: the source acts as a constant 1.</summary>
        None = 0,
        /// <summary>Note-on velocity.</summary>
        NoteOnVelocity = 2,
        /// <summary>Note-on key number.</summary>
        NoteOnKey = 3,
        /// <summary>Polyphonic (key) pressure.</summary>
        PolyPressure = 10,
        /// <summary>Channel pressure (aftertouch).</summary>
        ChannelPressure = 13,
        /// <summary>Pitch wheel (14-bit).</summary>
        PitchWheel = 14,
        /// <summary>Pitch wheel sensitivity (RPN 0) in semitones.</summary>
        PitchWheelSensitivity = 16,
        /// <summary>Output of another modulator (linked modulators; not supported, evaluates to 0).</summary>
        Link = 127,
    }

    /// <summary>Source curve types (SF2.04 8.2.1).</summary>
    public enum ModulatorCurve : byte
    {
        /// <summary>Linear.</summary>
        Linear = 0,
        /// <summary>Concave: the GM 40·log10 curve, slow start, steep end.</summary>
        Concave = 1,
        /// <summary>Convex: steep start, slow end.</summary>
        Convex = 2,
        /// <summary>Switch: 0 below the midpoint, 1 above.</summary>
        Switch = 3,
    }

    /// <summary>
    /// Builds and decodes the 16-bit SFModulator source enumeration: controller index (bits 0–6),
    /// CC flag (bit 7), direction (bit 8, 1 = max→min), polarity (bit 9, 1 = bipolar) and curve (bits 10–15).
    /// </summary>
    public static class ModulatorSource
    {
        /// <summary>Encodes a general-controller source.</summary>
        public static ushort General(ModulatorController controller, ModulatorCurve curve = ModulatorCurve.Linear, bool bipolar = false, bool negative = false) =>
            Make((int)controller, false, curve, bipolar, negative);

        /// <summary>Encodes a MIDI continuous-controller source (CC 0–127).</summary>
        public static ushort Midi(int cc, ModulatorCurve curve = ModulatorCurve.Linear, bool bipolar = false, bool negative = false) =>
            Make(cc, true, curve, bipolar, negative);

        private static ushort Make(int index, bool cc, ModulatorCurve curve, bool bipolar, bool negative) =>
            (ushort)((index & 0x7F) | (cc ? 0x80 : 0) | (negative ? 0x100 : 0) | (bipolar ? 0x200 : 0) | ((int)curve << 10));

        /// <summary>The controller index (CC number if <see cref="IsMidiController"/>).</summary>
        public static int Index(ushort source) => source & 0x7F;

        /// <summary>True if the source is a MIDI CC rather than a general controller.</summary>
        public static bool IsMidiController(ushort source) => (source & 0x80) != 0;

        /// <summary>True if the source maps max→min.</summary>
        public static bool IsNegative(ushort source) => (source & 0x100) != 0;

        /// <summary>True if the source is bipolar (−1..1) rather than unipolar (0..1).</summary>
        public static bool IsBipolar(ushort source) => (source & 0x200) != 0;

        /// <summary>The curve type.</summary>
        public static ModulatorCurve Curve(ushort source) => (ModulatorCurve)((source >> 10) & 0x3F);
    }

    /// <summary>
    /// A SoundFont modulator (SF2.04 8.2): <c>Amount × f(Source) × f(AmountSource)</c> added to the
    /// <see cref="Destination"/> generator, optionally through a transform.
    /// </summary>
    [Serializable]
    public struct Modulator : IEquatable<Modulator>
    {
        /// <summary>Primary source (SFModulator encoding, see <see cref="ModulatorSource"/>).</summary>
        public ushort Source;
        /// <summary>Destination generator (bit 15 set = link to another modulator; unsupported).</summary>
        public GeneratorType Destination;
        /// <summary>Signed amount in the destination's units.</summary>
        public short Amount;
        /// <summary>Secondary source that scales the amount (0 = constant 1).</summary>
        public ushort AmountSource;
        /// <summary>Output transform: 0 = linear, 2 = absolute value.</summary>
        public ushort Transform;

        /// <summary>Creates a modulator.</summary>
        public Modulator(ushort source, GeneratorType destination, short amount, ushort amountSource = 0, ushort transform = 0)
        {
            Source = source;
            Destination = destination;
            Amount = amount;
            AmountSource = amountSource;
            Transform = transform;
        }

        /// <summary>
        /// True if two modulators are "identical" in the spec's sense (same sources, destination and
        /// transform; the amount may differ), meaning the later one replaces the earlier.
        /// </summary>
        public bool IsIdenticalTo(Modulator other) =>
            Source == other.Source && Destination == other.Destination && AmountSource == other.AmountSource && Transform == other.Transform;

        /// <inheritdoc />
        public bool Equals(Modulator other) => IsIdenticalTo(other) && Amount == other.Amount;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is Modulator m && Equals(m);

        /// <inheritdoc />
        public override int GetHashCode() => Source | ((int)Destination << 16) ^ (Amount * 31) ^ (AmountSource << 7) ^ Transform;

        /// <inheritdoc />
        public override string ToString() => $"Mod src=0x{Source:X4} dst={Destination} amt={Amount} amtSrc=0x{AmountSource:X4} tr={Transform}";

        /// <summary>
        /// The ten SF2.04 default modulators (section 8.4) that every instrument zone implicitly has:
        /// velocity → attenuation and filter cutoff, channel pressure and CC1 → vibrato depth,
        /// CC7/CC11 → attenuation, CC10 → pan, CC91/CC93 → reverb/chorus send, pitch wheel → pitch.
        /// Returns a new array each call.
        /// </summary>
        public static Modulator[] CreateDefaults() => new[]
        {
            new Modulator(ModulatorSource.General(ModulatorController.NoteOnVelocity, ModulatorCurve.Concave, false, true), GeneratorType.InitialAttenuation, 960),
            new Modulator(ModulatorSource.General(ModulatorController.NoteOnVelocity, ModulatorCurve.Linear, false, true), GeneratorType.InitialFilterFc, -2400),
            new Modulator(ModulatorSource.General(ModulatorController.ChannelPressure), GeneratorType.VibLfoToPitch, 50),
            new Modulator(ModulatorSource.Midi(1), GeneratorType.VibLfoToPitch, 50),
            new Modulator(ModulatorSource.Midi(7, ModulatorCurve.Concave, false, true), GeneratorType.InitialAttenuation, 960),
            new Modulator(ModulatorSource.Midi(10, ModulatorCurve.Linear, true), GeneratorType.Pan, 1000),
            new Modulator(ModulatorSource.Midi(11, ModulatorCurve.Concave, false, true), GeneratorType.InitialAttenuation, 960),
            new Modulator(ModulatorSource.Midi(91), GeneratorType.ReverbEffectsSend, 200),
            new Modulator(ModulatorSource.Midi(93), GeneratorType.ChorusEffectsSend, 200),
            new Modulator(ModulatorSource.General(ModulatorController.PitchWheel, ModulatorCurve.Linear, true), GeneratorType.FineTune, 12700,
                ModulatorSource.General(ModulatorController.PitchWheelSensitivity)),
        };

        /// <summary>
        /// Cadence's optional extra defaults for the GS/XG "sound controllers": CC71 resonance,
        /// CC74 brightness (filter cutoff), CC73 attack and CC72 release time, all bipolar around 64.
        /// Enabled by <see cref="SoundFontSynthesizer.UseSoundControllers"/>.
        /// </summary>
        public static Modulator[] CreateSoundControllerDefaults() => new[]
        {
            new Modulator(ModulatorSource.Midi(71, ModulatorCurve.Linear, true), GeneratorType.InitialFilterQ, 200),
            new Modulator(ModulatorSource.Midi(74, ModulatorCurve.Linear, true), GeneratorType.InitialFilterFc, 4800),
            new Modulator(ModulatorSource.Midi(73, ModulatorCurve.Linear, true), GeneratorType.AttackVolEnv, 4800),
            new Modulator(ModulatorSource.Midi(72, ModulatorCurve.Linear, true), GeneratorType.ReleaseVolEnv, 4800),
        };
    }
}
