// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Synths.LA;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// LA-like page: the front-panel LCD rendered big, SysEx display messages like a 1990 adventure game,
    /// loading a game-style setup .syx with custom timbres and sound effects, the 128 presets, and the
    /// 32-partial meter.
    /// </summary>
    public sealed class LAPanel : EnginePanel
    {
        private static readonly string[] Messages = { "Insert Disk 2", "Loading...", "Game saved.", "Thank you for playing", "Cadence LA Synth" };
        private static readonly string[] CustomNames = { "SpaceBass", "GlassPad", "Laser", "Thunder" };

        private readonly SynthesizerAsset _asset;
        private LcdView _lcd;
        private CellMeterView _partials;
        private readonly VisualElement[] _parts = new VisualElement[9];
        private Label _stats, _program;
        private TextField _text;
        private bool _setupLoaded;
        private int _current;
        private readonly List<Label> _customLabels = new List<Label>();

        /// <summary>Creates the page.</summary>
        public LAPanel(SynthesizerAsset asset) { _asset = asset; }

        /// <inheritdoc />
        public override string Label => "LA-like";
        /// <inheritdoc />
        public override string Description => "Original LA-style synthesis, MT-32-compatible at the SysEx level: PCM attacks plus synthesized partials, 9 parts, rhythm part, reverb and the famous 32-partial limit.";
        /// <inheritdoc />
        public override Color Accent => DemoUI.Ember;
        /// <inheritdoc />
        public override int Channel => 1; // Standard mapping: part 1 listens on MIDI channel 2.
        /// <inheritdoc />
        public override SynthesizerAsset Asset => _asset;
        /// <inheritdoc />
        protected override string BrowserTitle => "LA-like presets";
        /// <inheritdoc />
        protected override string BrowserHint => "Part 1 on MIDI channel 2 (standard mapping). Load the example setup to fill programs 125-128 with custom timbres.";

        private LASynthesizer Synth => Host.Source.SynthesizerInstance as LASynthesizer;

        /// <inheritdoc />
        protected override void BuildBrowser()
        {
            for (var i = 0; i < 128; i++)
            {
                var p = i;
                var item = AddItem((i + 1).ToString("000"), LAPresets.Names[i], () => SelectProgram(p));
                if (i >= 124) _customLabels.Add(item.Q<Label>(className: "sd-item__name"));
            }
        }

        /// <inheritdoc />
        protected override void BuildDetail(VisualElement root)
        {
            root.Add(DemoUI.Text("FRONT PANEL", "sd-panel__title"));
            var lcdFrame = DemoUI.Box();
            lcdFrame.style.backgroundColor = new Color(0.08f, 0.07f, 0.09f);
            lcdFrame.style.paddingLeft = lcdFrame.style.paddingRight = lcdFrame.style.paddingTop = lcdFrame.style.paddingBottom = 10;
            lcdFrame.style.borderTopLeftRadius = lcdFrame.style.borderTopRightRadius = lcdFrame.style.borderBottomLeftRadius = lcdFrame.style.borderBottomRightRadius = 8;
            lcdFrame.style.borderBottomWidth = 3;
            lcdFrame.style.borderBottomColor = new Color(0.02f, 0.02f, 0.03f);
            _lcd = new LcdView();
            _lcd.style.height = 104;
            lcdFrame.Add(_lcd);
            var partsRow = DemoUI.Row();
            partsRow.style.marginTop = 8;
            for (var i = 0; i < 9; i++)
            {
                var col = DemoUI.Box();
                col.style.alignItems = Align.Center;
                col.style.marginRight = 14;
                _parts[i] = DemoUI.Box("sd-led");
                col.Add(_parts[i]);
                col.Add(DemoUI.Text(i < 8 ? "PART " + (i + 1) : "RHYTHM", "sd-tiny", "sd-muted"));
                partsRow.Add(col);
            }
            partsRow.Add(DemoUI.Spacer());
            var green = DemoUI.Button("Green / amber LCD", () => _lcd.Green = !_lcd.Green, "sd-btn--small");
            partsRow.Add(green);
            lcdFrame.Add(partsRow);
            root.Add(lcdFrame);

            var cols = DemoUI.Row();
            cols.style.alignItems = Align.FlexStart;
            cols.style.marginTop = 10;
            var left = DemoUI.Box("sd-grow");
            left.Add(DemoUI.Text("DISPLAY MESSAGES (ROLAND SYSEX DT1 TO ADDRESS 20 00 00)", "sd-panel__title"));
            var msgs = DemoUI.Box("sd-wrap");
            foreach (var m in Messages)
            {
                var text = m;
                msgs.Add(DemoUI.Button(text, () => Show(text), "sd-btn--small"));
            }
            left.Add(msgs);
            var custom = DemoUI.Row();
            custom.style.marginTop = 4;
            _text = new TextField { maxLength = 20, value = "Hello, adventurer!" };
            _text.AddToClassList("sd-textfield");
            _text.style.flexGrow = 1;
            custom.Add(_text);
            custom.Add(DemoUI.Button("Send", () => Show(_text.value), "sd-btn--amber"));
            left.Add(custom);

            var setup = DemoUI.Text("GAME SETUP (.SYX)", "sd-panel__title");
            setup.style.marginTop = 10;
            left.Add(setup);
            left.Add(DemoUI.Text("Games uploaded their own sounds at start-up. The example file sets Hall reverb, partial reserves, four custom timbres on programs 125-128 and two sound effects on rhythm keys.", "sd-tiny", "sd-muted", "sd-text"));
            var sb = DemoUI.Box("sd-wrap");
            sb.Add(DemoUI.Button("Load LA Example Setup.syx", LoadSetup, "sd-btn--amber"));
            sb.Add(DemoUI.Button("All parameters reset", ResetAll, "sd-btn--small"));
            sb.Add(DemoUI.Button("FX: Laser (key 86)", () => Fx(86), "sd-btn--small"));
            sb.Add(DemoUI.Button("FX: Thunder (key 87)", () => Fx(87), "sd-btn--small"));
            left.Add(sb);
            cols.Add(left);

            var right = DemoUI.Box();
            right.style.width = 330;
            right.style.marginLeft = 16;
            right.Add(DemoUI.Text("PARTIALS IN USE (HARDWARE LIMIT 32)", "sd-panel__title"));
            _partials = new CellMeterView { Cells = 32 };
            right.Add(_partials);
            _program = DemoUI.Text("", "sd-small", "sd-amber");
            _program.style.marginTop = 6;
            right.Add(_program);
            _stats = DemoUI.Text("", "sd-small", "sd-muted", "sd-text");
            _stats.style.marginTop = 4;
            right.Add(_stats);
            right.Add(DemoUI.Text("Each note uses 1-4 partials. Play big chords with a 4-partial timbre and watch notes get dropped, just like the real unit.", "sd-tiny", "sd-muted", "sd-text"));
            cols.Add(right);
            root.Add(cols);
        }

        /// <inheritdoc />
        public override void OnActivated()
        {
            _setupLoaded = false;
            RefreshCustomNames();
            Host.SetStepHandler(d => SelectProgram((_current + d + 128) % 128));
            SelectProgram(_current);
        }

        private void SelectProgram(int program)
        {
            _current = program;
            Select(program);
            Host.Program(program);
        }

        private void Show(string text)
        {
            Host.Source.SendSysEx(LASysEx.DisplayMessage(text ?? ""));
        }

        private void Fx(int key)
        {
            Host.Source.NoteOn(9, key, 110);
            Host.Source.NoteOff(9, key);
        }

        private void LoadSetup()
        {
            if (Host.LASetup == null) return;
            foreach (var m in Host.LASetup.GetMessages()) Host.Source.SendSysEx(m);
            _setupLoaded = true;
            RefreshCustomNames();
            SelectProgram(124);
            Host.Shell.Toast("Uploaded " + Host.LASetup.GetMessages().Count + " SysEx messages: custom timbres on 125-128", Accent);
        }

        private void ResetAll()
        {
            if (Host.LAReset != null) foreach (var m in Host.LAReset.GetMessages()) Host.Source.SendSysEx(m);
            _setupLoaded = false;
            RefreshCustomNames();
        }

        private void RefreshCustomNames()
        {
            for (var i = 0; i < _customLabels.Count; i++)
                _customLabels[i].text = _setupLoaded ? "I-" + (i + 1) + "  " + CustomNames[i] + "  (custom)" : LAPresets.Names[124 + i];
        }

        /// <inheritdoc />
        public override void Tick()
        {
            var s = Synth;
            if (s == null) return;
            _lcd.Text = s.DisplayText;
            _partials.Cells = s.PartialLimit > 32 ? 64 : 32;
            _partials.Lit = s.ActivePartialCount;
            for (var i = 0; i < 9; i++)
            {
                var a = Mathf.Clamp01(s.GetPartActivity(i));
                _parts[i].style.backgroundColor = Color.Lerp(new Color(0.16f, 0.12f, 0.3f), DemoUI.Ember, a);
            }
            _program.text = "Part 1: " + s.GetPartTimbreName(0);
            _stats.text = "Active partials " + s.ActivePartialCount + " / " + s.PartialLimit + "   ·   notes " + s.ActiveNoteCount +
                          "\nDropped notes " + s.DroppedNoteCount + "   ·   SysEx received " + s.SysExCount +
                          "\nReverb " + s.ReverbMode + " time " + s.ReverbTime + " level " + s.ReverbLevel + "   ·   master " + s.MasterLevel;
        }

        /// <inheritdoc />
        public override float PhraseBpm => 96f;

        /// <inheritdoc />
        public override IEnumerable<(float, float, int, int)> DemoPhrase()
        {
            // A little adventure-game fanfare.
            int[][] chords = { new[] { 50, 57, 62, 65 }, new[] { 46, 53, 58, 62 }, new[] { 48, 55, 60, 64 }, new[] { 45, 52, 57, 61 } };
            for (var c = 0; c < 4; c++) foreach (var n in chords[c]) yield return (c * 2f, 1.95f, n, 84);
            int[] mel = { 74, 77, 81, 79, 77, 74, 72, 74, 76, 73 };
            float[] len = { 0.5f, 0.5f, 1f, 0.5f, 0.5f, 1f, 1f, 0.5f, 0.5f, 2f };
            var t = 0f;
            for (var i = 0; i < mel.Length; i++)
            {
                yield return (t, len[i] * 0.95f, mel[i], 100);
                t += len[i];
            }
        }
    }
}
