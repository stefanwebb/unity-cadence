// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// A loop-shaped music timeline: bars and beats of the current cue/segment, decision points (amber),
    /// the playhead, and scheduled events (queued transitions, stingers) as coloured flags.
    /// </summary>
    public sealed class MusicTimelineView : VisualElement
    {
        /// <summary>A scheduled event to mark.</summary>
        public struct Flag
        {
            /// <summary>Position in bars (fractional).</summary>
            public float Bar;
            /// <summary>Colour.</summary>
            public Color Color;
        }

        /// <summary>Bars in the cue.</summary>
        public int Bars = 16;
        /// <summary>Beats per bar.</summary>
        public int BeatsPerBar = 4;
        /// <summary>Playhead in bars (fractional).</summary>
        public float Playhead;
        /// <summary>Decision points in bars.</summary>
        public readonly List<float> DecisionPoints = new List<float>();
        /// <summary>Scheduled events.</summary>
        public readonly List<Flag> Flags = new List<Flag>();
        /// <summary>Beat pulse 0..1 for the playhead glow.</summary>
        public float Pulse;

        private readonly List<Label> _barLabels = new List<Label>();
        private int _labelBars = -1;

        /// <summary>Creates the view.</summary>
        public MusicTimelineView()
        {
            style.height = 70;
            style.flexShrink = 0;
            generateVisualContent += Draw;
            schedule.Execute(() =>
            {
                if (_labelBars != Bars) RebuildLabels();
                MarkDirtyRepaint();
            }).Every(16);
            RegisterCallback<GeometryChangedEvent>(_ => RebuildLabels());
            pickingMode = PickingMode.Ignore;
        }

        private void RebuildLabels()
        {
            foreach (var l in _barLabels) l.RemoveFromHierarchy();
            _barLabels.Clear();
            _labelBars = Bars;
            var w = contentRect.width;
            if (float.IsNaN(w) || w < 10 || Bars <= 0) return;
            var step = Bars > 24 ? 4 : Bars > 12 ? 2 : 1;
            for (var b = 0; b < Bars; b += step)
            {
                var l = DemoUI.NoPick(new Label((b + 1).ToString()));
                l.style.position = Position.Absolute;
                l.style.left = b / (float)Bars * w + 3;
                l.style.top = 0;
                l.style.fontSize = 10;
                l.style.color = DemoUI.Muted;
                Add(l);
                _barLabels.Add(l);
            }
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 10 || Bars <= 0) return;
            var top = 16f;
            var h = r.height - top - 4;
            var bw = r.width / Bars;
            Gfx.Begin();
            for (var b = 0; b < Bars; b++)
            {
                Gfx.Rect(b * bw, top, bw - 1, h, b % 2 == 0 ? new Color(1f, 1f, 1f, 0.06f) : new Color(1f, 1f, 1f, 0.035f));
                for (var k = 1; k < BeatsPerBar; k++) Gfx.Rect(b * bw + k * bw / BeatsPerBar, top + h * 0.7f, 1, h * 0.3f, new Color(1f, 1f, 1f, 0.12f));
            }
            // Progress fill.
            var px = Mathf.Repeat(Playhead, Bars) / Bars * r.width;
            Gfx.RectH(new Rect(0, top + h - 4, px, 4), Gfx.A(DemoUI.Violet, 0.6f), DemoUI.VioletLight);
            foreach (var d in DecisionPoints)
            {
                var x = d / Bars * r.width;
                Gfx.Rect(x - 1, top - 4, 3, h + 4, Gfx.A(DemoUI.Amber, 0.85f));
                Gfx.Rect(x - 4, top - 6, 9, 5, DemoUI.Amber);
            }
            foreach (var f in Flags)
            {
                var x = Mathf.Repeat(f.Bar, Bars) / Bars * r.width;
                Gfx.Rect(x - 2, top, 5, h, f.Color);
                Gfx.Rect(x - 7, top + h * 0.35f, 14, 10, f.Color);
            }
            Gfx.Rect(px - 4, top, 9, h, new Color(1f, 1f, 1f, 0.1f + 0.25f * Pulse));
            Gfx.Rect(px - 1, top - 2, 2, h + 4, Color.white);
            Gfx.End(mgc);
        }
    }
}
