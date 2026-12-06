// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>A log-frequency bar spectrum of the final mix with peak caps (violet → amber).</summary>
    public sealed class SpectrumView : VisualElement
    {
        /// <summary>Draw a translucent background.</summary>
        public bool Background = true;

        /// <summary>Creates the view (repaints itself every frame).</summary>
        public SpectrumView()
        {
            style.flexGrow = 1;
            style.minHeight = 60;
            generateVisualContent += Draw;
            schedule.Execute(MarkDirtyRepaint).Every(16);
            pickingMode = PickingMode.Ignore;
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4 || r.height < 4) return;
            Gfx.Begin();
            if (Background) Gfx.Rect(0, 0, r.width, r.height, new Color(0.03f, 0.02f, 0.08f, 0.9f));
            var n = AudioAnalyzer.BandCount;
            var w = r.width / n;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)(n - 1);
                var v = AudioAnalyzer.Bands[i];
                var h = Mathf.Max(1f, v * (r.height - 4));
                var top = DemoUI.Gradient(t);
                var bottom = Gfx.A(DemoUI.Violet, 0.5f);
                Gfx.RectV(new Rect(i * w + 1, r.height - h, w - 2, h), top, bottom);
                var ph = AudioAnalyzer.BandPeaks[i] * (r.height - 4);
                Gfx.Rect(i * w + 1, r.height - ph - 3, w - 2, 2, Gfx.A(Color.white, 0.75f));
            }
            Gfx.End(mgc);
        }
    }
}
