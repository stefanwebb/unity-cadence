// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>The high nibble of a MIDI channel-voice status byte.</summary>
    public enum MidiCommand : byte
    {
        NoteOff = 0x80,
        NoteOn = 0x90,
        PolyPressure = 0xA0,
        ControlChange = 0xB0,
        ProgramChange = 0xC0,
        ChannelPressure = 0xD0,
        PitchBend = 0xE0,
        System = 0xF0,
    }

    /// <summary>
    /// A short (non-SysEx) MIDI message: one status byte and up to two data bytes.
    /// Immutable, 3 bytes of payload, safe to pass between threads by value.
    /// </summary>
    [Serializable]
    public readonly struct MidiMessage : IEquatable<MidiMessage>
    {
        public readonly byte Status;
        public readonly byte Data1;
        public readonly byte Data2;

        public MidiMessage(byte status, byte data1, byte data2)
        {
            Status = status;
            Data1 = data1;
            Data2 = data2;
        }

        /// <summary>The command (high nibble). For system messages returns <see cref="MidiCommand.System"/>.</summary>
        public MidiCommand Command => (MidiCommand)(Status & 0xF0);

        /// <summary>The channel 0–15 (low nibble). Meaningless for system messages.</summary>
        public int Channel => Status & 0x0F;

        /// <summary>True for a Note On with velocity &gt; 0.</summary>
        public bool IsNoteOn => Command == MidiCommand.NoteOn && Data2 > 0;

        /// <summary>True for a Note Off, or a Note On with velocity 0 (running-status note off).</summary>
        public bool IsNoteOff => Command == MidiCommand.NoteOff || (Command == MidiCommand.NoteOn && Data2 == 0);

        /// <summary>The 14-bit pitch-bend value 0–16383 (centre 8192). Only valid for PitchBend.</summary>
        public int PitchBendValue => Data1 | (Data2 << 7);

        public static MidiMessage NoteOn(int channel, int note, int velocity) =>
            new MidiMessage((byte)(0x90 | (channel & 0x0F)), (byte)(note & 0x7F), (byte)(velocity & 0x7F));

        public static MidiMessage NoteOff(int channel, int note, int velocity = 0) =>
            new MidiMessage((byte)(0x80 | (channel & 0x0F)), (byte)(note & 0x7F), (byte)(velocity & 0x7F));

        public static MidiMessage ControlChange(int channel, int controller, int value) =>
            new MidiMessage((byte)(0xB0 | (channel & 0x0F)), (byte)(controller & 0x7F), (byte)(value & 0x7F));

        public static MidiMessage ProgramChange(int channel, int program) =>
            new MidiMessage((byte)(0xC0 | (channel & 0x0F)), (byte)(program & 0x7F), 0);

        public static MidiMessage ChannelPressure(int channel, int pressure) =>
            new MidiMessage((byte)(0xD0 | (channel & 0x0F)), (byte)(pressure & 0x7F), 0);

        public static MidiMessage PolyPressure(int channel, int note, int pressure) =>
            new MidiMessage((byte)(0xA0 | (channel & 0x0F)), (byte)(note & 0x7F), (byte)(pressure & 0x7F));

        /// <summary>Pitch bend from a 14-bit value 0–16383 (8192 = centre).</summary>
        public static MidiMessage PitchBend(int channel, int value14)
        {
            if (value14 < 0) value14 = 0; else if (value14 > 16383) value14 = 16383;
            return new MidiMessage((byte)(0xE0 | (channel & 0x0F)), (byte)(value14 & 0x7F), (byte)(value14 >> 7));
        }

        /// <summary>Number of data bytes that follow a given status byte (channel messages and common system messages).</summary>
        public static int DataLength(byte status)
        {
            switch (status & 0xF0)
            {
                case 0x80: case 0x90: case 0xA0: case 0xB0: case 0xE0: return 2;
                case 0xC0: case 0xD0: return 1;
            }
            switch (status)
            {
                case 0xF1: case 0xF3: return 1;
                case 0xF2: return 2;
                default: return 0;
            }
        }

        public bool Equals(MidiMessage other) => Status == other.Status && Data1 == other.Data1 && Data2 == other.Data2;
        public override bool Equals(object obj) => obj is MidiMessage m && Equals(m);
        public override int GetHashCode() => Status | (Data1 << 8) | (Data2 << 16);
        public static bool operator ==(MidiMessage a, MidiMessage b) => a.Equals(b);
        public static bool operator !=(MidiMessage a, MidiMessage b) => !a.Equals(b);

        public override string ToString()
        {
            switch (Command)
            {
                case MidiCommand.NoteOn: return $"NoteOn ch{Channel} n{Data1} v{Data2}";
                case MidiCommand.NoteOff: return $"NoteOff ch{Channel} n{Data1} v{Data2}";
                case MidiCommand.ControlChange: return $"CC ch{Channel} #{Data1}={Data2}";
                case MidiCommand.ProgramChange: return $"Program ch{Channel} {Data1}";
                case MidiCommand.PitchBend: return $"PitchBend ch{Channel} {PitchBendValue}";
                case MidiCommand.ChannelPressure: return $"ChanPressure ch{Channel} {Data1}";
                case MidiCommand.PolyPressure: return $"PolyPressure ch{Channel} n{Data1} {Data2}";
                default: return $"System 0x{Status:X2} {Data1} {Data2}";
            }
        }
    }

    /// <summary>Standard MIDI controller numbers.</summary>
    public static class MidiController
    {
        public const int BankSelectMsb = 0;
        public const int ModulationWheel = 1;
        public const int BreathController = 2;
        public const int FootController = 4;
        public const int PortamentoTime = 5;
        public const int DataEntryMsb = 6;
        public const int Volume = 7;
        public const int Balance = 8;
        public const int Pan = 10;
        public const int Expression = 11;
        public const int BankSelectLsb = 32;
        public const int DataEntryLsb = 38;
        public const int Sustain = 64;
        public const int Portamento = 65;
        public const int Sostenuto = 66;
        public const int SoftPedal = 67;
        public const int Resonance = 71;          // GS/XG: Harmonic content / filter resonance
        public const int ReleaseTime = 72;
        public const int AttackTime = 73;
        public const int Brightness = 74;         // filter cutoff
        public const int ReverbSend = 91;
        public const int TremoloDepth = 92;
        public const int ChorusSend = 93;
        public const int DataIncrement = 96;
        public const int DataDecrement = 97;
        public const int NrpnLsb = 98;
        public const int NrpnMsb = 99;
        public const int RpnLsb = 100;
        public const int RpnMsb = 101;
        public const int AllSoundOff = 120;
        public const int ResetAllControllers = 121;
        public const int LocalControl = 122;
        public const int AllNotesOff = 123;
        public const int OmniOff = 124;
        public const int OmniOn = 125;
        public const int MonoOn = 126;
        public const int PolyOn = 127;
    }

    /// <summary>Pitch helpers.</summary>
    public static class MidiNote
    {
        /// <summary>Frequency in Hz of a (possibly fractional) MIDI note, A4 = note 69 = 440 Hz.</summary>
        public static double ToFrequency(double note) => 440.0 * Math.Pow(2.0, (note - 69.0) / 12.0);

        /// <summary>Frequency ratio for a pitch offset in semitones.</summary>
        public static double SemitonesToRatio(double semitones) => Math.Pow(2.0, semitones / 12.0);

        /// <summary>Frequency ratio for a pitch offset in cents.</summary>
        public static double CentsToRatio(double cents) => Math.Pow(2.0, cents / 1200.0);

        private static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        /// <summary>Note name with octave, middle C (60) = "C4".</summary>
        public static string ToName(int note) => Names[((note % 12) + 12) % 12] + ((note / 12) - 1);
    }
}
