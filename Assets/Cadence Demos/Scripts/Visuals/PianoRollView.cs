// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// A scrolling piano roll of a <see cref="MidiSequence"/>: notes flow right-to-left past a playhead,
    /// coloured by channel, lit while sounding; a keyboard on the left lights notes from the live activity
    /// snapshot; bar lines, loop region and markers are drawn behind.
    /// </summary>
    public sealed class PianoRollView : VisualElement
    {
        /// <summary>A precomputed note.</summary>
        public struct Note
        {
            /// <summary>Start tick.</summary>
            public long Start;
            /// <summary>End tick.</summary>
            public long End;
            /// <summary>Zero-based channel.</summary>
            public int Channel;
            /// <summary>MIDI note.</summary>
            public int Key;
            /// <summary>Velocity.</summary>
            public int Velocity;
        }

        private static readonly bool[] s_black = { false, true, false, true, false, false, true, false, true, false, true, false };
        private readonly List<Note> _notes = new List<Note>();
        private readonly List<(long tick, string name)> _markers = new List<(long, string)>();
        private MidiSequence _seq;
        private int _low = 36, _high = 96;

        /// <summary>Current playhead tick (set every frame).</summary>
        public double Tick;
        /// <summary>Beats visible across the width.</summary>
        public float BeatsVisible = 16f;
        /// <summary>Playhead position as a fraction of the roll width.</summary>
        public float PlayheadX = 0.28f;
        /// <summary>Live activity (for the keyboard).</summary>
        public MidiActivitySnapshot Activity;
        /// <summary>Per-channel audible flag (muted/solo-silenced channels are dimmed).</summary>
        public readonly bool[] Audible = new bool[16];

        /// <summary>The notes of the loaded sequence.</summary>
        public IReadOnlyList<Note> Notes => _notes;

        /// <summary>Creates the view.</summary>
        public PianoRollView()
        {
            style.flexGrow = 1;
            style.minHeight = 160;
            for (var i = 0; i < 16; i++) Audible[i] = true;
            generateVisualContent += Draw;
            schedule.Execute(MarkDirtyRepaint).Every(16);
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Loads (and analyses) a sequence.</summary>
        public void SetSequence(MidiSequence seq)
        {
            _seq = seq;
            _notes.Clear();
            _markers.Clear();
            if (seq == null) return;
            var open = new Stack<Note>[16 * 128];
            int lo = 127, hi = 0;
            for (var i = 0; i < seq.EventCount; i++)
            {
                var e = seq.GetEvent(i);
                if (e.Kind == MidiEventKind.Meta && e.MetaType == MetaEventType.Marker)
                {
                    var name = seq.GetText(i);
                    if (!string.IsNullOrEmpty(name) && !name.StartsWith("loop")) _markers.Add((e.Tick, name));
                    continue;
                }
                if (e.Kind != MidiEventKind.Channel) continue;
                var m = e.Message;
                if (m.IsNoteOn)
                {
                    var idx = m.Channel * 128 + m.Data1;
                    (open[idx] ?? (open[idx] = new Stack<Note>())).Push(new Note { Start = e.Tick, Channel = m.Channel, Key = m.Data1, Velocity = m.Data2 });
                }
                else if (m.IsNoteOff)
                {
                    var idx = m.Channel * 128 + m.Data1;
                    if (open[idx] == null || open[idx].Count == 0) continue;
                    var n = open[idx].Pop();
                    n.End = e.Tick;
                    _notes.Add(n);
                    if (n.Channel != GeneralMidi.PercussionChannel)
                    {
                        lo = Mathf.Min(lo, n.Key);
                        hi = Mathf.Max(hi, n.Key);
                    }
                }
            }
            _notes.Sort((a, b) => a.Start.CompareTo(b.Start));
            if (hi < lo) { lo = 48; hi = 84; }
            _low = Mathf.Max(0, lo - 3);
            _high = Mathf.Min(127, hi + 3);
            if (_high - _low < 24) { var mid = (_high + _low) / 2; _low = mid - 12; _high = mid + 12; }
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 50 || r.height < 30) return;
            const float kbW = 44f;
            var rollW = r.width - kbW;
            var drumRows = 1.5f;
            var keys = _high - _low + 1;
            var rowH = r.height / (keys + drumRows * 2f);
            var drumH = rowH * drumRows * 2f;
            var tpq = _seq != null ? _seq.TicksPerQuarterNote : 480;
            var ticksVisible = BeatsVisible * tpq;
            var pxPerTick = rollW / ticksVisible;
            var startTick = Tick - PlayheadX * ticksVisible;
            float X(double tick) => kbW + (float)((tick - startTick) * pxPerTick);
            float Y(int key) => (_high - key) * rowH;

            Gfx.Begin();
            Gfx.Rect(0, 0, r.width, r.height, new Color(0.03f, 0.02f, 0.08f, 0.88f));
            // Pitch rows: darker for black keys.
            for (var k = _low; k <= _high; k++)
                if (s_black[k % 12]) Gfx.Rect(kbW, Y(k), rollW, rowH, new Color(1f, 1f, 1f, 0.025f));
                else if (k % 12 == 0) Gfx.Rect(kbW, Y(k) + rowH - 1, rollW, 1, new Color(0.65f, 0.55f, 0.98f, 0.12f));
            Gfx.Rect(kbW, r.height - drumH, rollW, drumH, new Color(1f, 1f, 1f, 0.03f));

            if (_seq != null)
            {
                var map = _seq.TempoMap;
                // Loop region.
                if (_seq.HasLoopPoints)
                {
                    var ls = _seq.LoopStartTick;
                    var le = _seq.LoopEndTick > 0 ? _seq.LoopEndTick : _seq.LengthTicks;
                    var x0 = Mathf.Max(kbW, X(ls));
                    var x1 = Mathf.Min(r.width, X(le));
                    if (x1 > x0) Gfx.Rect(x0, 0, x1 - x0, 3, Gfx.A(DemoUI.Good, 0.5f));
                    if (X(ls) >= kbW && X(ls) <= r.width) Gfx.Rect(X(ls), 0, 2, r.height, Gfx.A(DemoUI.Good, 0.6f));
                    if (X(le) >= kbW && X(le) <= r.width) Gfx.Rect(X(le) - 2, 0, 2, r.height, Gfx.A(DemoUI.Good, 0.6f));
                }
                // Bar and beat lines.
                var firstBar = Mathf.Max(0, map.TicksToMusicalPosition((long)Mathf.Max(0f, (float)startTick)).Bar);
                for (var bar = firstBar; bar < firstBar + 64; bar++)
                {
                    var t = map.BarToTicks(bar);
                    var x = X(t);
                    if (x > r.width) break;
                    if (x >= kbW) Gfx.Rect(x, 0, 1, r.height, new Color(0.65f, 0.55f, 0.98f, 0.28f));
                    var tpb = map.TicksPerBeatAt(t);
                    var beats = map.TimeSignatureAt(t).Numerator;
                    for (var b = 1; b < beats; b++)
                    {
                        var bx = X(t + b * tpb);
                        if (bx >= kbW && bx <= r.width) Gfx.Rect(bx, 0, 1, r.height, new Color(0.65f, 0.55f, 0.98f, 0.08f));
                    }
                }
                foreach (var (tick, _) in _markers)
                {
                    var x = X(tick);
                    if (x >= kbW && x <= r.width) Gfx.Rect(x, 0, 3, r.height, Gfx.A(DemoUI.Amber, 0.45f));
                }

                // Notes.
                var endTick = startTick + ticksVisible;
                foreach (var n in _notes)
                {
                    if (n.Start > endTick) break;
                    if (n.End < startTick) continue;
                    var x0 = Mathf.Max(kbW, X(n.Start));
                    var x1 = Mathf.Min(r.width, X(n.End));
                    if (x1 <= x0) x1 = x0 + 2;
                    var c = DemoUI.ChannelColors[n.Channel & 15];
                    var playing = Tick >= n.Start && Tick < n.End;
                    var alpha = Audible[n.Channel] ? (playing ? 1f : 0.55f + n.Velocity / 127f * 0.25f) : 0.12f;
                    if (n.Channel == GeneralMidi.PercussionChannel)
                    {
                        var y = r.height - drumH + ((n.Key * 7) % 5) / 5f * (drumH - 6) + 1;
                        Gfx.Rect(x0, y, 5, 5, Gfx.A(c, alpha));
                        if (playing && Audible[n.Channel]) Gfx.Rect(x0 - 2, y - 2, 9, 9, Gfx.A(Color.white, 0.5f));
                        continue;
                    }
                    if (n.Key < _low || n.Key > _high) continue;
                    var ny = Y(n.Key);
                    if (playing && Audible[n.Channel]) Gfx.Rect(x0 - 2, ny - 2, x1 - x0 + 4, rowH + 4, Gfx.A(c, 0.35f));
                    Gfx.Rect(x0, ny + 0.5f, x1 - x0 - 1, Mathf.Max(1f, rowH - 1f), Gfx.A(playing ? Color.Lerp(c, Color.white, 0.45f) : c, alpha));
                }
            }

            // Playhead.
            var px = kbW + PlayheadX * rollW;
            Gfx.Rect(px - 3, 0, 7, r.height, new Color(1f, 1f, 1f, 0.08f));
            Gfx.Rect(px - 1, 0, 2, r.height, new Color(1f, 1f, 1f, 0.85f));

            // Keyboard.
            Gfx.Rect(0, 0, kbW, r.height, new Color(0.06f, 0.04f, 0.12f, 1f));
            for (var k = _low; k <= _high; k++)
            {
                var y = Y(k);
                var black = s_black[k % 12];
                var lit = false;
                var litColor = DemoUI.Amber;
                if (Activity != null)
                    for (var ch = 0; ch < 16; ch++)
                        if (ch != GeneralMidi.PercussionChannel && Activity.IsNoteOn(ch, k)) { lit = true; litColor = DemoUI.ChannelColors[ch]; break; }
                var baseC = black ? new Color(0.15f, 0.12f, 0.25f) : new Color(0.85f, 0.83f, 0.93f);
                Gfx.Rect(black ? 0 : 0, y + 0.5f, black ? kbW * 0.62f : kbW - 2, Mathf.Max(1f, rowH - 1f), lit ? litColor : baseC);
            }
            Gfx.Rect(0, r.height - drumH, kbW - 2, drumH, new Color(0.2f, 0.16f, 0.3f));
            Gfx.End(mgc);
        }
    }
}
