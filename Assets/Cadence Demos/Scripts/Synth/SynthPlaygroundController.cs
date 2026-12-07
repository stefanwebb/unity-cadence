// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections;
using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Midi;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// The Synth Playground: a playable keyboard (mouse + computer keys) for every engine, with engine pages
    /// (DX7, LA-like, OPL, chip, SoundFont, sine), an oscilloscope and spectrum of the output, pitch bend,
    /// modulation, sustain and octave controls.
    /// </summary>
    public sealed class SynthPlaygroundController : DemoAutoPilot
    {
        [SerializeField] private DemoShell shell;
        [SerializeField] private SynthesizerSource source;
        [SerializeField] private SynthesizerAsset dx7Asset;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("mt32Asset")] private SynthesizerAsset laAsset;
        [SerializeField] private SynthesizerAsset oplAsset;
        [SerializeField] private SynthesizerAsset chipAsset;
        [SerializeField] private SynthesizerAsset soundFontAsset;
        [SerializeField] private SynthesizerAsset sineAsset;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("mt32Setup")] private SysExAsset laSetup;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("mt32Reset")] private SysExAsset laReset;

        private static readonly Key[] NoteKeys =
        {
            Key.A, Key.W, Key.S, Key.E, Key.D, Key.F, Key.T, Key.G, Key.Y, Key.H, Key.U, Key.J, Key.K, Key.O, Key.L, Key.P, Key.Semicolon, Key.Quote,
        };
        private static readonly string[] NoteKeyLabels = { "A", "W", "S", "E", "D", "F", "T", "G", "Y", "H", "U", "J", "K", "O", "L", "P", ";", "'" };

        private readonly List<EnginePanel> _panels = new List<EnginePanel>();
        private readonly List<Button> _tabs = new List<Button>();
        private EnginePanel _active;
        private PianoKeyboard _keyboard;
        private readonly MidiActivitySnapshot _snap = new MidiActivitySnapshot();
        private readonly Dictionary<Key, int> _keyNotes = new Dictionary<Key, int>();
        private int _octave = 4;
        private int _velocity = 100;
        private bool _sustain;
        private float _bend;
        private int _mod;
        private Label _octaveLabel, _velLabel, _sustainLabel, _voices, _held, _engineInfo;
        private VisualElement _bendFill, _modFill;
        private Coroutine _phrase;

        /// <summary>The synthesizer source.</summary>
        public SynthesizerSource Source => source;
        /// <summary>The scene shell.</summary>
        public DemoShell Shell => shell;
        /// <summary>LA example setup SysEx.</summary>
        public SysExAsset LASetup => laSetup;
        /// <summary>LA reset SysEx.</summary>
        public SysExAsset LAReset => laReset;
        /// <summary>Latest activity snapshot.</summary>
        public MidiActivitySnapshot Activity => _snap;

        private void Start()
        {
            shell.EnsureBuilt();
            _panels.Add(new Dx7Panel(dx7Asset));
            _panels.Add(new LAPanel(laAsset));
            _panels.Add(new OplPanel(oplAsset));
            _panels.Add(new ChipPanel(chipAsset));
            _panels.Add(new SoundFontPanel(soundFontAsset));
            _panels.Add(new SinePanel(sineAsset));
            foreach (var p in _panels) p.Build(this);
            BuildUi();
            Activate(0);
        }

        // ---- UI ---------------------------------------------------------------------------------

        private void BuildUi()
        {
            shell.Right.style.width = 330;
            var tabs = DemoUI.Panel("engine", null);
            var wrap = DemoUI.Box("sd-wrap");
            for (var i = 0; i < _panels.Count; i++)
            {
                var idx = i;
                var b = DemoUI.Button(_panels[i].Label, () => Activate(idx));
                b.tooltip = _panels[i].Description;
                _tabs.Add(b);
                wrap.Add(b);
            }
            tabs.Add(wrap);
            _engineInfo = DemoUI.Text("", "sd-small", "sd-muted", "sd-text");
            _engineInfo.style.marginTop = 4;
            tabs.Add(_engineInfo);
            shell.Left.Add(tabs);
            shell.Left.style.flexDirection = FlexDirection.Column;

            shell.Center.style.paddingLeft = 12;
            shell.Center.style.paddingRight = 12;

            // Keyboard panel at the bottom of the centre.
            var kp = DemoUI.Panel(null);
            kp.name = "keyboard-panel";
            var controls = DemoUI.Row();
            controls.Add(DemoUI.Button("Oct -", () => SetOctave(_octave - 1), "sd-btn--small"));
            _octaveLabel = DemoUI.Text("", "sd-value");
            _octaveLabel.style.width = 60;
            _octaveLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            controls.Add(_octaveLabel);
            controls.Add(DemoUI.Button("Oct +", () => SetOctave(_octave + 1), "sd-btn--small"));
            var velBox = DemoUI.Box();
            velBox.style.width = 200;
            velBox.style.marginLeft = 12;
            DemoUI.SliderRow(velBox, "Velocity", 20, 127, _velocity, v => _velocity = Mathf.RoundToInt(v), v => Mathf.RoundToInt(v).ToString());
            controls.Add(velBox);
            _sustainLabel = DemoUI.Text("SUSTAIN", "sd-chip");
            controls.Add(_sustainLabel);
            controls.Add(DemoUI.Spacer());
            controls.Add(DemoUI.Text("Bend", "sd-small", "sd-muted"));
            var bendBox = DemoUI.Box();
            bendBox.style.width = 70;
            bendBox.style.marginLeft = 4;
            bendBox.style.marginRight = 10;
            DemoUI.Meter(bendBox, out _bendFill, 8);
            controls.Add(bendBox);
            controls.Add(DemoUI.Text("Mod", "sd-small", "sd-muted"));
            var modBox = DemoUI.Box();
            modBox.style.width = 70;
            modBox.style.marginLeft = 4;
            DemoUI.Meter(modBox, out _modFill, 8);
            controls.Add(modBox);
            kp.Add(controls);
            _keyboard = new PianoKeyboard { IsLit = n => _snap.IsNoteOn(_active != null ? _active.Channel : 0, n) };
            _keyboard.style.height = 130;
            _keyboard.style.flexGrow = 0;
            _keyboard.style.marginTop = 8;
            _keyboard.SetRange(36, 96);
            _keyboard.NoteOn += (n, v) => NoteOn(n, Mathf.RoundToInt(v * _velocity / 127f));
            _keyboard.NoteOff += NoteOff;
            kp.Add(_keyboard);
            shell.Center.Add(kp);

            // Right column: output.
            var outPanel = DemoUI.Panel("output", "Read back from the AudioListener mix: what you hear is what you see.");
            var scope = new ScopeView();
            scope.style.height = 140;
            scope.style.flexGrow = 0;
            outPanel.Add(scope);
            var spec = new SpectrumView();
            spec.style.height = 100;
            spec.style.flexGrow = 0;
            spec.style.marginTop = 6;
            outPanel.Add(spec);
            _voices = DemoUI.Text("", "sd-small", "sd-amber");
            _voices.style.marginTop = 6;
            outPanel.Add(_voices);
            _held = DemoUI.Text("", "sd-small", "sd-violet");
            outPanel.Add(_held);
            var row = DemoUI.Row();
            row.style.marginTop = 6;
            row.Add(DemoUI.Button("▶ Demo phrase", PlayPhrase, "sd-btn--amber"));
            row.Add(DemoUI.Button("Panic", () => { StopPhrase(); source.Panic(); }));
            outPanel.Add(row);
            shell.Right.Add(outPanel);

            var help = DemoUI.Panel("playing");
            help.Add(DemoUI.Text("Click or drag on the keyboard (lower on a key = louder), or use your computer keyboard: A W S E D F T G Y H U J K O L P ; ' is one and a half octaves from C.", "sd-small", "sd-muted", "sd-text"));
            shell.Right.Add(help);

            var f = shell.Footer;
            f.Add(DemoUI.Key("A-'", "Play"));
            f.Add(DemoUI.Key("Z / X", "Octave"));
            f.Add(DemoUI.Key("Space", "Sustain"));
            f.Add(DemoUI.Key("↑ ↓", "Pitch bend"));
            f.Add(DemoUI.Key("Wheel", "Mod wheel"));
            f.Add(DemoUI.Key("← →", "Prev / next sound"));
            f.Add(DemoUI.Key("1-6", "Engine"));
            SetOctave(4);
        }

        private void Activate(int index)
        {
            if (index < 0 || index >= _panels.Count) return;
            StopPhrase();
            ReleaseAll();
            if (_active != null)
            {
                _active.Browser.RemoveFromHierarchy();
                _active.Detail.RemoveFromHierarchy();
            }
            _active = _panels[index];
            for (var i = 0; i < _tabs.Count; i++) DemoUI.SetSelected(_tabs[i], i == index);
            _engineInfo.text = _active.Description;
            shell.Left.Add(_active.Browser);
            shell.Center.Insert(0, _active.Detail);
            LoadSynth(_active.Asset);
            _active.OnActivated();
            _keyboard.LitColor = _active.Accent;
        }

        /// <summary>Loads a synthesizer asset into the source (rebuilds it).</summary>
        public void LoadSynth(SynthesizerAsset asset)
        {
            ReleaseAll();
            if (source.Synthesizer == asset) source.Rebuild();
            else source.Synthesizer = asset;
            ApplyControllers();
        }

        private void ApplyControllers()
        {
            var ch = _active != null ? _active.Channel : 0;
            source.ControlChange(ch, MidiController.ModulationWheel, _mod);
            source.PitchBend(ch, 8192);
        }

        // ---- notes ------------------------------------------------------------------------------

        /// <summary>Plays a note on the active engine's channel.</summary>
        public void NoteOn(int note, int velocity) => source.NoteOn(_active.Channel, Mathf.Clamp(note, 0, 127), Mathf.Clamp(velocity, 1, 127));

        /// <summary>Releases a note.</summary>
        public void NoteOff(int note) => source.NoteOff(_active.Channel, Mathf.Clamp(note, 0, 127));

        /// <summary>Sends a program change on the active channel.</summary>
        public void Program(int program) => source.ProgramChange(_active.Channel, program & 127);

        private void ReleaseAll()
        {
            foreach (var kv in _keyNotes) source.NoteOff(_active != null ? _active.Channel : 0, kv.Value);
            _keyNotes.Clear();
            if (_sustain && _active != null) source.ControlChange(_active.Channel, MidiController.Sustain, 0);
            _sustain = false;
            source.AllNotesOff();
        }

        private void SetOctave(int octave)
        {
            _octave = Mathf.Clamp(octave, 1, 7);
            _octaveLabel.text = "C" + _octave;
            var baseNote = (_octave + 1) * 12;
            _keyboard.SetKeyLabels(baseNote, NoteKeyLabels);
        }

        private void Update()
        {
            source.GetActivity(_snap);
            var kb = Keyboard.current;
            var focused = shell.Root != null && shell.Root.panel != null ? shell.Root.panel.focusController.focusedElement as VisualElement : null;
            var typing = focused != null && (focused is TextField || focused.GetFirstAncestorOfType<TextField>() != null);
            if (kb != null && _active != null && !typing)
            {
                var baseNote = (_octave + 1) * 12;
                for (var i = 0; i < NoteKeys.Length; i++)
                {
                    var key = kb[NoteKeys[i]];
                    if (key.wasPressedThisFrame && !_keyNotes.ContainsKey(NoteKeys[i]))
                    {
                        var n = baseNote + i;
                        _keyNotes[NoteKeys[i]] = n;
                        NoteOn(n, _velocity);
                    }
                    else if (key.wasReleasedThisFrame && _keyNotes.TryGetValue(NoteKeys[i], out var held))
                    {
                        NoteOff(held);
                        _keyNotes.Remove(NoteKeys[i]);
                    }
                }
                if (kb.zKey.wasPressedThisFrame) SetOctave(_octave - 1);
                if (kb.xKey.wasPressedThisFrame) SetOctave(_octave + 1);
                if (kb.spaceKey.wasPressedThisFrame) SetSustain(true);
                if (kb.spaceKey.wasReleasedThisFrame) SetSustain(false);
                for (var i = 0; i < _panels.Count && i < 9; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) Activate(i);

                var target = kb.upArrowKey.isPressed ? 1f : kb.downArrowKey.isPressed ? -1f : 0f;
                var nb = Mathf.MoveTowards(_bend, target, Time.deltaTime * (target == 0f ? 6f : 3f));
                if (!Mathf.Approximately(nb, _bend))
                {
                    _bend = nb;
                    source.PitchBend(_active.Channel, Mathf.Clamp(Mathf.RoundToInt(8192 + _bend * 8191), 0, 16383));
                }
                if (kb.leftArrowKey.wasPressedThisFrame) Step(-1, true);
                if (kb.rightArrowKey.wasPressedThisFrame) Step(1, true);
            }
            var mouse = Mouse.current;
            if (mouse != null && _active != null)
            {
                var wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f && !shell.IsPointerOverUI())
                {
                    _mod = Mathf.Clamp(_mod + (wheel > 0 ? 8 : -8), 0, 127);
                    source.ControlChange(_active.Channel, MidiController.ModulationWheel, _mod);
                }
            }

            _active?.Tick();
            DemoUI.SetMeter(_bendFill, 0.5f + _bend * 0.5f, DemoUI.VioletLight);
            DemoUI.SetMeter(_modFill, _mod / 127f, DemoUI.Amber);
            DemoUI.SetSelected(_sustainLabel, _sustain, "sd-chip--amber");
            _voices.text = "Synth voices " + _snap.VoiceCount + "   ·   peak " + DemoUI.Db(Mathf.Max(_snap.PeakLeft, _snap.PeakRight));
            _held.text = HeldNotes();
        }

        /// <summary>Moves the active engine's browser selection (arrow keys).</summary>
        public System.Action<int> StepHandler;

        private void Step(int delta, bool fromKey) => StepHandler?.Invoke(delta);

        /// <summary>Registers the browser step handler of the active panel.</summary>
        public void SetStepHandler(System.Action<int> handler) => StepHandler = handler;

        private string HeldNotes()
        {
            var ch = _active != null ? _active.Channel : 0;
            var sb = new System.Text.StringBuilder("Sounding: ");
            var any = false;
            for (var n = 0; n < 128; n++)
                if (_snap.IsNoteOn(ch, n))
                {
                    sb.Append(ch == GeneralMidi.PercussionChannel ? GeneralMidi.GetDrumName(n) : MidiNote.ToName(n)).Append(' ');
                    any = true;
                }
            return any ? sb.ToString() : "Sounding: -";
        }

        private void SetSustain(bool down)
        {
            _sustain = down;
            source.ControlChange(_active.Channel, MidiController.Sustain, down ? 127 : 0);
        }

        // ---- demo phrase ------------------------------------------------------------------------

        /// <summary>A generic two-bar phrase: chords then a melody.</summary>
        public static IEnumerable<(float, float, int, int)> DefaultPhrase()
        {
            int[][] chords = { new[] { 48, 55, 60, 64 }, new[] { 45, 52, 57, 60 }, new[] { 41, 48, 53, 57 }, new[] { 43, 50, 55, 59 } };
            for (var c = 0; c < chords.Length; c++)
                foreach (var n in chords[c]) yield return (c * 2f, 1.9f, n, 80);
            int[] melody = { 72, 74, 76, 79, 77, 76, 74, 72, 74, 76, 72, 67, 69, 71, 72, 74 };
            for (var i = 0; i < melody.Length; i++) yield return (i * 0.5f, 0.45f, melody[i], 96);
        }

        private void PlayPhrase()
        {
            StopPhrase();
            _phrase = StartCoroutine(PhraseRoutine(_active));
        }

        private void StopPhrase()
        {
            if (_phrase != null) StopCoroutine(_phrase);
            _phrase = null;
        }

        private IEnumerator PhraseRoutine(EnginePanel panel)
        {
            var events = new List<(float time, int note, int vel, bool on)>();
            var spb = 60f / panel.PhraseBpm;
            foreach (var (beat, length, note, vel) in panel.DemoPhrase())
            {
                events.Add((beat * spb, note, vel, true));
                events.Add(((beat + length) * spb, note, 0, false));
            }
            events.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : (a.on ? 1 : 0).CompareTo(b.on ? 1 : 0));
            var t0 = Time.time;
            foreach (var e in events)
            {
                while (Time.time - t0 < e.time) yield return null;
                if (e.on) NoteOn(e.note, e.vel); else NoteOff(e.note);
            }
            _phrase = null;
        }

        /// <inheritdoc />
        public override void Step(int step)
        {
            if (step == 0) PlayPhrase();
        }

        /// <inheritdoc />
        public override string[] Variants => new[] { "DX7", "LA-like", "OPL", "Chip", "SoundFont" };

        /// <inheritdoc />
        public override void ShowVariant(int index)
        {
            Activate(index);
            PlayPhrase();
        }

        /// <summary>Activates the engine page with this label (auto-pilot / screenshots).</summary>
        public void ActivateByLabel(string label)
        {
            for (var i = 0; i < _panels.Count; i++) if (_panels[i].Label == label) Activate(i);
        }
    }
}
