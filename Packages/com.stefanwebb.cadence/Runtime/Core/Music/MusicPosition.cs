// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// The musical position of whatever music is playing (MIDI or audio): zero-based bar and beat, the
    /// fraction of the current beat, tempo and meter. Reported by <c>MusicClock</c> and the music players.
    /// </summary>
    public readonly struct MusicPosition : IEquatable<MusicPosition>
    {
        /// <summary>Zero-based bar.</summary>
        public readonly int Bar;

        /// <summary>Zero-based beat within the bar.</summary>
        public readonly int Beat;

        /// <summary>Progress through the current beat, 0 (on the beat) to just below 1.</summary>
        public readonly double BeatFraction;

        /// <summary>Tempo in beats (of the meter's beat unit) per minute, including any tempo scaling.</summary>
        public readonly double Bpm;

        /// <summary>Beats per bar (time-signature numerator).</summary>
        public readonly int BeatsPerBar;

        /// <summary>The meter's beat unit (time-signature denominator, e.g. 4 = quarter notes).</summary>
        public readonly int BeatUnit;

        /// <summary>Beats elapsed since the start of the piece (fractional).</summary>
        public readonly double TotalBeats;

        /// <summary>True if music is playing.</summary>
        public readonly bool IsPlaying;

        /// <summary>Creates a position.</summary>
        public MusicPosition(int bar, int beat, double beatFraction, double bpm, int beatsPerBar, int beatUnit, double totalBeats, bool isPlaying)
        {
            Bar = bar;
            Beat = beat;
            BeatFraction = beatFraction;
            Bpm = bpm;
            BeatsPerBar = Math.Max(1, beatsPerBar);
            BeatUnit = Math.Max(1, beatUnit);
            TotalBeats = totalBeats;
            IsPlaying = isPlaying;
        }

        /// <summary>Seconds per beat (∞ if the tempo is 0).</summary>
        public double SecondsPerBeat => Bpm > 0 ? 60.0 / Bpm : double.PositiveInfinity;

        /// <summary>Seconds until the next beat at the current tempo.</summary>
        public double TimeToNextBeat => (1.0 - BeatFraction) * SecondsPerBeat;

        /// <summary>Seconds until the next bar line at the current tempo.</summary>
        public double TimeToNextBar => (BeatsPerBar - Beat - BeatFraction) * SecondsPerBeat;

        /// <summary>Progress through the bar, 0–1.</summary>
        public double BarFraction => (Beat + BeatFraction) / BeatsPerBar;

        /// <summary>Seconds until a musical boundary (Immediate = 0; decision points and cue ends are not known here and use the next bar).</summary>
        public double TimeTo(MusicTiming timing)
        {
            switch (timing)
            {
                case MusicTiming.Immediate: return 0;
                case MusicTiming.NextBeat: return TimeToNextBeat;
                default: return TimeToNextBar;
            }
        }

        /// <summary>A pulse that is 1 on the beat and decays linearly to 0 over the beat (for lights, UI).</summary>
        public float BeatPulse => IsPlaying ? (float)(1.0 - BeatFraction) : 0f;

        /// <inheritdoc/>
        public bool Equals(MusicPosition o) => Bar == o.Bar && Beat == o.Beat && BeatFraction.Equals(o.BeatFraction) && Bpm.Equals(o.Bpm) && IsPlaying == o.IsPlaying;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is MusicPosition p && Equals(p);

        /// <inheritdoc/>
        public override int GetHashCode() => (Bar * 397 ^ Beat) * 397 ^ BeatFraction.GetHashCode();

        /// <inheritdoc/>
        public override string ToString() => $"{Bar + 1}:{Beat + 1} (+{BeatFraction:0.00}) @ {Bpm:0.#} BPM {BeatsPerBar}/{BeatUnit}";
    }

    /// <summary>Engine-free helpers converting between ticks, beats and <see cref="MusicPosition"/>s and mapping positions between songs.</summary>
    public static class MusicPositionMath
    {
        /// <summary>
        /// The musical position at a fractional tick of a song. <paramref name="tempoScale"/> scales the
        /// reported BPM. Beats are the meter's beats (eighths in 6/8).
        /// </summary>
        public static MusicPosition FromTicks(TempoMap map, double tick, double tempoScale = 1.0, bool isPlaying = true)
        {
            if (map == null) return default;
            if (tick < 0) tick = 0;
            var whole = (long)Math.Floor(tick);
            var p = map.TicksToMusicalPosition(whole);
            var ts = map.TimeSignatureAt(whole);
            var beatTicks = (double)ts.TicksPerBeat(map.TicksPerQuarterNote);
            var frac = (p.Tick + (tick - whole)) / beatTicks;
            if (frac >= 1.0) frac = 0.999999;
            var quarterBpm = map.BpmAt(whole) * tempoScale;
            var bpm = quarterBpm * ts.Denominator / 4.0;
            var barStartTick = map.BarToTicks(p.Bar);
            var totalBeats = TotalBeatsAt(map, barStartTick) + p.Beat + frac;
            return new MusicPosition(p.Bar, p.Beat, frac, bpm, ts.Numerator, ts.Denominator, totalBeats, isPlaying);
        }

        /// <summary>Meter beats from the start of the song to <paramref name="tick"/> (respecting meter changes).</summary>
        public static double TotalBeatsAt(TempoMap map, long tick)
        {
            double beats = 0;
            var n = map.TimeSignatureCount;
            for (var i = 0; i < n; i++)
            {
                var start = map.GetTimeSignatureTick(i);
                if (start >= tick) break;
                var end = i + 1 < n ? Math.Min(map.GetTimeSignatureTick(i + 1), tick) : tick;
                beats += (double)(end - start) / map.GetTimeSignature(i).TicksPerBeat(map.TicksPerQuarterNote);
            }
            return beats;
        }

        /// <summary>
        /// Maps a position in <paramref name="source"/> to <paramref name="target"/>:
        /// <see cref="PositionMapping.Start"/> returns <paramref name="entryTick"/>;
        /// <see cref="PositionMapping.KeepPosition"/> keeps the quarter-note position;
        /// <see cref="PositionMapping.SameBar"/> keeps the bar number and the offset within the bar.
        /// The result is wrapped into the target's loop region (if <paramref name="targetLoops"/>) or its length.
        /// </summary>
        public static long MapTick(MidiSequence source, long sourceTick, MidiSequence target, PositionMapping mapping, long entryTick, bool targetLoops)
        {
            if (target == null) return 0;
            if (mapping == PositionMapping.Start || source == null) return Math.Max(0, entryTick);
            long t;
            if (mapping == PositionMapping.KeepPosition)
            {
                t = (long)Math.Round((double)sourceTick * target.TicksPerQuarterNote / source.TicksPerQuarterNote);
            }
            else
            {
                var sp = source.TempoMap.TicksToMusicalPosition(sourceTick);
                var bars = Math.Max(1, target.BarCount);
                var bar = sp.Bar;
                var barTick = target.TempoMap.BarToTicks(bar);
                var offsetQuarters = (double)(sourceTick - source.TempoMap.BarToTicks(sp.Bar)) / source.TicksPerQuarterNote;
                t = barTick + (long)Math.Round(offsetQuarters * target.TicksPerQuarterNote);
                if (bar >= bars) t = target.TempoMap.BarToTicks(bar % bars) + (long)Math.Round(offsetQuarters * target.TicksPerQuarterNote);
            }
            return Wrap(target, t, targetLoops);
        }

        /// <summary>Wraps a tick into the loop region (loop markers, else the whole song) or clamps to the length.</summary>
        public static long Wrap(MidiSequence target, long t, bool loops)
        {
            var length = Math.Max(1, target.LengthTicks);
            if (t < 0) t = 0;
            if (loops)
            {
                var ls = target.LoopStartTick >= 0 ? target.LoopStartTick : 0;
                var le = target.LoopEndTick > ls ? target.LoopEndTick : length;
                if (t >= le && le > ls) t = ls + (t - ls) % (le - ls);
                return t;
            }
            return t >= length ? t % length : t;
        }
    }
}
