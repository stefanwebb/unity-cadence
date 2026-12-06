// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>Plots one or more envelope curves (time in seconds, value 0..1) with an optional key-release marker.</summary>
    public sealed class EnvelopeView : VisualElement
    {
        private readonly List<(List<Vector2> points, Color color, float width)> _curves = new List<(List<Vector2>, Color, float)>();

        /// <summary>Time span shown (seconds); 0 = fit to the curves.</summary>
        public float TimeSpan;
        /// <summary>Key-release time marker (negative = none).</summary>
        public float ReleaseTime = -1f;
        /// <summary>Fill under the first curve.</summary>
        public bool Fill = true;

        /// <summary>Creates the view.</summary>
        public EnvelopeView()
        {
            style.height = 40;
            style.flexShrink = 0;
            style.backgroundColor = new Color(0.03f, 0.02f, 0.08f, 0.8f);
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = 4;
            generateVisualContent += Draw;
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Removes all curves.</summary>
        public void ClearCurves()
        {
            _curves.Clear();
            MarkDirtyRepaint();
        }

        /// <summary>Adds a curve (points: x = seconds, y = 0..1).</summary>
        public void AddCurve(List<Vector2> points, Color color, float width = 1.6f)
        {
            _curves.Add((points, color, width));
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4 || r.height < 4 || _curves.Count == 0) return;
            var span = TimeSpan;
            if (span <= 0f)
                foreach (var c in _curves)
                    if (c.points.Count > 0) span = Mathf.Max(span, c.points[c.points.Count - 1].x);
            if (span <= 0f) span = 1f;
            var pad = 3f;
            Vector2 Map(Vector2 v) => new Vector2(pad + v.x / span * (r.width - pad * 2), r.height - pad - Mathf.Clamp01(v.y) * (r.height - pad * 2));

            if (ReleaseTime >= 0f)
            {
                Gfx.Begin();
                var x = Map(new Vector2(ReleaseTime, 0)).x;
                Gfx.Rect(x, 0, 1, r.height, new Color(1f, 1f, 1f, 0.25f));
                Gfx.End(mgc);
            }
            var p = mgc.painter2D;
            for (var ci = 0; ci < _curves.Count; ci++)
            {
                var (pts, color, width) = _curves[ci];
                if (pts.Count < 2) continue;
                if (Fill && ci == 0)
                {
                    p.fillColor = Gfx.A(color, 0.16f);
                    p.BeginPath();
                    p.MoveTo(Map(new Vector2(pts[0].x, 0f)));
                    foreach (var v in pts) p.LineTo(Map(v));
                    p.LineTo(Map(new Vector2(pts[pts.Count - 1].x, 0f)));
                    p.ClosePath();
                    p.Fill();
                }
                p.strokeColor = color;
                p.lineWidth = width;
                p.lineJoin = LineJoin.Round;
                p.BeginPath();
                p.MoveTo(Map(pts[0]));
                for (var i = 1; i < pts.Count; i++) p.LineTo(Map(pts[i]));
                p.Stroke();
            }
        }
    }
}
