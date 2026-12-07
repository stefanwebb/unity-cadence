// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Synths.OPL
{
    /// <summary>Configuration of an <see cref="OPLSynthesizer"/>.</summary>
    [Serializable]
    public sealed class OPLSynthesizerSettings
    {
        /// <summary>OPL2 (9 channels, waveforms 0–3, mono, 4-op patches folded to 2-op) or OPL3.</summary>
        public OPLChipMode ChipMode = OPLChipMode.OPL3;

        /// <summary>Authentic (native 49716 Hz + resampling, quantised pitch, clipping) or clean.</summary>
        public OPLRenderMode RenderMode = OPLRenderMode.Authentic;

        /// <summary>How MIDI pan maps to the output (OPL2 is always mono).</summary>
        public OPLPanMode PanMode = OPLPanMode.Smooth;

        /// <summary>Channel budget: the real chip's (9/18), a custom count, or unlimited.</summary>
        public OPLChannelBudget Budget = OPLChannelBudget.Authentic;

        /// <summary>Two-operator channels available when <see cref="Budget"/> is <see cref="OPLChannelBudget.Custom"/> (1–128).</summary>
        public int CustomChannels = 18;

        /// <summary>Use the bank's deep tremolo/vibrato flags; otherwise <see cref="DeepTremolo"/>/<see cref="DeepVibrato"/>.</summary>
        public bool UseBankLfoDepth = true;

        /// <summary>Deep tremolo (4.8 dB) instead of 1 dB, when not taken from the bank.</summary>
        public bool DeepTremolo = true;

        /// <summary>Deep vibrato (14 cents) instead of 7 cents, when not taken from the bank.</summary>
        public bool DeepVibrato = true;

        /// <summary>0..1: how strongly MIDI velocity attenuates the carriers (1 = 30·log10 curve).</summary>
        public float VelocitySensitivity = 1f;

        /// <summary>Vibrato depth in cents at full modulation wheel.</summary>
        public float ModWheelVibratoCents = 50f;

        /// <summary>Gain from chip units to float output; 2 makes one full-level carrier peak at 0.25.</summary>
        public float OutputGain = 2f;

        /// <summary>A copy.</summary>
        public OPLSynthesizerSettings Clone() => (OPLSynthesizerSettings)MemberwiseClone();
    }

    /// <summary>
    /// A General MIDI synthesizer built on an OPL2/OPL3-style FM engine, in the spirit of the AdLib
    /// and Sound Blaster MIDI drivers of DOS games. MIDI notes are dynamically allocated to a
    /// limited budget of chip channels (9 or 18, like the hardware, or more) with voice stealing;
    /// velocity scales carrier total level; pitch bend, RPN tuning, modulation-wheel vibrato,
    /// volume/expression and pan are supported; channel 10 plays fixed-note drum patches.
    /// <para>Uses <see cref="OPLBuiltInBank"/> ("Cadence FM-AdLib GM") unless another bank is given.</para>
    /// </summary>
    public sealed class OPLSynthesizer : SynthesizerBase
    {
        private const int ControlBlock = 64;
        private const int MaxPool = 128;
        private const int UnlimitedUnits = 256;
        private const int GhostCount = 8;
        private const int FadeBlocks = 3;

        private sealed class Voice
        {
            public readonly OPLOperator[] Ops = new OPLOperator[4];
            public readonly OPLChannelCore Core;
            public bool Active, Gate;
            public int Channel, Key, Velocity, Cost;
            public long Serial;
            public long Group;
            public OPLInstrument Instrument;
            public float BasePitch;
            public bool FollowsPitch;
            public float CurrentPitch = float.NaN;
            public float Gain, TargetGain, PanL, PanR;
            public int FadeLeft;

            public Voice() { Core = new OPLChannelCore(Ops, 0, 1, 2, 3); }
        }

        private readonly OPLSynthesizerSettings _settings;
        private OPLBank _bank;
        private Voice[] _voices;
        private Voice[] _ghosts;
        private int _budgetUnits;
        private int _maxFourOp;
        private long _serial;
        private long _group;
        private OPLTimebase _tb;
        private float[] _bufL, _bufR;
        private ulong _resPos, _resStep;
        private float _s0L, _s0R, _s1L, _s1R;
        private double _vibPhase, _vibInc;
        private float _dcR;
        private Dsp.DcBlocker _dcL, _dcRight;
        private int _waveMask;
        private float _outScale;

        /// <summary>Creates the synthesizer with optional settings and bank (null = built-in bank).</summary>
        public OPLSynthesizer(OPLSynthesizerSettings settings = null, OPLBank bank = null)
        {
            _settings = settings != null ? settings.Clone() : new OPLSynthesizerSettings();
            _bank = bank ?? OPLBuiltInBank.Instance;
        }

        /// <inheritdoc/>
        public override string Name => _settings.ChipMode == OPLChipMode.OPL2 ? "OPL2 FM (AdLib)" : "OPL3 FM (Sound Blaster)";

        /// <summary>A copy of the settings in use.</summary>
        public OPLSynthesizerSettings Settings => _settings.Clone();

        /// <summary>The bank in use.</summary>
        public OPLBank Bank => _bank;

        /// <summary>Number of two-operator channels the synth may use at once.</summary>
        public int ChannelBudget => _budgetUnits;

        /// <summary>Number of two-operator chip channels in use by sounding voices (four-op and double voices count twice).</summary>
        public int ChannelsInUse
        {
            get { var u = 0; if (_voices != null) foreach (var v in _voices) if (v.Active) u += v.Cost; return u; }
        }

        /// <inheritdoc/>
        public override int ActiveVoiceCount
        {
            get { var c = 0; if (_voices != null) foreach (var v in _voices) if (v.Active) c++; return c; }
        }

        /// <summary>
        /// Replaces the bank (null = built-in). Sounding notes keep their old patch until released.
        /// Call from the audio thread or while not rendering.
        /// </summary>
        public void SetBank(OPLBank bank)
        {
            _bank = bank ?? OPLBuiltInBank.Instance;
            ApplyLfoDepth();
        }

        private void ApplyLfoDepth()
        {
            if (_tb == null) return;
            _tb.DeepTremolo = _settings.UseBankLfoDepth ? _bank.DeepTremolo : _settings.DeepTremolo;
            _tb.DeepVibrato = _settings.UseBankLfoDepth ? _bank.DeepVibrato : _settings.DeepVibrato;
        }

        /// <inheritdoc/>
        protected override void OnInitialize(int sampleRate)
        {
            var opl3 = _settings.ChipMode == OPLChipMode.OPL3;
            switch (_settings.Budget)
            {
                case OPLChannelBudget.Custom: _budgetUnits = Math.Max(1, Math.Min(MaxPool, _settings.CustomChannels)); break;
                case OPLChannelBudget.Unlimited: _budgetUnits = UnlimitedUnits; break;
                default: _budgetUnits = opl3 ? 18 : 9; break;
            }
            _maxFourOp = _settings.Budget == OPLChannelBudget.Authentic ? 6 : int.MaxValue;
            var pool = Math.Min(MaxPool, _budgetUnits);
            _voices = new Voice[pool];
            for (var i = 0; i < pool; i++) _voices[i] = new Voice();
            _ghosts = new Voice[GhostCount];
            for (var i = 0; i < GhostCount; i++) _ghosts[i] = new Voice();

            var authentic = _settings.RenderMode == OPLRenderMode.Authentic;
            var engineRate = authentic ? OPLTables.ChipRate : sampleRate;
            var maxEngine = (int)Math.Ceiling(ControlBlock * OPLTables.ChipRate / sampleRate) + 16;
            maxEngine = Math.Max(maxEngine, ControlBlock + 16);
            _tb = new OPLTimebase(maxEngine);
            _tb.SetEngineRate(engineRate);
            _bufL = new float[maxEngine];
            _bufR = new float[maxEngine];
            _resStep = (ulong)Math.Round(OPLTables.ChipRate / sampleRate * 4294967296.0);
            _vibInc = 2.0 * Math.PI * 5.5 / sampleRate;
            _dcR = 1f - (float)(2.0 * Math.PI * 8.0 / sampleRate);
            _waveMask = opl3 ? 7 : 3;
            _outScale = _settings.OutputGain / 32768f;
            ApplyLfoDepth();
        }

        /// <inheritdoc/>
        protected override void OnReset()
        {
            if (_voices == null) return;
            foreach (var v in _voices) KillVoice(v);
            foreach (var v in _ghosts) KillVoice(v);
            _tb.Reset();
            _resPos = 0;
            _s0L = _s0R = _s1L = _s1R = 0f;
            _dcL.Reset();
            _dcRight.Reset();
            _vibPhase = 0;
        }

        private static void KillVoice(Voice v)
        {
            v.Active = false;
            v.Gate = false;
            v.FadeLeft = 0;
            for (var k = 0; k < 4; k++) v.Ops[k].Kill();
            v.Core.ResetFeedback();
        }

        // ---- Note handling ----------------------------------------------------------------------

        private OPLInstrument ResolveInstrument(int channel, int note)
        {
            var ch = Channels[channel];
            if (ch.IsPercussion) return _bank.GetPercussion(note);
            var inst = _bank.GetMelodic(ch.Program);
            if (inst != null) return inst;
            for (var i = 0; i < 128; i++) { inst = _bank.GetMelodic(i); if (inst != null) return inst; }
            return null;
        }

        /// <inheritdoc/>
        protected override void OnNoteOn(int channel, int note, int velocity)
        {
            var inst = ResolveInstrument(channel, note);
            if (inst == null) return;
            var opl3 = _settings.ChipMode == OPLChipMode.OPL3;
            var key = inst.FixedPitch ? inst.FixedNote : note;
            var follows = !inst.FixedPitch && !Channels[channel].IsPercussion;
            velocity = Math.Max(1, Math.Min(127, velocity + inst.VelocityOffset));

            var p1 = key + inst.NoteOffset1;
            int cost, parts;
            var fourOp = inst.Kind == OPLInstrumentKind.FourOp && opl3;
            if (fourOp) { cost = 2; parts = 1; }
            else if (inst.Kind == OPLInstrumentKind.DoubleVoice || (inst.Kind == OPLInstrumentKind.FourOp && inst.FourOpMode != 0)) { cost = 2; parts = 2; }
            else { cost = 1; parts = 1; }
            if (!MakeRoom(cost, parts, fourOp)) return;
            _group++;
            switch (inst.Kind)
            {
                case OPLInstrumentKind.FourOp when opl3:
                    StartVoice(channel, note, velocity, inst, 2, p1, follows, true, 0, 1, 0, inst.Feedback1, false);
                    break;
                case OPLInstrumentKind.FourOp:
                    // OPL2 has no 4-op mode: approximate each connection with one or two 2-op voices.
                    switch (inst.FourOpMode)
                    {
                        case 0: // 1→2→3→4: keep the final FM pair
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 2, 3, 0, inst.Feedback1, false);
                            break;
                        case 1: // (1→2) + (3→4): two FM voices
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 0, 1, 0, inst.Feedback1, false);
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 2, 3, 0, 0, false);
                            break;
                        case 2: // 1 + (2→3→4): op 1 alone plus the final FM pair
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 0, 1, 1, inst.Feedback1, true);
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 2, 3, 0, 0, false);
                            break;
                        default: // 1 + (2→3) + 4: (2→3) as FM, 1 + 4 additive
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 1, 2, 0, 0, false);
                            StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 0, 3, 1, inst.Feedback1, false);
                            break;
                    }
                    break;
                case OPLInstrumentKind.DoubleVoice:
                    StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 0, 1, inst.Connection1, inst.Feedback1, false);
                    StartVoice(channel, note, velocity, inst, 1, key + inst.NoteOffset2 + inst.SecondVoiceDetune, follows, false,
                        2, 3, inst.Connection2, inst.Feedback2, false);
                    break;
                default:
                    StartVoice(channel, note, velocity, inst, 1, p1, follows, false, 0, 1, inst.Connection1, inst.Feedback1, false);
                    break;
            }
        }

        private void StartVoice(int channel, int key, int velocity, OPLInstrument inst, int cost, float pitch, bool follows,
            bool fourOp, int opA, int opB, int connection, int feedback, bool muteB)
        {
            Voice v = null;
            foreach (var f in _voices) if (!f.Active) { v = f; break; }
            if (v == null) return;
            KillVoice(v);
            v.Group = _group;
            v.Active = true;
            v.Gate = true;
            v.Channel = channel;
            v.Key = key;
            v.Velocity = velocity;
            v.Cost = cost;
            v.Serial = ++_serial;
            v.Instrument = inst;
            v.BasePitch = pitch;
            v.FollowsPitch = follows;
            v.CurrentPitch = float.NaN;

            var core = v.Core;
            core.FourOp = fourOp;
            core.Feedback = feedback & 7;
            if (fourOp)
            {
                for (var k = 0; k < 4; k++) v.Ops[k].SetParams(inst.GetOperator(k));
                core.Cnt1 = inst.Connection1 & 1;
                core.Cnt2 = inst.Connection2 & 1;
            }
            else
            {
                v.Ops[0].SetParams(inst.GetOperator(opA));
                v.Ops[1].SetParams(inst.GetOperator(opB));
                core.Cnt1 = connection & 1;
                core.Cnt2 = 0;
            }
            ApplyVelocity(v);
            if (muteB) { v.Ops[1].ExtraAtt = OPLTables.MaxAttenuation; v.Ops[1].UpdateDerived(); }
            UpdateVoicePitch(v, 0f);
            UpdateVoiceGain(v);
            v.Gain = v.TargetGain;
            var count = fourOp ? 4 : 2;
            for (var k = 0; k < count; k++) v.Ops[k].KeyOn();
        }

        private void ApplyVelocity(Voice v)
        {
            var sens = Math.Max(0f, _settings.VelocitySensitivity);
            var db = -30.0 * Math.Log10(v.Velocity / 127.0) * sens;
            var units = (int)Math.Round(db / 0.1875);
            if (_settings.RenderMode == OPLRenderMode.Authentic) units = (units + 2) & ~3; // whole 0.75 dB TL steps
            var modUnits = units / 4; // softer notes are also a little darker
            var core = v.Core;
            if (!core.FourOp)
            {
                v.Ops[1].ExtraAtt = units;
                v.Ops[0].ExtraAtt = core.Cnt1 == 1 ? units : modUnits;
                v.Ops[0].UpdateDerived(); v.Ops[1].UpdateDerived();
                return;
            }
            int mask; // carrier bitmask per 4-op mode
            switch ((core.Cnt1 << 1) | core.Cnt2)
            {
                case 0: mask = 0b1000; break;
                case 1: mask = 0b1010; break;
                case 2: mask = 0b1001; break;
                default: mask = 0b1101; break;
            }
            for (var k = 0; k < 4; k++)
            {
                v.Ops[k].ExtraAtt = (mask & (1 << k)) != 0 ? units : modUnits;
                v.Ops[k].UpdateDerived();
            }
        }

        // Ensures there are enough free channel units and voice objects for a note, stealing whole notes if needed:
        // released notes first (quietest first), then the oldest.
        private bool MakeRoom(int cost, int parts, bool fourOp)
        {
            for (var guard = 0; guard <= _voices.Length; guard++)
            {
                int used = 0, fourOps = 0, free = 0;
                foreach (var v in _voices)
                {
                    if (v.Active) { used += v.Cost; if (v.Core.FourOp) fourOps++; }
                    else free++;
                }
                var needFourOp = fourOp && fourOps >= _maxFourOp;
                if (free >= parts && used + cost <= _budgetUnits && !needFourOp) return true;

                Voice victim = null;
                var bestScore = long.MinValue;
                foreach (var v in _voices)
                {
                    if (!v.Active) continue;
                    if (needFourOp && !v.Core.FourOp) continue;
                    long score = v.Gate ? 0 : 1L << 40;
                    if (!v.Gate) score += (long)v.Core.CarrierAttenuation << 20;
                    score += _serial - v.Serial; // older = higher
                    if (score > bestScore) { bestScore = score; victim = v; }
                }
                if (victim == null) return false;
                var group = victim.Group;
                for (var i = 0; i < _voices.Length; i++) if (_voices[i].Active && _voices[i].Group == group) StealVoice(i);
            }
            return false;
        }

        // Frees pool slot i at once; the stolen voice keeps sounding for a few milliseconds as a fading
        // "ghost" (outside the channel budget) so stealing does not click.
        private void StealVoice(int i)
        {
            var victim = _voices[i];
            for (var g = 0; g < _ghosts.Length; g++)
            {
                if (_ghosts[g].Active) continue;
                var fresh = _ghosts[g];
                _ghosts[g] = victim;
                victim.FadeLeft = FadeBlocks;
                victim.Gate = false;
                _voices[i] = fresh;
                KillVoice(fresh);
                return;
            }
            KillVoice(victim);
        }

        /// <inheritdoc/>
        protected override void OnNoteOff(int channel, int note, int velocity)
        {
            foreach (var v in _voices)
            {
                if (!v.Active || !v.Gate || v.Channel != channel || v.Key != note) continue;
                v.Gate = false;
                for (var k = 0; k < 4; k++) v.Ops[k].KeyOff();
            }
        }

        /// <inheritdoc/>
        protected override void OnAllSoundOff(int channel)
        {
            foreach (var v in _voices) if (v.Active && v.Channel == channel) KillVoice(v);
            foreach (var v in _ghosts) if (v.Active && v.Channel == channel) KillVoice(v);
        }

        /// <inheritdoc/>
        protected override void OnAllNotesOff(int channel)
        {
            foreach (var v in _voices)
            {
                if (!v.Active || !v.Gate || v.Channel != channel) continue;
                v.Gate = false;
                for (var k = 0; k < 4; k++) v.Ops[k].KeyOff();
            }
        }

        // ---- Control-rate updates ---------------------------------------------------------------

        private void UpdateVoicePitch(Voice v, float vibratoSemis)
        {
            var ch = Channels[v.Channel];
            var pitch = v.BasePitch + MasterTuneSemitones;
            if (v.FollowsPitch) pitch += ch.PitchOffsetSemitones + vibratoSemis * ch.ModWheel / 127f;
            if (pitch == v.CurrentPitch) return;
            v.CurrentPitch = pitch;
            var hz = 440.0 * Math.Pow(2.0, (pitch - 69.0) / 12.0);
            OPLTables.HzToBlockFnum(hz, out var block, out var fnum);
            uint baseInc;
            if (_settings.RenderMode == OPLRenderMode.Authentic) baseInc = (uint)(fnum << block) << 12;
            else
            {
                var inc = hz * 4294967296.0 / SampleRate;
                baseInc = inc >= 4294967295.0 ? uint.MaxValue : (uint)inc;
            }
            var count = v.Core.FourOp ? 4 : 2;
            for (var k = 0; k < count; k++) v.Ops[k].SetFrequency(block, fnum, baseInc, false);
        }

        private void UpdateVoiceGain(Voice v)
        {
            var ch = Channels[v.Channel];
            v.TargetGain = ch.Gain;
            const float c = 0.70710678f;
            var mode = _settings.ChipMode == OPLChipMode.OPL2 ? OPLPanMode.Mono : _settings.PanMode;
            switch (mode)
            {
                case OPLPanMode.Hardware:
                    if (ch.Pan < 43) { v.PanL = 1f; v.PanR = 0f; }
                    else if (ch.Pan > 84) { v.PanL = 0f; v.PanR = 1f; }
                    else { v.PanL = c; v.PanR = c; }
                    break;
                case OPLPanMode.Smooth:
                    ch.GetPanGains(0f, out v.PanL, out v.PanR);
                    break;
                default:
                    v.PanL = c; v.PanR = c;
                    break;
            }
        }

        // ---- Rendering ----------------------------------------------------------------------------

        /// <inheritdoc/>
        protected override void RenderVoices(Span<float> left, Span<float> right)
        {
            var n = left.Length;
            var authentic = _settings.RenderMode == OPLRenderMode.Authentic;
            for (var pos = 0; pos < n; pos += ControlBlock)
            {
                var len = Math.Min(ControlBlock, n - pos);

                // Control rate: shared mod-wheel vibrato LFO, voice pitch and gain.
                var vib = (float)Math.Sin(_vibPhase) * _settings.ModWheelVibratoCents / 100f;
                _vibPhase += _vibInc * len;
                if (_vibPhase > 2.0 * Math.PI) _vibPhase -= 2.0 * Math.PI;
                foreach (var v in _voices)
                {
                    if (!v.Active) continue;
                    UpdateVoicePitch(v, vib);
                    UpdateVoiceGain(v);
                }

                var engineCount = authentic ? (int)((_resPos + (ulong)(len - 1) * _resStep) >> 32) : len;
                if (engineCount > _bufL.Length) engineCount = _bufL.Length; // cannot happen with sane rates
                Array.Clear(_bufL, 0, engineCount);
                Array.Clear(_bufR, 0, engineCount);
                if (engineCount > 0)
                {
                    _tb.Prepare(engineCount);
                    foreach (var v in _voices)
                    {
                        if (!v.Active) continue;
                        RenderVoice(v, engineCount);
                        if (v.Core.CarriersSilent) KillVoice(v);
                    }
                    foreach (var v in _ghosts)
                    {
                        if (!v.Active) continue;
                        v.TargetGain = v.Gain * (v.FadeLeft - 1) / v.FadeLeft;
                        RenderVoice(v, engineCount);
                        if (--v.FadeLeft <= 0 || v.Core.CarriersSilent) KillVoice(v);
                    }
                }

                if (authentic)
                {
                    // 16-bit clip like the chip's DAC (in chip units, after voice gains).
                    for (var j = 0; j < engineCount; j++)
                    {
                        _bufL[j] = _bufL[j] > 32767f ? 32767f : _bufL[j] < -32768f ? -32768f : _bufL[j];
                        _bufR[j] = _bufR[j] > 32767f ? 32767f : _bufR[j] < -32768f ? -32768f : _bufR[j];
                    }
                    var k = 0;
                    for (var i = 0; i < len; i++)
                    {
                        while (_resPos >= 1UL << 32)
                        {
                            _s0L = _s1L; _s0R = _s1R;
                            if (k < engineCount) { _s1L = _bufL[k]; _s1R = _bufR[k]; }
                            k++;
                            _resPos -= 1UL << 32;
                        }
                        var frac = (float)((_resPos & 0xFFFFFFFFUL) * (1.0 / 4294967296.0));
                        var l = (_s0L + (_s1L - _s0L) * frac) * _outScale;
                        var r = (_s0R + (_s1R - _s0R) * frac) * _outScale;
                        _resPos += _resStep;
                        left[pos + i] += _dcL.Process(l, _dcR);
                        right[pos + i] += _dcRight.Process(r, _dcR);
                    }
                }
                else
                {
                    for (var i = 0; i < len; i++)
                    {
                        left[pos + i] += _dcL.Process(_bufL[i] * _outScale, _dcR);
                        right[pos + i] += _dcRight.Process(_bufR[i] * _outScale, _dcR);
                    }
                }
            }
        }

        private void RenderVoice(Voice v, int count)
        {
            var core = v.Core;
            var g = v.Gain;
            var dg = (v.TargetGain - g) / count;
            var pl = v.PanL;
            var pr = v.PanR;
            var mask = _waveMask;
            for (var j = 0; j < count; j++)
            {
                var s = core.Next(_tb, j, mask) * g;
                g += dg;
                _bufL[j] += s * pl;
                _bufR[j] += s * pr;
            }
            v.Gain = v.TargetGain;
        }
    }
}
