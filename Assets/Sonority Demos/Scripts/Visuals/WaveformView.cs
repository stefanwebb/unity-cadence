// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>Draws a static mono waveform (min/max per column) with an optional playhead.</summary>
    public sealed class WaveformView : VisualElement
    {
        private float[] _samples;

        /// <summary>Playhead position 0..1 (negative hides it).</summary>
        public float Playhead = -1f;

        /// <summary>Creates the view.</summary>
        public WaveformView()
        {
            style.height = 70;
            style.flexShrink = 0;
            style.backgroundColor = new Color(0.03f, 0.02f, 0.08f, 0.9f);
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = 6;
            generateVisualContent += Draw;
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Sets the samples to draw (kept by reference).</summary>
        public void SetSamples(float[] samples)
        {
            _samples = samples;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4) return;
            Gfx.Begin();
            var mid = r.height * 0.5f;
            Gfx.Rect(0, mid, r.width, 1, new Color(0.65f, 0.55f, 0.98f, 0.3f));
            if (_samples != null && _samples.Length > 0)
            {
                var cols = Mathf.Max(1, (int)r.width);
                for (var x = 0; x < cols; x++)
                {
                    var i0 = (int)((long)x * _samples.Length / cols);
                    var i1 = Mathf.Max(i0 + 1, (int)((long)(x + 1) * _samples.Length / cols));
                    float lo = 0f, hi = 0f;
                    for (var i = i0; i < i1 && i < _samples.Length; i++)
                    {
                        var s = _samples[i];
                        if (s < lo) lo = s;
                        if (s > hi) hi = s;
                    }
                    var t = x / (float)cols;
                    var c = DemoUI.Gradient(t);
                    Gfx.Rect(x, mid - hi * mid * 0.95f, 1, Mathf.Max(1f, (hi - lo) * mid * 0.95f), c);
                }
            }
            if (Playhead >= 0f && Playhead <= 1f) Gfx.Rect(Playhead * r.width, 0, 2, r.height, Color.white);
            Gfx.End(mgc);
        }
    }
}
