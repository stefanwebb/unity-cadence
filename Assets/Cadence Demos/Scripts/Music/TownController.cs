// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using StefanWebb.Cadence.Synths.LA;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// Harbour Town: interactive MIDI in the style of iMUSE. Walking into a location requests its cue; the
    /// change waits for the next decision point written into the MIDI, plays a bridge, and lands seamlessly.
    /// Characters arm hooks (the market guard, the tavern bard), keys toggle fog / key lift / the lighthouse
    /// beam, and the music can play on the LA-like synth, whose LCD shows where you are.
    /// </summary>
    public sealed class TownController : DemoAutoPilot
    {
        private static readonly string[] Locations = { "Harbour", "Market", "Tavern", "Lighthouse" };
        private static readonly Vector3[] Centers = { new Vector3(-18f, 0f, -13f), new Vector3(18f, 0f, -13f), new Vector3(18f, 0f, 13f), new Vector3(-18f, 0f, 13f) };
        private static readonly string[] Hooks = { "fog", "lift", "suspicious", "bard", "beam" };

        [SerializeField] private DemoShell shell;
        [SerializeField] private PlayerMover player;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private InteractiveMusicPlayer town;
        [SerializeField] private SynthesizerAsset soundFont;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("mt32")] private SynthesizerAsset la;

        private int _location;
        private string _pending;
        private float _landFlash;
        private Transform _guard, _bard, _beamPivot;
        private Light _beamLight;
        private bool _beam, _fog;
        private LogPanel _log;
        private Label _now, _queue, _detail, _synthLabel;
        private MusicTimelineView _timeline;
        private readonly Label[] _hookValues = new Label[5];
        private LcdView _lcd;
        private VisualElement _lcdPanel;
        private Button _sfButton, _laButton;
        private WorldLabels _labels;
        private readonly List<Material> _windowMats = new List<Material>();

        private void Start()
        {
            shell.EnsureBuilt();
            BuildWorld();
            BuildUi();
            town.CueChanged += OnCueChanged;
            town.DecisionPointReached += OnDecision;
            town.BridgeStarted += (a, b) => _log.Add("BridgeStarted", a + " / " + b, DemoUI.Cyan);
            town.TransitionScheduled += t => _log.Add("TransitionScheduled", t, DemoUI.VioletLight);
            town.HookFired += (h, v) => _log.Add("HookFired", h + " = " + v, DemoUI.Good);
            town.Notified += n => _log.Add("Notify", n, DemoUI.Muted);
        }

        private void OnDestroy()
        {
            if (town == null) return;
            town.CueChanged -= OnCueChanged;
            town.DecisionPointReached -= OnDecision;
        }

        // ---- world ----------------------------------------------------------------------------

        private void BuildWorld()
        {
            var root = new GameObject("Town").transform;
            var groundMat = DemoMaterials.Create(new Color(0.36f, 0.33f, 0.38f), new Color(0.02f, 0.02f, 0.03f), 0.3f);
            Color[] glow = { DemoUI.Cyan, DemoUI.Amber, DemoUI.Ember, new Color(1f, 0.95f, 0.7f) };
            for (var i = 0; i < 4; i++)
            {
                var l = new GameObject(Locations[i] + " Light").AddComponent<Light>();
                l.type = LightType.Point;
                l.color = glow[i];
                l.range = 16f;
                l.intensity = 3f;
                l.transform.position = Centers[i] + Vector3.up * 5f;
            }
            DemoMaterials.Primitive(PrimitiveType.Cube, root, new Vector3(0f, -0.5f, 3f), new Vector3(60f, 1f, 50f), groundMat).name = "Ground";
            var road = DemoMaterials.Create(new Color(0.42f, 0.36f, 0.3f), new Color(0.04f, 0.03f, 0.02f), 0.2f);
            for (var i = 0; i < 4; i++)
            {
                var a = Centers[i];
                var b = Centers[(i + 1) % 4];
                var mid = (a + b) * 0.5f;
                var len = Vector3.Distance(a, b);
                var seg = DemoMaterials.Primitive(PrimitiveType.Cube, root, mid + Vector3.up * 0.01f, new Vector3(3f, 0.02f, len), road, false);
                seg.transform.rotation = Quaternion.LookRotation(b - a);
            }
            // Harbour: water, pier, boats.
            var water = DemoMaterials.Create(new Color(0.05f, 0.2f, 0.4f), new Color(0.02f, 0.15f, 0.35f), 0.95f, 0.3f);
            DemoMaterials.Primitive(PrimitiveType.Cube, root, new Vector3(-18f, -0.2f, -24f), new Vector3(60f, 0.2f, 16f), water, false).name = "Sea";
            var wood = DemoMaterials.Create(new Color(0.45f, 0.28f, 0.15f), Color.black, 0.3f);
            DemoMaterials.Primitive(PrimitiveType.Cube, root, new Vector3(-18f, 0.1f, -20f), new Vector3(3f, 0.2f, 9f), wood);
            for (var i = 0; i < 3; i++)
            {
                var bp = new Vector3(-26f + i * 6f, 0.3f, -23f + (i % 2) * 2f);
                DemoMaterials.Primitive(PrimitiveType.Cube, root, bp, new Vector3(1.6f, 0.6f, 3.6f), wood, false);
                DemoMaterials.Primitive(PrimitiveType.Cylinder, root, bp + Vector3.up * 1.6f, new Vector3(0.1f, 1.4f, 0.1f), wood, false);
                DemoMaterials.Primitive(PrimitiveType.Cube, root, bp + new Vector3(0f, 1.8f, 0.4f), new Vector3(0.05f, 1.6f, 1.2f), DemoMaterials.Create(Color.white * 0.8f, Color.white * 0.1f, 0.2f), false);
            }
            // Market: stalls.
            Color[] awnings = { DemoUI.Bad, DemoUI.Amber, DemoUI.Cyan, DemoUI.Good };
            for (var i = 0; i < 4; i++)
            {
                var sp = Centers[1] + new Vector3(-4.5f + (i % 2) * 9f, 0f, -3f + (i / 2) * 6f);
                DemoMaterials.Primitive(PrimitiveType.Cube, root, sp + Vector3.up * 0.5f, new Vector3(2.6f, 1f, 1.4f), wood);
                DemoMaterials.Primitive(PrimitiveType.Cube, root, sp + Vector3.up * 2.1f, new Vector3(3f, 0.15f, 2f), DemoMaterials.Create(awnings[i] * 0.6f, awnings[i] * 0.5f, 0.3f), false);
            }
            // Tavern: a house with warm windows.
            var wall = DemoMaterials.Create(new Color(0.55f, 0.45f, 0.35f), Color.black, 0.2f);
            var house = Centers[2] + new Vector3(3f, 0f, 3f);
            DemoMaterials.Primitive(PrimitiveType.Cube, root, house + Vector3.up * 1.75f, new Vector3(7f, 3.5f, 5f), wall);
            var roof = DemoMaterials.Primitive(PrimitiveType.Cube, root, house + Vector3.up * 4f, new Vector3(5.2f, 5.2f, 5.4f), DemoMaterials.Create(new Color(0.45f, 0.12f, 0.1f), Color.black, 0.3f), false);
            roof.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            roof.transform.localScale = new Vector3(3.6f, 3.6f, 5.4f);
            for (var i = 0; i < 3; i++)
            {
                var wm = DemoMaterials.Create(DemoUI.Amber * 0.5f, DemoUI.Amber * 1.2f, 0.5f);
                _windowMats.Add(wm);
                DemoMaterials.Primitive(PrimitiveType.Cube, root, house + new Vector3(-2.2f + i * 2.2f, 1.8f, -2.52f), new Vector3(1f, 1f, 0.05f), wm, false);
            }
            // Lighthouse: striped tower with a rotating beam.
            var white = DemoMaterials.Create(new Color(0.9f, 0.88f, 0.85f), Color.black, 0.4f);
            var red = DemoMaterials.Create(new Color(0.7f, 0.12f, 0.12f), Color.black, 0.4f);
            var lh = Centers[3] + new Vector3(-3f, 0f, 4f);
            for (var i = 0; i < 5; i++)
                DemoMaterials.Primitive(PrimitiveType.Cylinder, root, lh + Vector3.up * (0.8f + i * 1.6f), new Vector3(2.2f - i * 0.15f, 0.8f, 2.2f - i * 0.15f), i % 2 == 0 ? white : red);
            DemoMaterials.Primitive(PrimitiveType.Sphere, root, lh + Vector3.up * 8.6f, Vector3.one * 1.3f, DemoMaterials.Neon(DemoUI.Amber, 1.5f), false);
            _beamPivot = new GameObject("Beam").transform;
            _beamPivot.position = lh + Vector3.up * 8.6f;
            _beamLight = _beamPivot.gameObject.AddComponent<Light>();
            _beamLight.type = LightType.Spot;
            _beamLight.range = 40f;
            _beamLight.spotAngle = 22f;
            _beamLight.intensity = 0f;
            _beamLight.color = new Color(1f, 0.9f, 0.6f);

            // Characters.
            _guard = Character(root, Centers[1] + new Vector3(0f, 0f, 1f), DemoUI.Bad);
            _bard = Character(root, Centers[2] + new Vector3(-2f, 0f, -1f), DemoUI.Good);
        }

        private static Transform Character(Transform root, Vector3 p, Color c)
        {
            var go = DemoMaterials.Primitive(PrimitiveType.Capsule, root, p + Vector3.up * 0.9f, new Vector3(0.8f, 0.9f, 0.8f), DemoMaterials.Create(c * 0.5f, c * 0.8f, 0.6f));
            return go.transform;
        }

        // ---- UI ---------------------------------------------------------------------------------

        private void BuildUi()
        {
            var center = shell.Center;
            center.style.paddingLeft = 12;
            center.style.paddingRight = 12;
            center.style.justifyContent = Justify.SpaceBetween;
            var card = DemoUI.Panel("transition", null);
            var row = DemoUI.Row();
            _now = DemoUI.Text("", "sd-huge");
            row.Add(_now);
            row.Add(DemoUI.Spacer());
            _queue = DemoUI.Text("", "sd-big");
            row.Add(_queue);
            card.Add(row);
            _detail = DemoUI.Text("", "sd-small", "sd-muted");
            card.Add(_detail);
            center.Add(card);
            var tl = DemoUI.Panel("cue timeline", "Amber flags are decision points written into the MIDI as markers; the cyan flag is where the queued transition will land.");
            _timeline = new MusicTimelineView();
            tl.Add(_timeline);
            center.Add(tl);

            var hooks = DemoUI.Panel("hooks", "Hooks arm branches inside the cue; the music takes them at the marker that checks them.");
            string[] desc = { "Harbour fog (F): accordion recedes", "Harbour lift (L): last phrase up a tone", "Market guard nearby: sneaky variation", "Tavern bard nearby: recorder joins", "Lighthouse beam (E): glockenspiel motif" };
            for (var i = 0; i < Hooks.Length; i++)
            {
                var r = DemoUI.Row();
                var n = DemoUI.Text(Hooks[i], "sd-small", "sd-value");
                n.style.width = 80;
                r.Add(n);
                r.Add(DemoUI.Text(desc[i], "sd-tiny", "sd-muted", "sd-grow"));
                _hookValues[i] = DemoUI.Text("0", "sd-small");
                r.Add(_hookValues[i]);
                hooks.Add(r);
            }
            shell.Left.Add(hooks);

            var synth = DemoUI.Panel("sound", "The same interactive cues on the SoundFont GM synth or the LA-like synth (with location names on its LCD, sent as SysEx).");
            var sr = DemoUI.Row();
            _sfButton = DemoUI.Button("SoundFont", () => SetSynth(false));
            _laButton = DemoUI.Button("LA-like", () => SetSynth(true));
            sr.Add(_sfButton);
            sr.Add(_laButton);
            synth.Add(sr);
            _synthLabel = DemoUI.Text("", "sd-tiny", "sd-muted");
            synth.Add(_synthLabel);
            shell.Left.Add(synth);
            _lcdPanel = DemoUI.Panel("la-like display");
            _lcd = new LcdView();
            _lcd.style.height = 60;
            _lcdPanel.Add(_lcd);
            _lcdPanel.style.display = DisplayStyle.None;
            shell.Left.Add(_lcdPanel);

            var map = DemoUI.Panel("map");
            map.Add(DemoUI.Text("Harbour ↔ Market ↔ Tavern ↔ Lighthouse ↔ Harbour: neighbours have composed bridges. Cutting across (Harbour ↔ Tavern) uses the default transition.", "sd-tiny", "sd-muted", "sd-text"));
            var jump = DemoUI.Box("sd-wrap");
            for (var i = 0; i < Locations.Length; i++)
            {
                var idx = i;
                jump.Add(DemoUI.Button("Go to " + Locations[i], () => GoTo(idx), "sd-btn--small"));
            }
            map.Add(jump);
            shell.Left.Add(map);

            _log = new LogPanel("interactive music engine", "Events from InteractiveMusicPlayer: queued transitions, decision points, bridges, cue changes and hooks.");
            shell.Right.Add(_log.Panel);

            var f = shell.Footer;
            f.Add(DemoUI.Key("WASD", "Walk between locations"));
            f.Add(DemoUI.Key("F", "Fog"));
            f.Add(DemoUI.Key("L", "Lift"));
            f.Add(DemoUI.Key("E", "Light the beacon (at the lighthouse)"));
            f.Add(DemoUI.Key("M", "LA-like / SoundFont"));

            _labels = new WorldLabels(shell.Root);
            for (var i = 0; i < Locations.Length; i++)
            {
                var anchor = new GameObject(Locations[i] + " Label").transform;
                anchor.position = Centers[i] + Vector3.up * 3f;
                _labels.Add(anchor, Locations[i], Vector3.zero, DemoUI.Amber).MaxDistance = 80f;
            }
            _labels.Add(_guard, "Guard (arms 'suspicious')", Vector3.up * 1.4f, DemoUI.Bad);
            _labels.Add(_bard, "Bard (arms 'bard')", Vector3.up * 1.4f, DemoUI.Good);
            SetSynth(false);
        }

        private void SetSynth(bool useLA)
        {
            var mp = town.MidiPlayer;
            mp.Synthesizer = useLA ? la : soundFont;
            DemoUI.SetSelected(_sfButton, !useLA);
            DemoUI.SetSelected(_laButton, useLA);
            _lcdPanel.style.display = useLA ? DisplayStyle.Flex : DisplayStyle.None;
            _synthLabel.text = useLA ? "LA-like (GM programs translated, alternate channel mapping)" : "SoundFont sampler, Cadence GM bank";
            if (useLA) SendLcd(Locations[_location]);
        }

        private void SendLcd(string text)
        {
            if (town.MidiPlayer.Synthesizer is LASynthesizerAsset) town.MidiPlayer.SendSysEx(LASysEx.DisplayMessage(("~ " + text + " ~").PadRight(20).Substring(0, 20)));
        }

        // ---- music --------------------------------------------------------------------------------

        private void GoTo(int location)
        {
            player.Teleport(Centers[location] + new Vector3(0f, 0.05f, -2f));
            Request(location);
        }

        private void Request(int location)
        {
            if (Locations[location] == town.CurrentCue && _pending == null) return;
            _location = location;
            if (town.RequestCue(Locations[location]))
            {
                _pending = Locations[location];
                _log.Add("RequestCue", Locations[location], DemoUI.Amber);
            }
        }

        private void OnCueChanged(string previous, string current)
        {
            _log.Add("CueChanged", (previous ?? "-") + " → " + current, DemoUI.Amber);
            if (current == _pending)
            {
                _pending = null;
                _landFlash = 1f;
                SendLcd(current);
            }
        }

        private void OnDecision(string label) => _log.Add("DecisionPoint", label, new Color(1f, 0.8f, 0.4f));

        private void Update()
        {
            var pp = player.transform.position;
            for (var i = 0; i < Centers.Length; i++)
            {
                var d = new Vector2(pp.x - Centers[i].x, pp.z - Centers[i].z).magnitude;
                if (d < 7f && i != _location) Request(i);
            }
            var nearGuard = Vector3.Distance(pp, _guard.position) < 5f ? 1 : 0;
            if (town.GetHook("suspicious") != nearGuard && (nearGuard == 1 || town.CurrentCue == "Market")) town.SetHook("suspicious", nearGuard);
            var nearBard = Vector3.Distance(pp, _bard.position) < 5.5f ? 1 : 0;
            if (town.GetHook("bard") != nearBard) town.SetHook("bard", nearBard);

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.fKey.wasPressedThisFrame) { _fog = !_fog; town.SetHook("fog", _fog ? 1 : 0); }
                if (kb.lKey.wasPressedThisFrame) town.SetHook("lift", town.GetHook("lift") == 0 ? 1 : 0);
                if (kb.eKey.wasPressedThisFrame && Vector3.Distance(pp, Centers[3]) < 9f) ToggleBeam();
                if (kb.mKey.wasPressedThisFrame) SetSynth(!(town.MidiPlayer.Synthesizer is LASynthesizerAsset));
            }

            RenderSettings.fogDensity = Mathf.MoveTowards(RenderSettings.fogDensity, _fog ? 0.045f : 0.006f, Time.deltaTime * 0.02f);
            _beamPivot.rotation = Quaternion.Euler(12f, Time.time * 50f, 0f);
            _beamLight.intensity = Mathf.MoveTowards(_beamLight.intensity, _beam ? 30f : 0f, Time.deltaTime * 30f);
            var pulse = 0f;
            if (town.TryGetMusicPosition(out var pos)) pulse = pos.BeatPulse;
            foreach (var w in _windowMats) DemoMaterials.SetEmission(w, DemoUI.Amber * (1f + pulse * 0.8f));
        }

        private void ToggleBeam()
        {
            _beam = !_beam;
            town.SetHook("beam", _beam ? 1 : 0);
            shell.Toast(_beam ? "The beacon is lit: the beam motif joins at the next phrase" : "Beacon off", DemoUI.Amber);
        }

        private void LateUpdate()
        {
            _labels?.Update(viewCamera);
            var cue = town.CurrentCue ?? "-";
            _now.text = town.IsInBridge ? "♫ " + cue.Replace("_To_", " → ") : cue;
            _landFlash = Mathf.Max(0f, _landFlash - Time.deltaTime);
            _now.style.color = Color.Lerp(Color.white, DemoUI.Amber, _landFlash);
            var has = town.TryGetMusicPosition(out var pos);
            if (_pending != null)
            {
                var dsp = town.GetDspTimeOf(MusicTiming.NextDecisionPoint);
                var secs = dsp > 0 ? (float)(dsp - AudioSettings.dspTime) : -1f;
                _queue.text = "→ " + _pending;
                _queue.style.color = DemoUI.Cyan;
                _detail.text = town.IsInBridge
                    ? "Bridge " + cue + " playing (a composed transition): lands on " + _pending + " when it ends."
                    : "Transition queued: waits for the next decision point" + (secs >= 0 ? " in " + secs.ToString("0.0") + " s" : "") + (has ? " (now bar " + (pos.Bar + 1) + "." + (pos.Beat + 1) + ")" : "") + ", then plays the bridge.";
            }
            else
            {
                _queue.text = "";
                _detail.text = "Walk to another location. The music never cuts: it waits for a musically sensible moment.";
            }
            for (var i = 0; i < Hooks.Length; i++)
            {
                var v = town.GetHook(Hooks[i]);
                _hookValues[i].text = v != 0 ? "ARMED" : "-";
                _hookValues[i].style.color = v != 0 ? DemoUI.Good : DemoUI.Muted;
            }
            UpdateTimeline(has, pos);
            if (_lcdPanel.resolvedStyle.display == DisplayStyle.Flex && la is LASynthesizerAsset mt && mt.TryGetRunningInstance(out var s)) _lcd.Text = s.DisplayText;
        }

        private MidiSequence _timelineSeq;

        private void UpdateTimeline(bool has, MusicPosition pos)
        {
            var seq = town.MidiPlayer.CurrentSequence;
            if (seq != _timelineSeq && seq != null)
            {
                _timelineSeq = seq;
                _timeline.Bars = Mathf.Max(1, seq.BarCount);
                _timeline.BeatsPerBar = seq.TempoMap.TimeSignatureAt(0).Numerator;
                _timeline.DecisionPoints.Clear();
                foreach (var m in seq.Markers)
                {
                    var n = " " + m.Name.ToLowerInvariant() + " ";
                    if (!n.Contains(" decision") && !n.Contains(" dp ") && !n.Contains(" dp:")) continue;
                    var mp = seq.TempoMap.TicksToMusicalPosition(m.Tick);
                    _timeline.DecisionPoints.Add(mp.Bar + mp.Beat / (float)_timeline.BeatsPerBar);
                }
            }
            if (!has) return;
            _timeline.Playhead = pos.Bar + (float)((pos.Beat + pos.BeatFraction) / Mathf.Max(1, pos.BeatsPerBar));
            _timeline.Pulse = pos.BeatPulse;
            _timeline.Flags.Clear();
            if (_pending != null && !town.IsInBridge)
            {
                var dsp = town.GetDspTimeOf(MusicTiming.NextDecisionPoint);
                if (dsp > 0)
                {
                    var bars = (float)((dsp - AudioSettings.dspTime) * pos.Bpm / 60.0 / Mathf.Max(1, pos.BeatsPerBar));
                    _timeline.Flags.Add(new MusicTimelineView.Flag { Bar = _timeline.Playhead + bars, Color = DemoUI.Cyan });
                }
            }
        }

        /// <inheritdoc />
        public override void Step(int step)
        {
            if (step == 2) GoTo(1);
            if (step == 3) town.SetHook("fog", 1);
        }
    }
}
