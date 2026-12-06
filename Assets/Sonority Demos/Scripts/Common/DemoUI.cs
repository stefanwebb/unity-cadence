// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>Factory helpers that build styled UI Toolkit elements for the demos (see SonorityDemo.uss).</summary>
    public static class DemoUI
    {
        /// <summary>Neon violet.</summary>
        public static readonly Color Violet = new Color32(0x6D, 0x3A, 0xE8, 0xFF);
        /// <summary>Light violet.</summary>
        public static readonly Color VioletLight = new Color32(0xA7, 0x8B, 0xFA, 0xFF);
        /// <summary>Amber.</summary>
        public static readonly Color Amber = new Color32(0xFF, 0xB5, 0x47, 0xFF);
        /// <summary>Ember orange.</summary>
        public static readonly Color Ember = new Color32(0xFF, 0x8A, 0x3D, 0xFF);
        /// <summary>Ink background.</summary>
        public static readonly Color Ink = new Color32(0x0D, 0x0A, 0x1F, 0xFF);
        /// <summary>Muted text.</summary>
        public static readonly Color Muted = new Color32(0x9A, 0x91, 0xC4, 0xFF);
        /// <summary>Positive green.</summary>
        public static readonly Color Good = new Color32(0x5E, 0xF0, 0xA8, 0xFF);
        /// <summary>Negative red.</summary>
        public static readonly Color Bad = new Color32(0xFF, 0x5D, 0x7A, 0xFF);
        /// <summary>Cyan accent.</summary>
        public static readonly Color Cyan = new Color32(0x4C, 0xD8, 0xFF, 0xFF);

        /// <summary>16 distinct channel colours (violet → amber wheel), channel 9 (drums) in grey-violet.</summary>
        public static readonly Color[] ChannelColors =
        {
            new Color32(0xFF, 0xB5, 0x47, 0xFF), new Color32(0xA7, 0x8B, 0xFA, 0xFF), new Color32(0x4C, 0xD8, 0xFF, 0xFF), new Color32(0xFF, 0x6F, 0xB5, 0xFF),
            new Color32(0x5E, 0xF0, 0xA8, 0xFF), new Color32(0xFF, 0x8A, 0x3D, 0xFF), new Color32(0x8F, 0x6B, 0xFF, 0xFF), new Color32(0xF5, 0xE6, 0x6B, 0xFF),
            new Color32(0x6B, 0xA8, 0xFF, 0xFF), new Color32(0xC9, 0xC2, 0xE8, 0xFF), new Color32(0xFF, 0x5D, 0x7A, 0xFF), new Color32(0x3F, 0xE0, 0xD0, 0xFF),
            new Color32(0xE0, 0x8C, 0xFF, 0xFF), new Color32(0xB8, 0xF0, 0x5E, 0xFF), new Color32(0xFF, 0xD0, 0x9A, 0xFF), new Color32(0x9A, 0xB0, 0xFF, 0xFF),
        };

        /// <summary>Linear interpolation violet → amber.</summary>
        public static Color Gradient(float t) => Color.Lerp(Violet, Amber, Mathf.Clamp01(t));

        /// <summary>A plain element with classes.</summary>
        public static VisualElement Box(params string[] classes)
        {
            var e = new VisualElement();
            foreach (var c in classes) e.AddToClassList(c);
            return e;
        }

        /// <summary>A horizontal row.</summary>
        public static VisualElement Row(params string[] classes)
        {
            var e = Box(classes);
            e.AddToClassList("sd-row");
            return e;
        }

        /// <summary>A flexible spacer.</summary>
        public static VisualElement Spacer() => Box("sd-spacer");

        /// <summary>A label with classes.</summary>
        public static Label Text(string text, params string[] classes)
        {
            var l = new Label(text);
            foreach (var c in classes) l.AddToClassList(c);
            return l;
        }

        /// <summary>A titled panel; returns the panel (add children to it).</summary>
        public static VisualElement Panel(string title, string hint = null)
        {
            var p = Box("sd-panel");
            if (!string.IsNullOrEmpty(title)) p.Add(Text(title.ToUpperInvariant(), "sd-panel__title"));
            if (!string.IsNullOrEmpty(hint)) p.Add(Text(hint, "sd-panel__hint"));
            return p;
        }

        /// <summary>A button that plays the UI click sound.</summary>
        public static Button Button(string text, Action onClick, params string[] classes)
        {
            var b = new Button(() =>
            {
                DemoShell.PlayClick();
                onClick?.Invoke();
            }) { text = text, focusable = false };
            b.AddToClassList("sd-btn");
            foreach (var c in classes) b.AddToClassList(c);
            b.RegisterCallback<PointerEnterEvent>(_ => DemoShell.PlayHover());
            return b;
        }

        /// <summary>Sets or clears the selected style.</summary>
        public static void SetSelected(VisualElement e, bool selected, string cls = "sd-btn--selected")
        {
            if (selected) e.AddToClassList(cls); else e.RemoveFromClassList(cls);
        }

        /// <summary>A labelled horizontal slider row with a value readout.</summary>
        public static Slider SliderRow(VisualElement parent, string label, float min, float max, float value, Action<float> onChange,
            Func<float, string> format = null, string tooltip = null)
        {
            var row = Row("sd-slider-row");
            var l = Text(label, "sd-slider-row__label");
            var s = new Slider(min, max) { value = value, focusable = false };
            s.AddToClassList("sd-slider");
            var v = Text(format != null ? format(value) : value.ToString("0.00"), "sd-slider-row__value");
            s.RegisterValueChangedCallback(e =>
            {
                v.text = format != null ? format(e.newValue) : e.newValue.ToString("0.00");
                onChange?.Invoke(e.newValue);
            });
            if (!string.IsNullOrEmpty(tooltip)) row.tooltip = tooltip;
            s.userData = new SliderInfo { Value = v, Format = format };
            row.Add(l);
            row.Add(s);
            row.Add(v);
            parent?.Add(row);
            return s;
        }

        private sealed class SliderInfo
        {
            public Label Value;
            public Func<float, string> Format;
        }

        /// <summary>Sets a slider made by <see cref="SliderRow"/> without notifying, updating its readout.</summary>
        public static void SetSlider(Slider s, float value)
        {
            s.SetValueWithoutNotify(value);
            if (s.userData is SliderInfo info) info.Value.text = info.Format != null ? info.Format(value) : value.ToString("0.00");
        }

        /// <summary>A styled toggle.</summary>
        public static Toggle Toggle(string label, bool value, Action<bool> onChange)
        {
            var t = new Toggle(label) { value = value, focusable = false };
            t.AddToClassList("sd-toggle");
            t.RegisterValueChangedCallback(e =>
            {
                DemoShell.PlayClick();
                onChange?.Invoke(e.newValue);
            });
            return t;
        }

        /// <summary>A key hint ("[Esc] Back").</summary>
        public static VisualElement Key(string key, string description)
        {
            var row = Box("sd-kbd");
            row.Add(Text(key, "sd-kbd__key"));
            row.Add(Text(description, "sd-kbd__desc"));
            return row;
        }

        /// <summary>A horizontal meter; returns the fill element (set its width percentage).</summary>
        public static VisualElement Meter(VisualElement parent, out VisualElement fill, float height = 6f)
        {
            var m = Box("sd-meter");
            m.style.height = height;
            fill = Box("sd-meter__fill");
            fill.style.width = Length.Percent(0);
            m.Add(fill);
            parent?.Add(m);
            return m;
        }

        /// <summary>Sets a meter fill (0..1) and optional colour.</summary>
        public static void SetMeter(VisualElement fill, float value, Color? color = null)
        {
            fill.style.width = Length.Percent(Mathf.Clamp01(value) * 100f);
            if (color.HasValue) fill.style.backgroundColor = color.Value;
        }

        /// <summary>A vertical scroll view styled for the demos.</summary>
        public static ScrollView Scroll()
        {
            var s = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            s.AddToClassList("sd-scroll");
            return s;
        }

        /// <summary>Makes an element ignore pointer input (decorative overlays).</summary>
        public static T NoPick<T>(T e) where T : VisualElement
        {
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        /// <summary>Sets absolute position in pixels.</summary>
        public static void Place(VisualElement e, float left, float top, float width = -1, float height = -1)
        {
            e.style.position = Position.Absolute;
            e.style.left = left;
            e.style.top = top;
            if (width >= 0) e.style.width = width;
            if (height >= 0) e.style.height = height;
        }

        /// <summary>Formats a linear gain as dB.</summary>
        public static string Db(float linear) => linear <= 0.0001f ? "-inf" : (20f * Mathf.Log10(linear)).ToString("0.0") + " dB";
    }
}
