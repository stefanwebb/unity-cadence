// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>Whether a <see cref="MidiMarker"/> came from a Marker or a Cue Point meta event.</summary>
    public enum MidiMarkerKind : byte
    {
        /// <summary>Marker meta event (0x06).</summary>
        Marker,
        /// <summary>Cue Point meta event (0x07).</summary>
        CuePoint,
    }

    /// <summary>A named position in a song (Marker or Cue Point meta event).</summary>
    [Serializable]
    public readonly struct MidiMarker
    {
        /// <summary>Position in ticks.</summary>
        public readonly long Tick;
        /// <summary>The marker text.</summary>
        public readonly string Name;
        /// <summary>Marker or cue point.</summary>
        public readonly MidiMarkerKind Kind;

        /// <summary>Creates a marker.</summary>
        public MidiMarker(long tick, string name, MidiMarkerKind kind)
        {
            Tick = tick;
            Name = name;
            Kind = kind;
        }

        /// <inheritdoc/>
        public override string ToString() => $"{Kind} \"{Name}\" @ {Tick}";
    }

    /// <summary>
    /// An immutable, playback-ready compilation of a <see cref="MidiFile"/>: all tracks merged into one
    /// time-ordered event array, text decoded in advance, split SysEx packets joined, the tempo map,
    /// markers and loop points extracted. <see cref="MidiSequencer"/> plays these.
    /// <para>
    /// Create it on the main thread (it allocates) and hand it to the audio thread; because it never
    /// changes afterwards it can be shared by any number of sequencers and read from any thread.
    /// Changing the source <see cref="MidiFile"/> afterwards does not affect an existing sequence.
    /// </para>
    /// <para>Loop points: a marker named <c>loopStart</c>/<c>loopEnd</c> (case-insensitive; spaces,
    /// '_' and '-' ignored) defines the loop region. Otherwise the first Control Change 111 (the RPG
    /// Maker convention) marks the loop start and the loop end is the end of the song.</para>
    /// </summary>
    public sealed class MidiSequence
    {
        internal readonly MidiEvent[] EventArray;
        internal readonly string[] Texts;
        private readonly MidiMarker[] _markers;

        /// <summary>Compiles a file.</summary>
        public MidiSequence(MidiFile file)
            : this(file.TicksPerQuarterNote, file.GetMergedEvents(), file.Name)
        {
            SourceFile = file;
        }

        /// <summary>
        /// Compiles an already merged, time-ordered event list (e.g. from <see cref="MidiFile.GetMergedEvents"/>).
        /// </summary>
        public MidiSequence(int ticksPerQuarterNote, IReadOnlyList<MidiEvent> mergedEvents, string name = null)
        {
            TicksPerQuarterNote = Math.Max(1, ticksPerQuarterNote);
            Name = name;

            var list = new List<MidiEvent>(mergedEvents.Count + 1);
            var pending = new Dictionary<int, List<byte>>();
            long length = 0;
            for (var i = 0; i < mergedEvents.Count; i++)
            {
                var e = mergedEvents[i];
                if (i > 0 && e.Tick < mergedEvents[i - 1].Tick)
                    throw new ArgumentException("Events must be in time order.", nameof(mergedEvents));
                if (e.Tick > length) length = e.Tick;

                if (e.Kind == MidiEventKind.SysEx && e.Data != null && e.Data.Length > 0 && e.Data[e.Data.Length - 1] != 0xF7)
                {
                    // First packet of a divided SysEx message: collect until the packet that ends with F7.
                    pending[e.Track] = new List<byte>(e.Data);
                    continue;
                }
                if (e.Kind == MidiEventKind.SysExEscape && pending.TryGetValue(e.Track, out var buf))
                {
                    if (e.Data != null) buf.AddRange(e.Data);
                    if (e.Data != null && e.Data.Length > 0 && e.Data[e.Data.Length - 1] == 0xF7)
                    {
                        pending.Remove(e.Track);
                        e.Kind = MidiEventKind.SysEx;
                        e.Data = buf.ToArray();
                    }
                    else continue;
                }
                if (e.IsEndOfTrack) continue;
                list.Add(e);
            }
            list.Add(new MidiEvent { Tick = length, Kind = MidiEventKind.Meta, MetaType = MetaEventType.EndOfTrack, Data = Array.Empty<byte>() });

            EventArray = list.ToArray();
            LengthTicks = length;
            Texts = new string[EventArray.Length];
            var markers = new List<MidiMarker>();
            LoopStartTick = -1;
            LoopEndTick = -1;
            Cc111Tick = -1;
            FirstNoteTick = -1;
            for (var i = 0; i < EventArray.Length; i++)
            {
                ref var e = ref EventArray[i];
                if (e.Kind == MidiEventKind.Channel)
                {
                    ChannelMask |= 1 << e.Message.Channel;
                    if (e.Message.IsNoteOn)
                    {
                        NoteCount++;
                        if (FirstNoteTick < 0) FirstNoteTick = e.Tick;
                    }
                    if (Cc111Tick < 0 && e.Message.Command == MidiCommand.ControlChange && e.Message.Data1 == 111) Cc111Tick = e.Tick;
                    continue;
                }
                if (!e.IsTextMeta) continue;
                var text = e.Text;
                Texts[i] = text;
                if (e.MetaType == MetaEventType.Marker || e.MetaType == MetaEventType.CuePoint)
                {
                    markers.Add(new MidiMarker(e.Tick, text, e.MetaType == MetaEventType.Marker ? MidiMarkerKind.Marker : MidiMarkerKind.CuePoint));
                    var norm = NormalizeLoopName(text);
                    if (norm == "loopstart" && LoopStartTick < 0) LoopStartTick = e.Tick;
                    else if (norm == "loopend" && LoopEndTick < 0) LoopEndTick = e.Tick;
                }
                if (Name == null && e.MetaType == MetaEventType.TrackName && e.Track == 0 && e.Tick == 0) Name = text;
            }
            _markers = markers.ToArray();
            if (LoopEndTick >= 0 && LoopStartTick < 0) LoopStartTick = Cc111Tick >= 0 ? Cc111Tick : 0;
            if (LoopStartTick < 0 && Cc111Tick >= 0) LoopStartTick = Cc111Tick;
            if (LoopEndTick >= 0 && LoopEndTick <= LoopStartTick) LoopEndTick = -1;

            TempoMap = new TempoMap(TicksPerQuarterNote, EventArray);
            DurationSeconds = TempoMap.TicksToSeconds(LengthTicks);

            // Which controllers / programs / RPNs the song sets anywhere (non-negative entries), so a seek
            // backwards can return the ones not yet set at the target to their defaults.
            EverSet = new MidiSequencer.ChannelStateTable();
            EverSet.Clear();
            for (var i = 0; i < EventArray.Length; i++)
                if (EventArray[i].Kind == MidiEventKind.Channel) EverSet.Apply(EventArray[i].Message);
        }

        /// <summary>Channel state the song sets somewhere (entries >= 0); used by the sequencer's chase.</summary>
        internal readonly MidiSequencer.ChannelStateTable EverSet;

        /// <summary>The file this sequence was compiled from, or null.</summary>
        public MidiFile SourceFile { get; }

        /// <summary>Song name (track name of the first track), or null.</summary>
        public string Name { get; }

        /// <summary>Division in ticks per quarter note.</summary>
        public int TicksPerQuarterNote { get; }

        /// <summary>Number of events (including the final End of Track).</summary>
        public int EventCount => EventArray.Length;

        /// <summary>Event <paramref name="index"/> (time-ordered; read-only).</summary>
        public MidiEvent GetEvent(int index) => EventArray[index];

        /// <summary>The pre-decoded text of event <paramref name="index"/> if it is a text meta event, else null. No allocation.</summary>
        public string GetText(int index) => Texts[index];

        /// <summary>Tempo and time-signature map.</summary>
        public TempoMap TempoMap { get; }

        /// <summary>Song length in ticks (the End of Track position).</summary>
        public long LengthTicks { get; }

        /// <summary>Song length in seconds at the song's own tempo.</summary>
        public double DurationSeconds { get; }

        /// <summary>Number of bars (a partial last bar counts).</summary>
        public int BarCount => TempoMap.BarCount(LengthTicks);

        /// <summary>Number of notes.</summary>
        public int NoteCount { get; }

        /// <summary>Tick of the first note, or −1 if there are none.</summary>
        public long FirstNoteTick { get; }

        /// <summary>Bit mask of the channels used (bit 0 = channel 1).</summary>
        public int ChannelMask { get; }

        /// <summary>Loop start from a <c>loopStart</c> marker or CC 111, or −1 if the song has no loop points.</summary>
        public long LoopStartTick { get; }

        /// <summary>Loop end from a <c>loopEnd</c> marker, or −1 (loop at the end of the song).</summary>
        public long LoopEndTick { get; }

        /// <summary>Tick of the first CC 111 (RPG Maker loop point), or −1.</summary>
        public long Cc111Tick { get; }

        /// <summary>True if the song defines a loop start (marker or CC 111).</summary>
        public bool HasLoopPoints => LoopStartTick >= 0;

        /// <summary>Markers and cue points in time order.</summary>
        public IReadOnlyList<MidiMarker> Markers => _markers;

        /// <summary>Tick of the first marker or cue point named <paramref name="name"/> (case-insensitive) at or after <paramref name="fromTick"/>, or −1.</summary>
        public long FindMarker(string name, long fromTick = 0)
        {
            foreach (var m in _markers)
                if (m.Tick >= fromTick && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) return m.Tick;
            return -1;
        }

        /// <summary>
        /// Tick of the first marker/cue point strictly after <paramref name="afterTick"/>, optionally only
        /// those named <paramref name="name"/> (case-insensitive). −1 if none. Does not allocate.
        /// </summary>
        public long NextMarkerTick(long afterTick, string name = null)
        {
            foreach (var m in _markers)
            {
                if (m.Tick <= afterTick) continue;
                if (name == null || string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) return m.Tick;
            }
            return -1;
        }

        /// <summary>Index of the first event with <c>Tick &gt;= tick</c> (binary search).</summary>
        public int IndexOfTick(long tick)
        {
            int lo = 0, hi = EventArray.Length;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (EventArray[mid].Tick < tick) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>Lower-cases and strips spaces, '_' and '-' so "Loop Start", "loop_start" and "LOOPSTART" compare equal.</summary>
        internal static string NormalizeLoopName(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var c = new char[s.Length];
            var n = 0;
            foreach (var ch in s)
            {
                if (ch == ' ' || ch == '_' || ch == '-') continue;
                c[n++] = char.ToLowerInvariant(ch);
            }
            return new string(c, 0, n);
        }

        /// <inheritdoc/>
        public override string ToString() => $"MidiSequence \"{Name}\" ({EventArray.Length} events, {DurationSeconds:0.0} s)";
    }
}
