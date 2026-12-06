// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// A 20-character dot-matrix LCD (5×7 glyphs in 5×8 cells) like the MT-32's front panel, drawn as
    /// vector dots so it stays crisp at any size. Amber or green backlight.
    /// </summary>
    public sealed class LcdView : VisualElement
    {
        /// <summary>Characters per line.</summary>
        public const int Columns = 20;
        private string _text = "";
        private bool _green;

        /// <summary>Creates the LCD.</summary>
        public LcdView()
        {
            style.height = 86;
            style.flexShrink = 0;
            generateVisualContent += Draw;
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Displayed text (first 20 characters).</summary>
        public string Text
        {
            get => _text;
            set
            {
                value = value ?? "";
                if (value == _text) return;
                _text = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>Green (true) or amber (false) backlight.</summary>
        public bool Green
        {
            get => _green;
            set { _green = value; MarkDirtyRepaint(); }
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 10 || r.height < 10) return;
            Color frame, bg, lit, unlit;
            if (_green)
            {
                frame = new Color32(0x05, 0x0D, 0x05, 0xFF); bg = new Color32(0x0C, 0x1C, 0x0C, 0xFF);
                lit = new Color32(0x9C, 0xFF, 0x57, 0xFF); unlit = new Color32(0x17, 0x2E, 0x15, 0xFF);
            }
            else
            {
                frame = new Color32(0x0D, 0x07, 0x01, 0xFF); bg = new Color32(0x1C, 0x0F, 0x02, 0xFF);
                lit = new Color32(0xFF, 0xB3, 0x2E, 0xFF); unlit = new Color32(0x30, 0x1D, 0x07, 0xFF);
            }

            // Layout: 20 cells of 5 dots + 1 gap = 119 dot columns, 8 dot rows, plus margins.
            const int dotsX = Columns * 6 - 1, dotsY = 8;
            var margin = 10f;
            var pitch = Mathf.Min((r.width - margin * 2) / dotsX, (r.height - margin * 2) / dotsY);
            var w = pitch * dotsX;
            var h = pitch * dotsY;
            var ox = (r.width - w) * 0.5f;
            var oy = (r.height - h) * 0.5f;
            var dot = pitch * 0.82f;

            Gfx.Begin();
            Gfx.Rect(0, 0, r.width, r.height, frame);
            Gfx.Rect(ox - pitch * 2, oy - pitch * 2, w + pitch * 4, h + pitch * 4, bg);
            var glow = Gfx.A(lit, 0.16f);
            for (var c = 0; c < Columns; c++)
            {
                var ch = c < _text.Length ? _text[c] : ' ';
                var glyph = (ch >= 32 && ch < 127) ? ch - 32 : '?' - 32;
                for (var row = 0; row < 8; row++)
                {
                    var bits = row < 7 ? LcdFont.Glyphs[glyph * 7 + row] : 0;
                    for (var col = 0; col < 5; col++)
                    {
                        var on = (bits & (0x10 >> col)) != 0;
                        var x = ox + (c * 6 + col) * pitch;
                        var y = oy + row * pitch;
                        if (on) Gfx.Rect(x - pitch * 0.25f, y - pitch * 0.25f, dot + pitch * 0.5f, dot + pitch * 0.5f, glow);
                        Gfx.Rect(x, y, dot, dot, on ? lit : unlit);
                    }
                }
            }
            Gfx.End(mgc);
        }
    }
}
