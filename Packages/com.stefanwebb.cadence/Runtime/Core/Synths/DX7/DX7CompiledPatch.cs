// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// A <see cref="DX7Patch"/> converted into engine units (dB, Hz, seconds). Preallocated and
    /// reused: <see cref="Compile"/> and <see cref="CopyFrom"/> never allocate, so they are safe on
    /// the audio thread.
    /// </summary>
    internal sealed class DX7CompiledPatch
    {
        public int Algorithm;
        public readonly int[] ModMask = new int[6];
        public int CarrierMask;
        public int FeedbackTarget, FeedbackSource;
        public float FeedbackScale;
        public float CarrierGain;
        public int OperatorEnable = 63; // bit 5 = OP1 … bit 0 = OP6 (DX7 parameter 155 order)
        public bool OscSync;

        // Per operator (index 0 = OP1)
        public readonly float[] EgTargetDb = new float[24];   // [op*4 + stage]
        public readonly float[] EgQ = new float[24];          // [op*4 + stage]
        public readonly float[] OutputDb = new float[6];
        public readonly int[] RateScaling = new int[6];
        public readonly float[] AmsScale = new float[6];
        public readonly int[] Kvs = new int[6];
        public readonly bool[] Fixed = new bool[6];
        public readonly double[] FreqFactor = new double[6]; // ratio × detune, or fixed Hz × detune
        public readonly int[] BreakPoint = new int[6];
        public readonly int[] LeftDepth = new int[6], RightDepth = new int[6];
        public readonly int[] LeftCurve = new int[6], RightCurve = new int[6];

        // Pitch EG
        public readonly float[] PitchLevel = new float[4];
        public readonly float[] PitchSpeed = new float[4];
        public bool PitchEgActive;

        // LFO
        public float LfoHz;
        public float LfoDelay;
        public float LfoPmd, LfoAmd;
        public bool LfoSync;
        public int LfoWave;
        public float PmsSemitones;
        public int Transpose;

        private readonly DX7Operator _scratchOp = new DX7Operator();

        public void Compile(DX7Patch p)
        {
            Algorithm = p.Algorithm & 31;
            for (var i = 0; i < 6; i++) ModMask[i] = DX7Algorithms.ModulatorMask(Algorithm, i);
            CarrierMask = DX7Algorithms.CarrierMask(Algorithm);
            FeedbackTarget = DX7Algorithms.FeedbackTarget(Algorithm);
            FeedbackSource = DX7Algorithms.FeedbackSource(Algorithm);
            FeedbackScale = DX7Tables.FeedbackScale(p.Feedback);
            // Scale by 1/sqrt(carriers): constant loudness for uncorrelated carriers, and the peak of
            // six carriers in phase stays below full scale.
            CarrierGain = 1f / (float)Math.Sqrt(DX7Algorithms.CarrierCount(Algorithm));
            OscSync = p.OscillatorSync;

            for (var o = 0; o < 6; o++)
            {
                var op = p.Operators[o];
                for (var s = 0; s < 4; s++)
                {
                    EgTargetDb[o * 4 + s] = DX7Tables.LevelToAttenuationDb(op.Levels[s]);
                    EgQ[o * 4 + s] = (float)DX7Tables.RateToQ(op.Rates[s]);
                }
                OutputDb[o] = DX7Tables.LevelToAttenuationDb(op.OutputLevel);
                RateScaling[o] = op.RateScaling;
                AmsScale[o] = DX7Tables.AmpModSensitivityScale[op.AmpModSensitivity & 3];
                Kvs[o] = op.VelocitySensitivity;
                Fixed[o] = op.FixedFrequency;
                FreqFactor[o] = (op.FixedFrequency ? op.FixedHz : op.Ratio) * DX7Tables.DetuneRatio(op.Detune);
                BreakPoint[o] = op.BreakPoint;
                LeftDepth[o] = op.LeftDepth;
                RightDepth[o] = op.RightDepth;
                LeftCurve[o] = (int)op.LeftCurve;
                RightCurve[o] = (int)op.RightCurve;
            }

            PitchEgActive = false;
            for (var s = 0; s < 4; s++)
            {
                PitchLevel[s] = p.PitchLevels[s];
                PitchSpeed[s] = DX7Tables.PitchEgLevelsPerSecond(p.PitchRates[s]);
                if (p.PitchLevels[s] != 50) PitchEgActive = true;
            }

            LfoHz = DX7Tables.LfoSpeedHz(p.LfoSpeed);
            LfoDelay = DX7Tables.LfoDelaySeconds(p.LfoDelay);
            LfoPmd = p.LfoPitchModDepth / 99f;
            LfoAmd = p.LfoAmpModDepth / 99f;
            LfoSync = p.LfoSync;
            LfoWave = (int)p.LfoWave;
            PmsSemitones = DX7Tables.PitchModSensitivitySemitones[p.PitchModSensitivity & 7];
            Transpose = p.Transpose - 24;
        }

        /// <summary>Static per-note attenuation of one operator: output level + keyboard scaling + velocity.</summary>
        public float NoteAttenuationDb(int op, int note, int velocity)
        {
            _scratchOp.BreakPoint = BreakPoint[op];
            _scratchOp.LeftDepth = LeftDepth[op];
            _scratchOp.RightDepth = RightDepth[op];
            _scratchOp.LeftCurve = (DX7ScalingCurve)LeftCurve[op];
            _scratchOp.RightCurve = (DX7ScalingCurve)RightCurve[op];
            var db = OutputDb[op] + DX7Tables.KeyboardScalingDb(_scratchOp, note) + DX7Tables.VelocityDb(velocity, Kvs[op]);
            return db < 0f ? 0f : db;
        }

        public void CopyFrom(DX7CompiledPatch o)
        {
            Algorithm = o.Algorithm;
            Array.Copy(o.ModMask, ModMask, 6);
            CarrierMask = o.CarrierMask;
            FeedbackTarget = o.FeedbackTarget;
            FeedbackSource = o.FeedbackSource;
            FeedbackScale = o.FeedbackScale;
            CarrierGain = o.CarrierGain;
            OperatorEnable = o.OperatorEnable;
            OscSync = o.OscSync;
            Array.Copy(o.EgTargetDb, EgTargetDb, 24);
            Array.Copy(o.EgQ, EgQ, 24);
            Array.Copy(o.OutputDb, OutputDb, 6);
            Array.Copy(o.RateScaling, RateScaling, 6);
            Array.Copy(o.AmsScale, AmsScale, 6);
            Array.Copy(o.Kvs, Kvs, 6);
            Array.Copy(o.Fixed, Fixed, 6);
            Array.Copy(o.FreqFactor, FreqFactor, 6);
            Array.Copy(o.BreakPoint, BreakPoint, 6);
            Array.Copy(o.LeftDepth, LeftDepth, 6);
            Array.Copy(o.RightDepth, RightDepth, 6);
            Array.Copy(o.LeftCurve, LeftCurve, 6);
            Array.Copy(o.RightCurve, RightCurve, 6);
            Array.Copy(o.PitchLevel, PitchLevel, 4);
            Array.Copy(o.PitchSpeed, PitchSpeed, 4);
            PitchEgActive = o.PitchEgActive;
            LfoHz = o.LfoHz;
            LfoDelay = o.LfoDelay;
            LfoPmd = o.LfoPmd;
            LfoAmd = o.LfoAmd;
            LfoSync = o.LfoSync;
            LfoWave = o.LfoWave;
            PmsSemitones = o.PmsSemitones;
            Transpose = o.Transpose;
        }
    }
}
