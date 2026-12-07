// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Music;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// Stems &amp; Stingers: the AudioClip stem player. Mix layers with states and parameters, switch segments
    /// horizontally on the next beat / bar / decision point (sample-accurate DSP scheduling), and fire
    /// quantized stingers, all on a live timeline. Five pillars on stage show the stem volumes and the beat.
    /// </summary>
    public sealed class StemController : DemoAutoPilot
    {
        private static readonly string[] Layers = { "base", "melody", "riding", "danger", "night" };

        [SerializeField] private DemoShell shell;
        [SerializeField] private MusicDirector director;
        [SerializeField] private StemMusicPlayer stems;
        [SerializeField] private MusicStinger[] stingers = new MusicStinger[0];

        private readonly Transform[] _pillars = new Transform[5];
        private readonly Material[] _pillarMats = new Material[5];
        private Material _stageMat;
        private MusicTimelineView _timeline;
        private Label _segment, _pos, _queued;
        private readonly VisualElement[] _layerFills = new VisualElement[5];
        private readonly List<Button> _stateButtons = new List<Button>();
        private Button _nightButton;
        private List<Button> _timingButtons;
        private MusicTiming _timing = MusicTiming.NextBar;
        private LogPanel _log;
        private readonly List<(double dsp, Color color, string what)> _scheduled = new List<(double, Color, string)>();
        private string _lastSegment;
        private string _state = "Explore";

        private void Start()
        {
            shell.EnsureBuilt();
            BuildStage();
            BuildUi();
        }

        private void BuildStage()
        {
            var root = new GameObject("Stage").transform;
            _stageMat = DemoMaterials.Create(new Color(0.06f, 0.05f, 0.12f), Color.black, 0.9f, 0.3f);
            DemoMaterials.Primitive(PrimitiveType.Cylinder, root, new Vector3(0f, -0.25f, 0f), new Vector3(15f, 0.25f, 9f), _stageMat);
            for (var i = 0; i < 5; i++)
            {
                var c = DemoUI.Gradient(i / 4f);
                _pillarMats[i] = DemoMaterials.Create(c * 0.3f, c, 0.8f);
                var x = (i - 2) * 2.6f;
                _pillars[i] = DemoMaterials.Primitive(PrimitiveType.Cube, root, new Vector3(x, 1f, 0f), new Vector3(1.4f, 2f, 1.4f), _pillarMats[i], false).transform;
            }
        }

        private void BuildUi()
        {
            var seg = DemoUI.Panel("segments (horizontal)", "Overworld → ToBattle (1-bar transition) → Battle, and back via ToOverworld. Switches are scheduled on the audio clock.");
            _segment = DemoUI.Text("", "sd-huge");
            seg.Add(_segment);
            _pos = DemoUI.Text("", "sd-small", "sd-amber");
            seg.Add(_pos);
            _timingButtons = EnginePanelOptions(seg, "Quantize", new[] { "Next beat", "Next bar", "Decision point" }, i => _timing = i == 0 ? MusicTiming.NextBeat : i == 1 ? MusicTiming.NextBar : MusicTiming.NextDecisionPoint);
            for (var i = 0; i < _timingButtons.Count; i++) DemoUI.SetSelected(_timingButtons[i], i == 1);
            var sr = DemoUI.Row();
            sr.style.marginTop = 6;
            sr.Add(DemoUI.Button("⚔ To Battle", () => Segment("ToBattle"), "sd-btn--amber"));
            sr.Add(DemoUI.Button("☀ To Overworld", () => Segment("ToOverworld")));
            seg.Add(sr);
            _queued = DemoUI.Text("", "sd-small", "sd-violet");
            _queued.style.marginTop = 4;
            seg.Add(_queued);
            shell.Left.Add(seg);

            var mix = DemoUI.Panel("layers (vertical)", "Each stem is an AudioClip; states and parameters from the Overworld profile fade them in sync.");
            var states = DemoUI.Box("sd-wrap");
            foreach (var s in new[] { "Explore", "Riding", "EnemyNear" })
            {
                var name = s;
                var b = DemoUI.Button(s, () => SetState(name));
                b.userData = s;
                _stateButtons.Add(b);
                states.Add(b);
            }
            _nightButton = DemoUI.Button("Night overlay", () => { var on = !stems.StateMachine.IsStateActive("Night"); director.SetStateActive("Night", on); });
            states.Add(_nightButton);
            mix.Add(states);
            DemoUI.SliderRow(mix, "danger", 0f, 1f, 0f, v => director.SetParameter("danger", v), v => v.ToString("0.00"));
            DemoUI.SliderRow(mix, "speed", 0f, 10f, 0f, v => director.SetParameter("speed", v), v => v.ToString("0.0"));
            for (var i = 0; i < Layers.Length; i++)
            {
                var r = DemoUI.Row();
                r.style.marginTop = 3;
                var n = DemoUI.Text(Layers[i] + " stem", "sd-small");
                n.style.width = 92;
                r.Add(n);
                var m = DemoUI.Box();
                m.style.flexGrow = 1;
                DemoUI.Meter(m, out _layerFills[i], 10);
                r.Add(m);
                mix.Add(r);
            }
            shell.Left.Add(mix);

            var st = DemoUI.Panel("stingers", "One-shots quantized to the music clock; the music ducks under them.");
            foreach (var s in stingers)
            {
                if (s == null) continue;
                var stinger = s;
                var row = DemoUI.Row();
                row.Add(DemoUI.Button(s.name, () => Stinger(stinger), "sd-btn--amber"));
                row.Add(DemoUI.Text(Describe(s.Quantize) + "  ·  duck " + s.DuckDb.ToString("0") + " dB", "sd-tiny", "sd-muted"));
                st.Add(row);
            }
            shell.Right.Add(st);
            _log = new LogPanel("scheduler", "Every request and the exact moment (DSP clock) it is scheduled for.");
            shell.Right.Add(_log.Panel);

            shell.Center.style.justifyContent = Justify.FlexEnd;
            shell.Center.style.paddingLeft = 12;
            shell.Center.style.paddingRight = 12;
            var tl = DemoUI.Panel("timeline", "Amber = decision points of the current segment · cyan = queued segment switch · pink = stinger.");
            _timeline = new MusicTimelineView();
            tl.Add(_timeline);
            shell.Center.Add(tl);

            var f = shell.Footer;
            f.Add(DemoUI.Key("B / O", "To Battle / Overworld"));
            f.Add(DemoUI.Key("1-3", "States"));
            f.Add(DemoUI.Key("N", "Night"));
            f.Add(DemoUI.Key("Q W E R", "Stingers"));
            RefreshStateButtons();
        }

        private static List<Button> EnginePanelOptions(VisualElement parent, string label, string[] options, System.Action<int> onPick)
        {
            var row = DemoUI.Row();
            row.style.marginTop = 4;
            var l = DemoUI.Text(label, "sd-small", "sd-muted");
            l.style.width = 70;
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

        private static string Describe(MusicTiming t) => t == MusicTiming.Immediate ? "immediate" : t == MusicTiming.NextBeat ? "next beat" : t == MusicTiming.NextBar ? "next bar" : t.ToString();

        private void SetState(string s)
        {
            _state = s;
            director.SetState(s);
            RefreshStateButtons();
        }

        private void RefreshStateButtons()
        {
            foreach (var b in _stateButtons) DemoUI.SetSelected(b, (string)b.userData == _state);
        }

        private void Segment(string name)
        {
            var dsp = stems.RequestSegment(name, _timing);
            var secs = dsp - AudioSettings.dspTime;
            if (dsp < 0)
            {
                _log.Add("RequestSegment", name + ": not possible now", DemoUI.Bad);
                return;
            }
            _scheduled.Add((dsp, DemoUI.Cyan, name));
            _log.Add("RequestSegment", name + " (" + Describe(_timing) + ") in " + secs.ToString("0.00") + " s", DemoUI.Cyan);
        }

        private void Stinger(MusicStinger s)
        {
            var dsp = director.PlayStinger(s);
            if (dsp < 0) return;
            _scheduled.Add((dsp, new Color(1f, 0.43f, 0.9f), s.name));
            _log.Add("PlayStinger", s.name + " (" + Describe(s.Quantize) + ") in " + (dsp - AudioSettings.dspTime).ToString("0.00") + " s", new Color(1f, 0.43f, 0.9f));
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.bKey.wasPressedThisFrame) Segment("ToBattle");
                if (kb.oKey.wasPressedThisFrame) Segment("ToOverworld");
                if (kb.digit1Key.wasPressedThisFrame) SetState("Explore");
                if (kb.digit2Key.wasPressedThisFrame) SetState("Riding");
                if (kb.digit3Key.wasPressedThisFrame) SetState("EnemyNear");
                if (kb.nKey.wasPressedThisFrame) director.SetStateActive("Night", !stems.StateMachine.IsStateActive("Night"));
                Key[] keys = { Key.Q, Key.W, Key.E, Key.R };
                for (var i = 0; i < keys.Length && i < stingers.Length; i++) if (kb[keys[i]].wasPressedThisFrame) Stinger(stingers[i]);
            }

            var has = stems.TryGetMusicPosition(out var pos);
            var pulse = has ? pos.BeatPulse : 0f;
            for (var i = 0; i < 5; i++)
            {
                var v = stems.GetLayerVolume(Layers[i]);
                var playing = stems.IsPlaying && SegmentHasLayer(Layers[i]);
                var h = 0.2f + (playing ? v : 0f) * (3.5f + pulse * 1.2f);
                var t = _pillars[i];
                t.localScale = new Vector3(1.4f, Mathf.Lerp(t.localScale.y, h, Time.deltaTime * 12f), 1.4f);
                t.localPosition = new Vector3(t.localPosition.x, t.localScale.y * 0.5f, 0f);
                var c = DemoUI.Gradient(i / 4f);
                DemoMaterials.SetEmission(_pillarMats[i], c * ((playing ? v : 0f) * (0.6f + pulse * 1.2f) + 0.08f));
                DemoUI.SetMeter(_layerFills[i], playing ? v : 0f, c);
            }
            DemoMaterials.SetEmission(_stageMat, DemoUI.Violet * (pulse * pulse * 0.25f));
        }

        private bool SegmentHasLayer(string layer)
        {
            var cur = stems.CurrentCueName;
            if (stems.Music == null || cur == null) return false;
            foreach (var s in stems.Music.Segments) if (s.name == cur) return s.GetClip(layer) != null;
            return false;
        }

        private void LateUpdate()
        {
            var cur = stems.CurrentCueName ?? "-";
            if (cur != _lastSegment)
            {
                if (_lastSegment != null) _log.Add("SegmentStarted", cur, DemoUI.Amber);
                _lastSegment = cur;
                StemSegmentDefinition def = null;
                if (stems.Music != null) foreach (var s in stems.Music.Segments) if (s.name == cur) def = s;
                if (def != null)
                {
                    _timeline.Bars = Mathf.Max(1, Mathf.RoundToInt(def.lengthBars));
                    _timeline.BeatsPerBar = def.beatsPerBar;
                    _timeline.DecisionPoints.Clear();
                    if (def.decisionBars.Count > 0) foreach (var b in def.decisionBars) _timeline.DecisionPoints.Add(b);
                    else if (def.decisionEveryBars > 0) for (var b = 0; b < def.lengthBars; b += def.decisionEveryBars) _timeline.DecisionPoints.Add(b);
                }
            }
            _segment.text = cur;
            var has = stems.TryGetMusicPosition(out var pos);
            if (has)
            {
                _pos.text = "bar " + (pos.Bar + 1) + " · beat " + (pos.Beat + 1) + "  ·  " + pos.Bpm.ToString("0") + " bpm  ·  state " + (stems.CurrentStateName ?? "-") + (stems.StateMachine != null && stems.StateMachine.IsStateActive("Night") ? " + Night" : "");
                _timeline.Playhead = pos.Bar + (float)((pos.Beat + pos.BeatFraction) / Mathf.Max(1, pos.BeatsPerBar));
                _timeline.Pulse = pos.BeatPulse;
            }
            _timeline.Flags.Clear();
            var now = AudioSettings.dspTime;
            _scheduled.RemoveAll(s => s.dsp < now - 0.3);
            var nextText = "";
            foreach (var (dsp, color, what) in _scheduled)
            {
                if (has) _timeline.Flags.Add(new MusicTimelineView.Flag { Bar = _timeline.Playhead + (float)((dsp - now) * pos.Bpm / 60.0 / Mathf.Max(1, pos.BeatsPerBar)), Color = color });
                if (dsp > now) nextText += what + " in " + (dsp - now).ToString("0.00") + " s   ";
            }
            _queued.text = nextText;
            DemoUI.SetSelected(_nightButton, stems.StateMachine != null && stems.StateMachine.IsStateActive("Night"), "sd-btn--on");
        }

        /// <inheritdoc />
        public override void Step(int step)
        {
            if (step == 1) SetState("Riding");
            if (step == 3) director.SetParameter("danger", 0.8f);
            if (step == 8) Segment("ToBattle");
            if (step == 10 && stingers.Length > 0) Stinger(stingers[0]);
        }
    }
}
