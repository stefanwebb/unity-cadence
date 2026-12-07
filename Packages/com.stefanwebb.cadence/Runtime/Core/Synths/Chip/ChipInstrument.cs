// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>
    /// A tracker-style chip instrument: a channel type (pulse, triangle, noise or wavetable) plus
    /// macros that animate volume, pitch, arpeggio and duty cycle at the synth's tick rate.
    /// <para>A plain serializable class with public fields, so Unity's serializer and Inspector can edit it.</para>
    /// </summary>
    [Serializable]
    public sealed class ChipInstrument
    {
        /// <summary>Number of steps in a wavetable.</summary>
        public const int WavetableLength = 32;

        /// <summary>Display name.</summary>
        public string Name = "New Instrument";

        /// <summary>The channel type this instrument plays on.</summary>
        public ChipWaveform Waveform = ChipWaveform.Pulse;

        /// <summary>Pulse duty cycle used when the duty macro is empty.</summary>
        public ChipDuty Duty = ChipDuty.Half;

        /// <summary>
        /// The 32-step wavetable, each value 0–15 (used by <see cref="ChipWaveform.Wavetable"/>).
        /// Missing or short tables fall back to a sine.
        /// </summary>
        public int[] Wavetable = ChipWavetables.Sine();

        /// <summary>For noise: use the short, 93-step "metallic" LFSR sequence instead of the long 32767-step one.</summary>
        public bool NoiseShortMode;

        /// <summary>Output gain multiplier for level balancing (1 = nominal).</summary>
        public float Gain = 1f;

        /// <summary>Semitones added to every note.</summary>
        public int Transpose;

        /// <summary>Fine tuning in cents.</summary>
        public float FineTune;

        /// <summary>Stereo pan offset −1 (left) .. +1 (right), added to the MIDI channel pan.</summary>
        public float Pan;

        /// <summary>Volume envelope: steps 0–15 per tick. Empty = constant 15 while held.</summary>
        public ChipMacro VolumeMacro = new ChipMacro();

        /// <summary>Arpeggio: semitone offsets per tick, e.g. 0,4,7 looped for the classic major-chord arpeggio.</summary>
        public ChipMacro ArpeggioMacro = new ChipMacro();

        /// <summary>Pitch: offsets in cents per tick (absolute offsets, or accumulated if <see cref="PitchMacroRelative"/>).</summary>
        public ChipMacro PitchMacro = new ChipMacro();

        /// <summary>When true the pitch macro's steps are added up tick by tick (a slide), like a tracker's relative pitch macro.</summary>
        public bool PitchMacroRelative;

        /// <summary>Duty: values 0–3 (see <see cref="ChipDuty"/>) per tick. For noise, odd values select the short mode.</summary>
        public ChipMacro DutyMacro = new ChipMacro();

        /// <summary>Built-in vibrato depth in cents (peak).</summary>
        public float VibratoDepth;

        /// <summary>Built-in vibrato rate in Hz (also used for the mod-wheel vibrato).</summary>
        public float VibratoRate = 5.5f;

        /// <summary>Ticks after note-on before the built-in vibrato starts.</summary>
        public int VibratoDelay;

        /// <summary>
        /// Fade-out length in ticks applied on key release when the volume macro has no release point
        /// (or after its release section ends on a non-zero value). 0 = cut immediately.
        /// </summary>
        public int ReleaseTicks = 6;

        /// <summary>Creates a default 50% pulse instrument.</summary>
        public ChipInstrument() { }

        /// <summary>Creates an instrument with a name and channel type.</summary>
        public ChipInstrument(string name, ChipWaveform waveform)
        {
            Name = name;
            Waveform = waveform;
        }

        /// <summary>A deep copy (macros and wavetable are copied too).</summary>
        public ChipInstrument Clone()
        {
            var c = (ChipInstrument)MemberwiseClone();
            c.Wavetable = Wavetable == null ? null : (int[])Wavetable.Clone();
            c.VolumeMacro = (VolumeMacro ?? new ChipMacro()).Clone();
            c.ArpeggioMacro = (ArpeggioMacro ?? new ChipMacro()).Clone();
            c.PitchMacro = (PitchMacro ?? new ChipMacro()).Clone();
            c.DutyMacro = (DutyMacro ?? new ChipMacro()).Clone();
            return c;
        }

        /// <summary>Replaces null fields (e.g. from old serialized data) with valid defaults and clamps values into range.</summary>
        public void Sanitize()
        {
            if (Name == null) Name = "";
            if (VolumeMacro == null) VolumeMacro = new ChipMacro();
            if (ArpeggioMacro == null) ArpeggioMacro = new ChipMacro();
            if (PitchMacro == null) PitchMacro = new ChipMacro();
            if (DutyMacro == null) DutyMacro = new ChipMacro();
            if (VolumeMacro.Steps == null) VolumeMacro.Steps = new int[0];
            if (ArpeggioMacro.Steps == null) ArpeggioMacro.Steps = new int[0];
            if (PitchMacro.Steps == null) PitchMacro.Steps = new int[0];
            if (DutyMacro.Steps == null) DutyMacro.Steps = new int[0];
            if (Wavetable == null || Wavetable.Length != WavetableLength)
            {
                var w = ChipWavetables.Sine();
                if (Wavetable != null) for (var i = 0; i < Math.Min(w.Length, Wavetable.Length); i++) w[i] = Wavetable[i];
                Wavetable = w;
            }
            for (var i = 0; i < Wavetable.Length; i++) Wavetable[i] = Math.Max(0, Math.Min(15, Wavetable[i]));
            for (var i = 0; i < VolumeMacro.Steps.Length; i++) VolumeMacro.Steps[i] = Math.Max(0, Math.Min(15, VolumeMacro.Steps[i]));
            for (var i = 0; i < DutyMacro.Steps.Length; i++) DutyMacro.Steps[i] = Math.Max(0, Math.Min(3, DutyMacro.Steps[i]));
            if (Gain < 0f) Gain = 0f;
            if (ReleaseTicks < 0) ReleaseTicks = 0;
            if (VibratoDelay < 0) VibratoDelay = 0;
            if (Pan < -1f) Pan = -1f; else if (Pan > 1f) Pan = 1f;
        }

        /// <inheritdoc />
        public override string ToString() => $"{Name} ({Waveform})";
    }
}
