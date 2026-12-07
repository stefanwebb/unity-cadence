// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Synths.Chip;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// Chip page: browse the built-in chiptune instruments, see their frame macros (volume, arpeggio,
    /// pitch, duty) as tracker-style step graphs, and compare authentic vs clean output and hardware voice limits.
    /// </summary>
    public sealed class ChipPanel : EnginePanel
    {
        private readonly ChipSynthesizerAsset _base;
        private ChipSynthesizerAsset _runtime;
        private readonly List<ChipInstrument> _instruments = ChipBuiltInBank.CreateInstruments();
        private int _program;
        private Label _name, _wave, _limits;
        private StepGraphView _vol, _arp, _pitch, _duty;
        private Label _volL, _arpL, _pitchL, _dutyL;
        private CellMeterView _voices;
        private List<Button> _modeButtons, _limitButtons, _filterButtons;
        private float _cursorTime = -1f;

        /// <summary>Creates the page.</summary>
        public ChipPanel(SynthesizerAsset asset) { _base = asset as ChipSynthesizerAsset; }

        /// <inheritdoc />
        public override string Label => "Chip";
        /// <inheritdoc />
        public override string Description => "Programmable sound generator in the style of 8-bit consoles: pulse, triangle, noise and wavetable voices driven by 60 Hz frame macros.";
        /// <inheritdoc />
        public override Color Accent => new Color(1f, 0.43f, 0.71f);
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
        protected override string BrowserTitle => ChipBuiltInBank.SetName + " instruments";
        /// <inheritdoc />
        protected override string BrowserHint => "Leads, arps, basses, pads and effects built from macros.";

        /// <inheritdoc />
        protected override void BuildBrowser()
        {
            for (var i = 0; i < _instruments.Count; i++)
            {
                var p = i;
                AddItem((i + 1).ToString("00"), _instruments[i].Name, () => SelectProgram(p), _instruments[i].Waveform.ToString());
            }
        }

        /// <inheritdoc />
        protected override void BuildDetail(VisualElement root)
        {
            _name = DemoUI.Text("", "sd-huge");
            root.Add(_name);
            _wave = DemoUI.Text("", "sd-small", "sd-amber");
            root.Add(_wave);
            _modeButtons = Options(root, "Output", new[] { "Authentic", "Clean" }, i => Apply(a => a.mode = i == 0 ? ChipOutputMode.Authentic : ChipOutputMode.Clean));
            _limitButtons = Options(root, "Voices", new[] { "Unlimited", "Hardware limits" }, i => Apply(a => a.limitVoices = i == 1));
            _filterButtons = Options(root, "Filter", new[] { "None", "NES", "Famicom", "Handheld" }, i => Apply(a => a.outputFilter = (ChipOutputFilter)i));
            _limits = DemoUI.Text("", "sd-tiny", "sd-muted", "sd-text");
            root.Add(_limits);
            var vt = DemoUI.Text("VOICES SOUNDING", "sd-panel__title");
            vt.style.marginTop = 8;
            root.Add(vt);
            _voices = new CellMeterView { Cells = 16 };
            root.Add(_voices);

            var mt = DemoUI.Text("FRAME MACROS  ·  one step per 1/60 s  ·  green = loop, red = release", "sd-panel__title");
            mt.style.marginTop = 10;
            root.Add(mt);
            var grid = DemoUI.Row();
            grid.style.flexWrap = Wrap.Wrap;
            _vol = Macro(grid, "Volume", out _volL);
            _arp = Macro(grid, "Arpeggio (semitones)", out _arpL);
            _pitch = Macro(grid, "Pitch", out _pitchL);
            _duty = Macro(grid, "Duty cycle", out _dutyL);
            root.Add(grid);
        }

        private static StepGraphView Macro(VisualElement parent, string title, out Label info)
        {
            var box = DemoUI.Box();
            box.style.width = Length.Percent(48);
            box.style.marginRight = Length.Percent(2);
            box.style.marginBottom = 8;
            var row = DemoUI.Row();
            row.Add(DemoUI.Text(title, "sd-small"));
            row.Add(DemoUI.Spacer());
            info = DemoUI.Text("", "sd-tiny", "sd-muted");
            row.Add(info);
            box.Add(row);
            var g = new StepGraphView();
            box.Add(g);
            parent.Add(box);
            return g;
        }

        private void Apply(System.Action<ChipSynthesizerAsset> change)
        {
            var a = (ChipSynthesizerAsset)Asset;
            change(a);
            Host.LoadSynth(a);
            Host.Program(_program);
            Refresh();
        }

        /// <inheritdoc />
        public override void OnActivated()
        {
            Host.SetStepHandler(d => SelectProgram((_program + d + _instruments.Count) % _instruments.Count));
            var a = (ChipSynthesizerAsset)Asset;
            Mark(_modeButtons, a.mode == ChipOutputMode.Authentic ? 0 : 1);
            Mark(_limitButtons, a.limitVoices ? 1 : 0);
            Mark(_filterButtons, (int)a.outputFilter);
            SelectProgram(_program);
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
            var inst = _instruments[_program];
            var a = (ChipSynthesizerAsset)Asset;
            _name.text = inst.Name;
            _wave.text = inst.Waveform + (inst.Waveform == ChipWaveform.Pulse ? "  ·  duty " + inst.Duty : "") +
                         (inst.VibratoDepth > 0 ? "  ·  vibrato " + inst.VibratoDepth.ToString("0") + " cents" : "") + "  ·  release " + inst.ReleaseTicks + " frames";
            var l = a.voiceLimits;
            _limits.text = a.limitVoices
                ? "Hardware limits: " + l.Pulse + " pulse, " + l.Triangle + " triangle, " + l.Noise + " noise, " + l.Wavetable + " wave. Play a chord: older notes of the same type are cut, the classic chiptune juggling act."
                : "Unlimited polyphony (clean-mode convenience). Switch to hardware limits to hear a real chip's constraints.";
            Show(_vol, _volL, inst.VolumeMacro, 0, 15, DemoUI.Amber);
            Show(_arp, _arpL, inst.ArpeggioMacro, -12, 24, DemoUI.VioletLight);
            Show(_pitch, _pitchL, inst.PitchMacro, -16, 16, DemoUI.Cyan);
            Show(_duty, _dutyL, inst.DutyMacro, 0, 3, new Color(1f, 0.43f, 0.71f));
        }

        private static void Show(StepGraphView g, Label info, ChipMacro m, float min, float max, Color c)
        {
            if (m == null || m.IsEmpty)
            {
                g.Set(new int[0], -1, -1, min, max, c);
                info.text = "(none)";
                return;
            }
            var lo = min;
            var hi = max;
            foreach (var v in m.Steps)
            {
                lo = Mathf.Min(lo, v);
                hi = Mathf.Max(hi, v);
            }
            g.Set(m.Steps, m.Loop, m.Release, lo, hi, c);
            info.text = m.Length + " steps" + (m.Speed > 1 ? " · speed " + m.Speed : "") + (m.Loop >= 0 ? " · loops" : "");
        }

        /// <inheritdoc />
        public override void Tick()
        {
            _voices.Lit = Host.Activity.VoiceCount;
            // Animate a macro cursor while any note is down.
            var anyOn = Host.Activity.NoteCounts[0] > 0;
            if (anyOn)
            {
                if (_cursorTime < 0f) _cursorTime = 0f;
                _cursorTime += Time.deltaTime;
            }
            else _cursorTime = -1f;
            var step = _cursorTime < 0f ? -1f : Mathf.Floor(_cursorTime * 60f);
            foreach (var (g, m) in new[] { (_vol, _instruments[_program].VolumeMacro), (_arp, _instruments[_program].ArpeggioMacro), (_pitch, _instruments[_program].PitchMacro), (_duty, _instruments[_program].DutyMacro) })
            {
                if (m == null || m.IsEmpty || step < 0f) { g.Cursor = -1f; g.MarkDirtyRepaint(); continue; }
                var s = (int)step / Mathf.Max(1, m.Speed);
                if (s >= m.Length) s = m.Loop >= 0 ? m.Loop + (s - m.Loop) % Mathf.Max(1, (m.Release >= 0 ? m.Release : m.Length) - m.Loop) : m.Length - 1;
                g.Cursor = Mathf.Clamp(s, 0, m.Length - 1);
                g.MarkDirtyRepaint();
            }
        }

        /// <inheritdoc />
        public override float PhraseBpm => 140f;

        /// <inheritdoc />
        public override IEnumerable<(float, float, int, int)> DemoPhrase()
        {
            int[] mel = { 72, 76, 79, 84, 83, 79, 76, 79, 81, 77, 74, 77, 79, 76, 72, 67 };
            for (var i = 0; i < mel.Length; i++) yield return (i * 0.5f, 0.4f, mel[i], 100);
            int[] bass = { 48, 55, 45, 52, 41, 48, 43, 50 };
            for (var i = 0; i < bass.Length; i++) yield return (i * 1f, 0.5f, bass[i], 90);
        }
    }
}
