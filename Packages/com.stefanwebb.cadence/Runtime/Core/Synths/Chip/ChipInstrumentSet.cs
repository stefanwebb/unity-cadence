// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>
    /// Everything a <see cref="ChipSynthesizer"/> plays: melodic instruments, a General MIDI program
    /// map that picks an instrument for each GM program 0–127, and a drum kit for the percussion channel.
    /// </summary>
    [Serializable]
    public sealed class ChipInstrumentSet
    {
        /// <summary>Number of entries in <see cref="ProgramMap"/>.</summary>
        public const int ProgramCount = 128;

        /// <summary>Display name.</summary>
        public string Name = "Instrument Set";

        /// <summary>Melodic instruments.</summary>
        public List<ChipInstrument> Instruments = new List<ChipInstrument>();

        /// <summary>
        /// For each GM program 0–127, the index into <see cref="Instruments"/> to play. Out-of-range or
        /// missing entries fall back to instrument 0 (or to the program number if it is a valid index).
        /// </summary>
        public int[] ProgramMap = new int[ProgramCount];

        /// <summary>The kit used on percussion channels (MIDI channel 10 by default).</summary>
        public ChipDrumKit DrumKit = new ChipDrumKit();

        /// <summary>
        /// The instrument for a MIDI program. With <paramref name="useProgramMap"/> the GM map is used;
        /// otherwise the program number indexes <see cref="Instruments"/> directly. Never returns null
        /// unless the set has no instruments.
        /// </summary>
        public ChipInstrument GetInstrument(int program, bool useProgramMap)
        {
            if (Instruments == null || Instruments.Count == 0) return null;
            var index = program;
            if (useProgramMap && ProgramMap != null && program >= 0 && program < ProgramMap.Length) index = ProgramMap[program];
            if (index < 0 || index >= Instruments.Count) index = program >= 0 && program < Instruments.Count ? program : 0;
            return Instruments[index] ?? Instruments[0];
        }

        /// <summary>Index of the instrument with the given name, or −1.</summary>
        public int IndexOf(string name)
        {
            if (Instruments == null) return -1;
            for (var i = 0; i < Instruments.Count; i++) if (Instruments[i] != null && Instruments[i].Name == name) return i;
            return -1;
        }

        /// <summary>Fixes nulls and out-of-range values in place (call after deserialisation).</summary>
        public void Sanitize()
        {
            if (Instruments == null) Instruments = new List<ChipInstrument>();
            for (var i = 0; i < Instruments.Count; i++)
            {
                if (Instruments[i] == null) Instruments[i] = new ChipInstrument();
                Instruments[i].Sanitize();
            }
            if (ProgramMap == null || ProgramMap.Length != ProgramCount)
            {
                var map = new int[ProgramCount];
                for (var i = 0; i < ProgramCount; i++) map[i] = ProgramMap != null && i < ProgramMap.Length ? ProgramMap[i] : 0;
                ProgramMap = map;
            }
            if (DrumKit == null) DrumKit = new ChipDrumKit();
            if (DrumKit.Sounds == null) DrumKit.Sounds = new List<ChipInstrument>();
            if (DrumKit.Keys == null) DrumKit.Keys = new List<ChipDrumKey>();
            for (var i = 0; i < DrumKit.Sounds.Count; i++)
            {
                if (DrumKit.Sounds[i] == null) DrumKit.Sounds[i] = new ChipInstrument();
                DrumKit.Sounds[i].Sanitize();
            }
        }

        /// <summary>A deep copy (so a running synth is unaffected by later edits of the original).</summary>
        public ChipInstrumentSet Clone()
        {
            var c = new ChipInstrumentSet { Name = Name };
            if (Instruments != null) foreach (var i in Instruments) c.Instruments.Add(i == null ? new ChipInstrument() : i.Clone());
            c.ProgramMap = ProgramMap == null ? new int[ProgramCount] : (int[])ProgramMap.Clone();
            c.DrumKit = DrumKit == null ? new ChipDrumKit() : DrumKit.Clone();
            return c;
        }
    }

    /// <summary>Per-channel-type voice limits used in <see cref="ChipOutputMode.Authentic"/> mode, like the fixed channels of a real chip.</summary>
    [Serializable]
    public sealed class ChipVoiceLimits
    {
        /// <summary>Maximum simultaneous pulse voices (NES: 2).</summary>
        public int Pulse = 2;

        /// <summary>Maximum simultaneous triangle voices (NES: 1).</summary>
        public int Triangle = 1;

        /// <summary>Maximum simultaneous noise voices (NES: 1).</summary>
        public int Noise = 1;

        /// <summary>Maximum simultaneous wavetable voices (Game Boy: 1).</summary>
        public int Wavetable = 1;

        /// <summary>The limit for a channel type.</summary>
        public int For(ChipWaveform waveform)
        {
            switch (waveform)
            {
                case ChipWaveform.Pulse: return Pulse;
                case ChipWaveform.Triangle: return Triangle;
                case ChipWaveform.Noise: return Noise;
                default: return Wavetable;
            }
        }

        /// <summary>A copy.</summary>
        public ChipVoiceLimits Clone() => (ChipVoiceLimits)MemberwiseClone();
    }
}
