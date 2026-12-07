// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Music
{
    /// <summary>A marker added to a cue from outside the MIDI file (e.g. from an asset): position and script text.</summary>
    [Serializable]
    public struct CueMarker
    {
        /// <summary>Position in ticks.</summary>
        public long Tick;

        /// <summary>Marker text in <see cref="MarkerScript"/> syntax.</summary>
        public string Text;

        /// <summary>Creates a marker.</summary>
        public CueMarker(long tick, string text)
        {
            Tick = tick;
            Text = text;
        }

        /// <summary>A marker at a zero-based bar and beat of <paramref name="sequence"/>.</summary>
        public static CueMarker AtBar(MidiSequence sequence, int bar, int beat, string text) =>
            new CueMarker(sequence.TempoMap.MusicalPositionToTicks(Math.Max(0, bar), Math.Max(0, beat)), text);
    }

    /// <summary>A marker of a compiled cue: its tick, the exact text instance the sequencer reports, and its parsed script.</summary>
    public sealed class CompiledMarker
    {
        internal CompiledMarker(long tick, string text, MarkerScript script)
        {
            Tick = tick;
            Text = text;
            Script = script;
        }

        /// <summary>Position in ticks.</summary>
        public long Tick { get; }

        /// <summary>The marker text.</summary>
        public string Text { get; }

        /// <summary>The parsed instructions.</summary>
        public MarkerScript Script { get; }

        /// <inheritdoc/>
        public override string ToString() => $"{Tick}: {Text}";
    }

    /// <summary>
    /// One piece of interactive MIDI music, compiled for the <see cref="InteractiveMusicEngine"/>: a
    /// <see cref="MidiSequence"/> plus its parsed markers (labels, decision points, hooks and actions; see
    /// <see cref="MarkerScript"/> for the syntax). Markers can come from the MIDI file and from
    /// <see cref="CueMarker"/>s added at construction (they are merged into the sequence as real Marker
    /// events, so they fire sample-accurately too).
    /// <para>Create cues on the main thread; afterwards they are immutable apart from the settings properties,
    /// which should be set before the cue is added to an engine.</para>
    /// </summary>
    public sealed class InteractiveCue
    {
        private readonly CompiledMarker[] _markers;
        private readonly long[] _decisionTicks;
        private readonly List<string> _warnings = new List<string>();

        /// <summary>
        /// Compiles a cue. Hook names are registered in <paramref name="hooks"/> (pass the engine's table);
        /// <paramref name="partResolver"/> maps part names used in marker scripts to channel masks.
        /// </summary>
        public InteractiveCue(string name, MidiSequence sequence, MusicHookTable hooks = null,
            IEnumerable<CueMarker> extraMarkers = null, Func<string, int> partResolver = null)
        {
            Name = string.IsNullOrEmpty(name) ? sequence?.Name ?? "Cue" : name;
            SourceSequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
            Sequence = extraMarkers != null ? InjectMarkers(sequence, extraMarkers) : sequence;

            var list = new List<CompiledMarker>();
            var decisions = new List<long>();
            for (var i = 0; i < Sequence.EventCount; i++)
            {
                var e = Sequence.GetEvent(i);
                if (e.Kind != MidiEventKind.Meta || (e.MetaType != MetaEventType.Marker && e.MetaType != MetaEventType.CuePoint)) continue;
                var text = Sequence.GetText(i);
                var script = MarkerScript.Parse(text, partResolver);
                if (script.HasHook && hooks != null) script.HookIndex = hooks.Register(script.HookName);
                var actions = script.Actions;
                for (var a = 0; a < actions.Length; a++)
                {
                    if (actions[a].Type == MusicActionType.SetHook && hooks != null) actions[a].TargetIndex = hooks.Register(actions[a].Target);
                }
                foreach (var err in script.Errors) _warnings.Add($"Marker \"{text}\" at tick {e.Tick}: {err}");
                list.Add(new CompiledMarker(e.Tick, text, script));
                if (script.IsDecisionPoint) decisions.Add(e.Tick);
            }
            _markers = list.ToArray();
            _decisionTicks = decisions.ToArray();

            // Resolve jump labels within this cue.
            foreach (var m in _markers)
            {
                var actions = m.Script.Actions;
                for (var a = 0; a < actions.Length; a++)
                {
                    if (actions[a].Type != MusicActionType.Jump) continue;
                    var t = FindLabel(actions[a].Target);
                    if (t < 0) _warnings.Add($"Marker \"{m.Text}\": jump target '{actions[a].Target}' not found in cue '{Name}'.");
                    actions[a].TargetTick = t;
                }
            }
        }

        /// <summary>The cue's name (unique within an engine).</summary>
        public string Name { get; }

        /// <summary>The sequence played (with any extra markers merged in).</summary>
        public MidiSequence Sequence { get; }

        /// <summary>The sequence passed to the constructor.</summary>
        public MidiSequence SourceSequence { get; }

        /// <summary>Id assigned by the engine when the cue is added (−1 before).</summary>
        public int Id { get; internal set; } = -1;

        /// <summary>Whether the cue loops (using its loop markers, or the whole song). Default true.</summary>
        public bool Loop { get; set; } = true;

        /// <summary>
        /// A short connecting piece played between two cues by a transition rule. Bridges never loop and
        /// continue to the transition's destination when they end.
        /// </summary>
        public bool IsBridge { get; set; }

        /// <summary>For a non-looping cue: the cue that follows when it ends (e.g. intro → main loop), or null.</summary>
        public string NextCue { get; set; }

        /// <summary>Label of the marker where the cue starts by default (null = the beginning).</summary>
        public string EntryMarker { get; set; }

        /// <summary>The default start tick (the entry marker, or 0).</summary>
        public long EntryTick
        {
            get
            {
                if (string.IsNullOrEmpty(EntryMarker)) return 0;
                var t = FindLabel(EntryMarker);
                return t < 0 ? 0 : t;
            }
        }

        /// <summary>All markers in time order.</summary>
        public IReadOnlyList<CompiledMarker> Markers => _markers;

        /// <summary>Ticks of the decision points in time order.</summary>
        public IReadOnlyList<long> DecisionPoints => _decisionTicks;

        /// <summary>Problems found in the marker scripts.</summary>
        public IReadOnlyList<string> Warnings => _warnings;

        /// <summary>Song length in ticks.</summary>
        public long LengthTicks => Sequence.LengthTicks;

        /// <summary>
        /// The tick of the first marker whose label (or whole text) equals <paramref name="label"/>
        /// (case-insensitive), or −1. Does not allocate.
        /// </summary>
        public long FindLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return -1;
            for (var i = 0; i < _markers.Length; i++)
            {
                var m = _markers[i];
                if (string.Equals(m.Script.Label, label, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Text, label, StringComparison.OrdinalIgnoreCase)) return m.Tick;
            }
            return -1;
        }

        /// <summary>
        /// The first decision point strictly after <paramref name="afterTick"/> (with a <paramref name="group"/>,
        /// only decision points of that group; without one, any decision point), or −1. No allocation.
        /// </summary>
        public long NextDecisionTick(long afterTick, string group = null)
        {
            for (var i = 0; i < _markers.Length; i++)
            {
                var m = _markers[i];
                if (m.Tick <= afterTick || !m.Script.IsDecisionPoint) continue;
                if (GroupMatches(m.Script, group)) return m.Tick;
            }
            return -1;
        }

        /// <summary>The first decision point at or after <paramref name="fromTick"/> (group-filtered), or −1.</summary>
        public long FirstDecisionTick(long fromTick, string group = null) => NextDecisionTick(fromTick - 1, group);

        /// <summary>True if the cue has at least one decision point matching <paramref name="group"/>.</summary>
        public bool HasDecisionPoints(string group = null) => FirstDecisionTick(0, group) >= 0;

        /// <summary>The compiled marker at <paramref name="tick"/> with exactly this text (reference or value), or null. No allocation.</summary>
        public CompiledMarker FindMarker(long tick, string text)
        {
            int lo = 0, hi = _markers.Length;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (_markers[mid].Tick < tick) lo = mid + 1; else hi = mid;
            }
            for (var i = lo; i < _markers.Length && _markers[i].Tick == tick; i++)
                if (ReferenceEquals(_markers[i].Text, text)) return _markers[i];
            for (var i = lo; i < _markers.Length && _markers[i].Tick == tick; i++)
                if (string.Equals(_markers[i].Text, text, StringComparison.Ordinal)) return _markers[i];
            return null;
        }

        /// <summary>Maps a position in another cue to this cue according to <paramref name="mapping"/> (see <see cref="MusicPositionMath"/>).</summary>
        public long MapPositionFrom(MidiSequence source, long sourceTick, PositionMapping mapping, long entryTick) =>
            MusicPositionMath.MapTick(source, sourceTick, Sequence, mapping, entryTick, Loop);

        private static bool GroupMatches(MarkerScript s, string group) =>
            string.IsNullOrEmpty(group) || string.Equals(s.DecisionGroup, group, StringComparison.OrdinalIgnoreCase);

        /// <summary>Returns a copy of <paramref name="sequence"/> with extra Marker events merged in (placed first at their tick).</summary>
        public static MidiSequence InjectMarkers(MidiSequence sequence, IEnumerable<CueMarker> markers)
        {
            var extra = new List<CueMarker>();
            foreach (var m in markers) if (!string.IsNullOrEmpty(m.Text)) extra.Add(m);
            if (extra.Count == 0) return sequence;
            extra.Sort((a, b) => a.Tick.CompareTo(b.Tick));
            var events = new List<MidiEvent>(sequence.EventCount + extra.Count);
            var k = 0;
            for (var i = 0; i < sequence.EventCount; i++)
            {
                var e = sequence.GetEvent(i);
                while (k < extra.Count && extra[k].Tick <= e.Tick)
                {
                    events.Add(MidiEvent.TextMeta(Math.Max(0, extra[k].Tick), MetaEventType.Marker, extra[k].Text));
                    k++;
                }
                events.Add(e);
            }
            // Markers past the end extend the song.
            for (; k < extra.Count; k++) events.Add(MidiEvent.TextMeta(extra[k].Tick, MetaEventType.Marker, extra[k].Text));
            return new MidiSequence(sequence.TicksPerQuarterNote, events, sequence.Name);
        }

        /// <inheritdoc/>
        public override string ToString() => $"Cue \"{Name}\" ({_markers.Length} markers, {_decisionTicks.Length} decision points)";
    }
}
