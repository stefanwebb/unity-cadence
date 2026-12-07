// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// The SoundManager's voice pool as a grid: one cell per voice, coloured by priority (violet = low,
    /// amber = high), brightness by volume, with a progress bar; freshly started voices flash white.
    /// </summary>
    public sealed class VoiceGridView : VisualElement
    {
        private readonly List<SoundVoiceInfo> _voices = new List<SoundVoiceInfo>();
        private readonly Dictionary<int, float> _flash = new Dictionary<int, float>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        private readonly HashSet<int> _now = new HashSet<int>();

        /// <summary>Columns of the grid.</summary>
        public int Columns = 8;

        /// <summary>Latest voice list (refreshed every frame).</summary>
        public IReadOnlyList<SoundVoiceInfo> Voices => _voices;

        /// <summary>Creates the grid.</summary>
        public VoiceGridView()
        {
            style.height = 96;
            style.flexShrink = 0;
            generateVisualContent += Draw;
            schedule.Execute(Refresh).Every(16);
            pickingMode = PickingMode.Ignore;
        }

        private void Refresh()
        {
            _voices.Clear();
            if (SoundManager.HasInstance) SoundManager.Instance.GetActiveVoices(_voices);
            _now.Clear();
            foreach (var v in _voices)
            {
                _now.Add(v.Handle.Id);
                if (!_seen.Contains(v.Handle.Id)) _flash[v.Handle.Id] = 1f;
            }
            _seen.Clear();
            foreach (var id in _now) _seen.Add(id);
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            var max = SoundManager.HasInstance ? SoundManager.Instance.MaxVoices : 32;
            var rows = Mathf.CeilToInt(max / (float)Columns);
            if (r.width < 10 || rows <= 0) return;
            var gap = 3f;
            var cw = (r.width - gap * (Columns - 1)) / Columns;
            var ch = (r.height - gap * (rows - 1)) / rows;
            Gfx.Begin();
            for (var i = 0; i < max; i++)
            {
                var x = (i % Columns) * (cw + gap);
                var y = (i / Columns) * (ch + gap);
                Gfx.Rect(x, y, cw, ch, new Color(1f, 1f, 1f, 0.04f));
            }
            var dt = Time.unscaledDeltaTime;
            for (var k = 0; k < _voices.Count && k < max; k++)
            {
                var v = _voices[k];
                var i = k;
                var x = (i % Columns) * (cw + gap);
                var y = (i / Columns) * (ch + gap);
                var c = DemoUI.Gradient(v.Priority / 100f);
                var bright = 0.35f + 0.65f * Mathf.Clamp01(v.Volume);
                if (v.State == SoundVoiceState.Stopping) bright *= 0.4f;
                if (v.State == SoundVoiceState.Delayed) bright *= 0.25f;
                var fill = Gfx.A(c * bright, 0.95f);
                Gfx.Rect(x, y, cw, ch, fill);
                if (_flash.TryGetValue(v.Handle.Id, out var f) && f > 0f)
                {
                    Gfx.Rect(x, y, cw, ch, new Color(1f, 1f, 1f, f * 0.8f));
                    _flash[v.Handle.Id] = f - dt * 4f;
                }
                var progress = v.Loop || v.Length <= 0f ? 1f : Mathf.Clamp01(v.Time / v.Length);
                Gfx.Rect(x, y + ch - 3, cw * progress, 3, Gfx.A(Color.white, 0.8f));
                if (v.Is3D) Gfx.Rect(x + 3, y + 3, 4, 4, Gfx.A(DemoUI.Cyan, 0.9f));
            }
            Gfx.End(mgc);
        }
    }
}
