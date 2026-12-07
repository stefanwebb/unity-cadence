// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// One track (MTrk chunk) of a <see cref="MidiFile"/>: a list of events at absolute ticks, in
    /// playback order. Events with equal ticks keep their list order, which matters (e.g. a Note Off
    /// before a Note On of the same key).
    /// </summary>
    public sealed class MidiTrack
    {
        /// <summary>The events in time order. An End of Track event, if present, is the last one.</summary>
        public readonly List<MidiEvent> Events;

        /// <summary>Creates an empty track.</summary>
        public MidiTrack() { Events = new List<MidiEvent>(); }

        /// <summary>Creates an empty track with a name (stored as a Track Name meta event at tick 0).</summary>
        public MidiTrack(string name) : this()
        {
            if (!string.IsNullOrEmpty(name)) Events.Add(MidiEvent.TextMeta(0, MetaEventType.TrackName, name));
        }

        /// <summary>The first Track Name meta event's text, or null.</summary>
        public string Name
        {
            get
            {
                foreach (var e in Events) if (e.IsMeta(MetaEventType.TrackName)) return e.Text;
                return null;
            }
        }

        /// <summary>The first Instrument Name meta event's text, or null.</summary>
        public string InstrumentName
        {
            get
            {
                foreach (var e in Events) if (e.IsMeta(MetaEventType.InstrumentName)) return e.Text;
                return null;
            }
        }

        /// <summary>Tick of the last event (the End of Track position if present), 0 if empty.</summary>
        public long EndTick
        {
            get
            {
                long t = 0;
                foreach (var e in Events) if (e.Tick > t) t = e.Tick;
                return t;
            }
        }

        /// <summary>Number of Note On events (velocity &gt; 0).</summary>
        public int NoteCount
        {
            get
            {
                var n = 0;
                foreach (var e in Events) if (e.IsNoteOn) n++;
                return n;
            }
        }

        /// <summary>Bit mask of the channels (bit 0 = channel 1) used by channel events in this track.</summary>
        public int ChannelMask
        {
            get
            {
                var m = 0;
                foreach (var e in Events) if (e.Kind == MidiEventKind.Channel) m |= 1 << e.Message.Channel;
                return m;
            }
        }

        /// <summary>Adds an event, keeping the list sorted by tick (inserted after existing events at the same tick).</summary>
        public void Add(MidiEvent e)
        {
            var i = Events.Count;
            if (i == 0 || Events[i - 1].Tick <= e.Tick)
            {
                // Keep End of Track last.
                if (i > 0 && Events[i - 1].IsEndOfTrack && !e.IsEndOfTrack)
                {
                    var eot = Events[i - 1];
                    if (eot.Tick < e.Tick) eot.Tick = e.Tick;
                    Events[i - 1] = e;
                    Events.Add(eot);
                    return;
                }
                Events.Add(e);
                return;
            }
            while (i > 0 && Events[i - 1].Tick > e.Tick) i--;
            Events.Insert(i, e);
        }

        /// <summary>Adds a channel message at a tick.</summary>
        public void Add(long tick, MidiMessage message) => Add(MidiEvent.FromMessage(tick, message));

        /// <summary>Stable-sorts the events by tick (use after adding events out of order directly to <see cref="Events"/>).</summary>
        public void Sort()
        {
            // List.Sort is unstable; do a stable merge sort via indices.
            var arr = Events.ToArray();
            var keys = new long[arr.Length];
            var idx = new int[arr.Length];
            for (var i = 0; i < arr.Length; i++) { keys[i] = arr[i].Tick; idx[i] = i; }
            Array.Sort(idx, (a, b) =>
            {
                var c = keys[a].CompareTo(keys[b]);
                if (c != 0) return c;
                // End of Track sorts after everything else at its tick.
                var ea = arr[a].IsEndOfTrack ? 1 : 0;
                var eb = arr[b].IsEndOfTrack ? 1 : 0;
                return ea != eb ? ea - eb : a.CompareTo(b);
            });
            Events.Clear();
            foreach (var i in idx) Events.Add(arr[i]);
        }

        /// <summary>
        /// Ensures the track ends with exactly one End of Track event, at or after the last event
        /// (and no earlier than <paramref name="minTick"/>). Removes stray End of Track events.
        /// </summary>
        public void NormalizeEndOfTrack(long minTick = 0)
        {
            long end = minTick;
            for (var i = Events.Count - 1; i >= 0; i--)
            {
                if (Events[i].Tick > end) end = Events[i].Tick;
                if (Events[i].IsEndOfTrack) Events.RemoveAt(i);
            }
            Events.Add(MidiEvent.EndOfTrack(end));
        }

        /// <summary>A shallow copy (events are value types; payload arrays are shared).</summary>
        public MidiTrack Clone()
        {
            var t = new MidiTrack();
            t.Events.AddRange(Events);
            return t;
        }

        /// <inheritdoc/>
        public override string ToString() => $"MidiTrack \"{Name}\" ({Events.Count} events, {NoteCount} notes)";
    }
}
