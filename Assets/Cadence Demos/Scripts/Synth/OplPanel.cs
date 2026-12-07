// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.OPL;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// OPL page: browse the built-in Cadence FM-AdLib GM bank, see each instrument's operators and
    /// envelopes, and switch the chip between OPL2 (AdLib) and OPL3 (SB16), authentic and clean rendering.
    /// </summary>
    public sealed class OplPanel : EnginePanel
    {
        private readonly OPLSynthesizerAsset _base;
        private OPLSynthesizerAsset _runtime;
        private readonly OPLBank _bank = OPLBuiltInBank.Instance;
        private int _program;
        private Label _name, _kind, _budget;
        private VisualElement _ops;
        private CellMeterView _channels;
        private List<Button> _chipButtons, _renderButtons;

        /// <summary>Creates the page.</summary>
        public OplPanel(SynthesizerAsset asset) { _base = asset as OPLSynthesizerAsset; }

        /// <inheritdoc />
        public override string Label => "OPL";
        /// <inheritdoc />
        public override string Description => "Yamaha OPL-style FM: 2- and 4-operator voices with the chip's 8 waveforms, as heard on AdLib and Sound Blaster cards.";
        /// <inheritdoc />
        public override Color Accent => DemoUI.Cyan;
        /// <inheritdoc />
        public override SynthesizerAsset Asset
        {
            get
            {
                if (_runtime == null && _base != null)
                {
                    _runtime = Object.Instantiate(_base);
                    _runtime.name = _base.name + " (live)";
                    _runtime.hideFlags = HideFlags.DontSave;
                }
                return _runtime;
            }
        }
        /// <inheritdoc />
        protected override string BrowserTitle => OPLBuiltInBank.BankName;
        /// <inheritdoc />
        protected override string BrowserHint => "128 General MIDI instruments designed for the OPL, plus a drum bank.";

        /// <inheritdoc />
        protected override void BuildBrowser()
        {
            for (var i = 0; i < 128; i++)
            {
                var p = i;
                var inst = _bank.GetMelodic(i);
                var name = inst != null && !string.IsNullOrEmpty(inst.Name) ? inst.Name : GeneralMidi.GetProgramName(i);
                AddItem((i + 1).ToString("000"), name, () => SelectProgram(p), inst != null && inst.Kind != OPLInstrumentKind.TwoOp ? (inst.Kind == OPLInstrumentKind.FourOp ? "4-op" : "2x2") : null);
            }
        }

        /// <inheritdoc />
        protected override void BuildDetail(VisualElement root)
        {
            _name = DemoUI.Text("", "sd-huge");
            root.Add(_name);
            _kind = DemoUI.Text("", "sd-small", "sd-amber");
            root.Add(_kind);
            _chipButtons = Options(root, "Chip", new[] { "OPL2 (AdLib)", "OPL3 (SB16)" }, i => SetChip(i == 0 ? OPLChipMode.OPL2 : OPLChipMode.OPL3));
            _renderButtons = Options(root, "Rendering", new[] { "Authentic 49.7 kHz", "Clean" }, i => SetRender(i == 0 ? OPLRenderMode.Authentic : OPLRenderMode.Clean));
            var meterTitle = DemoUI.Text("HARDWARE CHANNELS IN USE", "sd-panel__title");
            meterTitle.style.marginTop = 10;
            root.Add(meterTitle);
            _channels = new CellMeterView { Cells = 18 };
            root.Add(_channels);
            _budget = DemoUI.Text("", "sd-tiny", "sd-muted", "sd-text");
            root.Add(_budget);
            var opsTitle = DemoUI.Text("OPERATORS  ·  waveform, frequency multiple, level and ADSR", "sd-panel__title");
            opsTitle.style.marginTop = 10;
            root.Add(opsTitle);
            _ops = DemoUI.Box();
            root.Add(_ops);
        }

        /// <inheritdoc />
        public override void OnActivated()
        {
            Host.SetStepHandler(d => SelectProgram((_program + d + 128) % 128));
            var a = (OPLSynthesizerAsset)Asset;
            Mark(_chipButtons, a.chipMode == OPLChipMode.OPL2 ? 0 : 1);
            Mark(_renderButtons, a.renderMode == OPLRenderMode.Authentic ? 0 : 1);
            SelectProgram(_program);
        }

        private void SetChip(OPLChipMode mode)
        {
            var a = (OPLSynthesizerAsset)Asset;
            a.chipMode = mode;
            Host.LoadSynth(a);
            Host.Program(_program);
            Host.Shell.Toast(mode == OPLChipMode.OPL2 ? "OPL2: 9 channels, 4 waveforms, mono (AdLib, 1987)" : "OPL3: 18 channels, 8 waveforms, 4-op, stereo (SB16)", Accent);
            Refresh();
        }

        private void SetRender(OPLRenderMode mode)
        {
            var a = (OPLSynthesizerAsset)Asset;
            a.renderMode = mode;
            Host.LoadSynth(a);
            Host.Program(_program);
            Refresh();
        }

        private void SelectProgram(int program)
        {
            _program = program;
            Select(program);
            Host.Program(program);
            Refresh();
        }

        private void Refresh()
        {
            var inst = _bank.GetMelodic(_program);
            var a = (OPLSynthesizerAsset)Asset;
            _name.text = inst != null && !string.IsNullOrEmpty(inst.Name) ? inst.Name : GeneralMidi.GetProgramName(_program);
            var chipChannels = a.chipMode == OPLChipMode.OPL2 ? 9 : 18;
            _channels.Cells = chipChannels;
            _budget.text = (a.chipMode == OPLChipMode.OPL2 ? "OPL2: 9 two-operator channels; 4-op instruments fall back to 2-op. " : "OPL3: 18 two-operator channels; a 4-op voice takes two. ") +
                           "When they run out, the oldest note is stolen, exactly the AdLib-era sound.";
            _ops.Clear();
            if (inst == null || inst.Empty)
            {
                _kind.text = "(empty slot)";
                return;
            }
            var opCount = inst.Kind == OPLInstrumentKind.TwoOp ? 2 : 4;
            _kind.text = (inst.Kind == OPLInstrumentKind.TwoOp ? "2-operator" : inst.Kind == OPLInstrumentKind.FourOp ? "4-operator" : "double voice (2 x 2-op)") +
                         "  ·  feedback " + inst.Feedback1 + "  ·  " + (inst.Connection1 == 0 ? "FM (op1 modulates op2)" : "additive (AM)") +
                         (inst.FixedPitch ? "  ·  fixed note " + inst.FixedNote : "");
            for (var i = 0; i < opCount; i++)
            {
                var o = inst.Operators[i];
                var row = DemoUI.Row();
                row.style.marginBottom = 4;
                var carrier = i == 1 || i == 3;
                var label = DemoUI.Text("OP" + (i + 1) + (carrier ? " car" : " mod"), "sd-small");
                label.style.width = 64;
                label.style.color = carrier ? DemoUI.Amber : DemoUI.VioletLight;
                row.Add(label);
                var info = DemoUI.Text(((OPLWaveform)(o.Waveform & 7)) + "  x" + (o.Multiplier == 0 ? "0.5" : o.Multiplier.ToString()) + "  TL " + o.TotalLevel, "sd-tiny", "sd-muted");
                info.style.width = 190;
                row.Add(info);
                var env = new EnvelopeView();
                env.style.flexGrow = 1;
                env.style.height = 34;
                env.TimeSpan = 3f;
                var attack = (15 - o.Attack) / 15f * 0.4f + 0.005f;
                var decay = (15 - o.Decay) / 15f * 0.9f + 0.02f;
                var sustain = 1f - o.SustainLevel / 15f;
                var release = (15 - o.Release) / 15f * 1.2f + 0.02f;
                var hold = o.Sustaining ? 1.2f : 0f;
                var level = 1f - o.TotalLevel / 63f;
                var pts = new List<Vector2> { new Vector2(0, 0), new Vector2(attack, level), new Vector2(attack + decay, sustain * level) };
                var relStart = o.Sustaining ? attack + decay + hold : attack + decay;
                if (o.Sustaining) pts.Add(new Vector2(relStart, sustain * level));
                pts.Add(new Vector2(relStart + release, 0f));
                env.ReleaseTime = attack + decay + hold;
                env.AddCurve(pts, carrier ? DemoUI.Amber : DemoUI.VioletLight);
                row.Add(env);
                _ops.Add(row);
            }
        }

        /// <inheritdoc />
        public override void Tick()
        {
            _channels.Lit = Host.Activity.VoiceCount;
        }

        /// <inheritdoc />
        public override float PhraseBpm => 132f;

        /// <inheritdoc />
        public override IEnumerable<(float, float, int, int)> DemoPhrase()
        {
            int[] riff = { 57, 60, 64, 69, 67, 64, 60, 62, 64, 62, 60, 59, 57, 59, 60, 64 };
            for (var i = 0; i < riff.Length; i++) yield return (i * 0.5f, 0.45f, riff[i], 104);
            int[][] chords = { new[] { 45, 52, 57, 60, 64 }, new[] { 41, 48, 53, 57, 60 }, new[] { 43, 50, 55, 59, 62 }, new[] { 40, 47, 52, 56, 59 } };
            for (var c = 0; c < 4; c++) foreach (var n in chords[c]) yield return (8f + c * 2f, 1.9f, n, 90);
        }
    }
}
