// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>An oscilloscope of the final mix (from <see cref="AudioAnalyzer"/>), triggered on a rising zero crossing.</summary>
    public sealed class ScopeView : VisualElement
    {
        /// <summary>Samples shown across the width.</summary>
        public int Window = 700;
        /// <summary>Vertical gain.</summary>
        public float Gain = 1.6f;
        /// <summary>Trace colour.</summary>
        public Color TraceColor = DemoUI.Amber;

        /// <summary>Creates the scope (repaints itself every frame).</summary>
        public ScopeView()
        {
            style.flexGrow = 1;
            style.minHeight = 80;
            style.backgroundColor = new Color(0.03f, 0.02f, 0.08f, 0.9f);
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = 6;
            generateVisualContent += Draw;
            schedule.Execute(MarkDirtyRepaint).Every(16);
            pickingMode = PickingMode.Ignore;
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4 || r.height < 4) return;
            Gfx.Begin();
            var grid = new Color(0.43f, 0.23f, 0.91f, 0.18f);
            for (var i = 1; i < 8; i++) Gfx.Rect(r.width * i / 8f, 0, 1, r.height, grid);
            for (var i = 1; i < 4; i++) Gfx.Rect(0, r.height * i / 4f, r.width, 1, grid);
            Gfx.Rect(0, r.height * 0.5f, r.width, 1, new Color(0.65f, 0.55f, 0.98f, 0.35f));
            Gfx.End(mgc);

            var wave = AudioAnalyzer.Wave;
            var n = Mathf.Min(Window, AudioAnalyzer.WaveSize / 2);
            var start = AudioAnalyzer.FindTrigger(n);
            var p = mgc.painter2D;
            var mid = r.height * 0.5f;
            var amp = r.height * 0.45f * Gain;
            var steps = Mathf.Min(n, (int)r.width);
            for (var pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? Gfx.A(TraceColor, 0.22f) : TraceColor;
                p.lineWidth = pass == 0 ? 6f : 1.8f;
                p.lineJoin = LineJoin.Round;
                p.BeginPath();
                for (var i = 0; i <= steps; i++)
                {
                    var idx = start + i * n / steps;
                    if (idx >= AudioAnalyzer.WaveSize) idx = AudioAnalyzer.WaveSize - 1;
                    var y = mid - Mathf.Clamp(wave[idx] * amp, -mid + 1, mid - 1);
                    var x = r.width * i / steps;
                    if (i == 0) p.MoveTo(new Vector2(x, y)); else p.LineTo(new Vector2(x, y));
                }
                p.Stroke();
            }
        }
    }
}
