// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using System.Text;

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>OPL instrument/bank file formats understood by <see cref="OPLBankFile"/>.</summary>
    public enum OPLBankFormat
    {
        /// <summary>Not recognised.</summary>
        Unknown = 0,
        /// <summary>Sound Blaster Instrument (.sbi): one two-operator instrument.</summary>
        Sbi = 1,
        /// <summary>Instrument Bank (.ibk): 128 two-operator instruments with 8-character names.</summary>
        Ibk = 2,
        /// <summary>DMX OPL-2 bank (.op2, the "GENMIDI" lump format): 128 melodic + 47 percussion instruments, double voices.</summary>
        Op2 = 3,
        /// <summary>WOPL (.wopl, OPL3 Bank Editor / libADLMIDI): GM banks with 4-op and pseudo 4-op instruments.</summary>
        Wopl = 4,
    }

    /// <summary>
    /// Loads and saves OPL instrument banks in common formats, implemented from their public format
    /// descriptions. All loaders produce an <see cref="OPLBank"/> (melodic programs 0–127, percussion
    /// by MIDI key). Not for the audio thread (allocates, may throw <see cref="InvalidDataException"/>).
    /// </summary>
    public static class OPLBankFile
    {
        private static readonly byte[] SbiMagic = { (byte)'S', (byte)'B', (byte)'I', 0x1A };
        private static readonly byte[] IbkMagic = { (byte)'I', (byte)'B', (byte)'K', 0x1A };
        private static readonly byte[] Op2Magic = Encoding.ASCII.GetBytes("#OPL_II#");
        private static readonly byte[] WoplMagic = Encoding.ASCII.GetBytes("WOPL3-BANK\0");
        private static readonly int[] WoplOperatorOrder = { 1, 0, 3, 2 };

        /// <summary>Number of instruments in a DMX OP2 bank (128 melodic + 47 percussion).</summary>
        public const int Op2InstrumentCount = 175;

        /// <summary>First percussion key of a DMX OP2 bank (keys 35–81).</summary>
        public const int Op2FirstPercussionKey = 35;

        /// <summary>Identifies a format from the file contents (magic bytes), falling back to the extension.</summary>
        public static OPLBankFormat Detect(byte[] data, string fileName = null)
        {
            if (data != null)
            {
                if (StartsWith(data, Op2Magic)) return OPLBankFormat.Op2;
                if (StartsWith(data, WoplMagic)) return OPLBankFormat.Wopl;
                if (StartsWith(data, IbkMagic)) return OPLBankFormat.Ibk;
                if (StartsWith(data, SbiMagic)) return OPLBankFormat.Sbi;
            }
            switch (Path.GetExtension(fileName ?? "").ToLowerInvariant())
            {
                case ".op2": return OPLBankFormat.Op2;
                case ".wopl": return OPLBankFormat.Wopl;
                case ".ibk": return OPLBankFormat.Ibk;
                case ".sbi": return OPLBankFormat.Sbi;
                default: return OPLBankFormat.Unknown;
            }
        }

        /// <summary>Loads a bank from any supported format. A single SBI instrument becomes program 0 of a bank.</summary>
        public static OPLBank Load(byte[] data, string fileName = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            OPLBank bank;
            switch (Detect(data, fileName))
            {
                case OPLBankFormat.Op2: bank = ReadOp2(data); break;
                case OPLBankFormat.Wopl: bank = ReadWopl(data); break;
                case OPLBankFormat.Ibk: bank = ReadIbk(data); break;
                case OPLBankFormat.Sbi:
                    bank = new OPLBank();
                    bank.Melodic[0] = ReadSbi(data);
                    break;
                default: throw new InvalidDataException("Unrecognised OPL bank format");
            }
            if (string.IsNullOrEmpty(bank.Name) && fileName != null) bank.Name = Path.GetFileNameWithoutExtension(fileName);
            return bank;
        }

        /// <summary>Saves a bank in a format. For SBI, writes melodic program 0.</summary>
        public static byte[] Save(OPLBank bank, OPLBankFormat format)
        {
            switch (format)
            {
                case OPLBankFormat.Op2: return WriteOp2(bank);
                case OPLBankFormat.Wopl: return WriteWopl(bank);
                case OPLBankFormat.Ibk: return WriteIbk(bank);
                case OPLBankFormat.Sbi: return WriteSbi(bank.Melodic[0]);
                default: throw new ArgumentOutOfRangeException(nameof(format));
            }
        }

        // ---- SBI ------------------------------------------------------------------------------------
        // 0: "SBI\x1A"; 4: name[32]; 36..46: registers 20m 20c 40m 40c 60m 60c 80m 80c E0m E0c C0; 47..51: padding.

        /// <summary>Reads a .sbi single instrument.</summary>
        public static OPLInstrument ReadSbi(byte[] data)
        {
            if (data.Length < 47 || !StartsWith(data, SbiMagic)) throw new InvalidDataException("Not an SBI file");
            var inst = ReadSbiRegisters(data, 36);
            inst.Name = ReadString(data, 4, 32);
            return inst;
        }

        /// <summary>Writes a .sbi single instrument (52 bytes; only the first operator pair of a 4-op patch).</summary>
        public static byte[] WriteSbi(OPLInstrument inst)
        {
            var d = new byte[52];
            Array.Copy(SbiMagic, d, 4);
            WriteString(d, 4, 32, inst?.Name);
            WriteSbiRegisters(d, 36, inst);
            return d;
        }

        private static OPLInstrument ReadSbiRegisters(byte[] d, int o)
        {
            var inst = new OPLInstrument { Kind = OPLInstrumentKind.TwoOp };
            inst.Operators[0] = OPLOperatorParams.FromRegisters(d[o + 0], d[o + 2], d[o + 4], d[o + 6], d[o + 8]);
            inst.Operators[1] = OPLOperatorParams.FromRegisters(d[o + 1], d[o + 3], d[o + 5], d[o + 7], d[o + 9]);
            inst.Feedback1 = (d[o + 10] >> 1) & 7;
            inst.Connection1 = d[o + 10] & 1;
            return inst;
        }

        private static void WriteSbiRegisters(byte[] d, int o, OPLInstrument inst)
        {
            if (inst == null || inst.Empty) return;
            var m = inst.GetOperator(0);
            var c = inst.GetOperator(1);
            d[o + 0] = m.Reg20; d[o + 1] = c.Reg20;
            d[o + 2] = m.Reg40; d[o + 3] = c.Reg40;
            d[o + 4] = m.Reg60; d[o + 5] = c.Reg60;
            d[o + 6] = m.Reg80; d[o + 7] = c.Reg80;
            d[o + 8] = m.RegE0; d[o + 9] = c.RegE0;
            d[o + 10] = inst.RegC0First;
        }

        // ---- IBK ------------------------------------------------------------------------------------
        // 0: "IBK\x1A"; 4: 128 × 16 bytes (11 SBI registers, percussion voice, transpose, 3 reserved);
        // 2052: 128 × 9-byte names. Total 3204 bytes.

        /// <summary>Reads a .ibk bank (128 melodic instruments).</summary>
        public static OPLBank ReadIbk(byte[] data)
        {
            if (data.Length < 4 + 128 * 16 || !StartsWith(data, IbkMagic)) throw new InvalidDataException("Not an IBK file");
            var bank = new OPLBank();
            for (var i = 0; i < 128; i++)
            {
                var o = 4 + i * 16;
                var inst = ReadSbiRegisters(data, o);
                inst.NoteOffset1 = (sbyte)data[o + 12];
                var no = 4 + 128 * 16 + i * 9;
                inst.Name = no + 9 <= data.Length ? ReadString(data, no, 9) : "";
                inst.Empty = IsAllZero(data, o, 11);
                bank.Melodic[i] = inst;
            }
            return bank;
        }

        /// <summary>Writes a .ibk bank from the melodic programs (first operator pair of each).</summary>
        public static byte[] WriteIbk(OPLBank bank)
        {
            var d = new byte[4 + 128 * 16 + 128 * 9];
            Array.Copy(IbkMagic, d, 4);
            for (var i = 0; i < 128; i++)
            {
                var inst = bank.Melodic[i];
                var o = 4 + i * 16;
                WriteSbiRegisters(d, o, inst);
                if (inst != null && !inst.Empty) d[o + 12] = (byte)(sbyte)Math.Max(-128, Math.Min(127, inst.NoteOffset1));
                WriteString(d, 4 + 128 * 16 + i * 9, 9, inst?.Name);
            }
            return d;
        }

        // ---- DMX OP2 ("GENMIDI") ----------------------------------------------------------------------------
        // 0: "#OPL_II#"; 8: 175 × 36-byte instruments; 6308: 175 × 32-byte names.
        // Instrument: u16 flags (1 fixed pitch, 4 double voice), u8 fine tune (128 = none), u8 fixed note,
        // then two 16-byte voices: mod 20/60/80/E0/KSL/TL, C0, car 20/60/80/E0/KSL/TL, unused, s16 note offset.

        /// <summary>Reads a DMX .op2 bank (melodic 0–127, percussion keys 35–81).</summary>
        public static OPLBank ReadOp2(byte[] data)
        {
            if (data.Length < 8 + Op2InstrumentCount * 36 || !StartsWith(data, Op2Magic)) throw new InvalidDataException("Not a DMX OP2 bank");
            var bank = new OPLBank();
            for (var i = 0; i < Op2InstrumentCount; i++)
            {
                var o = 8 + i * 36;
                var flags = data[o] | (data[o + 1] << 8);
                var fine = data[o + 2];
                var fixedNote = data[o + 3];
                var inst = new OPLInstrument
                {
                    Kind = (flags & 4) != 0 ? OPLInstrumentKind.DoubleVoice : OPLInstrumentKind.TwoOp,
                    FixedPitch = (flags & 1) != 0,
                    FixedNote = fixedNote,
                    SecondVoiceDetune = (fine - 128) / 64f,
                };
                ReadOp2Voice(data, o + 4, inst, 0);
                ReadOp2Voice(data, o + 20, inst, 1);
                inst.Empty = IsAllZero(data, o + 4, 13);
                var no = 8 + Op2InstrumentCount * 36 + i * 32;
                inst.Name = no + 32 <= data.Length ? ReadString(data, no, 32) : "";
                if (i < 128) bank.Melodic[i] = inst;
                else bank.Percussion[Op2FirstPercussionKey + i - 128] = inst;
            }
            return bank;
        }

        private static void ReadOp2Voice(byte[] d, int o, OPLInstrument inst, int voice)
        {
            inst.Operators[voice * 2] = OPLOperatorParams.FromRegisters(d[o + 0], Op2Level(d[o + 4], d[o + 5]), d[o + 1], d[o + 2], d[o + 3]);
            inst.Operators[voice * 2 + 1] = OPLOperatorParams.FromRegisters(d[o + 7], Op2Level(d[o + 11], d[o + 12]), d[o + 8], d[o + 9], d[o + 10]);
            var fb = (d[o + 6] >> 1) & 7;
            var con = d[o + 6] & 1;
            var offset = (short)(d[o + 14] | (d[o + 15] << 8));
            if (voice == 0) { inst.Feedback1 = fb; inst.Connection1 = con; inst.NoteOffset1 = offset; }
            else { inst.Feedback2 = fb; inst.Connection2 = con; inst.NoteOffset2 = offset; }
        }

        // The key-scale field is stored in register position (bits 6–7); tolerate banks that store 0–3.
        private static byte Op2Level(byte scale, byte level) =>
            (byte)(((scale >= 0x40 ? scale >> 6 : scale & 3) << 6) | (level & 63));

        /// <summary>
        /// Writes a DMX .op2 bank. Four-operator instruments are stored as double voices of their two
        /// operator pairs (an approximation: the format has no 4-op mode).
        /// </summary>
        public static byte[] WriteOp2(OPLBank bank)
        {
            var d = new byte[8 + Op2InstrumentCount * 68];
            Array.Copy(Op2Magic, d, 8);
            for (var i = 0; i < Op2InstrumentCount; i++)
            {
                var inst = i < 128 ? bank.Melodic[i] : bank.Percussion[Op2FirstPercussionKey + i - 128];
                var o = 8 + i * 36;
                WriteString(d, 8 + Op2InstrumentCount * 36 + i * 32, 32, inst?.Name);
                if (inst == null || inst.Empty) { d[o + 2] = 128; continue; }
                var dbl = inst.Kind != OPLInstrumentKind.TwoOp;
                var flags = (inst.FixedPitch ? 1 : 0) | (dbl ? 4 : 0);
                d[o] = (byte)flags;
                d[o + 2] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(128 + inst.SecondVoiceDetune * 64f)));
                d[o + 3] = (byte)(inst.FixedPitch ? Math.Max(0, Math.Min(127, inst.FixedNote)) : 0);
                WriteOp2Voice(d, o + 4, inst, 0);
                if (dbl) WriteOp2Voice(d, o + 20, inst, 1);
            }
            return d;
        }

        private static void WriteOp2Voice(byte[] d, int o, OPLInstrument inst, int voice)
        {
            var m = inst.GetOperator(voice * 2);
            var c = inst.GetOperator(voice * 2 + 1);
            d[o + 0] = m.Reg20; d[o + 1] = m.Reg60; d[o + 2] = m.Reg80; d[o + 3] = m.RegE0;
            d[o + 4] = (byte)((m.KeyScaleLevel & 3) << 6); d[o + 5] = (byte)(m.TotalLevel & 63);
            d[o + 6] = voice == 0 ? inst.RegC0First :
                inst.Kind == OPLInstrumentKind.FourOp ? (byte)(inst.Connection2 & 1) : inst.RegC0Second;
            d[o + 7] = c.Reg20; d[o + 8] = c.Reg60; d[o + 9] = c.Reg80; d[o + 10] = c.RegE0;
            d[o + 11] = (byte)((c.KeyScaleLevel & 3) << 6); d[o + 12] = (byte)(c.TotalLevel & 63);
            var offset = (short)(voice == 0 ? inst.NoteOffset1 : (inst.Kind == OPLInstrumentKind.FourOp ? inst.NoteOffset1 : inst.NoteOffset2));
            d[o + 14] = (byte)(offset & 0xFF);
            d[o + 15] = (byte)((offset >> 8) & 0xFF);
        }

        // ---- WOPL --------------------------------------------------------------------------------------
        // "WOPL3-BANK\0", u16le version, u16be melodic banks, u16be percussion banks, u8 flags
        // (1 deep tremolo, 2 deep vibrato), u8 volume model; v2+: per bank name[32], LSB, MSB;
        // then 128 instruments per melodic bank, then per percussion bank. Instrument (62 bytes, 66 in v3):
        // name[32], s16be note offset 1, s16be note offset 2, s8 velocity offset, s8 second voice detune,
        // u8 percussion key, u8 flags (1 = 4-op, 2 = pseudo 4-op, 4 = blank), u8 C0 #1, u8 C0 #2,
        // 4 × 5 operator bytes (carrier 1, modulator 1, carrier 2, modulator 2: 20 40 60 80 E0),
        // v3: u16be key-on delay ms, u16be key-off delay ms.

        /// <summary>Reads a .wopl bank (versions 1–3). Uses the first melodic and first percussion bank.</summary>
        public static OPLBank ReadWopl(byte[] data)
        {
            if (data.Length < 19 || !StartsWith(data, WoplMagic)) throw new InvalidDataException("Not a WOPL bank");
            var version = data[11] | (data[12] << 8);
            if (version < 1 || version > 3) throw new InvalidDataException($"Unsupported WOPL version {version}");
            var melodicBanks = (data[13] << 8) | data[14];
            var percBanks = (data[15] << 8) | data[16];
            var flags = data[17];
            var bank = new OPLBank { DeepTremolo = (flags & 1) != 0, DeepVibrato = (flags & 2) != 0 };
            var pos = 19;
            if (version >= 2)
            {
                if (melodicBanks > 0) bank.Name = ReadString(data, pos, 32);
                pos += (melodicBanks + percBanks) * 34;
            }
            var size = version >= 3 ? 66 : 62;
            var total = 19 + (version >= 2 ? (melodicBanks + percBanks) * 34 : 0) + (melodicBanks + percBanks) * 128 * size;
            if (data.Length < total) throw new InvalidDataException("WOPL bank is truncated");
            if (melodicBanks > 0)
                for (var i = 0; i < 128; i++) bank.Melodic[i] = ReadWoplInstrument(data, pos + i * size, false);
            pos += melodicBanks * 128 * size;
            if (percBanks > 0)
                for (var i = 0; i < 128; i++) bank.Percussion[i] = ReadWoplInstrument(data, pos + i * size, true);
            return bank;
        }

        private static OPLInstrument ReadWoplInstrument(byte[] d, int o, bool percussion)
        {
            var flags = d[o + 39];
            var inst = new OPLInstrument
            {
                Name = ReadString(d, o, 32),
                NoteOffset1 = (short)((d[o + 32] << 8) | d[o + 33]),
                NoteOffset2 = (short)((d[o + 34] << 8) | d[o + 35]),
                VelocityOffset = (sbyte)d[o + 36],
                SecondVoiceDetune = (sbyte)d[o + 37] / 64f,
                Empty = (flags & 4) != 0,
                Kind = (flags & 1) != 0 ? OPLInstrumentKind.FourOp : (flags & 2) != 0 ? OPLInstrumentKind.DoubleVoice : OPLInstrumentKind.TwoOp,
                Feedback1 = (d[o + 40] >> 1) & 7, Connection1 = d[o + 40] & 1,
                Feedback2 = (d[o + 41] >> 1) & 7, Connection2 = d[o + 41] & 1,
            };
            if (percussion && d[o + 38] != 0)
            {
                inst.FixedPitch = true;
                inst.FixedNote = d[o + 38];
            }
            // File order: carrier 1, modulator 1, carrier 2, modulator 2.
            for (var k = 0; k < 4; k++)
            {
                var b = o + 42 + k * 5;
                inst.Operators[WoplOperatorOrder[k]] = OPLOperatorParams.FromRegisters(d[b], d[b + 1], d[b + 2], d[b + 3], d[b + 4]);
            }
            return inst;
        }

        /// <summary>Writes a version 3 .wopl bank with one melodic and one percussion bank.</summary>
        public static byte[] WriteWopl(OPLBank bank)
        {
            const int size = 66;
            var d = new byte[19 + 2 * 34 + 2 * 128 * size];
            Array.Copy(WoplMagic, d, 11);
            d[11] = 3; d[12] = 0;
            d[13] = 0; d[14] = 1; // one melodic bank
            d[15] = 0; d[16] = 1; // one percussion bank
            d[17] = (byte)((bank.DeepTremolo ? 1 : 0) | (bank.DeepVibrato ? 2 : 0));
            d[18] = 0; // generic volume model
            WriteString(d, 19, 32, bank.Name);
            WriteString(d, 19 + 34, 32, bank.Name);
            var pos = 19 + 2 * 34;
            for (var i = 0; i < 128; i++) WriteWoplInstrument(d, pos + i * size, bank.Melodic[i], false);
            pos += 128 * size;
            for (var i = 0; i < 128; i++) WriteWoplInstrument(d, pos + i * size, bank.Percussion[i], true);
            return d;
        }

        private static void WriteWoplInstrument(byte[] d, int o, OPLInstrument inst, bool percussion)
        {
            WriteString(d, o, 32, inst?.Name);
            if (inst == null || inst.Empty) { d[o + 39] = 4; return; }
            d[o + 32] = (byte)(inst.NoteOffset1 >> 8); d[o + 33] = (byte)inst.NoteOffset1;
            d[o + 34] = (byte)(inst.NoteOffset2 >> 8); d[o + 35] = (byte)inst.NoteOffset2;
            d[o + 36] = (byte)(sbyte)Math.Max(-128, Math.Min(127, inst.VelocityOffset));
            d[o + 37] = (byte)(sbyte)Math.Max(-128, Math.Min(127, (int)Math.Round(inst.SecondVoiceDetune * 64f)));
            d[o + 38] = (byte)(percussion && inst.FixedPitch ? Math.Max(0, Math.Min(127, inst.FixedNote)) : 0);
            d[o + 39] = (byte)(inst.Kind == OPLInstrumentKind.FourOp ? 1 : inst.Kind == OPLInstrumentKind.DoubleVoice ? 2 : 0);
            d[o + 40] = inst.RegC0First;
            d[o + 41] = inst.RegC0Second;
            for (var k = 0; k < 4; k++)
            {
                var op = inst.GetOperator(WoplOperatorOrder[k]);
                var b = o + 42 + k * 5;
                d[b] = op.Reg20; d[b + 1] = op.Reg40; d[b + 2] = op.Reg60; d[b + 3] = op.Reg80; d[b + 4] = op.RegE0;
            }
        }

        // ---- Helpers ------------------------------------------------------------------------------------

        private static bool StartsWith(byte[] data, byte[] magic)
        {
            if (data.Length < magic.Length) return false;
            for (var i = 0; i < magic.Length; i++) if (data[i] != magic[i]) return false;
            return true;
        }

        private static bool IsAllZero(byte[] d, int o, int n)
        {
            for (var i = 0; i < n; i++) if (d[o + i] != 0) return false;
            return true;
        }

        private static string ReadString(byte[] d, int o, int max)
        {
            var n = 0;
            while (n < max && o + n < d.Length && d[o + n] != 0) n++;
            var chars = new char[n];
            for (var i = 0; i < n; i++)
            {
                var b = d[o + i];
                chars[i] = b >= 32 && b < 127 ? (char)b : '?';
            }
            return new string(chars).Trim();
        }

        private static void WriteString(byte[] d, int o, int max, string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            var n = Math.Min(s.Length, max - 1);
            for (var i = 0; i < n; i++)
            {
                var c = s[i];
                d[o + i] = c >= 32 && c < 127 ? (byte)c : (byte)'?';
            }
        }
    }
}
