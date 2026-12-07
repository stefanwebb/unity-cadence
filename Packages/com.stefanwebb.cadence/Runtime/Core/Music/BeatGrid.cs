// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// A constant-tempo beat grid anchored at a time (e.g. the DSP time of a segment's first downbeat):
    /// converts between seconds and bars/beats and finds the next beat or bar boundary. Engine-free and
    /// allocation-free; times are in seconds on any clock (Unity's <c>AudioSettings.dspTime</c> for stems).
    /// </summary>
    public readonly struct BeatGrid
    {
        /// <summary>Tolerance in seconds below which a time counts as "on" a boundary.</summary>
        public const double Epsilon = 1e-7;

        /// <summary>Beats (of <see cref="BeatUnit"/>) per minute.</summary>
        public readonly double Bpm;

        /// <summary>Beats per bar.</summary>
        public readonly int BeatsPerBar;

        /// <summary>The beat's note value (4 = quarter note).</summary>
        public readonly int BeatUnit;

        /// <summary>Time of bar 0, beat 0.</summary>
        public readonly double StartTime;

        /// <summary>Creates a grid.</summary>
        public BeatGrid(double bpm, int beatsPerBar, double startTime, int beatUnit = 4)
        {
            Bpm = bpm > 0 ? bpm : 120;
            BeatsPerBar = Math.Max(1, beatsPerBar);
            BeatUnit = Math.Max(1, beatUnit);
            StartTime = startTime;
        }

        /// <summary>Seconds per beat.</summary>
        public double SecondsPerBeat => 60.0 / Bpm;

        /// <summary>Seconds per bar.</summary>
        public double SecondsPerBar => SecondsPerBeat * BeatsPerBar;

        /// <summary>Beats since <see cref="StartTime"/> at <paramref name="time"/> (fractional; negative before the start).</summary>
        public double BeatsAt(double time) => (time - StartTime) / SecondsPerBeat;

        /// <summary>The time of beat number <paramref name="beat"/> (counted from the start, fractional allowed).</summary>
        public double TimeOfBeat(double beat) => StartTime + beat * SecondsPerBeat;

        /// <summary>The time of zero-based bar <paramref name="bar"/>.</summary>
        public double TimeOfBar(double bar) => StartTime + bar * SecondsPerBar;

        /// <summary>The first beat at or after <paramref name="time"/> (or strictly after if <paramref name="strict"/>).</summary>
        public double NextBeat(double time, bool strict = false) => NextMultiple(time, SecondsPerBeat, strict);

        /// <summary>The first bar line at or after <paramref name="time"/> (or strictly after).</summary>
        public double NextBar(double time, bool strict = false) => NextMultiple(time, SecondsPerBar, strict);

        /// <summary>The first multiple of <paramref name="bars"/> bars (phrase boundary) at or after <paramref name="time"/>.</summary>
        public double NextBars(double time, int bars, bool strict = false) => NextMultiple(time, SecondsPerBar * Math.Max(1, bars), strict);

        /// <summary>The next boundary for a timing (decision points and cue ends are treated as bars here).</summary>
        public double Next(double time, MusicTiming timing)
        {
            switch (timing)
            {
                case MusicTiming.Immediate: return time;
                case MusicTiming.NextBeat: return NextBeat(time);
                default: return NextBar(time);
            }
        }

        /// <summary>The musical position at <paramref name="time"/>.</summary>
        public MusicPosition PositionAt(double time, bool isPlaying = true, double beatOffset = 0)
        {
            var beats = Math.Max(0, BeatsAt(time));
            var whole = Math.Floor(beats + 1e-9);
            var frac = Math.Max(0, beats - whole);
            var bar = (int)Math.Floor(whole / BeatsPerBar);
            var beat = (int)(whole - (double)bar * BeatsPerBar);
            return new MusicPosition(bar, beat, frac, Bpm, BeatsPerBar, BeatUnit, beats + beatOffset, isPlaying);
        }

        private double NextMultiple(double time, double period, bool strict)
        {
            var n = (time - StartTime) / period;
            var k = Math.Ceiling(n - Epsilon / period);
            if (k < 0) k = 0;
            var t = StartTime + k * period;
            if (strict && t <= time + Epsilon) t += period;
            return t;
        }

        /// <inheritdoc/>
        public override string ToString() => $"{Bpm:0.##} BPM {BeatsPerBar}/{BeatUnit} from {StartTime:0.###}";
    }
}
