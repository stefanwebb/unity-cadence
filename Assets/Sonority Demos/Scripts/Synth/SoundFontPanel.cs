// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound;
using StefanWebb.Sound.Midi;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// SoundFont page: the sampler playing the procedurally generated Sonority GM bank. Browse the 128 GM
    /// programs or switch the keyboard to channel 10 and play the eight drum kits.
    /// </summary>
    public sealed class SoundFontPanel : EnginePanel
    {
        private static readonly (string name, int program)[] Kits =
        {
            ("Standard", 0), ("Room", 8), ("Power", 16), ("Electronic", 24), ("Analog", 25), ("Jazz", 32), ("Brush", 40), ("Orchestra", 48),
        };

        private readonly SynthesizerAsset _asset;
        private int _program;
        private int _kit = -1;
        private Label _name, _family, _mode;
        private VisualElement _drumMap;

        /// <summary>Creates the page.</summary>
        public SoundFontPanel(SynthesizerAsset asset) { _asset = asset; }

        /// <inheritdoc />
        public override string Label => "SoundFont";
        /// <inheritdoc />
        public override string Description => "SoundFont 2 sampler with the Sonority GM bank: every sample generated procedurally in code, 128 programs and 8 drum kits.";
        /// <inheritdoc />
        public override Color Accent => DemoUI.Good;
        /// <inheritdoc />
        public override int Channel => _kit >= 0 ? GeneralMidi.PercussionChannel : 0;
        /// <inheritdoc />
        public override SynthesizerAsset Asset => _asset;
        /// <inheritdoc />
        protected override string BrowserTitle => "Sonority GM bank";
        /// <inheritdoc />
        protected override string BrowserHint => "General MIDI programs, then drum kits (channel 10).";

        /// <inheritdoc />
        protected override void BuildBrowser()
        {
            for (var i = 0; i < 128; i++)
            {
                var p = i;
                AddItem((i + 1).ToString("000"), GeneralMidi.GetProgramName(i), () => SelectProgram(p), i % 8 == 0 ? GeneralMidi.GetFamilyName(i) : null);
            }
            AddHeading("Drum kits (channel 10)");
            for (var k = 0; k < Kits.Length; k++)
            {
                var kit = k;
                AddItem("K" + (k + 1), Kits[k].name + " kit", () => SelectKit(kit), "prog " + (Kits[k].program + 1));
            }
        }

        /// <inheritdoc />
        protected override void BuildDetail(VisualElement root)
        {
            _name = DemoUI.Text("", "sd-huge");
            root.Add(_name);
            _family = DemoUI.Text("", "sd-small", "sd-amber");
            root.Add(_family);
            _mode = DemoUI.Text("", "sd-small", "sd-muted", "sd-text");
            _mode.style.marginTop = 8;
            root.Add(_mode);
            var t = DemoUI.Text("DRUM MAP (WHEN A KIT IS SELECTED, KEYS PLAY THESE SOUNDS)", "sd-panel__title");
            t.style.marginTop = 12;
            root.Add(t);
            _drumMap = DemoUI.Box("sd-wrap");
            root.Add(_drumMap);
            for (var key = 35; key <= 81; key++)
            {
                var k = key;
                var b = DemoUI.Button(MidiNote.ToName(key) + "  " + GeneralMidi.GetDrumName(key), () => Hit(k), "sd-btn--small");
                b.style.fontSize = 10;
                _drumMap.Add(b);
            }
        }

        private void Hit(int key)
        {
            Host.Source.NoteOn(GeneralMidi.PercussionChannel, key, 110);
            Host.Source.NoteOff(GeneralMidi.PercussionChannel, key);
        }

        /// <inheritdoc />
        public override void OnActivated()
        {
            Host.SetStepHandler(d => { if (_kit >= 0) SelectKit((_kit + d + Kits.Length) % Kits.Length); else SelectProgram((_program + d + 128) % 128); });
            if (_kit >= 0) SelectKit(_kit); else SelectProgram(_program);
        }

        private void SelectProgram(int program)
        {
            _kit = -1;
            _program = program;
            Select(program);
            Host.Program(program);
            _name.text = GeneralMidi.GetProgramName(program);
            _family.text = GeneralMidi.GetFamilyName(program) + "  ·  program " + (program + 1) + "  ·  channel 1";
            _mode.text = "Keys play the melodic program on channel 1. The bank is a real .sf2 (Sonority GM.sf2) built by the procedural generator, so you can open it in any SoundFont editor.";
        }

        private void SelectKit(int kit)
        {
            _kit = kit;
            Select(128 + kit);
            Host.Source.ProgramChange(GeneralMidi.PercussionChannel, Kits[kit].program);
            _name.text = Kits[kit].name + " kit";
            _family.text = "Drum kit  ·  program " + (Kits[kit].program + 1) + " on channel 10";
            _mode.text = "Keys now play channel 10: kick on C2 (A on octave 1), snare on D2, hats on F#2 / A#2. Pick a melodic program to go back.";
        }

        /// <inheritdoc />
        public override IEnumerable<(float, float, int, int)> DemoPhrase()
        {
            if (_kit >= 0)
            {
                for (var i = 0; i < 16; i++)
                {
                    if (i % 4 == 0) yield return (i * 0.5f, 0.25f, 36, 110);
                    if (i % 4 == 2) yield return (i * 0.5f, 0.25f, 38, 105);
                    yield return (i * 0.5f, 0.2f, 42, 80);
                    yield return (i * 0.5f + 0.25f, 0.2f, 42, 55);
                }
                yield break;
            }
            foreach (var e in SynthPlaygroundController.DefaultPhrase()) yield return e;
        }
    }
}
