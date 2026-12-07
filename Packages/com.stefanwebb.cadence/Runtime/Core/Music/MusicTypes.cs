// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// When a musical change (cue transition, segment change, song switch, stinger) takes effect. Used by
    /// every player of the music system, MIDI and audio alike.
    /// </summary>
    public enum MusicTiming
    {
        /// <summary>Right away.</summary>
        Immediate,
        /// <summary>At the next beat of the current meter.</summary>
        NextBeat,
        /// <summary>At the next bar line.</summary>
        NextBar,
        /// <summary>
        /// At the next decision point: a marker with the <c>decision</c> token in a MIDI cue, or a decision bar
        /// of an audio segment. Falls back to the next bar if the music has no decision points.
        /// </summary>
        NextDecisionPoint,
        /// <summary>When the current cue / segment reaches its end (its loop end if it loops).</summary>
        EndOfCue,
    }

    /// <summary>Unit of a fade or duration.</summary>
    public enum MusicTimeUnit : byte
    {
        /// <summary>Seconds of real time.</summary>
        Seconds,
        /// <summary>Beats (quarter notes for MIDI; meter beats for audio segments).</summary>
        Beats,
        /// <summary>Bars of the current meter.</summary>
        Bars,
    }

    /// <summary>Where playback starts in the destination when switching songs, cues or segments.</summary>
    public enum PositionMapping
    {
        /// <summary>At the destination's entry point (its entry marker, or its beginning).</summary>
        Start,
        /// <summary>
        /// At the same musical position (in beats from the start) as the source at the moment of the switch,
        /// wrapped into the destination's loop region — for variations of one song that share a structure.
        /// </summary>
        KeepPosition,
        /// <summary>At the same bar number (wrapped) and offset within the bar as the source.</summary>
        SameBar,
    }

    /// <summary>
    /// How several sources of a layer's volume combine (see <see cref="MusicParameterMapping"/>).
    /// </summary>
    public enum ParameterBlend
    {
        /// <summary>Multiply the state's volume by the curve value (the default; 0 mutes the layer).</summary>
        Multiply,
        /// <summary>Use the larger of the state's volume and the curve value.</summary>
        Max,
        /// <summary>Use the smaller of the state's volume and the curve value.</summary>
        Min,
        /// <summary>Add the curve value to the state's volume (clamped to 0–1).</summary>
        Add,
        /// <summary>Replace the state's volume with the curve value.</summary>
        Override,
    }

    /// <summary>Helpers for the music enums.</summary>
    public static class MusicTimingUtility
    {
        /// <summary>Converts a duration to seconds at <paramref name="secondsPerBeat"/> and <paramref name="beatsPerBar"/>.</summary>
        public static double ToSeconds(double amount, MusicTimeUnit unit, double secondsPerBeat, double beatsPerBar)
        {
            switch (unit)
            {
                case MusicTimeUnit.Beats: return amount * secondsPerBeat;
                case MusicTimeUnit.Bars: return amount * secondsPerBeat * beatsPerBar;
                default: return amount;
            }
        }
    }
}
