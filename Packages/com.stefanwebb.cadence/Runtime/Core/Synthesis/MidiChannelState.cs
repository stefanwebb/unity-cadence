// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Synthesis
{
    /// <summary>
    /// The standard per-channel MIDI state every synthesizer needs: program, bank, controllers,
    /// pitch bend and the RPN parameters (bend range, fine and coarse tuning). Maintained by
    /// <see cref="SynthesizerBase"/>; synths read it when starting and updating voices.
    /// </summary>
    public sealed class MidiChannelState
    {
        public readonly int Index;

        /// <summary>Raw value of every controller 0–127 as last received.</summary>
        public readonly byte[] Controllers = new byte[128];

        public int Program;
        public int BankMsb;
        public int BankLsb;

        /// <summary>14-bit pitch wheel position, 8192 = centre.</summary>
        public int PitchBend = 8192;

        /// <summary>Pitch bend range in semitones (RPN 0). Default 2.</summary>
        public float PitchBendRange = 2f;

        /// <summary>Channel fine tuning in cents (RPN 1), −100..+100.</summary>
        public float FineTuneCents;

        /// <summary>Channel coarse tuning in semitones (RPN 2), −64..+63.</summary>
        public int CoarseTuneSemitones;

        public int ChannelPressure;

        /// <summary>True if this channel plays percussion (GM channel 10, index 9, by default).</summary>
        public bool IsPercussion;

        /// <summary>Notes that received Note Off while the sustain pedal was down, still sounding.</summary>
        internal readonly bool[] Sustained = new bool[128];

        /// <summary>Notes currently held down on the keyboard.</summary>
        internal readonly bool[] Held = new bool[128];

        internal int RpnMsb = 127, RpnLsb = 127;
        internal bool NrpnSelected;

        public MidiChannelState(int index)
        {
            Index = index;
            Reset();
        }

        public int Volume => Controllers[MidiController.Volume];
        public int Expression => Controllers[MidiController.Expression];
        public int Pan => Controllers[MidiController.Pan];
        public int ModWheel => Controllers[MidiController.ModulationWheel];
        public int ReverbSend => Controllers[MidiController.ReverbSend];
        public int ChorusSend => Controllers[MidiController.ChorusSend];
        public int Brightness => Controllers[MidiController.Brightness];
        public bool Sustain => Controllers[MidiController.Sustain] >= 64;

        /// <summary>Total pitch offset in semitones from bend, fine and coarse tuning.</summary>
        public float PitchOffsetSemitones =>
            (PitchBend - 8192) / 8192f * PitchBendRange + FineTuneCents / 100f + CoarseTuneSemitones;

        /// <summary>
        /// Combined volume × expression gain using the GM-recommended 40·log10 curve
        /// (i.e. (v/127)² × (e/127)²). 0..1.
        /// </summary>
        public float Gain
        {
            get
            {
                var v = Volume / 127f;
                var e = Expression / 127f;
                return v * v * e * e;
            }
        }

        /// <summary>Equal-power pan gains for this channel's pan position, optionally offset by a voice pan (-1..1).</summary>
        public void GetPanGains(float voicePan, out float left, out float right)
        {
            var p = (Pan - 64) / 63f + voicePan;
            if (p < -1f) p = -1f; else if (p > 1f) p = 1f;
            var angle = (p + 1f) * 0.25f * (float)Math.PI;
            left = (float)Math.Cos(angle);
            right = (float)Math.Sin(angle);
        }

        /// <summary>Power-on defaults (does not change <see cref="IsPercussion"/>).</summary>
        public void Reset()
        {
            Array.Clear(Controllers, 0, Controllers.Length);
            Array.Clear(Sustained, 0, Sustained.Length);
            Array.Clear(Held, 0, Held.Length);
            Program = 0;
            BankMsb = 0;
            BankLsb = 0;
            FineTuneCents = 0;
            CoarseTuneSemitones = 0;
            PitchBendRange = 2f;
            ResetControllers();
        }

        /// <summary>The GM "Reset All Controllers" (CC 121) subset.</summary>
        public void ResetControllers()
        {
            Controllers[MidiController.Volume] = 100;
            Controllers[MidiController.Expression] = 127;
            Controllers[MidiController.Pan] = 64;
            Controllers[MidiController.ModulationWheel] = 0;
            Controllers[MidiController.Sustain] = 0;
            Controllers[MidiController.Sostenuto] = 0;
            Controllers[MidiController.SoftPedal] = 0;
            Controllers[MidiController.ReverbSend] = 40;
            Controllers[MidiController.ChorusSend] = 0;
            Controllers[MidiController.Brightness] = 64;
            Controllers[MidiController.Resonance] = 64;
            Controllers[MidiController.AttackTime] = 64;
            Controllers[MidiController.ReleaseTime] = 64;
            PitchBend = 8192;
            ChannelPressure = 0;
            RpnMsb = 127;
            RpnLsb = 127;
            NrpnSelected = false;
        }
    }
}
