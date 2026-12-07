// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>
    /// A tracker-style macro: a sequence of integer steps played back one step per
    /// <see cref="Speed"/> ticks (the synth's tick rate is 60 Hz by default), with an optional loop
    /// point and an optional release point.
    /// <para>Playback rules:</para>
    /// <list type="bullet">
    /// <item>Steps play from index 0 when a note starts.</item>
    /// <item>With a <see cref="Release"/> point, while the key is held the macro loops
    /// <c>[Loop..Release]</c> if <see cref="Loop"/> is at or before it, or otherwise holds on the release step.
    /// On key release it jumps to the step after the release point and plays on.</item>
    /// <item>At the end of the sequence it jumps back to <see cref="Loop"/> (if the loop lies after the
    /// release point, or there is no release point), otherwise it holds the last value.</item>
    /// </list>
    /// An empty macro is inactive (the instrument's static value applies).
    /// </summary>
    [Serializable]
    public sealed class ChipMacro
    {
        /// <summary>The step values. Their meaning depends on the macro (volume 0–15, semitones, cents, duty 0–3).</summary>
        public int[] Steps = new int[0];

        /// <summary>Step index to loop back to, or −1 for no loop.</summary>
        public int Loop = -1;

        /// <summary>Step index that is held (or looped) while the key is down, or −1 for no release point.</summary>
        public int Release = -1;

        /// <summary>Ticks per step (1 = one step per tick). Values below 1 count as 1.</summary>
        public int Speed = 1;

        /// <summary>Creates an empty (inactive) macro.</summary>
        public ChipMacro() { }

        /// <summary>Creates a macro from steps, a loop point and a release point.</summary>
        public ChipMacro(int[] steps, int loop = -1, int release = -1, int speed = 1)
        {
            Steps = steps ?? new int[0];
            Loop = loop;
            Release = release;
            Speed = speed;
        }

        /// <summary>True if the macro has no steps and is therefore ignored.</summary>
        public bool IsEmpty => Steps == null || Steps.Length == 0;

        /// <summary>Number of steps.</summary>
        public int Length => Steps == null ? 0 : Steps.Length;

        /// <summary>A deep copy.</summary>
        public ChipMacro Clone() => new ChipMacro(Steps == null ? new int[0] : (int[])Steps.Clone(), Loop, Release, Speed);

        /// <summary>A macro playing the given steps once and holding the last value.</summary>
        public static ChipMacro Once(params int[] steps) => new ChipMacro(steps);

        /// <summary>A macro looping all of the given steps forever.</summary>
        public static ChipMacro Looped(params int[] steps) => new ChipMacro(steps, 0);

        /// <summary>
        /// Simulates playback (for previews and tests): the value at each of <paramref name="ticks"/> ticks,
        /// with the key released at tick <paramref name="releaseTick"/> (−1 = never).
        /// </summary>
        public int[] Simulate(int ticks, int releaseTick = -1, int defaultValue = 0)
        {
            var result = new int[Math.Max(0, ticks)];
            var cursor = new ChipMacroCursor();
            var released = false;
            for (var t = 0; t < result.Length; t++)
            {
                if (t == releaseTick) { released = true; cursor.Release(this); }
                result[t] = cursor.Value(this, defaultValue);
                cursor.Advance(this, released);
            }
            return result;
        }
    }

    /// <summary>Playback position within a <see cref="ChipMacro"/>. A value type so voices can embed it without allocation.</summary>
    public struct ChipMacroCursor
    {
        /// <summary>Current step index.</summary>
        public int Position;

        /// <summary>Ticks spent on the current step.</summary>
        public int Counter;

        /// <summary>True once playback has reached a final, non-looping hold.</summary>
        public bool Finished;

        /// <summary>Restarts from step 0.</summary>
        public void Restart() { Position = 0; Counter = 0; Finished = false; }

        /// <summary>The value at the current position, or <paramref name="defaultValue"/> for an empty macro.</summary>
        public int Value(ChipMacro macro, int defaultValue)
        {
            if (macro == null || macro.IsEmpty) return defaultValue;
            var p = Position;
            if (p < 0) p = 0; else if (p >= macro.Steps.Length) p = macro.Steps.Length - 1;
            return macro.Steps[p];
        }

        /// <summary>Moves on by one tick. <paramref name="released"/> is true once the key is up.</summary>
        public void Advance(ChipMacro macro, bool released)
        {
            if (macro == null || macro.IsEmpty) { Finished = true; return; }
            var len = macro.Steps.Length;
            var speed = macro.Speed < 1 ? 1 : macro.Speed;
            if (++Counter < speed) return;
            Counter = 0;

            var release = macro.Release >= len ? len - 1 : macro.Release;
            var loop = macro.Loop >= len ? -1 : macro.Loop;

            if (!released && release >= 0 && Position >= release)
            {
                // Sustain section: loop [loop..release] or hold the release step.
                if (loop >= 0 && loop <= release) Position = loop;
                else Position = release;
                return;
            }

            var next = Position + 1;
            if (next >= len)
            {
                if (loop >= 0 && (release < 0 || loop > release)) { Position = loop; }
                else { Position = len - 1; Finished = true; }
                return;
            }
            Position = next;
        }

        /// <summary>Call when the key is released: jumps past the release point if the macro has one.</summary>
        public void Release(ChipMacro macro)
        {
            if (macro == null || macro.IsEmpty) return;
            var len = macro.Steps.Length;
            var release = macro.Release >= len ? len - 1 : macro.Release;
            if (release < 0 || Position > release) return;
            if (release + 1 < len) { Position = release + 1; Counter = 0; }
            else { Position = len - 1; Finished = macro.Loop < 0 || macro.Loop <= release; }
        }
    }
}
