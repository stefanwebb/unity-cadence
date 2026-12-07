// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>
    /// The settings of one OPL operator, i.e. the contents of its five registers
    /// (0x20 AM/VIB/EGT/KSR/MULT, 0x40 KSL/TL, 0x60 AR/DR, 0x80 SL/RR, 0xE0 WS).
    /// Plain public fields so Unity can serialize it.
    /// </summary>
    [Serializable]
    public struct OPLOperatorParams : IEquatable<OPLOperatorParams>
    {
        /// <summary>AM: apply the chip's tremolo LFO (1 dB or 4.8 dB deep).</summary>
        public bool Tremolo;
        /// <summary>VIB: apply the chip's vibrato LFO (7 or 14 cents).</summary>
        public bool Vibrato;
        /// <summary>EGT: true = sustaining envelope (holds at the sustain level while the key is down), false = percussive.</summary>
        public bool Sustaining;
        /// <summary>KSR: key scale rate (envelopes get faster with pitch).</summary>
        public bool KeyScaleRate;
        /// <summary>MULT 0–15: frequency multiplier (0 = ×0.5; 11, 13, 14 play as ×10, ×12, ×15).</summary>
        public int Multiplier;
        /// <summary>KSL 0–3: key scale level (0 off, 1 = 3 dB/oct, 2 = 1.5 dB/oct, 3 = 6 dB/oct).</summary>
        public int KeyScaleLevel;
        /// <summary>TL 0–63: total level attenuation in 0.75 dB steps (0 = loudest).</summary>
        public int TotalLevel;
        /// <summary>AR 0–15: attack rate (0 = never, 15 = instant).</summary>
        public int Attack;
        /// <summary>DR 0–15: decay rate.</summary>
        public int Decay;
        /// <summary>SL 0–15: sustain level in 3 dB steps below full (15 = −93 dB).</summary>
        public int SustainLevel;
        /// <summary>RR 0–15: release rate.</summary>
        public int Release;
        /// <summary>WS 0–7: waveform (see <see cref="OPLWaveform"/>).</summary>
        public int Waveform;

        /// <summary>Register 0x20 value: AM, VIB, EGT, KSR, MULT.</summary>
        public byte Reg20 => (byte)((Tremolo ? 0x80 : 0) | (Vibrato ? 0x40 : 0) | (Sustaining ? 0x20 : 0) |
                                    (KeyScaleRate ? 0x10 : 0) | (Multiplier & 15));
        /// <summary>Register 0x40 value: KSL (bits 6–7), TL (bits 0–5).</summary>
        public byte Reg40 => (byte)(((KeyScaleLevel & 3) << 6) | (TotalLevel & 63));
        /// <summary>Register 0x60 value: AR (high nibble), DR (low nibble).</summary>
        public byte Reg60 => (byte)(((Attack & 15) << 4) | (Decay & 15));
        /// <summary>Register 0x80 value: SL (high nibble), RR (low nibble).</summary>
        public byte Reg80 => (byte)(((SustainLevel & 15) << 4) | (Release & 15));
        /// <summary>Register 0xE0 value: WS (bits 0–2).</summary>
        public byte RegE0 => (byte)(Waveform & 7);

        /// <summary>Builds operator settings from the five register values.</summary>
        public static OPLOperatorParams FromRegisters(byte r20, byte r40, byte r60, byte r80, byte rE0)
        {
            return new OPLOperatorParams
            {
                Tremolo = (r20 & 0x80) != 0,
                Vibrato = (r20 & 0x40) != 0,
                Sustaining = (r20 & 0x20) != 0,
                KeyScaleRate = (r20 & 0x10) != 0,
                Multiplier = r20 & 15,
                KeyScaleLevel = r40 >> 6,
                TotalLevel = r40 & 63,
                Attack = r60 >> 4,
                Decay = r60 & 15,
                SustainLevel = r80 >> 4,
                Release = r80 & 15,
                Waveform = rE0 & 7,
            };
        }

        /// <summary>Compact constructor used by bank definitions.</summary>
        /// <param name="attack">AR 0–15.</param>
        /// <param name="decay">DR 0–15.</param>
        /// <param name="sustainLevel">SL 0–15.</param>
        /// <param name="release">RR 0–15.</param>
        /// <param name="multiplier">MULT 0–15.</param>
        /// <param name="totalLevel">TL 0–63.</param>
        /// <param name="waveform">WS 0–7.</param>
        /// <param name="sustaining">EGT.</param>
        /// <param name="keyScaleLevel">KSL 0–3.</param>
        /// <param name="vibrato">VIB.</param>
        /// <param name="tremolo">AM.</param>
        /// <param name="keyScaleRate">KSR.</param>
        public static OPLOperatorParams Make(int attack, int decay, int sustainLevel, int release, int multiplier,
            int totalLevel, int waveform = 0, bool sustaining = true, int keyScaleLevel = 0, bool vibrato = false,
            bool tremolo = false, bool keyScaleRate = false)
        {
            return new OPLOperatorParams
            {
                Attack = attack & 15, Decay = decay & 15, SustainLevel = sustainLevel & 15, Release = release & 15,
                Multiplier = multiplier & 15, TotalLevel = totalLevel < 0 ? 0 : totalLevel > 63 ? 63 : totalLevel,
                Waveform = waveform & 7, Sustaining = sustaining, KeyScaleLevel = keyScaleLevel & 3,
                Vibrato = vibrato, Tremolo = tremolo, KeyScaleRate = keyScaleRate,
            };
        }

        /// <summary>Value equality on the register contents.</summary>
        public bool Equals(OPLOperatorParams o) =>
            Reg20 == o.Reg20 && Reg40 == o.Reg40 && Reg60 == o.Reg60 && Reg80 == o.Reg80 && RegE0 == o.RegE0;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is OPLOperatorParams o && Equals(o);

        /// <inheritdoc/>
        public override int GetHashCode() => Reg20 | (Reg40 << 8) | (Reg60 << 16) | (Reg80 << 24) ^ RegE0;

        /// <inheritdoc/>
        public override string ToString() =>
            $"AR{Attack} DR{Decay} SL{SustainLevel} RR{Release} MUL{Multiplier} TL{TotalLevel} KSL{KeyScaleLevel} WS{Waveform}" +
            (Sustaining ? " EG" : "") + (Vibrato ? " VIB" : "") + (Tremolo ? " AM" : "") + (KeyScaleRate ? " KSR" : "");
    }

    /// <summary>
    /// One OPL instrument (patch): two or four operators, feedback and connection, note offsets and
    /// an optional fixed note for drums. This is the common model all bank formats load into.
    /// <para>
    /// Operator order: [0] modulator 1, [1] carrier 1, [2] modulator 2, [3] carrier 2. For
    /// <see cref="OPLInstrumentKind.FourOp"/> the four operators form one chain whose structure comes
    /// from <see cref="Connection1"/> and <see cref="Connection2"/> like the OPL3 (see <see cref="FourOpMode"/>).
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class OPLInstrument
    {
        /// <summary>Display name.</summary>
        public string Name = "";

        /// <summary>True for an unused bank slot (plays nothing).</summary>
        public bool Empty;

        /// <summary>Voice structure.</summary>
        public OPLInstrumentKind Kind = OPLInstrumentKind.TwoOp;

        /// <summary>Operators: modulator 1, carrier 1, modulator 2, carrier 2.</summary>
        public OPLOperatorParams[] Operators = new OPLOperatorParams[4];

        /// <summary>Feedback 0–7 of operator 0 (first voice).</summary>
        public int Feedback1;
        /// <summary>Connection of the first operator pair: 0 = FM (op0 modulates op1), 1 = additive.</summary>
        public int Connection1;
        /// <summary>Feedback 0–7 of operator 2 (second voice of a double-voice patch; ignored by 4-op).</summary>
        public int Feedback2;
        /// <summary>Connection of the second operator pair: 0 = FM, 1 = additive.</summary>
        public int Connection2;

        /// <summary>Semitone offset of the first voice (added to the MIDI note).</summary>
        public int NoteOffset1;
        /// <summary>Semitone offset of the second voice (double voice only).</summary>
        public int NoteOffset2;
        /// <summary>Detune of the second voice of a double-voice patch, in semitones.</summary>
        public float SecondVoiceDetune;

        /// <summary>True if the instrument always plays <see cref="FixedNote"/> (drums).</summary>
        public bool FixedPitch;
        /// <summary>The MIDI note played when <see cref="FixedPitch"/> is set.</summary>
        public int FixedNote = 60;

        /// <summary>Velocity offset added before velocity → level scaling (WOPL "MIDI velocity offset").</summary>
        public int VelocityOffset;

        /// <summary>The OPL3 4-operator connection mode 0–3: (<see cref="Connection1"/> &lt;&lt; 1) | <see cref="Connection2"/>.
        /// 0: 1→2→3→4; 1: (1→2) + (3→4); 2: 1 + (2→3→4); 3: 1 + (2→3) + 4.</summary>
        public int FourOpMode => ((Connection1 & 1) << 1) | (Connection2 & 1);

        /// <summary>Number of two-operator chip channels this instrument occupies (1 or 2).</summary>
        public int ChannelCost => Kind == OPLInstrumentKind.TwoOp ? 1 : 2;

        /// <summary>Register 0xC0 value for the first pair (feedback, connection; no pan bits).</summary>
        public byte RegC0First => (byte)(((Feedback1 & 7) << 1) | (Connection1 & 1));
        /// <summary>Register 0xC0 value for the second pair.</summary>
        public byte RegC0Second => (byte)(((Feedback2 & 7) << 1) | (Connection2 & 1));

        /// <summary>Creates an empty (silent) slot.</summary>
        public static OPLInstrument CreateEmpty(string name = "") => new OPLInstrument { Name = name, Empty = true };

        /// <summary>Creates a two-operator instrument.</summary>
        public static OPLInstrument TwoOp(string name, OPLOperatorParams modulator, OPLOperatorParams carrier,
            int feedback, int connection, int noteOffset = 0)
        {
            var i = new OPLInstrument { Name = name, Kind = OPLInstrumentKind.TwoOp, Feedback1 = feedback & 7, Connection1 = connection & 1, NoteOffset1 = noteOffset };
            i.Operators[0] = modulator;
            i.Operators[1] = carrier;
            return i;
        }

        /// <summary>Creates an OPL3 four-operator instrument. <paramref name="mode"/> is <see cref="FourOpMode"/> 0–3.</summary>
        public static OPLInstrument FourOp(string name, OPLOperatorParams op1, OPLOperatorParams op2, OPLOperatorParams op3,
            OPLOperatorParams op4, int feedback, int mode, int noteOffset = 0)
        {
            var i = new OPLInstrument
            {
                Name = name, Kind = OPLInstrumentKind.FourOp, Feedback1 = feedback & 7,
                Connection1 = (mode >> 1) & 1, Connection2 = mode & 1, NoteOffset1 = noteOffset, NoteOffset2 = noteOffset,
            };
            i.Operators[0] = op1; i.Operators[1] = op2; i.Operators[2] = op3; i.Operators[3] = op4;
            return i;
        }

        /// <summary>Creates a double-voice (pseudo four-op) instrument from two two-operator voices.</summary>
        public static OPLInstrument DoubleVoice(string name, OPLOperatorParams mod1, OPLOperatorParams car1, int fb1, int con1,
            OPLOperatorParams mod2, OPLOperatorParams car2, int fb2, int con2, float detune = 0f, int noteOffset1 = 0, int noteOffset2 = 0)
        {
            var i = new OPLInstrument
            {
                Name = name, Kind = OPLInstrumentKind.DoubleVoice, Feedback1 = fb1 & 7, Connection1 = con1 & 1,
                Feedback2 = fb2 & 7, Connection2 = con2 & 1, SecondVoiceDetune = detune, NoteOffset1 = noteOffset1, NoteOffset2 = noteOffset2,
            };
            i.Operators[0] = mod1; i.Operators[1] = car1; i.Operators[2] = mod2; i.Operators[3] = car2;
            return i;
        }

        /// <summary>Returns this instrument as a fixed-pitch drum playing <paramref name="note"/>.</summary>
        public OPLInstrument WithFixedNote(int note)
        {
            FixedPitch = true;
            FixedNote = note;
            return this;
        }

        /// <summary>A deep copy.</summary>
        public OPLInstrument Clone()
        {
            var c = (OPLInstrument)MemberwiseClone();
            c.Operators = new OPLOperatorParams[4];
            if (Operators != null) Array.Copy(Operators, c.Operators, Math.Min(4, Operators.Length));
            return c;
        }

        /// <summary>Gets operator <paramref name="index"/>, tolerating a short or missing array (e.g. after deserialization).</summary>
        public OPLOperatorParams GetOperator(int index) =>
            Operators != null && index < Operators.Length ? Operators[index] : default;

        /// <summary>True if every sound-relevant field equals <paramref name="other"/>'s (names ignored).</summary>
        public bool SoundEquals(OPLInstrument other)
        {
            if (other == null) return false;
            if (Empty != other.Empty || Kind != other.Kind) return false;
            if (Empty) return true;
            var ops = Kind == OPLInstrumentKind.TwoOp ? 2 : 4;
            for (var k = 0; k < ops; k++) if (!GetOperator(k).Equals(other.GetOperator(k))) return false;
            if (Feedback1 != other.Feedback1 || Connection1 != other.Connection1 || NoteOffset1 != other.NoteOffset1) return false;
            if (FixedPitch != other.FixedPitch || (FixedPitch && FixedNote != other.FixedNote)) return false;
            if (Kind == OPLInstrumentKind.FourOp && Connection2 != other.Connection2) return false;
            if (Kind == OPLInstrumentKind.DoubleVoice)
            {
                if (Feedback2 != other.Feedback2 || Connection2 != other.Connection2 || NoteOffset2 != other.NoteOffset2) return false;
                if (Math.Abs(SecondVoiceDetune - other.SecondVoiceDetune) > 0.02f) return false;
            }
            return true;
        }

        /// <inheritdoc/>
        public override string ToString() => Empty ? $"{Name} (empty)" : $"{Name} [{Kind}]";
    }

    /// <summary>
    /// A General MIDI style bank of OPL instruments: 128 melodic programs and 128 percussion slots
    /// indexed by MIDI key (GM drums use keys 35–81).
    /// </summary>
    [Serializable]
    public sealed class OPLBank
    {
        /// <summary>Bank name.</summary>
        public string Name = "";

        /// <summary>Melodic instruments by GM program 0–127.</summary>
        public OPLInstrument[] Melodic = new OPLInstrument[128];

        /// <summary>Percussion instruments by MIDI key 0–127.</summary>
        public OPLInstrument[] Percussion = new OPLInstrument[128];

        /// <summary>Bank-wide deep tremolo (4.8 dB instead of 1 dB) request, as stored by WOPL banks.</summary>
        public bool DeepTremolo = true;

        /// <summary>Bank-wide deep vibrato (14 instead of 7 cents) request.</summary>
        public bool DeepVibrato = true;

        /// <summary>Creates a bank with every slot empty.</summary>
        public OPLBank()
        {
            for (var i = 0; i < 128; i++)
            {
                Melodic[i] = OPLInstrument.CreateEmpty();
                Percussion[i] = OPLInstrument.CreateEmpty();
            }
        }

        /// <summary>The melodic instrument for a program, or null if the slot is empty.</summary>
        public OPLInstrument GetMelodic(int program)
        {
            if (Melodic == null || program < 0 || program >= Melodic.Length) return null;
            var i = Melodic[program];
            return i == null || i.Empty ? null : i;
        }

        /// <summary>The percussion instrument for a MIDI key, or null if the slot is empty.</summary>
        public OPLInstrument GetPercussion(int key)
        {
            if (Percussion == null || key < 0 || key >= Percussion.Length) return null;
            var i = Percussion[key];
            return i == null || i.Empty ? null : i;
        }

        /// <summary>A deep copy.</summary>
        public OPLBank Clone()
        {
            var b = new OPLBank { Name = Name, DeepTremolo = DeepTremolo, DeepVibrato = DeepVibrato };
            for (var i = 0; i < 128; i++)
            {
                b.Melodic[i] = (Melodic != null && i < Melodic.Length && Melodic[i] != null) ? Melodic[i].Clone() : OPLInstrument.CreateEmpty();
                b.Percussion[i] = (Percussion != null && i < Percussion.Length && Percussion[i] != null) ? Percussion[i].Clone() : OPLInstrument.CreateEmpty();
            }
            return b;
        }

        /// <summary>Number of non-empty melodic and percussion slots.</summary>
        public void Count(out int melodic, out int percussion)
        {
            melodic = 0; percussion = 0;
            for (var i = 0; i < 128; i++)
            {
                if (GetMelodic(i) != null) melodic++;
                if (GetPercussion(i) != null) percussion++;
            }
        }
    }
}
