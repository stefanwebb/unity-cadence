// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>A row of N cells, the first <see cref="Lit"/> of them lit (violet → amber → red at the limit).</summary>
    public sealed class CellMeterView : VisualElement
    {
        /// <summary>Number of cells.</summary>
        public int Cells = 32;
        /// <summary>Cells lit.</summary>
        public int Lit;
        /// <summary>Peak-hold cell.</summary>
        public int Peak;

        private float _peakTimer;

        /// <summary>Creates the meter.</summary>
        public CellMeterView()
        {
            style.height = 18;
            style.flexShrink = 0;
            generateVisualContent += Draw;
            schedule.Execute(MarkDirtyRepaint).Every(33);
            pickingMode = PickingMode.Ignore;
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4 || Cells <= 0) return;
            if (Lit >= Peak) { Peak = Lit; _peakTimer = 1.2f; }
            else
            {
                _peakTimer -= 0.033f;
                if (_peakTimer <= 0f && Peak > 0) Peak--;
            }
            var gap = 2f;
            var w = (r.width - gap * (Cells - 1)) / Cells;
            Gfx.Begin();
            for (var i = 0; i < Cells; i++)
            {
                var t = i / (float)Mathf.Max(1, Cells - 1);
                var c = i >= Cells - 1 ? DemoUI.Bad : DemoUI.Gradient(t);
                var on = i < Lit;
                Gfx.Rect(i * (w + gap), 0, w, r.height, on ? c : i == Peak - 1 ? Gfx.A(c, 0.6f) : new Color(1f, 1f, 1f, 0.06f));
            }
            Gfx.End(mgc);
        }
    }
}
