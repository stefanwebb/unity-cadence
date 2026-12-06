// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>A titled panel with a scrolling, newest-first list of coloured log lines.</summary>
    public sealed class LogPanel
    {
        private readonly ScrollView _scroll;
        private readonly int _max;

        /// <summary>The panel element.</summary>
        public VisualElement Panel { get; }

        /// <summary>Creates the panel.</summary>
        public LogPanel(string title, string hint, int maxLines = 40)
        {
            _max = maxLines;
            Panel = DemoUI.Panel(title, hint);
            Panel.style.flexGrow = 1;
            _scroll = DemoUI.Scroll();
            Panel.Add(_scroll);
        }

        /// <summary>Adds a line at the top.</summary>
        public void Add(string name, string data, Color color)
        {
            var row = DemoUI.Box("ev-line");
            row.Add(DemoUI.Text(Time.timeSinceLevelLoad.ToString("0.00") + "s", "ev-time")); // scene time, not session time
            var n = DemoUI.Text(name, "ev-name");
            n.style.color = color;
            row.Add(n);
            if (!string.IsNullOrEmpty(data))
            {
                var d = DemoUI.Text(data, "ev-data");
                d.style.whiteSpace = WhiteSpace.Normal;
                d.style.flexShrink = 1;
                row.Add(d);
            }
            _scroll.contentContainer.Insert(0, row);
            while (_scroll.contentContainer.childCount > _max) _scroll.contentContainer.RemoveAt(_scroll.contentContainer.childCount - 1);
        }
    }
}
