// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// Writes the events of one track of a <see cref="MidiBuilder"/>. Every method returns the builder
    /// so calls chain. Positions and lengths are in beats (quarter notes); inside
    /// <see cref="Repeat"/>, <see cref="RepeatBars"/>, <see cref="At"/> and <see cref="AtBar"/> blocks
    /// positions are relative to the block's start.
    /// </summary>
    public sealed class MidiTrackBuilder
    {
        private readonly MidiBuilder _song;
        private readonly List<MidiBuilder.Pending> _events = new List<MidiBuilder.Pending>();
        private double _offset;
        private int _transpose;

        internal MidiTrackBuilder(MidiBuilder song, string name, int channel)
        {
            _song = song;
            Name = name;
            Channel = channel & 15;
            if (!string.IsNullOrEmpty(name)) AddMeta(0, MetaEventType.TrackName, name, -2, absolute: true);
        }

        /// <summary>The song this track belongs to.</summary>
        public MidiBuilder Song => _song;

        /// <summary>Track name.</summary>
        public string Name { get; }

        /// <summary>Zero-based MIDI channel of the track's events. May be changed between calls.</summary>
        public int Channel { get; set; }

        /// <summary>Velocity used by overloads that do not take one. Default 100.</summary>
        public int DefaultVelocity { get; set; } = 100;

        /// <summary>
        /// Fraction of each note's written length that actually sounds in <see cref="Melody"/> and in
        /// <see cref="Arpeggio"/> without an explicit note length (1 = legato). Default 0.95. Drum step patterns
        /// (<c>Drums</c>, <see cref="DrumPattern"/>) ignore it: their hits always last half a step.
        /// </summary>
        public double Gate { get; set; } = 0.95;

        /// <summary>Starts another track on the same song (for chaining).</summary>
        public MidiTrackBuilder Track(string name, int channel = 0, int program = -1) => _song.Track(name, channel, program);

        /// <summary>Starts another track with a General MIDI program.</summary>
        public MidiTrackBuilder Track(string name, int channel, GeneralMidiProgram program) => _song.Track(name, channel, program);

        /// <summary>Starts a drum track on the same song.</summary>
        public MidiTrackBuilder DrumTrack(string name = "Drums") => _song.DrumTrack(name);

        /// <summary>Builds the whole song.</summary>
        public MidiFile Build() => _song.Build();

        /// <summary>The beat of a zero-based bar (absolute; see <see cref="MidiBuilder.Bar"/>).</summary>
        public double Bar(int bar, double quarterNotesIntoBar = 0) => _song.Bar(bar, quarterNotesIntoBar);

        // ---- Notes ----------------------------------------------------------------------------

        /// <summary>A note at <paramref name="beat"/> lasting <paramref name="length"/> beats.</summary>
        public MidiTrackBuilder Note(double beat, double length, int pitch, int velocity = -1)
        {
            pitch += _transpose;
            if (pitch < 0 || pitch > 127) return this;
            var vel = Clamp(velocity < 0 ? DefaultVelocity : velocity, 1, 127);
            var on = Ticks(beat);
            var off = Math.Max(on + 1, Ticks(beat + length));
            Add(on, 3, MidiMessage.NoteOn(Channel, pitch, vel));
            Add(off, 1, MidiMessage.NoteOff(Channel, pitch, 0));
            return this;
        }

        /// <summary>A note by name ("C4", "F#3").</summary>
        public MidiTrackBuilder Note(double beat, double length, string pitch, int velocity = -1) =>
            Note(beat, length, NoteName.Parse(pitch), velocity);

        /// <summary>A drum hit (General MIDI key) of length 0.25 beats.</summary>
        public MidiTrackBuilder Hit(double beat, GeneralMidiDrum drum, int velocity = -1) =>
            Note(beat, 0.25, (int)drum - _transpose, velocity);

        /// <summary>Several notes starting together.</summary>
        public MidiTrackBuilder Chord(double beat, double length, int[] pitches, int velocity = -1)
        {
            foreach (var p in pitches) Note(beat, length, p, velocity);
            return this;
        }

        /// <summary>
        /// A chord from a symbol ("C", "Am7", "F#dim", "G/B"; root octave 4 unless <paramref name="octave"/>
        /// is given) or a note list ("C4 E4 G4" or "C4+E4+G4").
        /// </summary>
        public MidiTrackBuilder Chord(double beat, double length, string chord, int velocity = -1, int octave = 4) =>
            Chord(beat, length, ParseChordOrNotes(chord, octave), velocity);

        /// <summary>A chord built from a root and quality, optionally inverted.</summary>
        public MidiTrackBuilder Chord(double beat, double length, int root, ChordQuality quality, int inversion = 0, int velocity = -1) =>
            Chord(beat, length, Midi.Chord.Build(root, quality, inversion), velocity);

        /// <summary>
        /// Writes a melody from a compact notation, starting at <paramref name="startBeat"/>. Tokens are
        /// separated by spaces: <c>pitch[:length[:velocity]]</c> where pitch is a note name ("C4", "Bb3"),
        /// a chord of names joined by '+' ("C4+E4+G4"), or a rest ("r", "-", "_"); length is in beats
        /// ("0.5", "1/3"), defaulting to the previous token's length (initially 1); '|' is ignored (use it
        /// for bar lines). Example: <c>"C4:0.5 D4 E4 F4 G4:2 r:1 | E4:1/3 F4 G4"</c>.
        /// </summary>
        public MidiTrackBuilder Melody(double startBeat, string notation, int velocity = -1)
        {
            var beat = startBeat;
            double length = 1;
            foreach (var raw in notation.Split(new[] { ' ', '\t', '\n', '\r', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw == "|") continue;
                var parts = raw.Split(':');
                if (parts.Length > 1 && parts[1].Length > 0) length = ParseLength(parts[1]);
                var vel = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : velocity;
                var p = parts[0];
                if (p != "r" && p != "R" && p != "-" && p != "_")
                {
                    foreach (var n in p.Split('+')) Note(beat, length * Gate, NoteName.Parse(n), vel);
                }
                beat += length;
            }
            return this;
        }

        /// <summary>
        /// An arpeggio: plays <paramref name="count"/> notes cycling through <paramref name="pitches"/>
        /// every <paramref name="stepBeats"/>, each lasting <paramref name="noteLength"/> beats
        /// (default: the step × <see cref="Gate"/>).
        /// </summary>
        public MidiTrackBuilder Arpeggio(double beat, double stepBeats, int[] pitches, int count, double noteLength = -1, int velocity = -1)
        {
            if (pitches == null || pitches.Length == 0) return this;
            var len = noteLength > 0 ? noteLength : stepBeats * Gate;
            for (var i = 0; i < count; i++) Note(beat + i * stepBeats, len, pitches[i % pitches.Length], velocity);
            return this;
        }

        /// <summary>
        /// A step pattern on one key: each character is one step of <paramref name="stepBeats"/>
        /// (default a 16th note). 'x' = hit at <paramref name="velocity"/>, 'X' = accent (127),
        /// 'o' = ghost note (half velocity), '.', '-' or '_' = rest; spaces and '|' are ignored.
        /// Works for any instrument, not only drums.
        /// </summary>
        public MidiTrackBuilder Drums(string pattern, int key, double startBeat = 0, double stepBeats = 0.25, int velocity = -1)
        {
            var vel = velocity < 0 ? DefaultVelocity : velocity;
            var step = 0;
            foreach (var c in pattern)
            {
                if (c == ' ' || c == '|') continue;
                var beat = startBeat + step * stepBeats;
                switch (c)
                {
                    case 'x': Note(beat, stepBeats * 0.5, key - _transpose, vel); break;
                    case 'X': Note(beat, stepBeats * 0.5, key - _transpose, 127); break;
                    case 'o': Note(beat, stepBeats * 0.5, key - _transpose, Math.Max(1, vel / 2)); break;
                }
                step++;
            }
            return this;
        }

        /// <summary>A step pattern on a drum named by alias ("kick", "snare", "hat", "openhat", "crash"...), GM name or note name.</summary>
        public MidiTrackBuilder Drums(string pattern, string drum, double startBeat = 0, double stepBeats = 0.25, int velocity = -1) =>
            Drums(pattern, GeneralMidi.GetDrumKey(drum), startBeat, stepBeats, velocity);

        /// <summary>A step pattern on a General MIDI drum.</summary>
        public MidiTrackBuilder Drums(string pattern, GeneralMidiDrum drum, double startBeat = 0, double stepBeats = 0.25, int velocity = -1) =>
            Drums(pattern, (int)drum, startBeat, stepBeats, velocity);

        /// <summary>
        /// Several step patterns at once, e.g.
        /// <c>DrumPattern(0, 0.25, ("kick", "x...x..."), ("hat", "x.x.x.x."))</c>.
        /// </summary>
        public MidiTrackBuilder DrumPattern(double startBeat, double stepBeats, params (string drum, string pattern)[] lines)
        {
            foreach (var (drum, pattern) in lines) Drums(pattern, drum, startBeat, stepBeats);
            return this;
        }

        // ---- Structure ------------------------------------------------------------------------

        /// <summary>
        /// Runs <paramref name="body"/> <paramref name="times"/> times, shifting it by
        /// <paramref name="everyBeats"/> each time. Positions inside the body are relative.
        /// </summary>
        public MidiTrackBuilder Repeat(int times, double everyBeats, Action<MidiTrackBuilder> body)
        {
            for (var i = 0; i < times; i++) At(i * everyBeats, body);
            return this;
        }

        /// <summary>
        /// Repeats a pattern of <paramref name="barsPerRepeat"/> bars <paramref name="times"/> times starting
        /// at zero-based bar <paramref name="startBar"/> (respecting time-signature changes). Positions inside
        /// the body are relative to each repetition's first bar.
        /// </summary>
        public MidiTrackBuilder RepeatBars(int startBar, int barsPerRepeat, int times, Action<MidiTrackBuilder> body)
        {
            for (var i = 0; i < times; i++) AtAbsolute(_song.Bar(startBar + i * barsPerRepeat), body);
            return this;
        }

        /// <summary>Runs <paramref name="body"/> with positions shifted by <paramref name="beatOffset"/> (relative to the current block).</summary>
        public MidiTrackBuilder At(double beatOffset, Action<MidiTrackBuilder> body)
        {
            var saved = _offset;
            _offset += beatOffset;
            try { body(this); }
            finally { _offset = saved; }
            return this;
        }

        /// <summary>Runs <paramref name="body"/> with positions relative to the start of a zero-based bar.</summary>
        public MidiTrackBuilder AtBar(int bar, Action<MidiTrackBuilder> body) => AtAbsolute(_song.Bar(bar), body);

        /// <summary>Runs <paramref name="body"/> with every note transposed by <paramref name="semitones"/>.</summary>
        public MidiTrackBuilder Transposed(int semitones, Action<MidiTrackBuilder> body)
        {
            var saved = _transpose;
            _transpose += semitones;
            try { body(this); }
            finally { _transpose = saved; }
            return this;
        }

        private MidiTrackBuilder AtAbsolute(double beat, Action<MidiTrackBuilder> body)
        {
            var saved = _offset;
            _offset = beat;
            try { body(this); }
            finally { _offset = saved; }
            return this;
        }

        // ---- Controllers ----------------------------------------------------------------------

        /// <summary>A program change (zero-based program).</summary>
        public MidiTrackBuilder Program(int program, double beat = 0)
        {
            Add(Ticks(beat), 2, MidiMessage.ProgramChange(Channel, program));
            return this;
        }

        /// <summary>A General MIDI program change.</summary>
        public MidiTrackBuilder Program(GeneralMidiProgram program, double beat = 0) => Program((int)program, beat);

        /// <summary>Bank select (CC 0 and CC 32). Follow it with a <see cref="Program(int,double)"/>.</summary>
        public MidiTrackBuilder Bank(int msb, int lsb = 0, double beat = 0)
        {
            var t = Ticks(beat);
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.BankSelectMsb, msb));
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.BankSelectLsb, lsb));
            return this;
        }

        /// <summary>A control change.</summary>
        public MidiTrackBuilder CC(double beat, int controller, int value)
        {
            Add(Ticks(beat), 2, MidiMessage.ControlChange(Channel, controller, Clamp(value, 0, 127)));
            return this;
        }

        /// <summary>Channel volume (CC 7).</summary>
        public MidiTrackBuilder Volume(double beat, int value) => CC(beat, MidiController.Volume, value);

        /// <summary>Expression (CC 11).</summary>
        public MidiTrackBuilder Expression(double beat, int value) => CC(beat, MidiController.Expression, value);

        /// <summary>Pan (CC 10): 0 = left, 64 = centre, 127 = right.</summary>
        public MidiTrackBuilder Pan(double beat, int value) => CC(beat, MidiController.Pan, value);

        /// <summary>Modulation wheel (CC 1).</summary>
        public MidiTrackBuilder Modulation(double beat, int value) => CC(beat, MidiController.ModulationWheel, value);

        /// <summary>Reverb send (CC 91).</summary>
        public MidiTrackBuilder Reverb(double beat, int value) => CC(beat, MidiController.ReverbSend, value);

        /// <summary>Chorus send (CC 93).</summary>
        public MidiTrackBuilder Chorus(double beat, int value) => CC(beat, MidiController.ChorusSend, value);

        /// <summary>Sustain pedal (CC 64) down or up.</summary>
        public MidiTrackBuilder Sustain(double beat, bool down) => CC(beat, MidiController.Sustain, down ? 127 : 0);

        /// <summary>
        /// A controller sweep from <paramref name="from"/> to <paramref name="to"/> between two beats in
        /// <paramref name="steps"/> steps (both ends included).
        /// </summary>
        public MidiTrackBuilder CCRamp(double startBeat, double endBeat, int controller, int from, int to, int steps = 16)
        {
            steps = Math.Max(1, steps);
            for (var i = 0; i <= steps; i++)
            {
                var t = (double)i / steps;
                CC(startBeat + (endBeat - startBeat) * t, controller, (int)Math.Round(from + (to - from) * t));
            }
            return this;
        }

        /// <summary>Pitch bend, 14-bit 0–16383 (8192 = centre).</summary>
        public MidiTrackBuilder PitchBend(double beat, int value14)
        {
            Add(Ticks(beat), 2, MidiMessage.PitchBend(Channel, value14));
            return this;
        }

        /// <summary>Pitch bend in semitones, given the channel's bend range (default ±2).</summary>
        public MidiTrackBuilder PitchBendSemitones(double beat, double semitones, double range = 2) =>
            PitchBend(beat, 8192 + (int)Math.Round(semitones / Math.Max(0.01, range) * 8192));

        /// <summary>A pitch-bend sweep in semitones (e.g. a slide), both ends included.</summary>
        public MidiTrackBuilder PitchBendRamp(double startBeat, double endBeat, double fromSemitones, double toSemitones, int steps = 16, double range = 2)
        {
            steps = Math.Max(1, steps);
            for (var i = 0; i <= steps; i++)
            {
                var t = (double)i / steps;
                PitchBendSemitones(startBeat + (endBeat - startBeat) * t, fromSemitones + (toSemitones - fromSemitones) * t, range);
            }
            return this;
        }

        /// <summary>Sets the pitch-bend range in semitones (RPN 0), then deselects the RPN.</summary>
        public MidiTrackBuilder PitchBendRange(double beat, int semitones)
        {
            var t = Ticks(beat);
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.RpnMsb, 0));
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.RpnLsb, 0));
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.DataEntryMsb, Clamp(semitones, 0, 127)));
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.DataEntryLsb, 0));
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.RpnMsb, 127));
            Add(t, 2, MidiMessage.ControlChange(Channel, MidiController.RpnLsb, 127));
            return this;
        }

        /// <summary>Any channel message at a beat (the message's own channel is used).</summary>
        public MidiTrackBuilder Message(double beat, MidiMessage message)
        {
            var prio = message.IsNoteOn ? 3 : message.IsNoteOff ? 1 : 2;
            Add(Ticks(beat), prio, message);
            return this;
        }

        /// <summary>A SysEx message (complete, starting with 0xF0).</summary>
        public MidiTrackBuilder SysEx(double beat, byte[] message)
        {
            var t = Ticks(beat);
            var e = MidiEvent.SysExMessage(t, message);
            _events.Add(new MidiBuilder.Pending { Tick = t, Priority = 0, Order = _song.NextOrder(), Event = e });
            return this;
        }

        // ---- Meta ------------------------------------------------------------------------------

        /// <summary>A text event on this track.</summary>
        public MidiTrackBuilder Text(double beat, string text) => AddMeta(beat, MetaEventType.Text, text, 0);

        /// <summary>A lyric event on this track.</summary>
        public MidiTrackBuilder Lyric(double beat, string text) => AddMeta(beat, MetaEventType.Lyric, text, 0);

        /// <summary>A marker on this track (song-wide markers usually go on the conductor: <see cref="MidiBuilder.Marker"/>).</summary>
        public MidiTrackBuilder Marker(double beat, string name) => AddMeta(beat, MetaEventType.Marker, name, 0);

        /// <summary>A cue point on this track.</summary>
        public MidiTrackBuilder CuePoint(double beat, string text) => AddMeta(beat, MetaEventType.CuePoint, text, 0);

        /// <summary>An Instrument Name meta event.</summary>
        public MidiTrackBuilder InstrumentName(string name) => AddMeta(0, MetaEventType.InstrumentName, name, -1, absolute: true);

        // ---- Internals -------------------------------------------------------------------------

        internal List<MidiBuilder.Pending> Collect() => new List<MidiBuilder.Pending>(_events);

        private long Ticks(double beat) => _song.BeatsToTicks(_offset + beat);

        private void Add(long tick, int priority, MidiMessage message) =>
            _events.Add(new MidiBuilder.Pending { Tick = tick, Priority = priority, Order = _song.NextOrder(), Event = MidiEvent.FromMessage(tick, message) });

        private MidiTrackBuilder AddMeta(double beat, byte type, string text, int priority, bool absolute = false)
        {
            var t = absolute ? _song.BeatsToTicks(beat) : Ticks(beat);
            _events.Add(new MidiBuilder.Pending { Tick = t, Priority = priority, Order = _song.NextOrder(), Event = MidiEvent.TextMeta(t, type, text) });
            return this;
        }

        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        private static double ParseLength(string s)
        {
            var slash = s.IndexOf('/');
            if (slash > 0)
                return double.Parse(s.Substring(0, slash), CultureInfo.InvariantCulture) / double.Parse(s.Substring(slash + 1), CultureInfo.InvariantCulture);
            return double.Parse(s, CultureInfo.InvariantCulture);
        }

        private static int[] ParseChordOrNotes(string chord, int octave)
        {
            chord = chord.Trim();
            var plus = chord.IndexOf('+');
            if (chord.IndexOf(' ') >= 0 || (plus > 0 && plus < chord.Length - 1))
            {
                var parts = chord.Split(new[] { ' ', '+' }, StringSplitOptions.RemoveEmptyEntries);
                var notes = new int[parts.Length];
                for (var i = 0; i < parts.Length; i++) notes[i] = NoteName.Parse(parts[i]);
                return notes;
            }
            try { return Midi.Chord.Parse(chord, octave); }
            catch (FormatException)
            {
                if (NoteName.TryParse(chord, out var single)) return new[] { single };
                throw;
            }
        }
    }
}
