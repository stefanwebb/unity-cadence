// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// Timing metadata of one horizontal piece of pre-rendered music (intro, loop A, transition, outro...):
    /// tempo, meter, musical length, pickup before the first downbeat and tail after the musical end.
    /// </summary>
    public sealed class MusicSegment
    {
        /// <summary>Creates a segment.</summary>
        public MusicSegment(string name, double bpm, int beatsPerBar, double lengthBars, int beatUnit = 4)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Bpm = bpm > 0 ? bpm : 120;
            BeatsPerBar = Math.Max(1, beatsPerBar);
            BeatUnit = Math.Max(1, beatUnit);
            LengthBars = Math.Max(0.0001, lengthBars);
        }

        /// <summary>Segment name.</summary>
        public string Name { get; }

        /// <summary>Beats per minute.</summary>
        public double Bpm { get; }

        /// <summary>Beats per bar.</summary>
        public int BeatsPerBar { get; }

        /// <summary>Beat unit (time-signature denominator).</summary>
        public int BeatUnit { get; }

        /// <summary>Musical length in bars (the loop length; the audio may be longer by its tail).</summary>
        public double LengthBars { get; }

        /// <summary>Seconds of audio before the first downbeat (pickup / anacrusis). Default 0.</summary>
        public double LeadInSeconds { get; set; }

        /// <summary>Seconds of audio after the musical end (reverb, ring-out) that play over what follows. Default 0.</summary>
        public double TailSeconds { get; set; }

        /// <summary>Loop when the end is reached. Default true.</summary>
        public bool Loop { get; set; } = true;

        /// <summary>For non-looping segments: the segment that follows (null = silence).</summary>
        public string Next { get; set; }

        /// <summary>Zero-based bars at which transitions may start (decision points). Empty = see <see cref="DecisionEveryBars"/>.</summary>
        public int[] DecisionBars { get; set; } = Array.Empty<int>();

        /// <summary>If &gt; 0 and <see cref="DecisionBars"/> is empty: a decision point every N bars. Default 0 (every bar).</summary>
        public int DecisionEveryBars { get; set; }

        /// <summary>Seconds per beat.</summary>
        public double SecondsPerBeat => 60.0 / Bpm;

        /// <summary>Seconds per bar.</summary>
        public double SecondsPerBar => SecondsPerBeat * BeatsPerBar;

        /// <summary>Musical length in seconds.</summary>
        public double LengthSeconds => LengthBars * SecondsPerBar;

        /// <summary>Length in beats.</summary>
        public double LengthBeats => LengthBars * BeatsPerBar;

        /// <summary>
        /// Offset (seconds from the first downbeat) of the first decision point at or after
        /// <paramref name="offset"/>, or −1 if none before the end.
        /// </summary>
        public double NextDecisionOffset(double offset)
        {
            var bar = SecondsPerBar;
            if (DecisionBars != null && DecisionBars.Length > 0)
            {
                var best = -1.0;
                foreach (var b in DecisionBars)
                {
                    var t = b * bar;
                    if (t + BeatGrid.Epsilon >= offset && t < LengthSeconds - BeatGrid.Epsilon && (best < 0 || t < best)) best = t;
                }
                return best;
            }
            var every = Math.Max(1, DecisionEveryBars) * bar;
            var k = Math.Ceiling((offset - BeatGrid.Epsilon) / every);
            if (k < 0) k = 0;
            var o = k * every;
            return o < LengthSeconds - BeatGrid.Epsilon ? o : -1;
        }

        /// <inheritdoc/>
        public override string ToString() => $"{Name} ({LengthBars} bars @ {Bpm} BPM {BeatsPerBar}/{BeatUnit})";
    }

    /// <summary>Kinds of <see cref="SegmentEvent"/>.</summary>
    public enum SegmentEventType
    {
        /// <summary>Start an instance of a segment at <see cref="SegmentEvent.Time"/> (DSP clock), from <see cref="SegmentEvent.ClipOffset"/> seconds into its audio, fading in over <see cref="SegmentEvent.FadeSeconds"/>.</summary>
        Play,
        /// <summary>Stop an instance at <see cref="SegmentEvent.Time"/>: a hard cut, or a fade-out over <see cref="SegmentEvent.FadeSeconds"/> starting then.</summary>
        Stop,
        /// <summary>Cancel an instance that was scheduled but should no longer play (stop it right away).</summary>
        Cancel,
    }

    /// <summary>A scheduling instruction for the audio host (e.g. <c>AudioSource.PlayScheduled</c> / <c>SetScheduledEndTime</c>).</summary>
    public struct SegmentEvent
    {
        /// <summary>What to do.</summary>
        public SegmentEventType Type;
        /// <summary>Instance id (unique per scheduled play).</summary>
        public int Instance;
        /// <summary>Segment index.</summary>
        public int Segment;
        /// <summary>When (seconds on the scheduling clock).</summary>
        public double Time;
        /// <summary>For Play: seconds into the segment's audio to start from (lead-in included).</summary>
        public double ClipOffset;
        /// <summary>Fade length in seconds (0 = hard).</summary>
        public double FadeSeconds;

        /// <inheritdoc/>
        public override string ToString() => $"{Type} #{Instance} seg {Segment} @ {Time:0.######} (+{ClipOffset:0.###}s, fade {FadeSeconds:0.###})";
    }

    /// <summary>
    /// Horizontal re-sequencing of pre-rendered music segments, engine-free: decides which segment instance
    /// plays when on a sample-accurate clock (Unity's DSP time), handles looping and follow-ups ahead of time,
    /// and turns transition requests into Play/Stop instructions at the next beat, bar, decision point or
    /// segment end, optionally through a bridge segment, with crossfades or hard cuts.
    /// <para>The host calls <see cref="Update"/> every frame with the current clock time and executes the
    /// <see cref="SegmentEvent"/>s from <see cref="TryDequeue"/>. Main thread only.</para>
    /// </summary>
    public sealed class SegmentScheduler
    {
        private sealed class Instance
        {
            public int Id, Segment;
            public double MusicalStart, MusicalEnd, StopTime = double.MaxValue;
            public double BeatOffset;
            public bool Followed, Stopped, IsBridgeFor;
        }

        private readonly List<MusicSegment> _segments;
        private readonly List<Instance> _instances = new List<Instance>();
        private readonly Queue<SegmentEvent> _events = new Queue<SegmentEvent>();
        private int _nextId = 1;
        private int _pendingTarget = -1;
        private double _pendingTime = -1;

        /// <summary>Creates a scheduler for the given segments and transition rules.</summary>
        public SegmentScheduler(IEnumerable<MusicSegment> segments, TransitionTable transitions = null)
        {
            _segments = new List<MusicSegment>(segments ?? Array.Empty<MusicSegment>());
            Transitions = transitions ?? new TransitionTable { Default = new TransitionRule { Timing = MusicTiming.NextBar } };
        }

        /// <summary>The segments.</summary>
        public IReadOnlyList<MusicSegment> Segments => _segments;

        /// <summary>Transition rules (From/To are segment names; <see cref="TransitionRule.Bridge"/> names a segment).</summary>
        public TransitionTable Transitions { get; set; }

        /// <summary>Minimum time between "now" and anything scheduled, so the audio system can honour it. Default 0.05 s.</summary>
        public double MinLeadTime { get; set; } = 0.05;

        /// <summary>How far ahead of a segment's end its successor is scheduled. Default 0.25 s.</summary>
        public double ScheduleAhead { get; set; } = 0.25;

        /// <summary>The destination of a pending transition, or −1.</summary>
        public int PendingSegment => _pendingTarget;

        /// <summary>When the pending transition's destination starts (clock seconds), or −1.</summary>
        public double PendingTime => _pendingTime;

        /// <summary>True if anything is playing or scheduled.</summary>
        public bool IsActive => _instances.Count > 0;

        /// <summary>Index of a segment by name, or −1.</summary>
        public int IndexOf(string name)
        {
            for (var i = 0; i < _segments.Count; i++) if (string.Equals(_segments[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>Takes the next scheduling instruction.</summary>
        public bool TryDequeue(out SegmentEvent e)
        {
            if (_events.Count > 0)
            {
                e = _events.Dequeue();
                return true;
            }
            e = default;
            return false;
        }

        /// <summary>The segment instance whose music is playing at <paramref name="now"/> (−1 if none): returns its segment index.</summary>
        public int CurrentSegmentAt(double now) => Current(now)?.Segment ?? -1;

        /// <summary>The musical position at <paramref name="now"/> (default if nothing plays).</summary>
        public MusicPosition PositionAt(double now)
        {
            var inst = Current(now);
            if (inst == null) return default;
            var s = _segments[inst.Segment];
            return new BeatGrid(s.Bpm, s.BeatsPerBar, inst.MusicalStart, s.BeatUnit).PositionAt(now, now >= inst.MusicalStart, inst.BeatOffset);
        }

        /// <summary>
        /// The beat grid of the music at <paramref name="now"/> (anchored at the current instance's first downbeat),
        /// for quantising stingers. Returns false if nothing plays.
        /// </summary>
        public bool TryGetGrid(double now, out BeatGrid grid)
        {
            var inst = Current(now);
            if (inst == null)
            {
                grid = default;
                return false;
            }
            var s = _segments[inst.Segment];
            grid = new BeatGrid(s.Bpm, s.BeatsPerBar, inst.MusicalStart, s.BeatUnit);
            return true;
        }

        /// <summary>The next time (≥ now + <see cref="MinLeadTime"/>) at which <paramref name="timing"/> is satisfied, or −1 if nothing plays.</summary>
        public double NextBoundary(double now, MusicTiming timing, string decisionGroup = null)
        {
            var inst = Current(now);
            if (inst == null) return -1;
            return Boundary(inst, now + MinLeadTime, timing);
        }

        /// <summary>Starts a segment (stopping whatever plays, hard) at <paramref name="startTime"/> (≥ now + lead time).</summary>
        public int Start(int segment, double now, double startTime = -1, double fadeIn = 0)
        {
            if (segment < 0 || segment >= _segments.Count) return -1;
            var t = Math.Max(startTime, now + MinLeadTime);
            StopAll(now, t, 0, cancelFuture: true);
            _pendingTarget = -1;
            _pendingTime = -1;
            return Schedule(segment, t, 0, now, fadeIn, 0).Id;
        }

        /// <summary>Starts a segment by name.</summary>
        public int Start(string segment, double now, double startTime = -1, double fadeIn = 0) => Start(IndexOf(segment), now, startTime, fadeIn);

        /// <summary>Stops everything, fading out over <paramref name="fadeSeconds"/> from now + lead time.</summary>
        public void Stop(double now, double fadeSeconds = 0)
        {
            StopAll(now, now + MinLeadTime, fadeSeconds, cancelFuture: true);
            _pendingTarget = -1;
            _pendingTime = -1;
        }

        /// <summary>
        /// Requests a transition to <paramref name="target"/> using the transition table (or
        /// <paramref name="ruleOverride"/>). Returns the time the destination's music starts (−1 if impossible).
        /// Requesting the segment that is playing cancels a pending transition.
        /// </summary>
        public double Request(int target, double now, TransitionRule ruleOverride = null)
        {
            if (target < 0 || target >= _segments.Count) return -1;
            var cur = Current(now + MinLeadTime) ?? Current(now);
            if (cur == null)
            {
                Start(target, now);
                return now + MinLeadTime;
            }
            if (_pendingTarget == target) return _pendingTime;
            if (_pendingTarget >= 0)
            {
                CancelPending(now);
                if (cur.Segment == target) return -1; // back to what is playing: cancelling was enough
            }
            else if (cur.Segment == target && !cur.Stopped) return -1;

            var rule = ruleOverride ?? Transitions.Resolve(_segments[cur.Segment].Name, _segments[target].Name);
            var bridge = IndexOf(rule.Bridge);
            var t = Boundary(cur, now + MinLeadTime, rule.Timing);
            var fade = Math.Max(0, rule.CrossfadeSeconds);

            var beatOffset = cur.BeatOffset + (t - cur.MusicalStart) / _segments[cur.Segment].SecondsPerBeat;

            // Everything playing at t stops there (outgoing music); later scheduled instances are cancelled.
            StopAll(now, t, fade, cancelFuture: true, keepTailIfAtEnd: true);
            var first = bridge >= 0 ? bridge : target;
            var offset = bridge >= 0 ? 0 : MapOffset(cur, t, target, rule.Mapping);
            var inst = Schedule(first, t, offset, now, fade, Math.Round(beatOffset));
            if (bridge >= 0)
            {
                inst.IsBridgeFor = true;
                inst.Followed = true;
                var b = _segments[bridge];
                var t2 = inst.MusicalStart + b.LengthSeconds;
                var next = Schedule(target, t2, 0, now, 0, inst.BeatOffset + b.LengthBeats);
                _pendingTarget = target;
                _pendingTime = next.MusicalStart;
                return next.MusicalStart;
            }
            _pendingTarget = target;
            _pendingTime = t;
            return t;
        }

        /// <summary>Requests a transition by segment name.</summary>
        public double Request(string target, double now, TransitionRule ruleOverride = null) => Request(IndexOf(target), now, ruleOverride);

        /// <summary>Call every frame: schedules loops and follow-up segments ahead of time and retires finished instances.</summary>
        public void Update(double now)
        {
            if (_pendingTarget >= 0 && now >= _pendingTime) { _pendingTarget = -1; _pendingTime = -1; }
            for (var i = 0; i < _instances.Count; i++)
            {
                var inst = _instances[i];
                if (inst.Stopped || inst.Followed) continue;
                if (now + ScheduleAhead < inst.MusicalEnd) continue;
                inst.Followed = true;
                var s = _segments[inst.Segment];
                var next = s.Loop ? inst.Segment : IndexOf(s.Next);
                if (next >= 0) Schedule(next, inst.MusicalEnd, 0, now, 0, inst.BeatOffset + s.LengthBeats);
            }
            // Forget instances whose music (and tail) is over.
            for (var i = _instances.Count - 1; i >= 0; i--)
            {
                var inst = _instances[i];
                var s = _segments[inst.Segment];
                var end = Math.Min(inst.StopTime, inst.MusicalEnd + s.TailSeconds);
                if (now > end + 1.0 && (inst.Followed || inst.Stopped || now > inst.MusicalEnd + s.TailSeconds + 1.0)) _instances.RemoveAt(i);
            }
        }

        // ---- Internals ----------------------------------------------------------------------

        private Instance Current(double now)
        {
            Instance best = null;
            foreach (var inst in _instances)
            {
                if (inst.MusicalStart > now + BeatGrid.Epsilon || inst.StopTime <= now) continue;
                if (now >= inst.MusicalEnd && inst.Followed) continue; // its successor took over
                if (best == null || inst.MusicalStart > best.MusicalStart) best = inst;
            }
            return best;
        }

        private double Boundary(Instance inst, double earliest, MusicTiming timing)
        {
            var s = _segments[inst.Segment];
            var grid = new BeatGrid(s.Bpm, s.BeatsPerBar, inst.MusicalStart, s.BeatUnit);
            switch (timing)
            {
                case MusicTiming.Immediate: return earliest;
                case MusicTiming.NextBeat: return grid.NextBeat(earliest);
                case MusicTiming.NextBar: return grid.NextBar(earliest);
                case MusicTiming.EndOfCue:
                {
                    var end = inst.MusicalEnd;
                    while (end < earliest - BeatGrid.Epsilon) end += s.LengthSeconds;
                    return end;
                }
                default:
                {
                    var off = s.NextDecisionOffset(Math.Max(0, earliest - inst.MusicalStart));
                    if (off >= 0) return inst.MusicalStart + off;
                    // None left in this pass: the segment end (where the next pass / follow-up starts).
                    var end = inst.MusicalEnd;
                    while (end < earliest - BeatGrid.Epsilon) end += s.LengthSeconds;
                    return end;
                }
            }
        }

        private double MapOffset(Instance cur, double t, int target, PositionMapping mapping)
        {
            if (mapping == PositionMapping.Start) return 0;
            var src = _segments[cur.Segment];
            var dst = _segments[target];
            var o = Math.Max(0, t - cur.MusicalStart);
            if (mapping == PositionMapping.SameBar)
            {
                var bar = Math.Floor(o / src.SecondsPerBar + 1e-9);
                var inBar = o - bar * src.SecondsPerBar;
                var bars = Math.Max(1, Math.Round(dst.LengthBars));
                o = (bar % bars) * dst.SecondsPerBar + inBar * dst.SecondsPerBar / src.SecondsPerBar;
            }
            var len = dst.LengthSeconds;
            if (len > 0) o %= len;
            return o < len - 1e-6 ? o : 0;
        }

        private Instance Schedule(int segment, double musicalTime, double offset, double now, double fadeIn, double beatOffset)
        {
            var s = _segments[segment];
            var inst = new Instance
            {
                Id = _nextId++,
                Segment = segment,
                MusicalStart = musicalTime - offset,
                MusicalEnd = musicalTime - offset + s.LengthSeconds,
                BeatOffset = beatOffset - offset / s.SecondsPerBeat,
            };
            _instances.Add(inst);
            // Audio position at musicalTime is leadIn + offset; start earlier for the pickup if there is time.
            // Joining mid-segment (offset > 0) starts exactly at musicalTime, past the pickup.
            var desiredClipStart = musicalTime - (s.LeadInSeconds + offset);
            var start = offset > 1e-9 ? musicalTime : Math.Max(desiredClipStart, Math.Min(musicalTime, now + MinLeadTime));
            _events.Enqueue(new SegmentEvent
            {
                Type = SegmentEventType.Play,
                Instance = inst.Id,
                Segment = segment,
                Time = start,
                ClipOffset = start - desiredClipStart,
                FadeSeconds = fadeIn,
            });
            return inst;
        }

        private void StopAll(double now, double t, double fade, bool cancelFuture, bool keepTailIfAtEnd = false)
        {
            foreach (var inst in _instances)
            {
                if (inst.Stopped) continue;
                if (inst.MusicalStart >= t - BeatGrid.Epsilon && cancelFuture)
                {
                    // Scheduled to start at or after t: should not play.
                    inst.Stopped = true;
                    inst.StopTime = now;
                    _events.Enqueue(new SegmentEvent { Type = SegmentEventType.Cancel, Instance = inst.Id, Segment = inst.Segment, Time = now });
                    continue;
                }
                var s = _segments[inst.Segment];
                if (t >= inst.MusicalEnd + s.TailSeconds - BeatGrid.Epsilon)
                {
                    inst.Followed = true; // already over by then; nothing more follows it
                    continue;
                }
                if (keepTailIfAtEnd && Math.Abs(t - inst.MusicalEnd) < 1e-6)
                {
                    inst.Followed = true; // ends naturally with its tail; nothing more follows it
                    continue;
                }
                inst.Stopped = true;
                inst.Followed = true;
                inst.StopTime = t;
                _events.Enqueue(new SegmentEvent { Type = SegmentEventType.Stop, Instance = inst.Id, Segment = inst.Segment, Time = t, FadeSeconds = fade });
            }
        }

        private void CancelPending(double now)
        {
            if (_pendingTarget < 0) return;
            // Cancel instances scheduled in the future (bridge and destination); restore the current one.
            Instance current = null;
            foreach (var inst in _instances)
                if (inst.StopTime > now && inst.MusicalStart <= now + MinLeadTime && (current == null || inst.MusicalStart > current.MusicalStart)) current = inst;
            foreach (var inst in _instances)
            {
                if (inst.Stopped || inst.MusicalStart <= now + MinLeadTime) continue;
                inst.Stopped = true;
                inst.StopTime = now;
                _events.Enqueue(new SegmentEvent { Type = SegmentEventType.Cancel, Instance = inst.Id, Segment = inst.Segment, Time = now });
            }
            _pendingTarget = -1;
            _pendingTime = -1;
            if (current == null) return;
            // The outgoing instance was told to stop at the transition time: it can't be un-stopped once
            // scheduled audio has been cut, so schedule its continuation from the stop point instead.
            if (current.Stopped && current.StopTime > now + MinLeadTime)
            {
                var s = _segments[current.Segment];
                var t = current.StopTime;
                // Make the stop a hard cut (a crossfade would overlap the identical continuation).
                _events.Enqueue(new SegmentEvent { Type = SegmentEventType.Stop, Instance = current.Id, Segment = current.Segment, Time = t });
                var offset = (t - current.MusicalStart) % s.LengthSeconds;
                if (offset > s.LengthSeconds - 1e-6) offset = 0;
                Schedule(current.Segment, t, offset, now, 0, current.BeatOffset + (t - current.MusicalStart) / s.SecondsPerBeat);
            }
            else if (!current.Stopped) current.Followed = false;
        }
    }
}
