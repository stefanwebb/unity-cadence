// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Synths.Chip;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// IMGUI widgets for chip instruments: an editable bar graph for integer step sequences (macros and
    /// wavetables; click or drag to set steps) and a small waveform preview.
    /// </summary>
    internal static class ChipMacroGraph
    {
        private static readonly int GraphHash = "CadenceChipMacroGraph".GetHashCode();
        private static readonly Color Background = new Color(0.13f, 0.13f, 0.13f);
        private static readonly Color Grid = new Color(1f, 1f, 1f, 0.06f);
        private static readonly Color Baseline = new Color(1f, 1f, 1f, 0.25f);
        private static readonly Color LoopColor = new Color(0.35f, 0.65f, 1f);
        private static readonly Color ReleaseColor = new Color(1f, 0.55f, 0.2f);
        private static int _lastIndex = -1;
        private static GUIStyle _tiny;

        private static GUIStyle Tiny
        {
            get
            {
                if (_tiny == null)
                {
                    _tiny = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 8, padding = new RectOffset(0, 0, 0, 0) };
                    _tiny.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
                }
                return _tiny;
            }
        }

        /// <summary>
        /// Draws <paramref name="steps"/> (an int array property) as bars between <paramref name="min"/> and
        /// <paramref name="max"/>, with loop and release markers. Left-click or drag sets values.
        /// </summary>
        public static void Draw(Rect rect, SerializedProperty steps, int min, int max, Color color, int loop = -1, int release = -1)
        {
            var id = GUIUtility.GetControlID(GraphHash, FocusType.Passive, rect);
            var e = Event.current;
            var n = steps.arraySize;
            if (max <= min) max = min + 1;

            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && n > 0 && rect.Contains(e.mousePosition))
                    {
                        GUIUtility.hotControl = id;
                        _lastIndex = -1;
                        Set(rect, steps, min, max, e.mousePosition);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id)
                    {
                        Set(rect, steps, min, max, e.mousePosition);
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        _lastIndex = -1;
                        e.Use();
                    }
                    break;
                case EventType.Repaint:
                    Paint(rect, steps, min, max, color, loop, release);
                    break;
            }
        }

        private static float ValueToY(Rect rect, float v, int min, int max) => rect.yMax - (v - min) / (max - min) * rect.height;

        private static void Paint(Rect rect, SerializedProperty steps, int min, int max, Color color, int loop, int release)
        {
            EditorGUI.DrawRect(rect, Background);
            var n = steps.arraySize;
            var range = max - min;
            if (range <= 32)
            {
                for (var v = min; v <= max; v++)
                {
                    var y = ValueToY(rect, v, min, max);
                    EditorGUI.DrawRect(new Rect(rect.x, y, rect.width, 1f), Grid);
                }
            }
            var zero = Mathf.Clamp(0, min, max);
            var baseY = ValueToY(rect, zero, min, max);
            if (min < 0) EditorGUI.DrawRect(new Rect(rect.x, baseY, rect.width, 1f), Baseline);
            if (n == 0) return;

            var w = rect.width / n;
            for (var i = 0; i < n; i++)
            {
                var v = Mathf.Clamp(steps.GetArrayElementAtIndex(i).intValue, min, max);
                var x = rect.x + i * w;
                var top = ValueToY(rect, v, min, max);
                float y0 = Mathf.Min(top, baseY), y1 = Mathf.Max(top, baseY);
                // Keep zero-height bars visible as a thin line.
                if (min >= 0) { y0 = top; y1 = rect.yMax; if (v == min) y0 = rect.yMax - 2f; }
                else if (Mathf.Abs(y1 - y0) < 2f) { y0 = baseY - 1f; y1 = baseY + 1f; }
                var c = color;
                if (loop >= 0 && i >= loop) c = Color.Lerp(color, LoopColor, 0.25f);
                EditorGUI.DrawRect(new Rect(x + 1f, Mathf.Max(rect.y, y0), Mathf.Max(1f, w - 2f), Mathf.Max(1f, y1 - Mathf.Max(rect.y, y0))), c);
                if (w >= 16f) GUI.Label(new Rect(x, rect.yMax - 12f, w, 12f), v.ToString(), Tiny);
            }
            if (loop >= 0 && loop < n) Marker(rect, rect.x + loop * w, LoopColor, "L");
            if (release >= 0 && release < n) Marker(rect, rect.x + (release + 1) * w - 2f, ReleaseColor, "R");
        }

        private static void Marker(Rect rect, float x, Color c, string label)
        {
            EditorGUI.DrawRect(new Rect(x, rect.y, 2f, rect.height), c);
            var old = GUI.color;
            GUI.color = c;
            GUI.Label(new Rect(x + 2f, rect.y, 14f, 12f), label, EditorStyles.miniBoldLabel);
            GUI.color = old;
        }

        private static void Set(Rect rect, SerializedProperty steps, int min, int max, Vector2 mouse)
        {
            var n = steps.arraySize;
            var i = Mathf.Clamp(Mathf.FloorToInt((mouse.x - rect.x) / rect.width * n), 0, n - 1);
            var t = 1f - (mouse.y - rect.y) / rect.height;
            var v = Mathf.Clamp(Mathf.RoundToInt(min + t * (max - min)), min, max);
            // Fill the columns skipped by a fast drag with a straight line from the previous point.
            var from = _lastIndex < 0 || _lastIndex >= n ? i : _lastIndex;
            var fromValue = from == i ? v : steps.GetArrayElementAtIndex(from).intValue;
            var lo = Mathf.Min(from, i);
            var hi = Mathf.Max(from, i);
            for (var k = lo; k <= hi; k++)
            {
                var value = from == i ? v : Mathf.RoundToInt(Mathf.Lerp(fromValue, v, (float)(k - from) / (i - from)));
                var el = steps.GetArrayElementAtIndex(k);
                if (el.intValue != value) { el.intValue = value; GUI.changed = true; }
            }
            _lastIndex = i;
        }

        /// <summary>Draws one period (two for short waves) of the instrument's waveform as it would sound.</summary>
        public static void DrawWavePreview(Rect rect, ChipWaveform waveform, int duty, SerializedProperty wavetable, bool shortNoise)
        {
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(rect, Background);
            var pts = new List<Vector3>();
            float X(float t) => rect.x + 4f + t * (rect.width - 8f);
            float Y(float v) => rect.yMax - 4f - v * (rect.height - 8f); // v in 0..1
            switch (waveform)
            {
                case ChipWaveform.Pulse:
                {
                    var seq = ChipTables.DutySequences[Mathf.Clamp(duty, 0, 3)];
                    for (var p = 0; p < 2; p++)
                        for (var s = 0; s < 8; s++)
                        {
                            var t0 = (p * 8 + s) / 16f;
                            var t1 = (p * 8 + s + 1) / 16f;
                            pts.Add(new Vector3(X(t0), Y(seq[s]), 0));
                            pts.Add(new Vector3(X(t1), Y(seq[s]), 0));
                        }
                    break;
                }
                case ChipWaveform.Triangle:
                {
                    var seq = ChipTables.TriangleSequence;
                    for (var p = 0; p < 2; p++)
                        for (var s = 0; s < 32; s++)
                        {
                            var t0 = (p * 32 + s) / 64f;
                            var t1 = (p * 32 + s + 1) / 64f;
                            pts.Add(new Vector3(X(t0), Y(seq[s] / 15f), 0));
                            pts.Add(new Vector3(X(t1), Y(seq[s] / 15f), 0));
                        }
                    break;
                }
                case ChipWaveform.Noise:
                {
                    var lfsr = ChipLfsr.PowerOn;
                    const int count = 96;
                    for (var s = 0; s < count; s++)
                    {
                        var v = lfsr.High ? 1f : 0f;
                        pts.Add(new Vector3(X(s / (float)count), Y(v), 0));
                        pts.Add(new Vector3(X((s + 1) / (float)count), Y(v), 0));
                        lfsr.Clock(shortNoise);
                    }
                    break;
                }
                default:
                {
                    var n = wavetable != null ? wavetable.arraySize : 0;
                    for (var p = 0; p < 2 && n > 0; p++)
                        for (var s = 0; s < n; s++)
                        {
                            var v = Mathf.Clamp(wavetable.GetArrayElementAtIndex(s).intValue, 0, 15) / 15f;
                            pts.Add(new Vector3(X((p * n + s) / (2f * n)), Y(v), 0));
                            pts.Add(new Vector3(X((p * n + s + 1) / (2f * n)), Y(v), 0));
                        }
                    break;
                }
            }
            if (pts.Count < 2) return;
            var old = Handles.color;
            Handles.color = new Color(0.45f, 1f, 0.55f);
            Handles.DrawAAPolyLine(2f, pts.ToArray());
            Handles.color = old;
        }
    }
}
