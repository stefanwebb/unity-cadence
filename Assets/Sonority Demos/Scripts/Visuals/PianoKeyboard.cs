// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// A playable piano keyboard: click or drag across keys (velocity from how low on the key you click),
    /// lights notes reported by <see cref="IsLit"/>, and can label keys with computer-keyboard letters.
    /// </summary>
    public sealed class PianoKeyboard : VisualElement
    {
        private static readonly bool[] s_black = { false, true, false, true, false, false, true, false, true, false, true, false };

        private int _low = 48, _high = 84;
        private int _pointerNote = -1;
        private int _pointerId = -1;
        private readonly List<Label> _labels = new List<Label>();
        private int _labelBase = -1;
        private string[] _labelKeys;

        /// <summary>Called with (note, velocity) when a key is pressed with the mouse.</summary>
        public event Action<int, int> NoteOn;
        /// <summary>Called with the note when a mouse-held key is released.</summary>
        public event Action<int> NoteOff;

        /// <summary>Returns true for notes to light up (e.g. from an activity snapshot).</summary>
        public Func<int, bool> IsLit;

        /// <summary>Highlight colour of lit keys.</summary>
        public Color LitColor = DemoUI.Amber;

        /// <summary>Creates the keyboard.</summary>
        public PianoKeyboard()
        {
            style.flexGrow = 1;
            style.minHeight = 90;
            generateVisualContent += Draw;
            schedule.Execute(MarkDirtyRepaint).Every(16);
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => Release());
            RegisterCallback<GeometryChangedEvent>(_ => LayoutLabels());
        }

        /// <summary>Sets the visible note range (inclusive; snapped to start on a white key).</summary>
        public void SetRange(int low, int high)
        {
            _low = Mathf.Clamp(low, 0, 120);
            if (s_black[_low % 12]) _low--;
            _high = Mathf.Clamp(high, _low + 12, 127);
            LayoutLabels();
            MarkDirtyRepaint();
        }

        /// <summary>Labels keys starting at <paramref name="baseNote"/> with the given strings (one per semitone).</summary>
        public void SetKeyLabels(int baseNote, string[] keys)
        {
            _labelBase = baseNote;
            _labelKeys = keys;
            LayoutLabels();
        }

        private int WhiteCount
        {
            get
            {
                var n = 0;
                for (var k = _low; k <= _high; k++) if (!s_black[k % 12]) n++;
                return n;
            }
        }

        private Rect KeyRect(int note, Rect r, float whiteW)
        {
            var whiteIndex = 0;
            for (var k = _low; k < note; k++) if (!s_black[k % 12]) whiteIndex++;
            if (!s_black[note % 12]) return new Rect(whiteIndex * whiteW, 0, whiteW, r.height);
            var bw = whiteW * 0.62f;
            return new Rect(whiteIndex * whiteW - bw * 0.5f, 0, bw, r.height * 0.62f);
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 10) return;
            var whiteW = r.width / Mathf.Max(1, WhiteCount);
            Gfx.Begin();
            Gfx.Rect(0, 0, r.width, r.height, new Color(0.05f, 0.03f, 0.1f, 1f));
            for (var k = _low; k <= _high; k++)
            {
                if (s_black[k % 12]) continue;
                var kr = KeyRect(k, r, whiteW);
                var lit = (IsLit != null && IsLit(k)) || k == _pointerNote;
                var top = lit ? LitColor : new Color(0.93f, 0.91f, 0.98f);
                var bottom = lit ? Color.Lerp(LitColor, Color.white, 0.3f) : new Color(0.78f, 0.75f, 0.88f);
                Gfx.RectV(new Rect(kr.x + 1, kr.y, kr.width - 2, kr.height - 2), top, bottom);
                if (k % 12 == 0) Gfx.Rect(kr.x + kr.width * 0.5f - 2, kr.height - 12, 4, 4, Gfx.A(DemoUI.Violet, 0.8f));
            }
            for (var k = _low; k <= _high; k++)
            {
                if (!s_black[k % 12]) continue;
                var kr = KeyRect(k, r, whiteW);
                var lit = (IsLit != null && IsLit(k)) || k == _pointerNote;
                var top = lit ? LitColor : new Color(0.16f, 0.12f, 0.28f);
                var bottom = lit ? Color.Lerp(LitColor, Color.black, 0.3f) : new Color(0.06f, 0.04f, 0.12f);
                Gfx.RectV(kr, top, bottom);
                if (!lit) Gfx.Rect(kr.x + 2, kr.y, kr.width - 4, 3, new Color(0.35f, 0.3f, 0.55f, 0.6f));
            }
            Gfx.End(mgc);
        }

        private void LayoutLabels()
        {
            foreach (var l in _labels) l.RemoveFromHierarchy();
            _labels.Clear();
            var r = contentRect;
            if (_labelKeys == null || _labelBase < 0 || float.IsNaN(r.width) || r.width < 10) return;
            var whiteW = r.width / Mathf.Max(1, WhiteCount);
            for (var i = 0; i < _labelKeys.Length; i++)
            {
                var note = _labelBase + i;
                if (note < _low || note > _high) continue;
                var kr = KeyRect(note, r, whiteW);
                var black = s_black[note % 12];
                var l = new Label(_labelKeys[i]) { pickingMode = PickingMode.Ignore };
                l.style.position = Position.Absolute;
                l.style.left = kr.x;
                l.style.width = kr.width;
                l.style.top = kr.yMax - (black ? 20 : 30);
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                l.style.fontSize = 10;
                l.style.color = black ? new Color(0.8f, 0.75f, 1f) : new Color(0.3f, 0.2f, 0.55f);
                Add(l);
                _labels.Add(l);
            }
        }

        private int NoteAt(Vector2 pos, out float depth)
        {
            var r = contentRect;
            var whiteW = r.width / Mathf.Max(1, WhiteCount);
            depth = 0.8f;
            for (var k = _low; k <= _high; k++)
            {
                if (!s_black[k % 12]) continue;
                var kr = KeyRect(k, r, whiteW);
                if (kr.Contains(pos)) { depth = pos.y / kr.height; return k; }
            }
            for (var k = _low; k <= _high; k++)
            {
                if (s_black[k % 12]) continue;
                var kr = KeyRect(k, r, whiteW);
                if (kr.Contains(pos)) { depth = pos.y / kr.height; return k; }
            }
            return -1;
        }

        private static int Velocity(float depth) => Mathf.Clamp(Mathf.RoundToInt(50 + depth * 77), 30, 127);

        private void OnDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            var note = NoteAt(e.localPosition, out var depth);
            if (note < 0) return;
            _pointerId = e.pointerId;
            this.CapturePointer(e.pointerId);
            _pointerNote = note;
            NoteOn?.Invoke(note, Velocity(depth));
            e.StopPropagation();
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (_pointerNote < 0 || e.pointerId != _pointerId) return;
            var note = NoteAt(e.localPosition, out var depth);
            if (note == _pointerNote || note < 0) return;
            NoteOff?.Invoke(_pointerNote);
            _pointerNote = note;
            NoteOn?.Invoke(note, Velocity(depth));
        }

        private void OnUp(PointerUpEvent e)
        {
            if (e.pointerId != _pointerId) return;
            if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId);
            Release();
        }

        private void Release()
        {
            if (_pointerNote >= 0) NoteOff?.Invoke(_pointerNote);
            _pointerNote = -1;
            _pointerId = -1;
        }
    }
}
