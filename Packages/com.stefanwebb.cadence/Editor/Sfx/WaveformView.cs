// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Draws mono sample data as a min/max waveform with an optional playhead.</summary>
    public static class WaveformView
    {
        /// <summary>Background colour of waveform panels.</summary>
        public static readonly Color Background = new Color(0.11f, 0.12f, 0.14f);
        /// <summary>Default waveform colour.</summary>
        public static readonly Color Wave = new Color(0.36f, 0.85f, 0.72f);
        private static readonly Color Grid = new Color(1f, 1f, 1f, 0.06f);
        private static readonly Color Playhead = new Color(1f, 0.8f, 0.3f, 0.9f);
        private static readonly Color Clip = new Color(1f, 0.35f, 0.3f, 0.9f);

        /// <summary>
        /// Draws <paramref name="samples"/> into <paramref name="rect"/>. <paramref name="playhead"/> is a 0..1
        /// position (negative = none). Samples at or beyond ±0.99 are tinted to show clipping.
        /// </summary>
        public static void Draw(Rect rect, float[] samples, float playhead = -1f, Color? color = null, string overlay = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(rect, Background);
            var mid = rect.y + rect.height * 0.5f;
            EditorGUI.DrawRect(new Rect(rect.x, mid, rect.width, 1f), Grid);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + rect.height * 0.25f, rect.width, 1f), Grid);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + rect.height * 0.75f, rect.width, 1f), Grid);

            var c = color ?? Wave;
            if (samples != null && samples.Length > 0)
            {
                var cols = Mathf.Max(1, (int)rect.width);
                var half = rect.height * 0.5f - 2f;
                for (var x = 0; x < cols; x++)
                {
                    var a = (int)((long)x * samples.Length / cols);
                    var b = Mathf.Max(a + 1, (int)((long)(x + 1) * samples.Length / cols));
                    float lo = 1f, hi = -1f;
                    for (var i = a; i < b && i < samples.Length; i++)
                    {
                        var s = samples[i];
                        if (s < lo) lo = s;
                        if (s > hi) hi = s;
                    }
                    if (hi < lo) continue;
                    var y0 = mid - hi * half;
                    var y1 = mid - lo * half;
                    var clipped = hi >= 0.99f || lo <= -0.99f;
                    EditorGUI.DrawRect(new Rect(rect.x + x, y0, 1f, Mathf.Max(1f, y1 - y0)), clipped ? Clip : c);
                }
            }
            if (playhead >= 0f && playhead <= 1f)
                EditorGUI.DrawRect(new Rect(rect.x + playhead * rect.width, rect.y, 1.5f, rect.height), Playhead);
            if (!string.IsNullOrEmpty(overlay))
            {
                var style = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(1f, 1f, 1f, 0.6f) } };
                GUI.Label(new Rect(rect.x + 6f, rect.y + 2f, rect.width - 12f, 16f), overlay, style);
            }
        }
    }
}
