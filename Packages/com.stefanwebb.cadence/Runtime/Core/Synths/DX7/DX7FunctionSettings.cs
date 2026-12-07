// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>Destinations a DX7 performance controller can be assigned to (combinable flags).</summary>
    [Flags]
    public enum DX7ControllerAssign
    {
        /// <summary>Not assigned.</summary>
        None = 0,
        /// <summary>Scales LFO pitch modulation (vibrato).</summary>
        Pitch = 1,
        /// <summary>Scales LFO amplitude modulation (tremolo) on operators with AMS &gt; 0.</summary>
        Amplitude = 2,
        /// <summary>Attenuates operators with AMS &gt; 0 directly (EG bias).</summary>
        EgBias = 4,
    }

    /// <summary>
    /// The DX7 "function" parameters that are not part of a voice: controller routing, mono mode
    /// and portamento. One instance per MIDI channel in <see cref="DX7Synthesizer"/>.
    /// Defaults: mod wheel → pitch (range 99), aftertouch → pitch (range 50), poly, no portamento.
    /// </summary>
    public sealed class DX7FunctionSettings
    {
        /// <summary>Mono mode: one voice, legato notes glide/retune without restarting envelopes.</summary>
        public bool Mono;
        /// <summary>Portamento time 0–99 (0 = off). CC 65 / CC 5 override it per channel.</summary>
        public int PortamentoTime;
        /// <summary>Portamento in "fingered" mode: only glide between overlapping (legato) notes.</summary>
        public bool PortamentoFingered;
        /// <summary>Mod wheel (CC 1) range 0–99.</summary>
        public int ModWheelRange = 99;
        /// <summary>Mod wheel destinations.</summary>
        public DX7ControllerAssign ModWheelAssign = DX7ControllerAssign.Pitch;
        /// <summary>Foot controller (CC 4) range 0–99.</summary>
        public int FootRange;
        /// <summary>Foot controller destinations.</summary>
        public DX7ControllerAssign FootAssign = DX7ControllerAssign.None;
        /// <summary>Breath controller (CC 2) range 0–99.</summary>
        public int BreathRange;
        /// <summary>Breath controller destinations.</summary>
        public DX7ControllerAssign BreathAssign = DX7ControllerAssign.None;
        /// <summary>Channel aftertouch range 0–99.</summary>
        public int AftertouchRange = 50;
        /// <summary>Aftertouch destinations.</summary>
        public DX7ControllerAssign AftertouchAssign = DX7ControllerAssign.Pitch;

        /// <summary>Copies every value from another instance.</summary>
        public void CopyFrom(DX7FunctionSettings o)
        {
            Mono = o.Mono;
            PortamentoTime = o.PortamentoTime;
            PortamentoFingered = o.PortamentoFingered;
            ModWheelRange = o.ModWheelRange;
            ModWheelAssign = o.ModWheelAssign;
            FootRange = o.FootRange;
            FootAssign = o.FootAssign;
            BreathRange = o.BreathRange;
            BreathAssign = o.BreathAssign;
            AftertouchRange = o.AftertouchRange;
            AftertouchAssign = o.AftertouchAssign;
        }

        /// <summary>Restores the defaults.</summary>
        public void Reset() => CopyFrom(Defaults);

        private static readonly DX7FunctionSettings Defaults = new DX7FunctionSettings();

        /// <summary>
        /// Applies a function parameter (64–77, as in group-2 parameter-change SysEx). Pitch-bend
        /// range (65) is not stored here; the synth forwards it to the channel state. Returns false if unknown.
        /// </summary>
        public bool Apply(int parameter, int value)
        {
            switch (parameter)
            {
                case DX7Parameters.FunctionMonoMode: Mono = value != 0; return true;
                case DX7Parameters.FunctionPortamentoMode: PortamentoFingered = value == 0; return true;
                case DX7Parameters.FunctionPortamentoTime: PortamentoTime = Math.Min(99, value); return true;
                case DX7Parameters.FunctionModWheelRange: ModWheelRange = Math.Min(99, value); return true;
                case DX7Parameters.FunctionModWheelAssign: ModWheelAssign = (DX7ControllerAssign)(value & 7); return true;
                case DX7Parameters.FunctionFootRange: FootRange = Math.Min(99, value); return true;
                case DX7Parameters.FunctionFootAssign: FootAssign = (DX7ControllerAssign)(value & 7); return true;
                case DX7Parameters.FunctionBreathRange: BreathRange = Math.Min(99, value); return true;
                case DX7Parameters.FunctionBreathAssign: BreathAssign = (DX7ControllerAssign)(value & 7); return true;
                case DX7Parameters.FunctionAftertouchRange: AftertouchRange = Math.Min(99, value); return true;
                case DX7Parameters.FunctionAftertouchAssign: AftertouchAssign = (DX7ControllerAssign)(value & 7); return true;
                case DX7Parameters.FunctionPitchBendRange:
                case DX7Parameters.FunctionPitchBendStep:
                case DX7Parameters.FunctionPortamentoGliss:
                    return true;
            }
            return false;
        }
    }
}
