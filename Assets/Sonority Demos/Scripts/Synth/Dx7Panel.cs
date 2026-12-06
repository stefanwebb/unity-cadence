// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound;
using StefanWebb.Sound.Synths.DX7;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// DX7 page: browse the 64 original Sonority FM patches, see the algorithm diagram and the six operator
    /// envelopes, and tweak algorithm, feedback and operator levels live through the synth's parameter queue.
    /// </summary>
    public sealed class Dx7Panel : EnginePanel
    {
        private readonly SynthesizerAsset _asset;
        private readonly DX7Bank[] _banks = DX7BuiltInBanks.CreateAll();
        private int _program;
        private DX7Patch _patch;
        private Label _name, _algLabel, _info;
        private AlgorithmView _alg;
        private readonly EnvelopeView[] _env = new EnvelopeView[6];
        private readonly Label[] _opLabels = new Label[6];
        private readonly Slider[] _levels = new Slider[6];
        private Slider _algSlider, _fbSlider, _lfoSlider;
        private bool _syncing;

        /// <summary>Creates the page.</summary>
        public Dx7Panel(SynthesizerAsset asset) { _asset = asset; }

        /// <inheritdoc />
        public override string Label => "DX7";
        /// <inheritdoc />
        public override string Description => "6-operator FM in the style of the DX7: 32 algorithms, per-operator envelopes, original Sonority FM banks (no factory ROMs).";
        /// <inheritdoc />
        public override SynthesizerAsset Asset => _asset;
        /// <inheritdoc />
        protected override string BrowserTitle => "Sonority FM patches";
        /// <inheritdoc />
        protected override string BrowserHint => "Two 32-voice banks (.syx), written from scratch.";

        private DX7Synthesizer Synth => Host.Source.SynthesizerInstance as DX7Synthesizer;

        /// <inheritdoc />
        protected override void BuildBrowser()
        {
            for (var b = 0; b < _banks.Length; b++)
            {
                AddHeading(DX7BuiltInBanks.Names[b]);
                for (var v = 0; v < _banks[b].Count; v++)
                {
                    var program = b * 32 + v;
                    AddItem((b == 0 ? "A" : "B") + (v + 1).ToString("00"), _banks[b].Voices[v].Name.Trim(), () => SelectProgram(program));
                }
            }
        }

        /// <inheritdoc />
        protected override void BuildDetail(VisualElement root)
        {
            var top = DemoUI.Row();
            top.style.alignItems = Align.FlexStart;
            var left = DemoUI.Box();
            left.style.width = 300;
            left.style.marginRight = 16;
            _name = DemoUI.Text("", "sd-huge");
            left.Add(_name);
            _algLabel = DemoUI.Text("", "sd-small", "sd-amber");
            left.Add(_algLabel);
            _alg = new AlgorithmView();
            _alg.style.marginTop = 8;
            left.Add(_alg);
            var legend = DemoUI.Text("amber = carriers (heard)  ·  violet = modulators  ·  orange loop = feedback", "sd-tiny", "sd-muted", "sd-text");
            left.Add(legend);
            _algSlider = DemoUI.SliderRow(left, "Algorithm", 1, 32, 1, v => Tweak(DX7Parameters.Algorithm, Mathf.RoundToInt(v) - 1), v => Mathf.RoundToInt(v).ToString());
            _fbSlider = DemoUI.SliderRow(left, "Feedback", 0, 7, 0, v => Tweak(DX7Parameters.Feedback, Mathf.RoundToInt(v)), v => Mathf.RoundToInt(v).ToString());
            _lfoSlider = DemoUI.SliderRow(left, "LFO pitch", 0, 99, 0, v => Tweak(DX7Parameters.LfoPitchModDepth, Mathf.RoundToInt(v)), v => Mathf.RoundToInt(v).ToString());
            _info = DemoUI.Text("", "sd-tiny", "sd-muted", "sd-text");
            _info.style.marginTop = 6;
            left.Add(_info);
            top.Add(left);

            var ops = DemoUI.Box("sd-grow");
            ops.Add(DemoUI.Text("OPERATORS  ·  envelope (note held, then released)  ·  output level", "sd-panel__title"));
            for (var i = 0; i < 6; i++)
            {
                var op = i;
                var row = DemoUI.Row();
                row.style.marginBottom = 4;
                _opLabels[i] = DemoUI.Text("", "sd-small");
                _opLabels[i].style.width = 120;
                row.Add(_opLabels[i]);
                _env[i] = new EnvelopeView();
                _env[i].style.flexGrow = 1;
                _env[i].style.height = 38;
                row.Add(_env[i]);
                var lv = new Slider(0, 99) { focusable = false };
                lv.AddToClassList("sd-slider");
                lv.style.width = 110;
                lv.RegisterValueChangedCallback(e => TweakOp(op, DX7OperatorParam.OutputLevel, Mathf.RoundToInt(e.newValue)));
                _levels[i] = lv;
                row.Add(lv);
                ops.Add(row);
            }
            ops.Add(DemoUI.Text("Sliders send DX7 parameter changes to the running synth (QueueParameter / QueueOperatorParameter), exactly like editing on the hardware's panel.", "sd-tiny", "sd-muted", "sd-text"));
            top.Add(ops);
            root.Add(top);
        }

        /// <inheritdoc />
        public override void OnActivated()
        {
            Host.SetStepHandler(d => SelectProgram((_program + d + 64) % 64));
            SelectProgram(_program);
        }

        private void SelectProgram(int program)
        {
            _program = program;
            Select(program);
            Host.Program(program);
            _patch = _banks[program / 32].Voices[program % 32].Clone();
            Refresh();
        }

        private void Tweak(int parameter, int value)
        {
            if (_syncing || _patch == null) return;
            _patch.SetParameter(parameter, value);
            Synth?.QueueParameter(0, parameter, value);
            Refresh();
        }

        private void TweakOp(int op, DX7OperatorParam param, int value)
        {
            if (_syncing || _patch == null) return;
            _patch.SetParameter(DX7Parameters.OperatorParameter(op, param), value);
            Synth?.QueueOperatorParameter(0, op, param, value);
            Refresh();
        }

        private void Refresh()
        {
            if (_patch == null) return;
            _syncing = true;
            _name.text = _patch.Name.Trim();
            var alg = _patch.Algorithm;
            _algLabel.text = "Algorithm " + (alg + 1) + "  ·  feedback " + _patch.Feedback + "  ·  " + DX7Algorithms.CarrierCount(alg) + " carriers  ·  program " + (_program + 1);
            _alg.Algorithm = alg;
            DemoUI.SetSlider(_algSlider, alg + 1);
            DemoUI.SetSlider(_fbSlider, _patch.Feedback);
            DemoUI.SetSlider(_lfoSlider, _patch.LfoPitchModDepth);
            _info.text = "LFO " + DX7Parameters.LfoWaveName(_patch.LfoWave) + " speed " + _patch.LfoSpeed + "  ·  transpose " + (_patch.Transpose - 24) + " st";

            var curves = new List<Vector2>[6];
            var rel = new float[6];
            var span = 0.5f;
            for (var i = 0; i < 6; i++)
            {
                var pts = DX7EnvelopeShape.Operator(_patch.Operators[i], 60, out rel[i], 3f, 0.25f, 2f);
                curves[i] = new List<Vector2>(pts.Count);
                foreach (var p in pts) curves[i].Add(new Vector2(p.Time, p.Value));
                if (pts.Count > 0) span = Mathf.Max(span, pts[pts.Count - 1].Time);
            }
            for (var i = 0; i < 6; i++)
            {
                var o = _patch.Operators[i];
                var carrier = DX7Algorithms.IsCarrier(alg, i);
                var c = carrier ? DemoUI.Amber : DemoUI.VioletLight;
                _opLabels[i].text = "OP" + (i + 1) + "  " + o.FrequencyLabel + (carrier ? "  ●" : "");
                _opLabels[i].style.color = c;
                _env[i].ClearCurves();
                _env[i].TimeSpan = span;
                _env[i].ReleaseTime = rel[i];
                _env[i].AddCurve(curves[i], Gfx.A(c, 0.35f + 0.65f * o.OutputLevel / 99f));
                _levels[i].SetValueWithoutNotify(o.OutputLevel);
                _alg.Levels[i] = o.OutputLevel / 99f;
            }
            _alg.MarkDirtyRepaint();
            _syncing = false;
        }

        /// <inheritdoc />
        public override IEnumerable<(float, float, int, int)> DemoPhrase()
        {
            // An e-piano style comp and a little run.
            int[][] chords = { new[] { 50, 57, 60, 65 }, new[] { 55, 59, 62, 65 }, new[] { 48, 55, 59, 64 }, new[] { 45, 52, 55, 60 } };
            for (var c = 0; c < 4; c++)
            {
                foreach (var n in chords[c]) yield return (c * 2f, 0.9f, n, 92);
                foreach (var n in chords[c]) yield return (c * 2f + 1.5f, 0.4f, n, 70);
            }
            int[] run = { 72, 74, 77, 79, 81, 79, 77, 74 };
            for (var i = 0; i < run.Length; i++) yield return (6f + i * 0.25f, 0.24f, run[i], 100);
        }
    }
}
