// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// A fluent API for composing music in code; produces a format-1 <see cref="MidiFile"/>.
    /// <para>
    /// <b>Positions and lengths are in beats = quarter notes</b> (double), counted from 0. Use
    /// <see cref="Bar"/> to convert a zero-based bar number (respecting time-signature changes) to beats.
    /// Channels are zero-based (0–15; channel 9 is General MIDI percussion).
    /// </para>
    /// <para>Song-wide events (tempo, time and key signatures, markers, loop points) go in a conductor
    /// track (track 0); each <see cref="Track(string,int,int)"/> adds a track with its own channel.</para>
    /// <example>
    /// <code>
    /// var song = new MidiBuilder()
    ///     .Title("Village Theme").Tempo(96).TimeSignature(4, 4)
    ///     .Marker(0, "A").LoopStart(0).LoopEnd(16).LengthBars(4);
    /// song.Track("Melody", channel: 0, program: GeneralMidiProgram.Flute)
    ///     .Melody(0, "E5:1 G5:0.5 A5:0.5 B5:2 | A5:1 G5:1 E5:2")
    ///     .Melody(8, "D5:1 E5:0.5 G5:0.5 E5:4");
    /// song.Track("Chords", 1, GeneralMidiProgram.StringEnsemble1)
    ///     .Chord(0, 4, "C").Chord(4, 4, "Am").Chord(8, 4, "F").Chord(12, 4, "G");
    /// song.DrumTrack()
    ///     .RepeatBars(0, 1, 4, d => d
    ///         .Drums("x...x...x...x...", "kick")
    ///         .Drums("....x.......x...", "snare")
    ///         .Drums("x.x.x.x.x.x.x.x.", "hat", velocity: 70));
    /// MidiFile file = song.Build();
    /// </code>
    /// </example>
    /// </summary>
    public sealed class MidiBuilder
    {
        internal struct Pending
        {
            public long Tick;
            public int Priority;
            public int Order;
            public MidiEvent Event;
        }

        private struct MeterChange
        {
            public int Bar;
            public int Numerator;
            public int Denominator;
        }

        private readonly List<Pending> _conductor = new List<Pending>();
        private readonly List<MidiTrackBuilder> _tracks = new List<MidiTrackBuilder>();
        private readonly List<MeterChange> _meters = new List<MeterChange>();
        private string _title;
        private double _lengthBeats = -1;
        private bool _hasTempo;
        private int _order;

        /// <summary>Creates a builder with the given division (ticks per quarter note).</summary>
        public MidiBuilder(int ticksPerQuarterNote = MidiFile.DefaultTicksPerQuarterNote)
        {
            TicksPerQuarterNote = Math.Max(24, Math.Min(32767, ticksPerQuarterNote));
        }

        /// <summary>Division in ticks per quarter note.</summary>
        public int TicksPerQuarterNote { get; }

        /// <summary>The tracks added so far, in order.</summary>
        public IReadOnlyList<MidiTrackBuilder> Tracks => _tracks;

        // ---- Conductor -------------------------------------------------------------------------

        /// <summary>Sets the song title (the conductor track's name).</summary>
        public MidiBuilder Title(string title)
        {
            _title = title;
            return this;
        }

        /// <summary>Sets the tempo at beat 0, in quarter notes per minute.</summary>
        public MidiBuilder Tempo(double bpm) => Tempo(0, bpm);

        /// <summary>Changes the tempo at a beat.</summary>
        public MidiBuilder Tempo(double beat, double bpm)
        {
            if (beat <= 0) _hasTempo = true;
            AddConductor(MidiEvent.TempoBpm(BeatsToTicks(beat), bpm));
            return this;
        }

        /// <summary>
        /// Sets the time signature from a zero-based bar onwards (default bar 0). Time signatures must be
        /// added in bar order; they affect <see cref="Bar"/> and the beat/bar events during playback.
        /// </summary>
        public MidiBuilder TimeSignature(int numerator, int denominator, int atBar = 0)
        {
            if (atBar < 0) atBar = 0;
            var tick = BeatsToTicks(Bar(atBar));
            _meters.RemoveAll(m => m.Bar >= atBar);
            _meters.Add(new MeterChange { Bar = atBar, Numerator = Math.Max(1, numerator), Denominator = Math.Max(1, denominator) });
            AddConductor(MidiEvent.TimeSignature(tick, numerator, denominator));
            return this;
        }

        /// <summary>Sets the key signature: <paramref name="sharpsOrFlats"/> −7..7 (negative = flats).</summary>
        public MidiBuilder KeySignature(int sharpsOrFlats, bool minor = false, double beat = 0)
        {
            AddConductor(MidiEvent.KeySignature(BeatsToTicks(beat), sharpsOrFlats, minor));
            return this;
        }

        /// <summary>Adds a marker (section name) at a beat. The sequencer reports markers to listeners.</summary>
        public MidiBuilder Marker(double beat, string name)
        {
            AddConductor(MidiEvent.TextMeta(BeatsToTicks(beat), MetaEventType.Marker, name));
            return this;
        }

        /// <summary>Adds a cue point at a beat.</summary>
        public MidiBuilder CuePoint(double beat, string text)
        {
            AddConductor(MidiEvent.TextMeta(BeatsToTicks(beat), MetaEventType.CuePoint, text));
            return this;
        }

        /// <summary>Adds a text event at a beat.</summary>
        public MidiBuilder Text(double beat, string text)
        {
            AddConductor(MidiEvent.TextMeta(BeatsToTicks(beat), MetaEventType.Text, text));
            return this;
        }

        /// <summary>Adds a lyric event at a beat (conductor track).</summary>
        public MidiBuilder Lyric(double beat, string text)
        {
            AddConductor(MidiEvent.TextMeta(BeatsToTicks(beat), MetaEventType.Lyric, text));
            return this;
        }

        /// <summary>Marks the loop start (a <c>loopStart</c> marker).</summary>
        public MidiBuilder LoopStart(double beat) => Marker(beat, "loopStart");

        /// <summary>Marks the loop end (a <c>loopEnd</c> marker).</summary>
        public MidiBuilder LoopEnd(double beat) => Marker(beat, "loopEnd");

        /// <summary>Marks a loop region with <c>loopStart</c>/<c>loopEnd</c> markers.</summary>
        public MidiBuilder Loop(double startBeat, double endBeat) => LoopStart(startBeat).LoopEnd(endBeat);

        /// <summary>Sets the song length in beats (End of Track position). Defaults to the last event.</summary>
        public MidiBuilder LengthBeats(double beats)
        {
            _lengthBeats = beats;
            return this;
        }

        /// <summary>Sets the song length to a whole number of bars.</summary>
        public MidiBuilder LengthBars(int bars) => LengthBeats(Bar(bars));

        /// <summary>Adds any meta event to the conductor track.</summary>
        public MidiBuilder ConductorEvent(double beat, byte metaType, byte[] data)
        {
            AddConductor(MidiEvent.Meta(BeatsToTicks(beat), metaType, data));
            return this;
        }

        // ---- Tracks ----------------------------------------------------------------------------

        /// <summary>Adds a track on a zero-based channel, optionally setting its program at beat 0.</summary>
        public MidiTrackBuilder Track(string name, int channel = 0, int program = -1)
        {
            var t = new MidiTrackBuilder(this, name, channel);
            _tracks.Add(t);
            if (program >= 0) t.Program(program);
            return t;
        }

        /// <summary>Adds a track with a General MIDI program.</summary>
        public MidiTrackBuilder Track(string name, int channel, GeneralMidiProgram program) => Track(name, channel, (int)program);

        /// <summary>Adds a percussion track on channel 9 (GM channel 10).</summary>
        public MidiTrackBuilder DrumTrack(string name = "Drums") => Track(name, GeneralMidi.PercussionChannel);

        // ---- Time helpers ----------------------------------------------------------------------

        /// <summary>
        /// The beat (quarter notes from the start) of a zero-based bar plus an offset in quarter notes,
        /// following the time-signature changes added so far.
        /// </summary>
        public double Bar(int bar, double quarterNotesIntoBar = 0)
        {
            double beats = 0;
            int curBar = 0, num = 4, den = 4;
            foreach (var m in _meters)
            {
                if (m.Bar > bar) break;
                beats += (m.Bar - curBar) * num * 4.0 / den;
                curBar = m.Bar;
                num = m.Numerator;
                den = m.Denominator;
            }
            beats += (bar - curBar) * num * 4.0 / den;
            return beats + quarterNotesIntoBar;
        }

        /// <summary>Length of a zero-based bar in quarter notes.</summary>
        public double BarLength(int bar) => Bar(bar + 1) - Bar(bar);

        /// <summary>Converts beats (quarter notes) to ticks.</summary>
        public long BeatsToTicks(double beats) => Math.Max(0, (long)Math.Round(beats * TicksPerQuarterNote));

        // ---- Output ----------------------------------------------------------------------------

        /// <summary>Builds the MIDI file. The builder can keep being used afterwards.</summary>
        public MidiFile Build()
        {
            var file = new MidiFile(TicksPerQuarterNote, 1);
            long end = _lengthBeats >= 0 ? BeatsToTicks(_lengthBeats) : 0;

            var conductor = new List<Pending>(_conductor.Count + 4);
            if (!string.IsNullOrEmpty(_title))
                conductor.Add(new Pending { Tick = 0, Priority = -2, Order = -2, Event = MidiEvent.TextMeta(0, MetaEventType.TrackName, _title) });
            if (!_hasTempo) conductor.Add(new Pending { Tick = 0, Priority = -1, Order = -1, Event = MidiEvent.TempoBpm(0, 120) });
            if (_meters.Count == 0 || _meters[0].Bar != 0)
                conductor.Add(new Pending { Tick = 0, Priority = -1, Order = -1, Event = MidiEvent.TimeSignature(0, 4, 4) });
            conductor.AddRange(_conductor);
            var tracks = new List<List<Pending>> { conductor };
            foreach (var t in _tracks) tracks.Add(t.Collect());

            foreach (var list in tracks) foreach (var p in list) if (p.Tick > end) end = p.Tick;

            foreach (var list in tracks)
            {
                list.Sort((a, b) =>
                {
                    var c = a.Tick.CompareTo(b.Tick);
                    if (c != 0) return c;
                    c = a.Priority.CompareTo(b.Priority);
                    return c != 0 ? c : a.Order.CompareTo(b.Order);
                });
                var track = new MidiTrack();
                foreach (var p in list)
                {
                    var e = p.Event;
                    e.Tick = p.Tick;
                    track.Events.Add(e);
                }
                track.Events.Add(MidiEvent.EndOfTrack(end));
                file.Tracks.Add(track);
            }
            return file;
        }

        /// <summary>Builds and compiles the song for playback.</summary>
        public MidiSequence BuildSequence() => Build().ToSequence();

        /// <summary>Builds and serialises the song as Standard MIDI File bytes.</summary>
        public byte[] ToBytes() => Build().ToBytes();

        internal int NextOrder() => _order++;

        private void AddConductor(MidiEvent e) =>
            _conductor.Add(new Pending { Tick = e.Tick, Priority = 0, Order = NextOrder(), Event = e });
    }
}
