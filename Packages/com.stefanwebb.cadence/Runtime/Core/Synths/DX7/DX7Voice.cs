// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>State of one sounding note: six operators, their envelopes, pitch EG and output ramps.</summary>
    internal sealed class DX7Voice
    {
        public bool Active;
        public int Channel;
        public int Note;          // key that started the voice (for Note Off matching)
        public int PitchNote;     // key that sets the pitch (differs for mapped drums / mono legato)
        public int Velocity;
        public bool Released;
        public bool IgnoreNoteOff; // GM drums: play the envelope through
        public long StartOrder;
        public int Serial;         // channel patch serial the voice was started with

        public readonly DX7CompiledPatch Patch = new DX7CompiledPatch();

        // Operators (index 0 = OP1)
        public readonly uint[] Phase = new uint[6];
        public readonly float[] EgDb = new float[6];
        public readonly int[] Stage = new int[6];
        public readonly bool[] Holding = new bool[6];
        public readonly float[] Gain = new float[6];
        public readonly float[] NoteDb = new float[6];
        public readonly float[] RateScaleQ = new float[6];
        public readonly float[] EgSpeed = new float[24]; // dB per second, [op*4 + stage], includes rate scaling
        public double LastPitchSemis = double.NaN, LastKeyHz;
        public float Fb1, Fb2;
        public bool StaticDirty;

        // Pitch
        public float PegLevel;
        public int PegStage;
        public bool PegHolding;
        public float Pitch, TargetPitch, PortaCoef;
        public float LfoTime;

        // Output
        public float GainL, GainR;
        public float Fade = 1f;
        public bool FadingOut;

        // A note waiting for the steal fade-out to finish
        public bool HasPending;
        public int PendingChannel, PendingNote, PendingPitchNote, PendingVelocity, PendingSerial;
        public bool PendingIgnoreNoteOff, PendingReleased;
        public float PendingStartPitch, PendingPortaCoef;
        public readonly DX7CompiledPatch PendingPatch = new DX7CompiledPatch();
    }
}
