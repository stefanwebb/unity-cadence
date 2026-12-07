// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>A time signature such as 4/4 or 6/8.</summary>
    [Serializable]
    public readonly struct TimeSignature : IEquatable<TimeSignature>
    {
        /// <summary>Beats per bar (the top number).</summary>
        public readonly int Numerator;

        /// <summary>The note value of one beat (the bottom number): 4 = quarter, 8 = eighth.</summary>
        public readonly int Denominator;

        /// <summary>Creates a time signature. The denominator should be a power of two.</summary>
        public TimeSignature(int numerator, int denominator)
        {
            Numerator = Math.Max(1, numerator);
            Denominator = Math.Max(1, denominator);
        }

        /// <summary>4/4.</summary>
        public static TimeSignature CommonTime => new TimeSignature(4, 4);

        /// <summary>Length of one beat in quarter notes (e.g. 0.5 in 6/8).</summary>
        public double BeatLengthInQuarters => 4.0 / Denominator;

        /// <summary>Length of one bar in quarter notes (e.g. 3 in 6/8).</summary>
        public double BarLengthInQuarters => Numerator * 4.0 / Denominator;

        /// <summary>Ticks per beat at a division.</summary>
        public long TicksPerBeat(int ticksPerQuarter) => Math.Max(1, (long)Math.Round(ticksPerQuarter * 4.0 / Denominator));

        /// <summary>Ticks per bar at a division.</summary>
        public long TicksPerBar(int ticksPerQuarter) => TicksPerBeat(ticksPerQuarter) * Numerator;

        /// <inheritdoc/>
        public bool Equals(TimeSignature other) => Numerator == other.Numerator && Denominator == other.Denominator;
        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is TimeSignature t && Equals(t);
        /// <inheritdoc/>
        public override int GetHashCode() => Numerator * 397 ^ Denominator;
        /// <inheritdoc/>
        public override string ToString() => $"{Numerator}/{Denominator}";
    }

    /// <summary>
    /// A position in bars, beats and ticks. All fields are <b>zero-based</b> (the first beat of the song
    /// is bar 0, beat 0, tick 0), which keeps arithmetic simple; <see cref="ToString"/> shows the
    /// one-based form musicians expect ("1.1.000").
    /// </summary>
    [Serializable]
    public readonly struct MusicalPosition : IEquatable<MusicalPosition>
    {
        /// <summary>Zero-based bar index.</summary>
        public readonly int Bar;

        /// <summary>Zero-based beat within the bar (beats as defined by the time signature denominator).</summary>
        public readonly int Beat;

        /// <summary>Ticks after the start of the beat.</summary>
        public readonly int Tick;

        /// <summary>Creates a position.</summary>
        public MusicalPosition(int bar, int beat, int tick)
        {
            Bar = bar;
            Beat = beat;
            Tick = tick;
        }

        /// <summary>True if the position is exactly on a beat.</summary>
        public bool IsOnBeat => Tick == 0;

        /// <summary>True if the position is exactly on a bar line.</summary>
        public bool IsOnBar => Tick == 0 && Beat == 0;

        /// <inheritdoc/>
        public bool Equals(MusicalPosition o) => Bar == o.Bar && Beat == o.Beat && Tick == o.Tick;
        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is MusicalPosition p && Equals(p);
        /// <inheritdoc/>
        public override int GetHashCode() => (Bar * 397 ^ Beat) * 397 ^ Tick;

        /// <summary>One-based "bar.beat.tick", e.g. "5.3.120".</summary>
        public override string ToString() => $"{Bar + 1}.{Beat + 1}.{Tick:000}";
    }

    /// <summary>
    /// Converts between ticks, seconds, sample frames and musical positions for a song with tempo and
    /// time-signature changes. Immutable once built, so it is safe to read from any thread.
    /// <para>
    /// Built from the Set Tempo and Time Signature meta events of a merged event list (see
    /// <see cref="MidiFile.CreateTempoMap"/> or <see cref="MidiSequence.TempoMap"/>). Without tempo
    /// events the MIDI default of 120 BPM applies; without time signatures, 4/4.
    /// </para>
    /// </summary>
    public sealed class TempoMap
    {
        /// <summary>The MIDI default tempo: 500000 µs per quarter note (120 BPM).</summary>
        public const int DefaultMicrosecondsPerQuarter = 500000;

        private readonly long[] _tempoTicks;
        private readonly int[] _tempoMicros;
        private readonly double[] _tempoSeconds;

        private readonly long[] _meterTicks;
        private readonly TimeSignature[] _meters;
        private readonly int[] _meterBars;

        /// <summary>Division in ticks per quarter note.</summary>
        public int TicksPerQuarterNote { get; }

        /// <summary>A map with a constant tempo and meter.</summary>
        public TempoMap(int ticksPerQuarterNote, double bpm = 120, TimeSignature? meter = null)
            : this(ticksPerQuarterNote, new[]
            {
                MidiEvent.TempoBpm(0, bpm),
                MidiEvent.TimeSignature(0, (meter ?? TimeSignature.CommonTime).Numerator, (meter ?? TimeSignature.CommonTime).Denominator),
            })
        {
        }

        /// <summary>Builds the map from time-ordered events (other events are ignored).</summary>
        public TempoMap(int ticksPerQuarterNote, IReadOnlyList<MidiEvent> events)
        {
            TicksPerQuarterNote = Math.Max(1, ticksPerQuarterNote);
            var tTicks = new List<long> { 0 };
            var tMicros = new List<int> { DefaultMicrosecondsPerQuarter };
            var mTicks = new List<long> { 0 };
            var meters = new List<TimeSignature> { TimeSignature.CommonTime };

            for (var i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind != MidiEventKind.Meta) continue;
                if (e.MetaType == MetaEventType.Tempo)
                {
                    var us = Math.Max(1, e.TempoMicroseconds);
                    if (tTicks[tTicks.Count - 1] == e.Tick) tMicros[tMicros.Count - 1] = us;
                    else if (tMicros[tMicros.Count - 1] != us) { tTicks.Add(e.Tick); tMicros.Add(us); }
                }
                else if (e.MetaType == MetaEventType.TimeSignature)
                {
                    var ts = new TimeSignature(e.TimeSignatureNumerator, e.TimeSignatureDenominator);
                    if (mTicks[mTicks.Count - 1] == e.Tick) meters[meters.Count - 1] = ts;
                    else if (!meters[meters.Count - 1].Equals(ts)) { mTicks.Add(e.Tick); meters.Add(ts); }
                }
            }

            _tempoTicks = tTicks.ToArray();
            _tempoMicros = tMicros.ToArray();
            _tempoSeconds = new double[_tempoTicks.Length];
            for (var i = 1; i < _tempoTicks.Length; i++)
                _tempoSeconds[i] = _tempoSeconds[i - 1] + (_tempoTicks[i] - _tempoTicks[i - 1]) * SecondsPerTick(_tempoMicros[i - 1]);

            _meterTicks = mTicks.ToArray();
            _meters = meters.ToArray();
            _meterBars = new int[_meterTicks.Length];
            for (var i = 1; i < _meterTicks.Length; i++)
            {
                var barTicks = _meters[i - 1].TicksPerBar(TicksPerQuarterNote);
                var elapsed = _meterTicks[i] - _meterTicks[i - 1];
                // A meter change in the middle of a bar starts a new bar.
                _meterBars[i] = _meterBars[i - 1] + (int)((elapsed + barTicks - 1) / barTicks);
            }
        }

        private double SecondsPerTick(int micros) => micros / (1000000.0 * TicksPerQuarterNote);

        // ---- Tempo -----------------------------------------------------------------------------

        /// <summary>Number of tempo segments (at least 1).</summary>
        public int TempoCount => _tempoTicks.Length;

        /// <summary>Tick at which tempo segment <paramref name="index"/> starts.</summary>
        public long GetTempoTick(int index) => _tempoTicks[index];

        /// <summary>Microseconds per quarter note of tempo segment <paramref name="index"/>.</summary>
        public int GetTempoMicroseconds(int index) => _tempoMicros[index];

        /// <summary>Microseconds per quarter note in effect at a tick.</summary>
        public int MicrosecondsPerQuarterAt(long tick) => _tempoMicros[FindTempo(tick)];

        /// <summary>Tempo in quarter notes per minute at a tick.</summary>
        public double BpmAt(long tick) => 60000000.0 / MicrosecondsPerQuarterAt(tick);

        /// <summary>The first tempo, in BPM.</summary>
        public double InitialBpm => 60000000.0 / _tempoMicros[0];

        /// <summary>Seconds from tick 0 to <paramref name="tick"/> (fractional ticks allowed).</summary>
        public double TicksToSeconds(double tick)
        {
            if (tick <= 0) return tick * SecondsPerTick(_tempoMicros[0]);
            var i = FindTempo((long)Math.Floor(tick));
            return _tempoSeconds[i] + (tick - _tempoTicks[i]) * SecondsPerTick(_tempoMicros[i]);
        }

        /// <summary>The (fractional) tick at a time in seconds.</summary>
        public double SecondsToTicks(double seconds)
        {
            if (seconds <= 0) return seconds / SecondsPerTick(_tempoMicros[0]);
            int lo = 0, hi = _tempoSeconds.Length - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) >> 1;
                if (_tempoSeconds[mid] <= seconds) lo = mid; else hi = mid - 1;
            }
            return _tempoTicks[lo] + (seconds - _tempoSeconds[lo]) / SecondsPerTick(_tempoMicros[lo]);
        }

        /// <summary>
        /// The sample frame at which an event at <paramref name="tick"/> is played: the first frame whose
        /// time is at or after the tick's time. This is exactly the frame <see cref="MidiSequencer"/> uses
        /// when playing from tick 0 at tempo scale 1.
        /// </summary>
        public long TicksToFrame(long tick, int sampleRate) => FrameOf(TicksToSeconds(tick) * sampleRate);

        /// <summary>Exact (fractional) sample position of a tick.</summary>
        public double TicksToFrameExact(double tick, int sampleRate) => TicksToSeconds(tick) * sampleRate;

        /// <summary>The (fractional) tick at a sample frame.</summary>
        public double FrameToTicks(double frame, int sampleRate) => SecondsToTicks(frame / sampleRate);

        /// <summary>Rounds an exact frame position up to the frame at which an event there plays (tolerating float error).</summary>
        public static long FrameOf(double exactFrame) => (long)Math.Ceiling(exactFrame - 1e-6);

        /// <summary>Samples per tick of tempo segment containing <paramref name="tick"/>.</summary>
        public double SamplesPerTickAt(long tick, int sampleRate) => SecondsPerTick(MicrosecondsPerQuarterAt(tick)) * sampleRate;

        private int FindTempo(long tick)
        {
            int lo = 0, hi = _tempoTicks.Length - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) >> 1;
                if (_tempoTicks[mid] <= tick) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        // ---- Meter -----------------------------------------------------------------------------

        /// <summary>Number of time-signature segments (at least 1).</summary>
        public int TimeSignatureCount => _meterTicks.Length;

        /// <summary>Tick at which time-signature segment <paramref name="index"/> starts.</summary>
        public long GetTimeSignatureTick(int index) => _meterTicks[index];

        /// <summary>Time signature of segment <paramref name="index"/>.</summary>
        public TimeSignature GetTimeSignature(int index) => _meters[index];

        /// <summary>The time signature in effect at a tick.</summary>
        public TimeSignature TimeSignatureAt(long tick) => _meters[FindMeter(tick)];

        /// <summary>Ticks per beat (time-signature beat, e.g. an eighth in 6/8) at a tick.</summary>
        public long TicksPerBeatAt(long tick) => TimeSignatureAt(tick).TicksPerBeat(TicksPerQuarterNote);

        /// <summary>Ticks per bar at a tick.</summary>
        public long TicksPerBarAt(long tick) => TimeSignatureAt(tick).TicksPerBar(TicksPerQuarterNote);

        /// <summary>Converts a tick to bar/beat/tick (zero-based).</summary>
        public MusicalPosition TicksToMusicalPosition(long tick)
        {
            if (tick < 0) tick = 0;
            var i = FindMeter(tick);
            var beatTicks = _meters[i].TicksPerBeat(TicksPerQuarterNote);
            var barTicks = beatTicks * _meters[i].Numerator;
            var rel = tick - _meterTicks[i];
            var bar = _meterBars[i] + (int)(rel / barTicks);
            var inBar = rel % barTicks;
            return new MusicalPosition(bar, (int)(inBar / beatTicks), (int)(inBar % beatTicks));
        }

        /// <summary>Converts a zero-based bar/beat/tick to ticks. Beats beyond the bar continue into the next bars.</summary>
        public long MusicalPositionToTicks(int bar, int beat = 0, int tick = 0)
        {
            var i = _meterBars.Length - 1;
            while (i > 0 && _meterBars[i] > bar) i--;
            var beatTicks = _meters[i].TicksPerBeat(TicksPerQuarterNote);
            var barTicks = beatTicks * _meters[i].Numerator;
            return _meterTicks[i] + (long)(bar - _meterBars[i]) * barTicks + (long)beat * beatTicks + tick;
        }

        /// <summary>Converts a <see cref="MusicalPosition"/> to ticks.</summary>
        public long MusicalPositionToTicks(MusicalPosition p) => MusicalPositionToTicks(p.Bar, p.Beat, p.Tick);

        /// <summary>Tick of the start of a zero-based bar.</summary>
        public long BarToTicks(int bar) => MusicalPositionToTicks(bar, 0, 0);

        /// <summary>The first bar line strictly after <paramref name="tick"/>.</summary>
        public long NextBarTick(long tick)
        {
            var p = TicksToMusicalPosition(tick);
            return Math.Max(tick + 1, BarToTicks(p.Bar + 1));
        }

        /// <summary>The first bar line at or after <paramref name="tick"/>.</summary>
        public long CeilingBarTick(long tick) => TicksToMusicalPosition(tick).IsOnBar ? tick : NextBarTick(tick);

        /// <summary>The first beat strictly after <paramref name="tick"/>.</summary>
        public long NextBeatTick(long tick)
        {
            var p = TicksToMusicalPosition(tick);
            var ts = TimeSignatureAt(tick);
            var next = p.Beat + 1 >= ts.Numerator ? BarToTicks(p.Bar + 1) : MusicalPositionToTicks(p.Bar, p.Beat + 1, 0);
            // A meter change may start a bar earlier than the old meter would.
            var mi = FindMeter(tick);
            if (mi + 1 < _meterTicks.Length && _meterTicks[mi + 1] > tick && _meterTicks[mi + 1] < next) next = _meterTicks[mi + 1];
            return Math.Max(tick + 1, next);
        }

        /// <summary>The first beat at or after <paramref name="tick"/>.</summary>
        public long CeilingBeatTick(long tick)
        {
            if (tick < 0) return 0;
            return TicksToMusicalPosition(tick).IsOnBeat ? tick : NextBeatTick(tick);
        }

        /// <summary>Number of bars needed to contain <paramref name="lengthTicks"/> (a partial last bar counts).</summary>
        public int BarCount(long lengthTicks)
        {
            if (lengthTicks <= 0) return 0;
            var p = TicksToMusicalPosition(lengthTicks);
            return p.IsOnBar ? p.Bar : p.Bar + 1;
        }

        private int FindMeter(long tick)
        {
            int lo = 0, hi = _meterTicks.Length - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) >> 1;
                if (_meterTicks[mid] <= tick) lo = mid; else hi = mid - 1;
            }
            return lo;
        }
    }
}
