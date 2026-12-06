// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// A tracker-style macro graph: one bar per step (bipolar values grow from the centre line), with the
    /// loop start (green) and release point (amber) marked and an optional live cursor.
    /// </summary>
    public sealed class StepGraphView : VisualElement
    {
        private int[] _steps = new int[0];
        private int _loop = -1, _release = -1;
        private float _min, _max = 15f;
        private Color _color = DemoUI.Amber;

        /// <summary>Step being played (negative hides the cursor).</summary>
        public float Cursor = -1f;

        /// <summary>Creates the graph.</summary>
        public StepGraphView()
        {
            style.height = 54;
            style.flexShrink = 0;
            style.backgroundColor = new Color(0.03f, 0.02f, 0.08f, 0.8f);
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = 4;
            generateVisualContent += Draw;
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Sets the data.</summary>
        public void Set(int[] steps, int loop, int release, float min, float max, Color color)
        {
            _steps = steps ?? new int[0];
            _loop = loop;
            _release = release;
            _min = min;
            _max = Mathf.Max(min + 1f, max);
            _color = color;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4) return;
            Gfx.Begin();
            var n = Mathf.Max(_steps.Length, 1);
            var w = Mathf.Min(14f, (r.width - 4) / n);
            var zeroT = Mathf.InverseLerp(_min, _max, 0f);
            var zeroY = r.height - 2 - zeroT * (r.height - 4);
            if (_min < 0) Gfx.Rect(0, zeroY, r.width, 1, new Color(1f, 1f, 1f, 0.15f));
            if (_steps.Length == 0)
            {
                Gfx.Rect(2, zeroY - 1, r.width - 4, 2, new Color(1f, 1f, 1f, 0.1f));
            }
            for (var i = 0; i < _steps.Length; i++)
            {
                var t = Mathf.InverseLerp(_min, _max, _steps[i]);
                var y = r.height - 2 - t * (r.height - 4);
                var top = Mathf.Min(y, zeroY);
                var h = Mathf.Max(2f, Mathf.Abs(zeroY - y));
                var inLoop = _loop >= 0 && i >= _loop && (_release < 0 || i < _release);
                Gfx.Rect(2 + i * w, top, w - 1, h, Gfx.A(_color, inLoop ? 1f : 0.7f));
            }
            if (_loop >= 0) Gfx.Rect(2 + _loop * w - 1, 0, 2, r.height, Gfx.A(DemoUI.Good, 0.9f));
            if (_release >= 0) Gfx.Rect(2 + _release * w - 1, 0, 2, r.height, Gfx.A(DemoUI.Bad, 0.9f));
            if (Cursor >= 0f && _steps.Length > 0) Gfx.Rect(2 + Cursor * w, 0, w - 1, r.height, new Color(1f, 1f, 1f, 0.25f));
            Gfx.End(mgc);
        }
    }
}
