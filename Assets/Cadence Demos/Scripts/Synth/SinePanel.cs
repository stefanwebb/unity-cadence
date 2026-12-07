// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>Sine page: the reference synthesizer, the smallest possible ISynthesizer.</summary>
    public sealed class SinePanel : EnginePanel
    {
        private readonly SynthesizerAsset _asset;

        /// <summary>Creates the page.</summary>
        public SinePanel(SynthesizerAsset asset) { _asset = asset; }

        /// <inheritdoc />
        public override string Label => "Sine";
        /// <inheritdoc />
        public override string Description => "The reference SineSynthesizer: about 90 lines on top of SynthesizerBase, which handles sustain, RPNs, resets and voice bookkeeping.";
        /// <inheritdoc />
        public override Color Accent => DemoUI.VioletLight;
        /// <inheritdoc />
        public override SynthesizerAsset Asset => _asset;
        /// <inheritdoc />
        protected override string BrowserTitle => "Sine";

        /// <inheritdoc />
        protected override void BuildBrowser()
        {
            AddItem("01", "Pure sine", null);
            Select(0);
        }

        /// <inheritdoc />
        protected override void BuildDetail(VisualElement root)
        {
            root.Add(DemoUI.Text("Pure sine", "sd-huge"));
            root.Add(DemoUI.Text("Your own synth starts here", "sd-small", "sd-amber"));
            var t = DemoUI.Text(
                "Derive from SynthesizerBase, implement voices, and wrap it in a SynthesizerAsset subclass so MidiPlayer and " +
                "SynthesizerSource can pick it in the Inspector. Rendering is allocation-free on the audio thread; MIDI arrives " +
                "through the same queue every engine uses. Compare the scope here with the FM and LA engines: one partial, " +
                "no harmonics, just the fundamental.", "sd-small", "sd-muted", "sd-text");
            t.style.marginTop = 10;
            t.style.maxWidth = 760;
            root.Add(t);
        }

        /// <inheritdoc />
        public override void OnActivated() => Host.SetStepHandler(null);
    }
}
