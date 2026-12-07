// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.LA
{
    /// <summary>
    /// A multi-segment LA envelope running at control rate: a start level, up to four timed segments,
    /// an optional sustain hold, and a timed release to a final level. Used for the TVA, TVF and
    /// pitch (TVP) envelopes. Levels are in parameter units (0–100, or −50..+50 for pitch).
    /// </summary>
    internal sealed class LAEnvelope
    {
        private const int PhaseRelease = 8;
        private const int PhaseDone = 9;

        private readonly float[] _target = new float[4];
        private readonly int[] _ticks = new int[4];
        private int _segments;
        private bool _hold;
        private float _releaseTarget;
        private int _releaseTicks = 1;
        private float _step;
        private int _remain;

        /// <summary>Current level.</summary>
        public float Level;

        /// <summary>Current phase: 0..segments-1 = segment, segments = sustain, 8 = release, 9 = done.</summary>
        public int Phase;

        /// <summary>True when the release has finished.</summary>
        public bool Done => Phase == PhaseDone;

        /// <summary>True while holding at the sustain level.</summary>
        public bool Sustaining => Phase == _segments && _hold;

        /// <summary>True once released.</summary>
        public bool Released => Phase >= PhaseRelease;

        /// <summary>Defines segment <paramref name="i"/>: move to <paramref name="target"/> over <paramref name="ticks"/> control ticks.</summary>
        public void SetSegment(int i, float target, int ticks)
        {
            _target[i] = target;
            _ticks[i] = Math.Max(1, ticks);
        }

        /// <summary>Defines the release: move to <paramref name="target"/> over <paramref name="ticks"/> control ticks.</summary>
        public void SetRelease(float target, int ticks)
        {
            _releaseTarget = target;
            _releaseTicks = Math.Max(1, ticks);
        }

        /// <summary>Starts from <paramref name="start"/> with <paramref name="segments"/> segments; if <paramref name="hold"/> it waits at the last level until <see cref="Release"/>.</summary>
        public void Begin(float start, int segments, bool hold)
        {
            Level = start;
            _segments = segments;
            _hold = hold;
            Enter(0);
        }

        private void Enter(int phase)
        {
            if (phase < _segments)
            {
                Phase = phase;
                _remain = _ticks[phase];
                _step = (_target[phase] - Level) / _remain;
            }
            else if (_hold)
            {
                Phase = _segments;
                _remain = 0;
                _step = 0;
            }
            else Release();
        }

        /// <summary>Enters the release phase from the current level.</summary>
        public void Release()
        {
            if (Phase >= PhaseRelease) return;
            Phase = PhaseRelease;
            _remain = _releaseTicks;
            _step = (_releaseTarget - Level) / _remain;
        }

        /// <summary>Advances one control tick and returns the new level.</summary>
        public float Tick()
        {
            if (_remain > 0)
            {
                Level += _step;
                if (--_remain == 0)
                {
                    if (Phase < _segments) { Level = _target[Phase]; Enter(Phase + 1); }
                    else if (Phase == PhaseRelease) { Level = _releaseTarget; Phase = PhaseDone; }
                }
            }
            return Level;
        }
    }
}
