// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Synthesis
{
    /// <summary>
    /// Base class that turns raw MIDI into simple callbacks and keeps the standard channel state,
    /// so a synthesizer only has to start, stop and render voices.
    /// <para>Handled here so subclasses never see them:</para>
    /// <list type="bullet">
    /// <item>Note On with velocity 0 becomes <see cref="OnNoteOff"/>.</item>
    /// <item>Sustain pedal (CC 64): Note Offs arriving while it is down are deferred until it is released.</item>
    /// <item>RPN 0/1/2 (pitch-bend range, fine and coarse tuning), data entry/increment/decrement.</item>
    /// <item>CC 120/123 (all sound/notes off), CC 121 (reset controllers), GM/GS/XG reset SysEx.</item>
    /// <item><see cref="MasterVolume"/> is applied after <see cref="RenderVoices"/>.</item>
    /// </list>
    /// </summary>
    public abstract class SynthesizerBase : ISynthesizer
    {
        public const int ChannelCount = 16;

        /// <summary>Per-channel MIDI state, index 0–15.</summary>
        public readonly MidiChannelState[] Channels = new MidiChannelState[ChannelCount];

        private float[] _scratchL = new float[4096];
        private float[] _scratchR = new float[4096];

        protected SynthesizerBase()
        {
            for (var i = 0; i < ChannelCount; i++) Channels[i] = new MidiChannelState(i) { IsPercussion = i == 9 };
        }

        public abstract string Name { get; }
        public int SampleRate { get; private set; }
        public abstract int ActiveVoiceCount { get; }
        public float MasterVolume { get; set; } = 1f;

        /// <summary>Global tuning offset in semitones added to every note (like a GM master tune).</summary>
        public float MasterTuneSemitones { get; set; }

        public void Initialize(int sampleRate)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
            OnInitialize(sampleRate);
            Reset();
        }

        public void Reset()
        {
            for (var i = 0; i < ChannelCount; i++) Channels[i].Reset();
            OnReset();
        }

        public void Render(Span<float> left, Span<float> right)
        {
            var n = left.Length;
            if (right.Length != n) throw new ArgumentException("left and right must have the same length");
            if (n == 0) return;
            if (_scratchL.Length < n)
            {
                // Only happens if the host's block size grows; unavoidable one-off allocation.
                _scratchL = new float[n];
                _scratchR = new float[n];
            }

            var sl = _scratchL.AsSpan(0, n);
            var sr = _scratchR.AsSpan(0, n);
            sl.Clear();
            sr.Clear();
            RenderVoices(sl, sr);

            var g = MasterVolume;
            for (var i = 0; i < n; i++)
            {
                left[i] += sl[i] * g;
                right[i] += sr[i] * g;
            }
        }

        public void ProcessMidiMessage(MidiMessage message)
        {
            var ch = Channels[message.Channel];
            switch (message.Command)
            {
                case MidiCommand.NoteOn:
                    if (message.Data2 == 0) goto case MidiCommand.NoteOff;
                    ch.Held[message.Data1] = true;
                    if (ch.Sustained[message.Data1])
                    {
                        // Re-striking a sustained note: end the old one first.
                        ch.Sustained[message.Data1] = false;
                        OnNoteOff(message.Channel, message.Data1, 0);
                    }
                    OnNoteOn(message.Channel, message.Data1, message.Data2);
                    break;

                case MidiCommand.NoteOff:
                    ch.Held[message.Data1] = false;
                    if (ch.Sustain) ch.Sustained[message.Data1] = true;
                    else OnNoteOff(message.Channel, message.Data1, message.Data2);
                    break;

                case MidiCommand.ControlChange:
                    HandleControlChange(ch, message.Data1, message.Data2);
                    break;

                case MidiCommand.ProgramChange:
                    ch.Program = message.Data1;
                    OnProgramChange(message.Channel, message.Data1);
                    break;

                case MidiCommand.PitchBend:
                    ch.PitchBend = message.PitchBendValue;
                    OnPitchChanged(message.Channel);
                    break;

                case MidiCommand.ChannelPressure:
                    ch.ChannelPressure = message.Data1;
                    OnChannelPressure(message.Channel, message.Data1);
                    break;

                case MidiCommand.PolyPressure:
                    OnPolyPressure(message.Channel, message.Data1, message.Data2);
                    break;
            }
        }

        public void ProcessSysEx(ReadOnlySpan<byte> data)
        {
            if (data.Length < 4) return;
            HandleUniversalSysEx(data);
            OnSysEx(data);
        }

        /// <summary>
        /// Handles the universal messages every Cadence synth understands: GM System On / GM2 On, GS Reset and
        /// XG System On (each calls <see cref="Reset"/>), and the universal real-time Master Volume message.
        /// Called by <see cref="ProcessSysEx"/> for every message (at least 4 bytes) before
        /// <see cref="OnSysEx"/>. Override to ignore some of them (call the base method for the rest).
        /// </summary>
        /// <returns>True if the message was recognised and handled here.</returns>
        protected virtual bool HandleUniversalSysEx(ReadOnlySpan<byte> data)
        {
            if (data.Length < 4) return false;

            // GM System On: F0 7E <dev> 09 01 F7 ; GM2: 09 03
            if (data[1] == 0x7E && data.Length >= 6 && data[3] == 0x09 && (data[4] == 0x01 || data[4] == 0x03))
            {
                Reset();
                return true;
            }
            // GS Reset: F0 41 <dev> 42 12 40 00 7F 00 41 F7
            if (data[1] == 0x41 && data.Length >= 11 && data[3] == 0x42 && data[4] == 0x12
                && data[5] == 0x40 && data[6] == 0x00 && data[7] == 0x7F)
            {
                Reset();
                return true;
            }
            // XG System On: F0 43 1n 4C 00 00 7E 00 F7
            if (data[1] == 0x43 && data.Length >= 9 && data[3] == 0x4C && data[4] == 0x00
                && data[5] == 0x00 && data[6] == 0x7E)
            {
                Reset();
                return true;
            }
            // Master volume (universal real-time): F0 7F <dev> 04 01 lsb msb F7
            if (data[1] == 0x7F && data.Length >= 8 && data[3] == 0x04 && data[4] == 0x01)
            {
                MasterVolume = (data[5] | (data[6] << 7)) / 16383f;
                return true;
            }
            return false;
        }

        private void HandleControlChange(MidiChannelState ch, int cc, int value)
        {
            var wasSustain = ch.Sustain;
            ch.Controllers[cc] = (byte)value;

            switch (cc)
            {
                case MidiController.BankSelectMsb: ch.BankMsb = value; break;
                case MidiController.BankSelectLsb: ch.BankLsb = value; break;

                case MidiController.Sustain:
                    if (wasSustain && !ch.Sustain) ReleaseSustained(ch);
                    break;

                case MidiController.RpnMsb: ch.RpnMsb = value; ch.NrpnSelected = false; break;
                case MidiController.RpnLsb: ch.RpnLsb = value; ch.NrpnSelected = false; break;
                case MidiController.NrpnMsb:
                case MidiController.NrpnLsb: ch.NrpnSelected = true; break;

                case MidiController.DataEntryMsb: ApplyRpn(ch, value, null); break;
                case MidiController.DataEntryLsb: ApplyRpn(ch, null, value); break;
                case MidiController.DataIncrement: StepRpn(ch, +1); break;
                case MidiController.DataDecrement: StepRpn(ch, -1); break;

                case MidiController.AllSoundOff:
                    Array.Clear(ch.Sustained, 0, 128);
                    OnAllSoundOff(ch.Index);
                    return;

                case MidiController.ResetAllControllers:
                    if (wasSustain) ReleaseSustained(ch);
                    ch.ResetControllers();
                    OnPitchChanged(ch.Index);
                    break;

                case MidiController.AllNotesOff:
                case MidiController.OmniOff:
                case MidiController.OmniOn:
                case MidiController.MonoOn:
                case MidiController.PolyOn:
                    Array.Clear(ch.Sustained, 0, 128);
                    for (var n = 0; n < 128; n++)
                    {
                        if (!ch.Held[n]) continue;
                        ch.Held[n] = false;
                        OnNoteOff(ch.Index, n, 0);
                    }
                    OnAllNotesOff(ch.Index);
                    if (cc == MidiController.MonoOn) OnModeChange(ch.Index, true);
                    else if (cc == MidiController.PolyOn) OnModeChange(ch.Index, false);
                    return;
            }

            OnControlChange(ch.Index, cc, value);
        }

        private void ReleaseSustained(MidiChannelState ch)
        {
            for (var n = 0; n < 128; n++)
            {
                if (!ch.Sustained[n]) continue;
                ch.Sustained[n] = false;
                if (!ch.Held[n]) OnNoteOff(ch.Index, n, 0);
            }
        }

        private void ApplyRpn(MidiChannelState ch, int? msb, int? lsb)
        {
            if (ch.NrpnSelected)
            {
                OnNrpn(ch.Index, ch.Controllers[MidiController.NrpnMsb], ch.Controllers[MidiController.NrpnLsb],
                    ch.Controllers[MidiController.DataEntryMsb], ch.Controllers[MidiController.DataEntryLsb]);
                return;
            }
            if (ch.RpnMsb != 0) return;
            switch (ch.RpnLsb)
            {
                case 0: // pitch bend sensitivity: MSB semitones, LSB cents
                    if (msb.HasValue) ch.PitchBendRange = msb.Value + (ch.PitchBendRange - (int)ch.PitchBendRange);
                    if (lsb.HasValue) ch.PitchBendRange = (int)ch.PitchBendRange + lsb.Value / 100f;
                    break;
                case 1: // fine tuning, 14-bit centred at 8192 = ±100 cents
                {
                    var v = (ch.Controllers[MidiController.DataEntryMsb] << 7) | ch.Controllers[MidiController.DataEntryLsb];
                    ch.FineTuneCents = (v - 8192) / 8192f * 100f;
                    break;
                }
                case 2: // coarse tuning, MSB centred at 64
                    if (msb.HasValue) ch.CoarseTuneSemitones = msb.Value - 64;
                    break;
                default:
                    return;
            }
            OnPitchChanged(ch.Index);
        }

        private void StepRpn(MidiChannelState ch, int delta)
        {
            if (ch.NrpnSelected || ch.RpnMsb != 0) return;
            switch (ch.RpnLsb)
            {
                case 0: ch.PitchBendRange = Math.Max(0, Math.Min(24, ch.PitchBendRange + delta)); break;
                case 2: ch.CoarseTuneSemitones = Math.Max(-64, Math.Min(63, ch.CoarseTuneSemitones + delta)); break;
                default: return;
            }
            OnPitchChanged(ch.Index);
        }

        // ---- Subclass API ---------------------------------------------------------------------

        /// <summary>Called once from <see cref="Initialize"/>; allocate voices and tables here.</summary>
        protected abstract void OnInitialize(int sampleRate);

        /// <summary>Silence everything immediately and restore power-on patch state. Channels are already reset.</summary>
        protected abstract void OnReset();

        /// <summary>Start a note. Velocity is 1–127. Read channel state from <see cref="Channels"/>.</summary>
        protected abstract void OnNoteOn(int channel, int note, int velocity);

        /// <summary>Release a note (enter its release phase). Sustain has already been accounted for.</summary>
        protected abstract void OnNoteOff(int channel, int note, int velocity);

        /// <summary>Render all voices into the (already cleared) buffers. Mix additively.</summary>
        protected abstract void RenderVoices(Span<float> left, Span<float> right);

        /// <summary>A controller changed; <see cref="MidiChannelState.Controllers"/> already holds the new value.</summary>
        protected virtual void OnControlChange(int channel, int controller, int value) { }

        protected virtual void OnProgramChange(int channel, int program) { }

        /// <summary>Pitch bend or tuning changed on a channel; retune its sounding voices.</summary>
        protected virtual void OnPitchChanged(int channel) { }

        protected virtual void OnChannelPressure(int channel, int pressure) { }
        protected virtual void OnPolyPressure(int channel, int note, int pressure) { }
        protected virtual void OnNrpn(int channel, int paramMsb, int paramLsb, int valueMsb, int valueLsb) { }

        /// <summary>Every SysEx message, after <see cref="HandleUniversalSysEx"/> has handled the universal ones.</summary>
        protected virtual void OnSysEx(ReadOnlySpan<byte> data) { }

        /// <summary>CC 120: cut every voice on the channel immediately (no release).</summary>
        protected abstract void OnAllSoundOff(int channel);

        /// <summary>CC 123: Note Offs have already been sent for held notes; release anything else still gated.</summary>
        protected virtual void OnAllNotesOff(int channel) { }

        /// <summary>
        /// CC 126 (Mono On, <paramref name="mono"/> = true) or CC 127 (Poly On, false) arrived on a channel. Called
        /// after the implied all-notes-off (held notes released, then <see cref="OnAllNotesOff"/>). The default
        /// does nothing; synths with a mono mode override it.
        /// </summary>
        protected virtual void OnModeChange(int channel, bool mono) { }

        // ---- Helpers --------------------------------------------------------------------------

        /// <summary>Effective pitch of a note on a channel in (fractional) semitones, including bend and tuning.</summary>
        protected float EffectivePitch(int channel, float note) =>
            note + Channels[channel].PitchOffsetSemitones + MasterTuneSemitones;
    }
}
