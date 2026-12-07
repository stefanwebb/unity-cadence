// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>
    /// Runtime state of one operator: its register settings, cached derived values, phase and
    /// envelope. A struct kept in arrays and manipulated through refs (allocation-free).
    /// </summary>
    internal struct OPLOperator
    {
        // Settings
        public bool Am, Vib, Sustaining, Ksr;
        public int Mult, Ksl, Tl, Ar, Dr, Sl, Rr, Ws;

        // Derived
        public uint PhaseInc;     // phase increment per engine sample, 2^32 = one cycle (without vibrato)
        public int Ksn;           // key scale number 0–15
        public int KslAtt;        // key scale level attenuation, envelope units
        public int ExtraAtt;      // extra attenuation (velocity / volume), envelope units
        public int LevelAtt;      // (TL << 2) + KslAtt + ExtraAtt
        public int EffAr, EffDr, EffRr;
        public int SlAtt;

        // State
        public uint Phase;
        public int Att;
        public OPLEnvelopeStage Stage;

        public void SetParams(in OPLOperatorParams p)
        {
            Am = p.Tremolo; Vib = p.Vibrato; Sustaining = p.Sustaining; Ksr = p.KeyScaleRate;
            Mult = p.Multiplier & 15; Ksl = p.KeyScaleLevel & 3; Tl = p.TotalLevel & 63;
            Ar = p.Attack & 15; Dr = p.Decay & 15; Sl = p.SustainLevel & 15; Rr = p.Release & 15; Ws = p.Waveform & 7;
            UpdateDerived();
        }

        public void Write20(byte v) { Am = (v & 0x80) != 0; Vib = (v & 0x40) != 0; Sustaining = (v & 0x20) != 0; Ksr = (v & 0x10) != 0; Mult = v & 15; UpdateDerived(); }
        public void Write40(byte v) { Ksl = v >> 6; Tl = v & 63; UpdateDerived(); }
        public void Write60(byte v) { Ar = v >> 4; Dr = v & 15; UpdateDerived(); }
        public void Write80(byte v) { Sl = v >> 4; Rr = v & 15; UpdateDerived(); }

        /// <summary>Recomputes rates and levels after a settings or pitch change.</summary>
        public void UpdateDerived()
        {
            EffAr = OPLTables.EffectiveRate(Ar, Ksn, Ksr);
            EffDr = OPLTables.EffectiveRate(Dr, Ksn, Ksr);
            EffRr = OPLTables.EffectiveRate(Rr, Ksn, Ksr);
            SlAtt = Sl == 15 ? 31 << 4 : Sl << 4;
            LevelAtt = (Tl << 2) + KslAtt + ExtraAtt;
        }

        /// <summary>Sets pitch-dependent values: block/F-number (for KSL/KSR) and the phase increment.</summary>
        public void SetFrequency(int block, int fnum, uint baseIncrement, bool noteSelect)
        {
            Ksn = OPLTables.KeyScaleNumber(block, fnum, noteSelect);
            KslAtt = OPLTables.KslAttenuation(Ksl, block, fnum);
            PhaseInc = unchecked((uint)(((ulong)baseIncrement * OPLTables.MultiplierX2[Mult]) >> 1));
            UpdateDerived();
        }

        public void KeyOn()
        {
            if (Stage != OPLEnvelopeStage.Off && Stage != OPLEnvelopeStage.Release) return;
            Phase = 0;
            if (EffAr >= 60) { Att = 0; Stage = OPLEnvelopeStage.Decay; }
            else Stage = OPLEnvelopeStage.Attack;
        }

        public void KeyOff()
        {
            if (Stage != OPLEnvelopeStage.Off) Stage = OPLEnvelopeStage.Release;
        }

        /// <summary>Silences immediately.</summary>
        public void Kill()
        {
            Stage = OPLEnvelopeStage.Off;
            Att = OPLTables.MaxAttenuation;
            Phase = 0;
        }

        /// <summary>One envelope generator clock at global counter value <paramref name="counter"/>.</summary>
        public void EnvelopeTick(uint counter)
        {
            int rate;
            switch (Stage)
            {
                case OPLEnvelopeStage.Attack: rate = EffAr; break;
                case OPLEnvelopeStage.Decay: rate = EffDr; break;
                case OPLEnvelopeStage.Sustain: if (Sustaining) return; rate = EffRr; break;
                case OPLEnvelopeStage.Release: rate = EffRr; break;
                default: return;
            }
            if (Stage == OPLEnvelopeStage.Attack)
            {
                if (rate >= 60) { Att = 0; Stage = OPLEnvelopeStage.Decay; return; }
                var inc = OPLTables.EnvelopeIncrement(rate, counter);
                if (inc == 0) return;
                Att += (~Att * inc) >> 3;
                if (Att <= 0) { Att = 0; Stage = OPLEnvelopeStage.Decay; }
                return;
            }
            if (Stage == OPLEnvelopeStage.Decay && Att >= SlAtt) { Stage = OPLEnvelopeStage.Sustain; return; }
            var step = OPLTables.EnvelopeIncrement(rate, counter);
            if (step == 0) return;
            Att += step;
            if (Att >= OPLTables.MaxAttenuation)
            {
                Att = OPLTables.MaxAttenuation;
                if (Stage != OPLEnvelopeStage.Decay) Stage = OPLEnvelopeStage.Off;
            }
            if (Stage == OPLEnvelopeStage.Decay && Att >= SlAtt) Stage = OPLEnvelopeStage.Sustain;
        }

        /// <summary>Computes the output for the current phase plus a modulation input, then advances the phase.</summary>
        public int Output(int modulation, int amAtt, int vibFactor, int waveMask)
        {
            var env = Att + LevelAtt + (Am ? amAtt : 0);
            int v;
            if (env >= OPLTables.MaxAttenuation) v = 0;
            else v = OPLTables.WaveSample(Ws & waveMask, (int)(Phase >> 22) + modulation, env << 3);
            var inc = PhaseInc;
            if (Vib && vibFactor != 0) inc = unchecked((uint)(inc + (((long)inc * vibFactor) >> 16)));
            Phase = unchecked(Phase + inc);
            return v;
        }

        /// <summary>True once the operator can no longer be heard.</summary>
        public bool IsSilent => Stage == OPLEnvelopeStage.Off ||
                                (Stage != OPLEnvelopeStage.Attack && Att + LevelAtt >= OPLTables.MaxAttenuation - 8);
    }

    /// <summary>
    /// Chip-wide clocks shared by all channels: the envelope counter and the tremolo and vibrato
    /// LFOs. Prepares per-sample arrays for a block so each channel can render independently.
    /// </summary>
    internal sealed class OPLTimebase
    {
        private const int AmPeriod = 210 * 64; // ≈ 3.7 Hz at the chip rate
        private static readonly sbyte[] VibShape = { 0, 1, 2, 1, 0, -1, -2, -1 };

        public uint EgCounter;
        private int _amCounter;
        private int _vibCounter;
        private ulong _tickAcc;
        private ulong _tickStep = 1UL << 32;

        public bool DeepTremolo = true;
        public bool DeepVibrato = true;

        /// <summary>Chip ticks for each engine sample of the prepared block.</summary>
        public byte[] Ticks;
        /// <summary>Envelope counter value at the first tick of each engine sample.</summary>
        public uint[] EgStart;
        /// <summary>Tremolo attenuation (envelope units) per engine sample.</summary>
        public int[] Am;
        /// <summary>Vibrato factor (1/65536 of the phase increment) per engine sample.</summary>
        public int[] Vib;

        private readonly int[] _vibFactorDeep = new int[8];
        private readonly int[] _vibFactorShallow = new int[8];

        public OPLTimebase(int maxBlock)
        {
            Ticks = new byte[maxBlock];
            EgStart = new uint[maxBlock];
            Am = new int[maxBlock];
            Vib = new int[maxBlock];
            for (var i = 0; i < 8; i++)
            {
                _vibFactorDeep[i] = (int)Math.Round((Math.Pow(2.0, VibShape[i] * 7.0 / 1200.0) - 1.0) * 65536.0);
                _vibFactorShallow[i] = (int)Math.Round((Math.Pow(2.0, VibShape[i] * 3.5 / 1200.0) - 1.0) * 65536.0);
            }
        }

        /// <summary>
        /// Sets how many chip clocks pass per engine sample: 1 when the engine runs at the chip rate,
        /// <c>ChipRate / outputRate</c> when it runs at the output rate.
        /// </summary>
        public void SetEngineRate(double engineRate)
        {
            _tickStep = (ulong)Math.Round(OPLTables.ChipRate / engineRate * 4294967296.0);
            _tickAcc = 0;
        }

        public void Reset()
        {
            EgCounter = 0; _amCounter = 0; _vibCounter = 0; _tickAcc = 0;
        }

        /// <summary>Prepares tick counts and LFO values for <paramref name="count"/> engine samples.</summary>
        public void Prepare(int count)
        {
            var vibTable = DeepVibrato ? _vibFactorDeep : _vibFactorShallow;
            for (var i = 0; i < count; i++)
            {
                _tickAcc += _tickStep;
                var ticks = (int)(_tickAcc >> 32);
                _tickAcc &= 0xFFFFFFFFUL;
                Ticks[i] = (byte)ticks;
                EgStart[i] = EgCounter;
                EgCounter += (uint)ticks;
                _amCounter += ticks;
                if (_amCounter >= AmPeriod) _amCounter -= AmPeriod;
                _vibCounter = (_vibCounter + ticks) & 8191;
                var pos = _amCounter >> 6;
                var tri = pos <= 104 ? pos : 209 - pos;
                Am[i] = DeepTremolo ? tri >> 2 : tri >> 4;
                Vib[i] = vibTable[_vibCounter >> 10];
            }
        }
    }

    /// <summary>
    /// One FM channel: two or four operators (referenced by index into an operator array, so the
    /// register-level chip can pair channels into OPL3 four-operator mode), feedback and connection.
    /// </summary>
    internal sealed class OPLChannelCore
    {
        public OPLOperator[] Ops;
        public int I0, I1, I2, I3;
        public bool FourOp;
        public int Feedback;   // 0–7, applies to operator I0
        public int Cnt1, Cnt2; // connection bits of the first/second pair
        private int _fb1, _fb2;

        public OPLChannelCore(OPLOperator[] ops, int i0, int i1, int i2 = -1, int i3 = -1)
        {
            Ops = ops; I0 = i0; I1 = i1; I2 = i2; I3 = i3;
        }

        public void ResetFeedback() { _fb1 = 0; _fb2 = 0; }

        /// <summary>Advances the envelopes by the ticks of engine sample <paramref name="j"/> and returns the channel output.</summary>
        public int Next(OPLTimebase tb, int j, int waveMask)
        {
            var ticks = tb.Ticks[j];
            var am = tb.Am[j];
            var vib = tb.Vib[j];
            ref var op0 = ref Ops[I0];
            ref var op1 = ref Ops[I1];
            if (ticks > 0)
            {
                var c = tb.EgStart[j];
                for (var t = 0; t < ticks; t++, c++)
                {
                    op0.EnvelopeTick(c);
                    op1.EnvelopeTick(c);
                    if (FourOp) { Ops[I2].EnvelopeTick(c); Ops[I3].EnvelopeTick(c); }
                }
            }

            var fbIn = Feedback > 0 ? (_fb1 + _fb2) >> (9 - Feedback) : 0;
            var o0 = op0.Output(fbIn, am, vib, waveMask);
            _fb2 = _fb1;
            _fb1 = o0;

            if (!FourOp)
            {
                if (Cnt1 == 0) return op1.Output(o0 >> 1, am, vib, waveMask);
                return o0 + op1.Output(0, am, vib, waveMask);
            }

            ref var op2 = ref Ops[I2];
            ref var op3 = ref Ops[I3];
            switch ((Cnt1 << 1) | Cnt2)
            {
                case 0: // 1 → 2 → 3 → 4
                {
                    var o1 = op1.Output(o0 >> 1, am, vib, waveMask);
                    var o2 = op2.Output(o1 >> 1, am, vib, waveMask);
                    return op3.Output(o2 >> 1, am, vib, waveMask);
                }
                case 1: // (1 → 2) + (3 → 4)
                {
                    var o1 = op1.Output(o0 >> 1, am, vib, waveMask);
                    var o2 = op2.Output(0, am, vib, waveMask);
                    return o1 + op3.Output(o2 >> 1, am, vib, waveMask);
                }
                case 2: // 1 + (2 → 3 → 4)
                {
                    var o1 = op1.Output(0, am, vib, waveMask);
                    var o2 = op2.Output(o1 >> 1, am, vib, waveMask);
                    return o0 + op3.Output(o2 >> 1, am, vib, waveMask);
                }
                default: // 1 + (2 → 3) + 4
                {
                    var o1 = op1.Output(0, am, vib, waveMask);
                    var o2 = op2.Output(o1 >> 1, am, vib, waveMask);
                    return o0 + o2 + op3.Output(0, am, vib, waveMask);
                }
            }
        }

        /// <summary>True if every operator that reaches the output is silent.</summary>
        public bool CarriersSilent
        {
            get
            {
                if (!FourOp)
                {
                    if (!Ops[I1].IsSilent) return false;
                    return Cnt1 == 0 || Ops[I0].IsSilent;
                }
                if (!Ops[I3].IsSilent) return false;
                switch ((Cnt1 << 1) | Cnt2)
                {
                    case 0: return true;
                    case 1: return Ops[I1].IsSilent;
                    case 2: return Ops[I0].IsSilent;
                    default: return Ops[I0].IsSilent && Ops[I2].IsSilent;
                }
            }
        }

        /// <summary>Loudness proxy for voice stealing: the smallest carrier attenuation (lower = louder).</summary>
        public int CarrierAttenuation
        {
            get
            {
                if (!FourOp)
                {
                    var a = Ops[I1].Att + Ops[I1].LevelAtt;
                    if (Cnt1 == 1) a = Math.Min(a, Ops[I0].Att + Ops[I0].LevelAtt);
                    return a;
                }
                return Ops[I3].Att + Ops[I3].LevelAtt;
            }
        }
    }
}
