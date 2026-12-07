// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Synths.DX7;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>IMGUI drawing helpers for DX7 editors: algorithm diagrams, envelope graphs and a piano keyboard.</summary>
    public static class DX7EditorGui
    {
        /// <summary>Colour used for carrier operators.</summary>
        public static readonly Color CarrierColor = new Color(0.25f, 0.62f, 0.95f);
        /// <summary>Colour used for modulator operators.</summary>
        public static readonly Color ModulatorColor = new Color(0.95f, 0.62f, 0.22f);
        /// <summary>Colour of connection lines.</summary>
        public static readonly Color LineColor = new Color(0.85f, 0.85f, 0.85f);
        /// <summary>Colour of the feedback loop.</summary>
        public static readonly Color FeedbackColor = new Color(0.95f, 0.35f, 0.45f);
        /// <summary>Background of graphs.</summary>
        public static readonly Color GraphBackground = new Color(0.13f, 0.13f, 0.15f);

        private static GUIStyle _boxLabel;

        private static GUIStyle BoxLabel
        {
            get
            {
                if (_boxLabel == null)
                {
                    _boxLabel = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
                    _boxLabel.normal.textColor = Color.black;
                }
                return _boxLabel;
            }
        }

        /// <summary>Computes operator box centres (in 0..1 units of the rect) for an algorithm 0–31.</summary>
        public static Vector2[] AlgorithmLayout(int algorithm, out int columns, out int rows)
        {
            var level = new int[6];
            for (var op = 0; op < 6; op++) level[op] = DX7Algorithms.IsCarrier(algorithm, op) ? 0 : -1;
            // Targets always have lower operator numbers than their modulators, so one pass suffices.
            for (var op = 0; op < 6; op++)
            {
                if (level[op] < 0) level[op] = 0;
                var mask = DX7Algorithms.ModulatorMask(algorithm, op);
                for (var m = 0; m < 6; m++)
                    if ((mask & (1 << m)) != 0) level[m] = Mathf.Max(level[m], level[op] + 1);
            }

            var targets = new List<int>[6];
            for (var i = 0; i < 6; i++) targets[i] = new List<int>();
            for (var op = 0; op < 6; op++)
            {
                var mask = DX7Algorithms.ModulatorMask(algorithm, op);
                for (var m = 0; m < 6; m++) if ((mask & (1 << m)) != 0) targets[m].Add(op);
            }

            var children = new List<int>[6];
            for (var i = 0; i < 6; i++) children[i] = new List<int>();
            for (var m = 0; m < 6; m++)
                if (targets[m].Count == 1) children[targets[m][0]].Add(m);

            var x = new float[6];
            var placed = new bool[6];
            var slot = 0;

            void Place(int op)
            {
                if (children[op].Count == 0) x[op] = slot++;
                else
                {
                    float sum = 0;
                    foreach (var c in children[op]) { Place(c); sum += x[c]; }
                    x[op] = sum / children[op].Count;
                }
                placed[op] = true;
            }

            for (var op = 0; op < 6; op++)
                if (DX7Algorithms.IsCarrier(algorithm, op)) Place(op);
            for (var m = 0; m < 6; m++)
            {
                if (placed[m] || targets[m].Count == 0) continue;
                float sum = 0;
                foreach (var t in targets[m]) sum += x[t];
                x[m] = sum / targets[m].Count;
                placed[m] = true;
            }

            columns = Mathf.Max(1, slot);
            rows = 1;
            foreach (var l in level) rows = Mathf.Max(rows, l + 1);
            var result = new Vector2[6];
            for (var op = 0; op < 6; op++)
                result[op] = new Vector2((x[op] + 0.5f) / columns, 1f - (level[op] + 1f) / (rows + 1f));
            return result;
        }

        /// <summary>
        /// Draws an algorithm diagram: operator boxes (carriers blue, modulators orange), modulation
        /// connections, the feedback loop and the output bus.
        /// </summary>
        /// <param name="rect">Area to draw in.</param>
        /// <param name="algorithm">Algorithm 0–31.</param>
        /// <param name="feedback">Feedback 0–7 (the loop is drawn brighter when non-zero).</param>
        /// <param name="operatorMask">Operator on/off mask (bit 5 = OP1 … bit 0 = OP6); disabled operators are greyed.</param>
        public static void DrawAlgorithm(Rect rect, int algorithm, int feedback, int operatorMask = 63)
        {
            EditorGUI.DrawRect(rect, GraphBackground);
            if (Event.current.type != EventType.Repaint) return;
            var inner = new Rect(rect.x + 10, rect.y + 6, rect.width - 20, rect.height - 18);
            var centres = AlgorithmLayout(algorithm, out var cols, out var rows);
            var size = Mathf.Min(34f, Mathf.Min(inner.width / cols, inner.height / (rows + 1)) * 0.62f);
            var pos = new Vector2[6];
            for (var op = 0; op < 6; op++)
                pos[op] = new Vector2(inner.x + centres[op].x * inner.width, inner.y + centres[op].y * inner.height);

            Handles.BeginGUI();
            // modulation connections
            Handles.color = LineColor;
            for (var op = 0; op < 6; op++)
            {
                var mask = DX7Algorithms.ModulatorMask(algorithm, op);
                for (var m = 0; m < 6; m++)
                {
                    if ((mask & (1 << m)) == 0) continue;
                    var from = pos[m] + new Vector2(0, size * 0.5f);
                    var to = pos[op] - new Vector2(0, size * 0.5f);
                    var midY = (from.y + to.y) * 0.5f;
                    Handles.DrawAAPolyLine(2f, from, new Vector3(from.x, midY), new Vector3(to.x, midY), to);
                }
            }

            // output bus
            var busY = inner.yMax - 2f;
            float minX = float.MaxValue, maxX = float.MinValue;
            for (var op = 0; op < 6; op++)
            {
                if (!DX7Algorithms.IsCarrier(algorithm, op)) continue;
                var from = pos[op] + new Vector2(0, size * 0.5f);
                Handles.DrawAAPolyLine(2f, from, new Vector3(from.x, busY));
                minX = Mathf.Min(minX, from.x);
                maxX = Mathf.Max(maxX, from.x);
            }
            Handles.DrawAAPolyLine(3f, new Vector3(minX - 4, busY), new Vector3(maxX + 4, busY));
            var outMid = (minX + maxX) * 0.5f;
            Handles.DrawAAPolyLine(3f, new Vector3(outMid, busY), new Vector3(outMid, rect.yMax - 2));

            // feedback loop
            var src = DX7Algorithms.FeedbackSource(algorithm);
            var dst = DX7Algorithms.FeedbackTarget(algorithm);
            Handles.color = feedback > 0 ? FeedbackColor : new Color(FeedbackColor.r, FeedbackColor.g, FeedbackColor.b, 0.35f);
            var half = size * 0.5f;
            var right = Mathf.Max(pos[src].x, pos[dst].x) + half + 7f;
            var fromPt = pos[src] + new Vector2(0, half + 4f);
            var top = pos[dst].y - half - 5f;
            Handles.DrawAAPolyLine(2.5f,
                pos[src] + new Vector2(0, half), fromPt, new Vector3(right, fromPt.y), new Vector3(right, top),
                new Vector3(pos[dst].x, top), pos[dst] - new Vector2(0, half));
            Handles.EndGUI();

            // boxes
            for (var op = 0; op < 6; op++)
            {
                var box = new Rect(pos[op].x - half, pos[op].y - half, size, size);
                var on = (operatorMask & (1 << (5 - op))) != 0;
                var c = DX7Algorithms.IsCarrier(algorithm, op) ? CarrierColor : ModulatorColor;
                if (!on) c = Color.Lerp(c, Color.gray, 0.75f);
                EditorGUI.DrawRect(new Rect(box.x - 1, box.y - 1, box.width + 2, box.height + 2), Color.black);
                EditorGUI.DrawRect(box, c);
                GUI.Label(box, (op + 1).ToString(), BoxLabel);
            }
        }

        /// <summary>Draws an envelope curve (values 0..1 for amplitude, or ±range for pitch when <paramref name="bipolarRange"/> &gt; 0).</summary>
        public static void DrawEnvelope(Rect rect, List<DX7EnvelopeShape.Point> points, float releaseTime, Color color, float bipolarRange = 0f, string label = null)
        {
            EditorGUI.DrawRect(rect, GraphBackground);
            if (points == null || points.Count < 2) return;
            if (Event.current.type != EventType.Repaint) return;
            var total = Mathf.Max(0.05f, points[points.Count - 1].Time);
            Handles.BeginGUI();
            // grid
            Handles.color = new Color(1, 1, 1, 0.07f);
            for (var g = 1; g < 4; g++)
            {
                var y = rect.y + rect.height * g / 4f;
                Handles.DrawLine(new Vector3(rect.x, y), new Vector3(rect.xMax, y));
            }
            if (bipolarRange > 0f)
            {
                Handles.color = new Color(1, 1, 1, 0.2f);
                Handles.DrawLine(new Vector3(rect.x, rect.center.y), new Vector3(rect.xMax, rect.center.y));
            }
            if (releaseTime >= 0f)
            {
                var rx = rect.x + rect.width * (releaseTime / total);
                Handles.color = new Color(1, 1, 1, 0.3f);
                Handles.DrawDottedLine(new Vector3(rx, rect.y), new Vector3(rx, rect.yMax), 2f);
            }

            var pts = new Vector3[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                var px = rect.x + 2 + (rect.width - 4) * (points[i].Time / total);
                float v;
                if (bipolarRange > 0f) v = 0.5f + 0.5f * Mathf.Clamp(points[i].Value / bipolarRange, -1f, 1f);
                else v = Mathf.Clamp01(points[i].Value);
                pts[i] = new Vector3(px, rect.yMax - 2 - (rect.height - 4) * v);
            }
            Handles.color = color;
            Handles.DrawAAPolyLine(2f, pts);
            Handles.EndGUI();

            var mini = new GUIStyle(EditorStyles.miniLabel);
            mini.normal.textColor = new Color(1, 1, 1, 0.55f);
            GUI.Label(new Rect(rect.xMax - 60, rect.yMax - 15, 58, 14), total.ToString("0.0") + " s", new GUIStyle(mini) { alignment = TextAnchor.LowerRight });
            if (!string.IsNullOrEmpty(label)) GUI.Label(new Rect(rect.x + 3, rect.y + 1, rect.width, 14), label, mini);
        }

        private static readonly bool[] IsBlack = { false, true, false, true, false, false, true, false, true, false, true, false };

        /// <summary>
        /// Draws a piano keyboard starting at <paramref name="lowNote"/> (should be a C) and returns
        /// the MIDI note clicked this event, or -1.
        /// </summary>
        public static int Piano(Rect rect, int lowNote, int octaves, int highlightNote = -1)
        {
            var whites = octaves * 7 + 1;
            var w = rect.width / whites;
            var clicked = -1;
            var e = Event.current;
            var blackRects = new List<KeyValuePair<int, Rect>>();
            var whiteIndex = 0;
            for (var n = lowNote; n <= lowNote + octaves * 12; n++)
            {
                if (IsBlack[n % 12]) continue;
                var r = new Rect(rect.x + whiteIndex * w, rect.y, w - 1, rect.height);
                EditorGUI.DrawRect(r, n == highlightNote ? new Color(0.55f, 0.8f, 1f) : new Color(0.93f, 0.93f, 0.93f));
                if (n % 12 == 0)
                {
                    var lbl = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.LowerCenter };
                    lbl.normal.textColor = Color.gray;
                    GUI.Label(new Rect(r.x, r.yMax - 16, r.width, 14), "C" + (n / 12 - 1), lbl);
                }
                if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) clicked = n;
                whiteIndex++;
                if (n + 1 <= lowNote + octaves * 12 && IsBlack[(n + 1) % 12])
                    blackRects.Add(new KeyValuePair<int, Rect>(n + 1, new Rect(r.xMax - w * 0.3f, rect.y, w * 0.6f, rect.height * 0.6f)));
            }
            foreach (var kv in blackRects)
            {
                EditorGUI.DrawRect(kv.Value, kv.Key == highlightNote ? new Color(0.3f, 0.55f, 0.85f) : new Color(0.12f, 0.12f, 0.12f));
                if (e.type == EventType.MouseDown && kv.Value.Contains(e.mousePosition)) clicked = kv.Key;
            }
            if (clicked >= 0) e.Use();
            return clicked;
        }
    }
}
