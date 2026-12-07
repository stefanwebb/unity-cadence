// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// One synthesizer engine page of the Synth Playground: a browser list (left column), a detail view
    /// (centre) and per-frame updates. The host owns the <see cref="SynthesizerSource"/> and the keyboard.
    /// </summary>
    public abstract class EnginePanel
    {
        /// <summary>The playground.</summary>
        protected SynthPlaygroundController Host;
        private readonly List<VisualElement> _items = new List<VisualElement>();
        private ScrollView _scroll;

        /// <summary>Tab label.</summary>
        public abstract string Label { get; }
        /// <summary>One-line description.</summary>
        public abstract string Description { get; }
        /// <summary>Accent colour.</summary>
        public virtual Color Accent => DemoUI.Amber;
        /// <summary>MIDI channel the keyboard plays (zero-based).</summary>
        public virtual int Channel => 0;
        /// <summary>The synthesizer asset to load when this page is activated.</summary>
        public abstract SynthesizerAsset Asset { get; }

        /// <summary>Browser panel root (left column).</summary>
        public VisualElement Browser { get; private set; }
        /// <summary>Detail panel root (centre).</summary>
        public VisualElement Detail { get; private set; }

        /// <summary>Builds both panels.</summary>
        public void Build(SynthPlaygroundController host)
        {
            Host = host;
            Browser = DemoUI.Panel(BrowserTitle, BrowserHint);
            Browser.style.flexGrow = 1;
            _scroll = DemoUI.Scroll();
            Browser.Add(_scroll);
            BuildBrowser();
            Detail = DemoUI.Panel(null);
            Detail.style.flexGrow = 1;
            BuildDetail(Detail);
        }

        /// <summary>Title of the browser panel.</summary>
        protected virtual string BrowserTitle => Label + " sounds";
        /// <summary>Hint under the browser title.</summary>
        protected virtual string BrowserHint => null;

        /// <summary>Fill the browser with <see cref="AddItem"/>.</summary>
        protected abstract void BuildBrowser();
        /// <summary>Build the centre view.</summary>
        protected abstract void BuildDetail(VisualElement root);

        /// <summary>Called after the host loaded <see cref="Asset"/> into the synthesizer source.</summary>
        public virtual void OnActivated() { }
        /// <summary>Called every frame while active.</summary>
        public virtual void Tick() { }
        /// <summary>Notes for the "demo phrase" button: (beat, length, note, velocity).</summary>
        public virtual IEnumerable<(float beat, float length, int note, int velocity)> DemoPhrase() => SynthPlaygroundController.DefaultPhrase();
        /// <summary>Tempo of the demo phrase.</summary>
        public virtual float PhraseBpm => 112f;

        /// <summary>Adds a browser entry.</summary>
        protected VisualElement AddItem(string index, string name, Action onClick, string tag = null)
        {
            var item = DemoUI.Box("sd-item");
            item.Add(DemoUI.NoPick(DemoUI.Text(index, "sd-item__index")));
            item.Add(DemoUI.NoPick(DemoUI.Text(name, "sd-item__name")));
            if (tag != null) item.Add(DemoUI.NoPick(DemoUI.Text(tag, "hub-tag")));
            var i = _items.Count;
            item.RegisterCallback<ClickEvent>(_ =>
            {
                Select(i);
                onClick?.Invoke();
            });
            _items.Add(item);
            _scroll.Add(item);
            return item;
        }

        /// <summary>Adds a section heading to the browser.</summary>
        protected void AddHeading(string text)
        {
            var l = DemoUI.Text(text.ToUpperInvariant(), "sd-panel__title");
            l.style.marginTop = 8;
            _scroll.Add(l);
        }

        /// <summary>Highlights browser entry <paramref name="index"/>.</summary>
        protected void Select(int index)
        {
            for (var k = 0; k < _items.Count; k++) DemoUI.SetSelected(_items[k], k == index, "sd-item--selected");
        }

        /// <summary>Browser entry by index.</summary>
        protected VisualElement Item(int index) => index >= 0 && index < _items.Count ? _items[index] : null;

        /// <summary>A labelled row of option buttons; returns the buttons.</summary>
        protected static List<Button> Options(VisualElement parent, string label, string[] options, Action<int> onPick)
        {
            var row = DemoUI.Row();
            row.style.marginTop = 4;
            var l = DemoUI.Text(label, "sd-small", "sd-muted");
            l.style.width = 92;
            row.Add(l);
            var list = new List<Button>();
            for (var i = 0; i < options.Length; i++)
            {
                var idx = i;
                Button b = null;
                b = DemoUI.Button(options[i], () =>
                {
                    foreach (var o in list) DemoUI.SetSelected(o, o == b);
                    onPick(idx);
                }, "sd-btn--small");
                list.Add(b);
                row.Add(b);
            }
            parent.Add(row);
            return list;
        }

        /// <summary>Selects option <paramref name="index"/> visually.</summary>
        protected static void Mark(List<Button> buttons, int index)
        {
            for (var i = 0; i < buttons.Count; i++) DemoUI.SetSelected(buttons[i], i == index);
        }
    }
}
