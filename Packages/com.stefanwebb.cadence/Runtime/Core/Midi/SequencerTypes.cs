// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>Transport state of a <see cref="MidiSequencer"/>.</summary>
    public enum SequencerState
    {
        /// <summary>Not playing; position is at the start (or where <see cref="MidiSequencer.Seek"/> put it).</summary>
        Stopped,
        /// <summary>Playing.</summary>
        Playing,
        /// <summary>Paused at the current position; the synth keeps rendering release tails.</summary>
        Paused,
        /// <summary>Reached the end of a non-looping song. <see cref="MidiSequencer.Play"/> restarts from the beginning.</summary>
        Finished,
    }

    /// <summary>When a scheduled jump or song change happens.</summary>
    public enum TransitionTiming
    {
        /// <summary>Right away (at the current position, or at the current event inside a listener callback).</summary>
        Immediate,
        /// <summary>At the next beat (time-signature beat) strictly after the current position.</summary>
        NextBeat,
        /// <summary>At the next bar line strictly after the current position.</summary>
        NextBar,
        /// <summary>At the next marker or cue point (optionally with a given name) after the current position.</summary>
        NextMarker,
        /// <summary>At an explicit tick.</summary>
        AtTick,
        /// <summary>When the song reaches its end (instead of looping or finishing).</summary>
        SongEnd,
    }

    /// <summary>Kinds of <see cref="SequencerEvent"/> reported to the main thread.</summary>
    public enum SequencerEventType : byte
    {
        /// <summary>A Marker meta event was reached. <see cref="SequencerEvent.Text"/> is its name.</summary>
        Marker,
        /// <summary>A Cue Point meta event was reached.</summary>
        CuePoint,
        /// <summary>A Text meta event was reached.</summary>
        Text,
        /// <summary>A Lyric meta event was reached (karaoke).</summary>
        Lyric,
        /// <summary>A beat started. <see cref="SequencerEvent.Bar"/>/<see cref="SequencerEvent.Beat"/> are zero-based.</summary>
        Beat,
        /// <summary>A bar started (sent just before the Beat event for beat 0).</summary>
        Bar,
        /// <summary>Playback looped from <see cref="SequencerEvent.FromTick"/> back to <see cref="SequencerEvent.Tick"/>.</summary>
        Looped,
        /// <summary>A jump (scheduled, or <see cref="MidiSequencer.JumpTo"/>) moved from FromTick to Tick.</summary>
        Jumped,
        /// <summary>The playing sequence was swapped; <see cref="SequencerEvent.Sequence"/> is the new one.</summary>
        SequenceChanged,
        /// <summary>A non-looping song reached its end.</summary>
        Finished,
        /// <summary>Playback started (from stopped or finished).</summary>
        Started,
        /// <summary>Playback was stopped.</summary>
        Stopped,
        /// <summary>A tempo change; <see cref="SequencerEvent.Value"/> is the new BPM (before tempo scaling).</summary>
        TempoChanged,
        /// <summary>A time-signature change; Value = numerator, Data = denominator.</summary>
        TimeSignatureChanged,
    }

    /// <summary>
    /// Something that happened during playback, queued by the audio thread for the main thread
    /// (see <see cref="MidiSequencer.Events"/>). A plain value type; <see cref="Text"/> is a string that
    /// was decoded when the sequence was compiled, so producing these never allocates.
    /// </summary>
    public struct SequencerEvent
    {
        /// <summary>What happened.</summary>
        public SequencerEventType Type;

        /// <summary>Song position in ticks (for jumps and loops: the destination).</summary>
        public long Tick;

        /// <summary>For jumps, loops and song changes: the position jumped from. Otherwise equal to <see cref="Tick"/>.</summary>
        public long FromTick;

        /// <summary>Zero-based bar at <see cref="Tick"/>.</summary>
        public int Bar;

        /// <summary>Zero-based beat within the bar at <see cref="Tick"/>.</summary>
        public int Beat;

        /// <summary>Sequencer clock (frames of playback rendered) at which it happened. Useful for latency compensation.</summary>
        public long Frame;

        /// <summary>Marker, cue point, text or lyric text; otherwise null.</summary>
        public string Text;

        /// <summary>Extra numeric data (tempo BPM, time-signature numerator, loop count, jump id).</summary>
        public double Value;

        /// <summary>Extra integer data (time-signature denominator, transition id).</summary>
        public int Data;

        /// <summary>The sequence playing when it happened.</summary>
        public MidiSequence Sequence;

        /// <inheritdoc/>
        public override string ToString() =>
            Text != null ? $"{Type} \"{Text}\" @ {Tick} ({Bar + 1}.{Beat + 1})" : $"{Type} @ {Tick} ({Bar + 1}.{Beat + 1})";
    }

    /// <summary>
    /// Synchronous, audio-thread callbacks from a <see cref="MidiSequencer"/>, invoked at the exact
    /// sample frame of the event. This is the hook for interactive music: calling
    /// <see cref="MidiSequencer.JumpTo"/>, <see cref="MidiSequencer.ScheduleJump(long,long,bool)"/> or
    /// <see cref="MidiSequencer.QueueSequence"/> from inside a callback takes effect sample-accurately at
    /// that event. Implementations run on the audio thread: no allocation, no locks, no Unity API.
    /// Derive from <see cref="SequencerListener"/> to override only what you need.
    /// </summary>
    public interface ISequencerListener
    {
        /// <summary>
        /// Any meta event was reached (marker, cue point, text, lyric, tempo, time signature, sequencer
        /// specific...). <paramref name="text"/> is the pre-decoded text for text-type events, else null.
        /// </summary>
        void OnMetaEvent(MidiSequencer sequencer, in MidiEvent metaEvent, string text);

        /// <summary>A beat starts at <paramref name="tick"/> (zero-based bar and beat). Called before the notes at that tick.</summary>
        void OnBeat(MidiSequencer sequencer, long tick, int bar, int beat);

        /// <summary>
        /// A channel message from the song is about to be sent. Modify it through the reference or return
        /// false to suppress it (e.g. to use certain controllers as iMUSE-style hooks).
        /// </summary>
        bool OnChannelMessage(MidiSequencer sequencer, long tick, ref MidiMessage message);

        /// <summary>
        /// A SysEx event from the song is about to be sent (complete message, F0…F7). Return false to
        /// suppress it, e.g. when SysEx messages carry iMUSE-style hook ids for the music system.
        /// </summary>
        bool OnSysEx(MidiSequencer sequencer, long tick, ReadOnlySpan<byte> data);

        /// <summary>
        /// After a discontinuity: a loop (<see cref="SequencerEventType.Looped"/>), a jump
        /// (<see cref="SequencerEventType.Jumped"/>) or a song change (<see cref="SequencerEventType.SequenceChanged"/>).
        /// </summary>
        void OnTransition(MidiSequencer sequencer, SequencerEventType kind, long fromTick, long toTick);

        /// <summary>
        /// The song reached its end and is not going to loop. Jump or queue another sequence from here
        /// (with <see cref="TransitionTiming.Immediate"/>) to keep playing; otherwise the sequencer finishes.
        /// </summary>
        void OnSongEnd(MidiSequencer sequencer);
    }

    /// <summary>Convenience base class for <see cref="ISequencerListener"/> with empty implementations.</summary>
    public abstract class SequencerListener : ISequencerListener
    {
        /// <inheritdoc/>
        public virtual void OnMetaEvent(MidiSequencer sequencer, in MidiEvent metaEvent, string text) { }
        /// <inheritdoc/>
        public virtual void OnBeat(MidiSequencer sequencer, long tick, int bar, int beat) { }
        /// <inheritdoc/>
        public virtual bool OnChannelMessage(MidiSequencer sequencer, long tick, ref MidiMessage message) => true;
        /// <inheritdoc/>
        public virtual bool OnSysEx(MidiSequencer sequencer, long tick, ReadOnlySpan<byte> data) => true;
        /// <inheritdoc/>
        public virtual void OnTransition(MidiSequencer sequencer, SequencerEventType kind, long fromTick, long toTick) { }
        /// <inheritdoc/>
        public virtual void OnSongEnd(MidiSequencer sequencer) { }
    }
}
