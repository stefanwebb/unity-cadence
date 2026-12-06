// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>A song position bar: progress, loop region, marker ticks; click or drag to seek.</summary>
    public sealed class SeekBar : VisualElement
    {
        /// <summary>Position 0..1.</summary>
        public float Value;
        /// <summary>Loop region start 0..1 (negative = none).</summary>
        public float LoopStart = -1f;
        /// <summary>Loop region end 0..1.</summary>
        public float LoopEnd = -1f;
        /// <summary>Marker positions 0..1.</summary>
        public readonly List<float> Markers = new List<float>();
        /// <summary>Called with the new position 0..1 while seeking.</summary>
        public event Action<float> Seek;

        private bool _drag;

        /// <summary>Creates the bar.</summary>
        public SeekBar()
        {
            style.height = 22;
            style.flexGrow = 1;
            generateVisualContent += Draw;
            schedule.Execute(MarkDirtyRepaint).Every(33);
            RegisterCallback<PointerDownEvent>(e =>
            {
                _drag = true;
                this.CapturePointer(e.pointerId);
                Fire(e.localPosition.x);
            });
            RegisterCallback<PointerMoveEvent>(e => { if (_drag) Fire(e.localPosition.x); });
            RegisterCallback<PointerUpEvent>(e =>
            {
                _drag = false;
                if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId);
            });
        }

        private void Fire(float x)
        {
            var w = contentRect.width;
            if (w <= 0) return;
            Value = Mathf.Clamp01(x / w);
            Seek?.Invoke(Value);
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 4) return;
            var y = r.height * 0.5f - 4;
            Gfx.Begin();
            Gfx.Rect(0, y, r.width, 8, new Color(1f, 1f, 1f, 0.07f));
            if (LoopStart >= 0f && LoopEnd > LoopStart) Gfx.Rect(LoopStart * r.width, y - 3, (LoopEnd - LoopStart) * r.width, 14, Gfx.A(DemoUI.Good, 0.18f));
            Gfx.RectH(new Rect(0, y, Value * r.width, 8), DemoUI.Violet, DemoUI.Amber);
            foreach (var m in Markers) Gfx.Rect(m * r.width - 1, y - 5, 2, 18, Gfx.A(DemoUI.Amber, 0.8f));
            Gfx.Rect(Value * r.width - 5, r.height * 0.5f - 7, 10, 14, Color.white);
            Gfx.End(mgc);
        }
    }
}
