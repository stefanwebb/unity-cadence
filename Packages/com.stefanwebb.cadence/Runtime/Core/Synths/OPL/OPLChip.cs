// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>
    /// A register-level OPL2/OPL3-style chip: write registers exactly as a program would write to an
    /// AdLib (ports 0x388/0x389) or Sound Blaster OPL3 (two register banks), then generate samples at
    /// the native rate <see cref="SampleRate"/> (≈ 49716 Hz).
    /// <para>
    /// Supported: all operator registers, F-number/block/key-on, feedback/connection, OPL3 pan bits,
    /// OPL3 four-operator pairing (register 0x104), the OPL3 enable bit (0x105), waveform select
    /// enable (0x01), note select (0x08), deep tremolo/vibrato (0xBD). Not emulated: timers, the
    /// status register, CSM speech mode and the rhythm (percussion) mode of register 0xBD.
    /// </para>
    /// <para>Useful for playing back register dumps; the MIDI <see cref="OPLSynthesizer"/> uses the same engine.</para>
    /// </summary>
    public sealed class OPLChip
    {
        /// <summary>Native output rate in Hz.</summary>
        public const double SampleRate = OPLTables.ChipRate;

        private const int Block = 256;
        private static readonly sbyte[] SlotByOffset =
        {
            0, 1, 2, 3, 4, 5, -1, -1, 6, 7, 8, 9, 10, 11, -1, -1, 12, 13, 14, 15, 16, 17, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1,
        };

        private readonly OPLOperator[] _ops = new OPLOperator[36];
        private readonly OPLChannelCore[] _cores = new OPLChannelCore[18];
        private readonly byte[] _regs = new byte[512];
        private readonly int[] _fnum = new int[18];
        private readonly int[] _block = new int[18];
        private readonly bool[] _key = new bool[18];
        private readonly OPLTimebase _tb = new OPLTimebase(Block);
        private readonly bool _allowOpl3;
        private bool _new, _wse, _nts;
        private int _fourOpMask;

        /// <summary>Creates a chip. With <paramref name="opl3"/> false the second register bank and OPL3 features are ignored (YM3812).</summary>
        public OPLChip(bool opl3 = true)
        {
            _allowOpl3 = opl3;
            for (var ch = 0; ch < 18; ch++)
            {
                var mod = ModSlot(ch);
                _cores[ch] = new OPLChannelCore(_ops, mod, mod + 3);
            }
            Reset();
        }

        /// <summary>True if this chip emulates an OPL3 (YMF262).</summary>
        public bool IsOpl3 => _allowOpl3;

        /// <summary>Returns all registers to zero and silences every operator.</summary>
        public void Reset()
        {
            Array.Clear(_regs, 0, _regs.Length);
            Array.Clear(_fnum, 0, 18);
            Array.Clear(_block, 0, 18);
            Array.Clear(_key, 0, 18);
            _new = _wse = _nts = false;
            _fourOpMask = 0;
            for (var i = 0; i < 36; i++)
            {
                _ops[i] = default;
                _ops[i].UpdateDerived();
                _ops[i].Kill();
            }
            for (var ch = 0; ch < 18; ch++) { _cores[ch].ResetFeedback(); ConfigureChannel(ch); }
            _tb.Reset();
            _tb.SetEngineRate(OPLTables.ChipRate);
            _tb.DeepTremolo = false;
            _tb.DeepVibrato = false;
        }

        /// <summary>The last value written to a register (0x000–0x1FF).</summary>
        public byte GetRegister(int address) => _regs[address & 0x1FF];

        // Operator slot index (0–35) of channel ch's modulator.
        private static int ModSlot(int ch) => (ch >= 9 ? 18 : 0) + (ch % 9 / 3) * 6 + ch % 3;

        /// <summary>
        /// Writes a register. Addresses 0x000–0x0FF are the first bank (the OPL2 register set),
        /// 0x100–0x1FF the OPL3 second bank (channels 9–17).
        /// </summary>
        public void WriteRegister(int address, byte value)
        {
            address &= 0x1FF;
            var bank = address >> 8;
            if (bank == 1 && !_allowOpl3) return;
            _regs[address] = value;
            var reg = address & 0xFF;

            if (bank == 0 && reg == 0x01) { _wse = (value & 0x20) != 0; return; }
            if (bank == 0 && reg == 0x08) { _nts = (value & 0x40) != 0; for (var c = 0; c < 18; c++) UpdateFrequency(c); return; }
            if (bank == 0 && reg == 0xBD) { _tb.DeepTremolo = (value & 0x80) != 0; _tb.DeepVibrato = (value & 0x40) != 0; return; }
            if (bank == 1 && reg == 0x04) { _fourOpMask = value & 0x3F; for (var c = 0; c < 18; c++) ConfigureChannel(c); return; }
            if (bank == 1 && reg == 0x05) { _new = (value & 1) != 0; for (var c = 0; c < 18; c++) ConfigureChannel(c); return; }

            if (reg >= 0x20 && reg <= 0x95 || reg >= 0xE0 && reg <= 0xF5)
            {
                var slot = SlotByOffset[reg & 0x1F];
                if (slot < 0) return;
                var op = bank * 18 + slot;
                switch (reg & 0xE0)
                {
                    case 0x20: _ops[op].Write20(value); break;
                    case 0x40: _ops[op].Write40(value); break;
                    case 0x60: _ops[op].Write60(value); break;
                    case 0x80: _ops[op].Write80(value); break;
                    case 0xE0: _ops[op].Ws = value & 7; return;
                }
                // Frequency-dependent values (multiplier, KSL, KSR) of the owning channel.
                var chInBank = (slot / 6) * 3 + slot % 3;
                UpdateFrequency(bank * 9 + chInBank);
                return;
            }

            if (reg >= 0xA0 && reg <= 0xA8 || reg >= 0xB0 && reg <= 0xB8 || reg >= 0xC0 && reg <= 0xC8)
            {
                var ch = bank * 9 + (reg & 0x0F);
                if ((reg & 0xF0) == 0xC0) { ConfigureChannel(ch); return; }
                _fnum[ch] = _regs[(bank << 8) | (0xA0 + (reg & 0x0F))] | ((_regs[(bank << 8) | (0xB0 + (reg & 0x0F))] & 3) << 8);
                _block[ch] = (_regs[(bank << 8) | (0xB0 + (reg & 0x0F))] >> 2) & 7;
                UpdateFrequency(ch);
                if ((reg & 0xF0) == 0xB0)
                {
                    var on = (value & 0x20) != 0;
                    if (on != _key[ch]) { _key[ch] = on; KeyChannel(ch, on); }
                }
            }
        }

        private bool IsOpl3Active => _allowOpl3 && _new;

        // For a channel, the 4-op primary channel index if it is the secondary half of an enabled pair, else -1.
        private int PrimaryOf(int ch)
        {
            if (!IsOpl3Active) return -1;
            var b = ch / 9; var c = ch % 9;
            if (c >= 3 && c <= 5 && (_fourOpMask & (1 << (b * 3 + c - 3))) != 0) return ch - 3;
            return -1;
        }

        private bool IsFourOpPrimary(int ch)
        {
            if (!IsOpl3Active) return false;
            var b = ch / 9; var c = ch % 9;
            return c <= 2 && (_fourOpMask & (1 << (b * 3 + c))) != 0;
        }

        private void ConfigureChannel(int ch)
        {
            var core = _cores[ch];
            var c0 = _regs[((ch / 9) << 8) | (0xC0 + ch % 9)];
            core.Feedback = (c0 >> 1) & 7;
            core.Cnt1 = c0 & 1;
            if (IsFourOpPrimary(ch))
            {
                var sec = ch + 3;
                var mod2 = ModSlot(sec);
                core.FourOp = true;
                core.I2 = mod2;
                core.I3 = mod2 + 3;
                core.Cnt2 = _regs[((sec / 9) << 8) | (0xC0 + sec % 9)] & 1;
            }
            else core.FourOp = false;
            UpdateFrequency(ch);
        }

        private void UpdateFrequency(int ch)
        {
            var primary = PrimaryOf(ch);
            if (primary >= 0) { UpdateFrequency(primary); return; }
            var block = _block[ch];
            var fnum = _fnum[ch];
            var baseInc = (uint)(fnum << block) << 12;
            var mod = ModSlot(ch);
            _ops[mod].SetFrequency(block, fnum, baseInc, _nts);
            _ops[mod + 3].SetFrequency(block, fnum, baseInc, _nts);
            if (IsFourOpPrimary(ch))
            {
                var mod2 = ModSlot(ch + 3);
                _ops[mod2].SetFrequency(block, fnum, baseInc, _nts);
                _ops[mod2 + 3].SetFrequency(block, fnum, baseInc, _nts);
            }
        }

        private void KeyChannel(int ch, bool on)
        {
            if (PrimaryOf(ch) >= 0) return; // the secondary half of a 4-op pair is keyed by its primary
            var mod = ModSlot(ch);
            Key(mod, on); Key(mod + 3, on);
            if (IsFourOpPrimary(ch)) { var m2 = ModSlot(ch + 3); Key(m2, on); Key(m2 + 3, on); }
        }

        private void Key(int op, bool on)
        {
            if (on) _ops[op].KeyOn(); else _ops[op].KeyOff();
        }

        /// <summary>Generates samples at <see cref="SampleRate"/> as 16-bit integers (clipped like the chip's DAC). Overwrites the spans.</summary>
        public void Generate(Span<short> left, Span<short> right)
        {
            var n = Math.Min(left.Length, right.Length);
            var waveMask = IsOpl3Active ? 7 : (_wse ? 3 : 0);
            for (var pos = 0; pos < n; pos += Block)
            {
                var count = Math.Min(Block, n - pos);
                _tb.Prepare(count);
                for (var j = 0; j < count; j++)
                {
                    int l = 0, r = 0;
                    for (var ch = 0; ch < (_allowOpl3 ? 18 : 9); ch++)
                    {
                        if (PrimaryOf(ch) >= 0) continue;
                        var s = _cores[ch].Next(_tb, j, waveMask);
                        if (!IsOpl3Active) { l += s; r += s; continue; }
                        var c0 = _regs[((ch / 9) << 8) | (0xC0 + ch % 9)];
                        if ((c0 & 0x10) != 0) l += s;
                        if ((c0 & 0x20) != 0) r += s;
                    }
                    left[pos + j] = (short)(l > 32767 ? 32767 : l < -32768 ? -32768 : l);
                    right[pos + j] = (short)(r > 32767 ? 32767 : r < -32768 ? -32768 : r);
                }
            }
        }

        /// <summary>Generates samples at <see cref="SampleRate"/> as floats (−1..1, 16-bit clipped). Overwrites the spans.</summary>
        public void Generate(Span<float> left, Span<float> right)
        {
            Span<short> l = stackalloc short[Block];
            Span<short> r = stackalloc short[Block];
            var n = Math.Min(left.Length, right.Length);
            for (var pos = 0; pos < n; pos += Block)
            {
                var count = Math.Min(Block, n - pos);
                Generate(l.Slice(0, count), r.Slice(0, count));
                for (var i = 0; i < count; i++)
                {
                    left[pos + i] = l[i] / 32768f;
                    right[pos + i] = r[i] / 32768f;
                }
            }
        }

        /// <summary>
        /// Convenience: programs channel <paramref name="channel"/> (0–8, or 0–17 on OPL3) with a
        /// two-operator instrument's registers (no key-on). Pan bits are set to both sides.
        /// </summary>
        public void LoadInstrument(int channel, OPLInstrument instrument)
        {
            var bank = channel / 9;
            var c = channel % 9;
            var mod = (c / 3) * 8 + c % 3;
            var b = bank << 8;
            var m = instrument.GetOperator(0);
            var k = instrument.GetOperator(1);
            WriteRegister(b | (0x20 + mod), m.Reg20); WriteRegister(b | (0x23 + mod), k.Reg20);
            WriteRegister(b | (0x40 + mod), m.Reg40); WriteRegister(b | (0x43 + mod), k.Reg40);
            WriteRegister(b | (0x60 + mod), m.Reg60); WriteRegister(b | (0x63 + mod), k.Reg60);
            WriteRegister(b | (0x80 + mod), m.Reg80); WriteRegister(b | (0x83 + mod), k.Reg80);
            WriteRegister(b | (0xE0 + mod), m.RegE0); WriteRegister(b | (0xE3 + mod), k.RegE0);
            WriteRegister(b | (0xC0 + c), (byte)(0x30 | instrument.RegC0First));
        }

        /// <summary>Convenience: sets F-number/block of a channel and keys it on or off.</summary>
        public void SetNote(int channel, int block, int fnum, bool keyOn)
        {
            var b = (channel / 9) << 8;
            var c = channel % 9;
            WriteRegister(b | (0xA0 + c), (byte)(fnum & 0xFF));
            WriteRegister(b | (0xB0 + c), (byte)((keyOn ? 0x20 : 0) | ((block & 7) << 2) | ((fnum >> 8) & 3)));
        }
    }
}
