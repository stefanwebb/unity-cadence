// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Synths.DX7;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// Draws a DX7 algorithm as a layered graph: carriers on the bottom row (amber), modulators stacked above
    /// the operators they modulate (violet), with the feedback loop marked. Operator brightness follows
    /// <see cref="Levels"/> (output level 0..1).
    /// </summary>
    public sealed class AlgorithmView : VisualElement
    {
        private int _algorithm;
        private readonly Label[] _labels = new Label[6];
        private readonly Vector2[] _pos = new Vector2[6];
        private readonly int[] _depth = new int[6];

        /// <summary>Output level per operator (0..1) for brightness.</summary>
        public readonly float[] Levels = { 1, 1, 1, 1, 1, 1 };

        /// <summary>Creates the view.</summary>
        public AlgorithmView()
        {
            style.height = 170;
            style.flexShrink = 0;
            generateVisualContent += Draw;
            for (var i = 0; i < 6; i++)
            {
                _labels[i] = DemoUI.NoPick(new Label((i + 1).ToString()));
                _labels[i].style.position = Position.Absolute;
                _labels[i].style.unityTextAlign = TextAnchor.MiddleCenter;
                _labels[i].style.unityFontStyleAndWeight = FontStyle.Bold;
                _labels[i].style.color = new Color(0.08f, 0.05f, 0.18f);
                _labels[i].style.fontSize = 14;
                Add(_labels[i]);
            }
            RegisterCallback<GeometryChangedEvent>(_ => Layout());
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>The algorithm (0–31).</summary>
        public int Algorithm
        {
            get => _algorithm;
            set
            {
                _algorithm = value & 31;
                Layout();
                MarkDirtyRepaint();
            }
        }

        private bool Modulates(int mod, int target) => (DX7Algorithms.ModulatorMask(_algorithm, target) & (1 << mod)) != 0;

        private void Layout()
        {
            var r = contentRect;
            if (float.IsNaN(r.width) || r.width < 10) return;
            // Depth: carriers 0, modulators 1 + max depth of their targets.
            for (var i = 0; i < 6; i++) _depth[i] = DX7Algorithms.IsCarrier(_algorithm, i) ? 0 : -1;
            for (var pass = 0; pass < 6; pass++)
                for (var m = 0; m < 6; m++)
                {
                    if (DX7Algorithms.IsCarrier(_algorithm, m)) continue;
                    var d = -1;
                    for (var t = 0; t < 6; t++) if (Modulates(m, t) && _depth[t] >= 0) d = Mathf.Max(d, _depth[t] + 1);
                    if (d >= 0) _depth[m] = d;
                }
            for (var i = 0; i < 6; i++) if (_depth[i] < 0) _depth[i] = 0;
            var maxDepth = 0;
            for (var i = 0; i < 6; i++) maxDepth = Mathf.Max(maxDepth, _depth[i]);

            // Horizontal: carriers spread by op number; modulators at the mean x of their targets, then de-overlapped per row.
            var x = new float[6];
            var carriers = new List<int>();
            for (var i = 0; i < 6; i++) if (_depth[i] == 0) carriers.Add(i);
            for (var k = 0; k < carriers.Count; k++) x[carriers[k]] = (k + 1f) / (carriers.Count + 1f);
            for (var d = 1; d <= maxDepth; d++)
            {
                var row = new List<int>();
                for (var m = 0; m < 6; m++)
                {
                    if (_depth[m] != d) continue;
                    float sum = 0f; var n = 0;
                    for (var t = 0; t < 6; t++) if (Modulates(m, t)) { sum += x[t]; n++; }
                    x[m] = n > 0 ? sum / n : 0.5f;
                    row.Add(m);
                }
                row.Sort((a, b) => x[a].CompareTo(x[b]));
                const float gap = 0.17f;
                for (var k = 1; k < row.Count; k++)
                    if (x[row[k]] - x[row[k - 1]] < gap) x[row[k]] = x[row[k - 1]] + gap;
                if (row.Count > 0)
                {
                    var over = x[row[row.Count - 1]] - 0.92f;
                    if (over > 0) foreach (var m in row) x[m] -= over;
                }
            }
            var box = 30f;
            var rowH = Mathf.Min(44f, (r.height - box) / Mathf.Max(1, maxDepth));
            var baseY = r.height - box - 4f;
            for (var i = 0; i < 6; i++)
            {
                _pos[i] = new Vector2(Mathf.Clamp(x[i], 0.06f, 0.94f) * r.width - box * 0.5f, baseY - _depth[i] * rowH);
                var l = _labels[i];
                l.style.left = _pos[i].x;
                l.style.top = _pos[i].y;
                l.style.width = box;
                l.style.height = box;
            }
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 10) return;
            const float box = 30f;
            var p = mgc.painter2D;
            p.lineWidth = 2f;
            p.strokeColor = new Color(0.75f, 0.68f, 1f, 0.8f);
            for (var m = 0; m < 6; m++)
                for (var t = 0; t < 6; t++)
                {
                    if (!Modulates(m, t)) continue;
                    p.BeginPath();
                    p.MoveTo(_pos[m] + new Vector2(box * 0.5f, box));
                    p.LineTo(_pos[t] + new Vector2(box * 0.5f, 0f));
                    p.Stroke();
                }
            // Output bus line.
            var carriersY = 0f;
            float minX = float.MaxValue, maxX = float.MinValue;
            for (var i = 0; i < 6; i++)
            {
                if (!DX7Algorithms.IsCarrier(_algorithm, i)) continue;
                carriersY = _pos[i].y + box;
                minX = Mathf.Min(minX, _pos[i].x + box * 0.5f);
                maxX = Mathf.Max(maxX, _pos[i].x + box * 0.5f);
            }
            p.strokeColor = Gfx.A(DemoUI.Amber, 0.8f);
            p.BeginPath();
            p.MoveTo(new Vector2(minX, carriersY + 3));
            p.LineTo(new Vector2(maxX, carriersY + 3));
            p.Stroke();
            // Feedback loop: from the source's right side, up and around into the target's top.
            var fbS = DX7Algorithms.FeedbackSource(_algorithm);
            var fbT = DX7Algorithms.FeedbackTarget(_algorithm);
            if (fbS >= 0 && fbT >= 0)
            {
                p.strokeColor = Gfx.A(DemoUI.Ember, 0.9f);
                var a = _pos[fbS] + new Vector2(box, box * 0.5f);
                var b = _pos[fbT] + new Vector2(box * 0.5f, 0f);
                p.BeginPath();
                p.MoveTo(a);
                p.LineTo(a + new Vector2(10f, 0f));
                p.LineTo(new Vector2(a.x + 10f, Mathf.Min(b.y, a.y) - 9f));
                p.LineTo(new Vector2(b.x, Mathf.Min(b.y, a.y) - 9f));
                p.LineTo(b);
                p.Stroke();
            }
            Gfx.Begin();
            for (var i = 0; i < 6; i++)
            {
                var carrier = DX7Algorithms.IsCarrier(_algorithm, i);
                var c = carrier ? DemoUI.Amber : DemoUI.VioletLight;
                var lv = Mathf.Clamp01(Levels[i]);
                var fill = Color.Lerp(new Color(0.25f, 0.2f, 0.4f), c, 0.25f + 0.75f * lv);
                Gfx.Rect(_pos[i].x - 2, _pos[i].y - 2, box + 4, box + 4, Gfx.A(c, 0.3f * lv));
                Gfx.Rect(_pos[i].x, _pos[i].y, box, box, fill);
            }
            Gfx.End(mgc);
        }
    }
}
