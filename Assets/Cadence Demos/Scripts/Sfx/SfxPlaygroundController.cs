// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections;
using System.Collections.Generic;
using StefanWebb.Cadence;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// The Sound Effects Playground: clickable props showing SoundEvent features (random containers,
    /// instance limits, cooldowns, priorities / voice stealing), orbiting 3D emitters, an occluded MIDI radio,
    /// ambient zones, footsteps per surface, a bus mixer with dialogue ducking, a voice monitor and a live
    /// sfxr generator.
    /// </summary>
    public sealed class SfxPlaygroundController : DemoAutoPilot
    {
        [Header("Scene")]
        [SerializeField] private DemoShell shell;
        [SerializeField] private PlayerMover player;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private ClickableProp[] props = new ClickableProp[0];
        [SerializeField] private Transform swarmCenter;
        [SerializeField] private Transform crateSpawn;
        [SerializeField] private Material crateMaterial;
        [SerializeField] private MidiPlayer radio;
        [SerializeField] private AudioOcclusion radioOcclusion;
        [SerializeField] private AmbientZone forest;
        [SerializeField] private AmbientZone machines;
        [SerializeField] private Orbiter[] drones = new Orbiter[0];
        [SerializeField] private Transform[] surfaceTiles = new Transform[0];
        [SerializeField] private string[] surfaceNames = new string[0];

        [Header("Sounds")]
        [SerializeField] private SoundEvent crystal;
        [SerializeField] private SoundEvent bell;
        [SerializeField] private SoundEvent gong;
        [SerializeField] private SoundEvent blip;
        [SerializeField] private SoundEvent alarm;
        [SerializeField] private SoundEvent babble;
        [SerializeField] private SoundEvent crateImpact;

        private static readonly string[] Lines =
        {
            "Hi! While I talk, the Voice bus ducks the Music bus by 15 dB.",
            "Hear the ambience dip as well? One bus can have several ducking rules.",
            "My voice is a SoundEvent of sfxr blips with random pitch. Neat, huh?",
        };

        private DemoAssets _assets;
        private WorldLabels _labels;
        private readonly Dictionary<string, WorldLabels.Item> _propLabels = new Dictionary<string, WorldLabels.Item>();
        private readonly Dictionary<string, ClickableProp> _propById = new Dictionary<string, ClickableProp>();
        private WorldLabels.Item _radioLabel, _bubble, _surfaceLabel;
        private readonly List<WorldLabels.Item> _droneLabels = new List<WorldLabels.Item>();
        private SfxrLab _lab;
        private readonly List<(SoundBus bus, VisualElement fill, Label duck, Button mute, Button solo)> _mixer = new List<(SoundBus, VisualElement, Label, Button, Button)>();
        private VisualElement _forestFill, _machineFill;
        private Label _forestValue, _machineValue, _surfaceValue, _voiceSummary;
        private readonly List<Label> _voiceRows = new List<Label>();
        private VoiceGridView _grid;
        private bool _talking;
        private int _line;
        private float _gongFlash;
        private string _lastCrystal = "";
        private readonly List<GameObject> _crates = new List<GameObject>();
        private readonly List<SoundVoiceInfo> _voices = new List<SoundVoiceInfo>();

        private void Start()
        {
            _assets = shell.Assets;
            shell.EnsureBuilt();
            foreach (var p in props) if (p != null) _propById[p.Id] = p;
            BuildUi();
            _labels = new WorldLabels(shell.Root);
            foreach (var p in props)
                if (p != null) _propLabels[p.Id] = _labels.Add(p.transform, p.Title, Vector3.up * 2.6f, p.GlowColor);
            if (radio != null) _radioLabel = _labels.Add(radio.transform, "MIDI radio behind a wall", Vector3.up * 1.8f, DemoUI.Cyan);
            for (var i = 0; i < drones.Length; i++)
                if (drones[i] != null) _droneLabels.Add(_labels.Add(drones[i].transform, i == 0 ? "3D drone (doppler)" : "3D drone", Vector3.up * 1.2f, DemoUI.VioletLight));
            for (var i = 0; i < surfaceTiles.Length && i < surfaceNames.Length; i++)
                if (surfaceTiles[i] != null) _labels.Add(surfaceTiles[i], surfaceNames[i] + " footsteps", Vector3.up * 0.4f, DemoUI.Muted);
            if (forest != null) _labels.Add(forest.transform, "Forest ambience zone", Vector3.up * 5.5f, DemoUI.Good);
            if (machines != null) _labels.Add(machines.transform, "Machine room zone", Vector3.up * 5f, DemoUI.Ember);
            _bubble = _labels.Add(player.transform, "", Vector3.up * 2.6f, DemoUI.Amber);
            _bubble.Element.style.display = DisplayStyle.None;
            _bubble.Element.style.maxWidth = 360;
            _bubble.Title.style.whiteSpace = WhiteSpace.Normal;
            _bubble.Element.style.backgroundColor = new Color(1f, 0.71f, 0.28f, 0.95f);
            _bubble.Title.style.color = new Color(0.1f, 0.06f, 0.2f);
            _bubble.Target = null;
            if (_bubble != null) _bubble.MaxDistance = 100f;
        }

        // ---- UI ---------------------------------------------------------------------------------

        private void BuildUi()
        {
            // Mixer
            var mixer = DemoUI.Panel("bus mixer", "Every sound plays through a bus. Voice ducks Music and Ambience while anyone talks.");
            foreach (var bus in _assets.Buses)
            {
                if (bus == null) continue;
                var row = DemoUI.Row("sd-slider-row");
                var name = DemoUI.Text(bus.name, "sd-slider-row__label");
                name.style.width = 66;
                row.Add(name);
                var b = bus;
                var s = new Slider(0f, 1f) { value = bus.Volume, focusable = false };
                s.AddToClassList("sd-slider");
                s.RegisterValueChangedCallback(e => b.Volume = e.newValue);
                row.Add(s);
                Button mute = null, solo = null;
                mute = DemoUI.Button("M", () => { b.Mute = !b.Mute; }, "sd-btn--small", "sd-btn--square");
                solo = DemoUI.Button("S", () => { b.Solo = !b.Solo; }, "sd-btn--small", "sd-btn--square");
                mute.tooltip = "Mute";
                solo.tooltip = "Solo";
                row.Add(mute);
                row.Add(solo);
                var meterBox = DemoUI.Box();
                meterBox.style.width = 34;
                meterBox.style.marginLeft = 4;
                DemoUI.Meter(meterBox, out var fill, 8);
                row.Add(meterBox);
                var duck = DemoUI.Text("", "sd-tiny", "sd-violet");
                duck.style.width = 44;
                duck.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(duck);
                mixer.Add(row);
                _mixer.Add((bus, fill, duck, mute, solo));
            }
            var talkRow = DemoUI.Row();
            talkRow.style.marginTop = 6;
            talkRow.Add(DemoUI.Button("Talk (T)", Talk, "sd-btn--amber"));
            talkRow.Add(DemoUI.Button("Radio on/off (R)", ToggleRadio));
            mixer.Add(talkRow);
            shell.Left.Add(mixer);

            // Ambience & footsteps
            var amb = DemoUI.Panel("ambience & footsteps", "Walk into the zones: beds fade in, birds and clanks spawn around you. Footsteps change with the floor.");
            _forestValue = AddZoneRow(amb, "Forest", out _forestFill);
            _machineValue = AddZoneRow(amb, "Machines", out _machineFill);
            var sr = DemoUI.Row();
            sr.style.marginTop = 4;
            sr.Add(DemoUI.Text("Surface underfoot", "sd-small", "sd-muted"));
            sr.Add(DemoUI.Spacer());
            _surfaceValue = DemoUI.Text("-", "sd-value");
            sr.Add(_surfaceValue);
            amb.Add(sr);
            DemoUI.SliderRow(amb, "Drone speed", 0f, 3f, 1f, v => { foreach (var d in drones) if (d != null) d.SpeedScale = v; }, v => v.ToString("0.0") + "x");
            shell.Left.Add(amb);

            // Voices
            var voices = DemoUI.Panel("voice pool", "32 pooled AudioSources. Colour = priority (violet low, amber high); cyan dot = 3D; white flash = new voice.");
            _grid = new VoiceGridView();
            voices.Add(_grid);
            _voiceSummary = DemoUI.Text("", "sd-small", "sd-amber");
            _voiceSummary.style.marginTop = 4;
            voices.Add(_voiceSummary);
            for (var i = 0; i < 7; i++)
            {
                var l = DemoUI.Text("", "sd-tiny");
                l.style.color = new Color(0.85f, 0.82f, 0.95f);
                _voiceRows.Add(l);
                voices.Add(l);
            }
            var vb = DemoUI.Row();
            vb.style.marginTop = 4;
            vb.Add(DemoUI.Button("Swarm x40 (1)", Swarm, "sd-btn--small"));
            vb.Add(DemoUI.Button("Alarm p100 (2)", Alarm, "sd-btn--small"));
            vb.Add(DemoUI.Button("Stop all", () => SoundManager.Instance.StopAll(0.2f), "sd-btn--small"));
            voices.Add(vb);
            shell.Right.Add(voices);

            _lab = new SfxrLab(_assets.sfx, () => player.transform.position);
            shell.Right.Add(_lab.Panel);

            var f = shell.Footer;
            f.Add(DemoUI.Key("WASD", "Move"));
            f.Add(DemoUI.Key("Shift", "Run"));
            f.Add(DemoUI.Key("Space", "Jump (landing sounds)"));
            f.Add(DemoUI.Key("Click", "Play props"));
            f.Add(DemoUI.Key("T", "Talk (ducking)"));
            f.Add(DemoUI.Key("1/2", "Swarm / Alarm"));
            f.Add(DemoUI.Key("G", "New sfxr sound"));
        }

        private static Label AddZoneRow(VisualElement parent, string name, out VisualElement fill)
        {
            var row = DemoUI.Row();
            row.style.marginTop = 3;
            var l = DemoUI.Text(name, "sd-small");
            l.style.width = 80;
            row.Add(l);
            var m = DemoUI.Box();
            m.style.flexGrow = 1;
            DemoUI.Meter(m, out fill, 8);
            row.Add(m);
            var v = DemoUI.Text("0%", "sd-small", "sd-amber");
            v.style.width = 42;
            v.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(v);
            parent.Add(row);
            return v;
        }

        // ---- interaction ------------------------------------------------------------------------

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.tKey.wasPressedThisFrame) Talk();
                if (kb.rKey.wasPressedThisFrame) ToggleRadio();
                if (kb.digit1Key.wasPressedThisFrame) Swarm();
                if (kb.digit2Key.wasPressedThisFrame) Alarm();
                if (kb.gKey.wasPressedThisFrame) _lab.Generate((StefanWebb.Cadence.Sfxr.SfxrPreset)Random.Range(0, 11));
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !shell.IsPointerOverUI() && viewCamera != null)
            {
                var ray = viewCamera.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                {
                    var prop = hit.collider.GetComponentInParent<ClickableProp>();
                    if (prop != null) Activate(prop.Id);
                }
            }
            _lab?.Tick();
            if (_gongFlash > 0f) _gongFlash -= Time.deltaTime;
        }

        /// <summary>Triggers a prop by id (also used by the auto-pilot).</summary>
        public void Activate(string id)
        {
            _propById.TryGetValue(id, out var prop);
            var pos = prop != null ? prop.transform.position + Vector3.up : Vector3.zero;
            var mgr = SoundManager.Instance;
            switch (id)
            {
                case "crystal":
                {
                    var h = mgr.Play(crystal, pos);
                    _lastCrystal = DescribeVoice(h);
                    prop?.Pulse();
                    break;
                }
                case "bell":
                    mgr.Play(bell, pos);
                    prop?.Pulse();
                    break;
                case "gong":
                    if (gong.IsCoolingDown(Time.unscaledTime))
                    {
                        _gongFlash = 0.5f;
                        prop?.Pulse(0.5f, DemoUI.Bad);
                    }
                    else
                    {
                        mgr.Play(gong, pos);
                        prop?.Pulse();
                    }
                    break;
                case "swarm": Swarm(); prop?.Pulse(); break;
                case "alarm": Alarm(); prop?.Pulse(); break;
                case "crates": DropCrates(); prop?.Pulse(); break;
            }
        }

        private string DescribeVoice(SoundHandle h)
        {
            if (!h.IsValid) return "culled";
            _voices.Clear();
            SoundManager.Instance.GetActiveVoices(_voices);
            foreach (var v in _voices)
                if (v.Handle == h)
                {
                    var st = 12f * Mathf.Log(Mathf.Max(0.01f, v.Pitch), 2f);
                    return (v.Clip != null ? v.Clip.name : "?") + "  " + (st >= 0 ? "+" : "") + st.ToString("0.0") + " st";
                }
            return "";
        }

        private void Swarm()
        {
            _propById.TryGetValue("swarm", out var prop);
            StartCoroutine(SwarmRoutine());
            shell.Toast("40 low-priority blips: the pool fills up, the quietest voices get stolen", DemoUI.VioletLight);
        }

        private IEnumerator SwarmRoutine()
        {
            var c = swarmCenter != null ? swarmCenter.position : Vector3.zero;
            for (var i = 0; i < 40; i++)
            {
                var o = Random.insideUnitCircle * 7f;
                SoundManager.Instance.Play(blip, c + new Vector3(o.x, Random.Range(0.5f, 3f), o.y), Random.Range(0.3f, 1f));
                yield return new WaitForSeconds(0.03f);
            }
        }

        private void Alarm()
        {
            _propById.TryGetValue("alarm", out var prop);
            var pos = prop != null ? prop.transform.position + Vector3.up : Vector3.zero;
            SoundManager.Instance.Play(alarm, pos);
            prop?.Pulse(1f, DemoUI.Bad);
            shell.Toast("Priority 100: always gets a voice, even when the pool is full", DemoUI.Amber);
        }

        private void DropCrates()
        {
            var origin = crateSpawn != null ? crateSpawn.position : Vector3.up * 6f;
            for (var i = 0; i < 4; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Crate";
                go.transform.position = origin + new Vector3(Random.Range(-1.2f, 1.2f), i * 1.3f, Random.Range(-1.2f, 1.2f));
                go.transform.rotation = Random.rotation;
                go.transform.localScale = Vector3.one * Random.Range(0.6f, 0.9f);
                if (crateMaterial != null) go.GetComponent<Renderer>().sharedMaterial = crateMaterial;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 2f;
                var em = go.AddComponent<SoundEmitter>();
                em.SoundEvent = crateImpact;
                em.Triggers = SoundEmitterTrigger.CollisionEnter;
                _crates.Add(go);
                Destroy(go, 14f);
            }
            _crates.RemoveAll(g => g == null);
        }

        private void ToggleRadio()
        {
            if (radio == null) return;
            if (radio.IsPlaying) radio.Pause(); else radio.Play();
        }

        /// <summary>Starts a line of dialogue (babble on the Voice bus, which ducks music and ambience).</summary>
        public void Talk()
        {
            if (_talking) return;
            StartCoroutine(TalkRoutine(Lines[_line++ % Lines.Length]));
        }

        private IEnumerator TalkRoutine(string text)
        {
            _talking = true;
            _bubble.Target = player.transform;
            for (var i = 1; i <= text.Length; i++)
            {
                _bubble.Title.text = text.Substring(0, i);
                var ch = text[i - 1];
                if (char.IsLetter(ch) && i % 2 == 0) SoundManager.Instance.Play(babble);
                yield return new WaitForSeconds(ch == '.' || ch == ',' || ch == '!' || ch == '?' ? 0.18f : 0.045f);
            }
            yield return new WaitForSeconds(1.4f);
            _bubble.Target = null;
            _talking = false;
        }

        // ---- per-frame readouts -----------------------------------------------------------------

        private void LateUpdate()
        {
            _labels?.Update(viewCamera);
            if (_assets == null) return;

            foreach (var (bus, fill, duck, mute, solo) in _mixer)
            {
                var active = bus.IsActive || bus.ActiveVoiceCount > 0;
                DemoUI.SetMeter(fill, active ? Mathf.Clamp01(0.25f + bus.ActiveVoiceCount * 0.15f) * bus.EffectiveVolume : 0f,
                    bus.CurrentDuckDb < -0.5f ? DemoUI.VioletLight : DemoUI.Amber);
                duck.text = bus.CurrentDuckDb < -0.5f ? bus.CurrentDuckDb.ToString("0") + " dB" : "";
                DemoUI.SetSelected(mute, bus.Mute, "sd-btn--danger");
                DemoUI.SetSelected(solo, bus.Solo, "sd-btn--on");
            }

            if (forest != null)
            {
                DemoUI.SetMeter(_forestFill, forest.Weight, DemoUI.Good);
                _forestValue.text = Mathf.RoundToInt(forest.Weight * 100) + "%";
            }
            if (machines != null)
            {
                DemoUI.SetMeter(_machineFill, machines.Weight, DemoUI.Ember);
                _machineValue.text = Mathf.RoundToInt(machines.Weight * 100) + "%";
            }
            _surfaceValue.text = SurfaceUnderPlayer();

            // Voice list
            var vs = _grid.Voices;
            var mgr = SoundManager.HasInstance ? SoundManager.Instance : null;
            _voiceSummary.text = mgr != null ? mgr.ActiveVoiceCount + " / " + mgr.MaxVoices + " voices in use" : "";
            for (var i = 0; i < _voiceRows.Count; i++)
            {
                if (i < vs.Count)
                {
                    var v = vs[i];
                    var name = v.Event != null ? v.Event.name : v.Clip != null ? v.Clip.name : "clip";
                    _voiceRows[i].text = (v.Is3D ? "3D  " : "2D  ") + name + "  ·  " + (v.Bus != null ? v.Bus.name : "-") + "  ·  p" + v.Priority +
                                         (v.Loop ? "  ·  loop" : "  ·  " + v.Time.ToString("0.0") + "/" + v.Length.ToString("0.0") + " s");
                }
                else _voiceRows[i].text = i == vs.Count && vs.Count > _voiceRows.Count ? "" : "";
            }
            if (vs.Count > _voiceRows.Count) _voiceRows[_voiceRows.Count - 1].text = "+ " + (vs.Count - _voiceRows.Count + 1) + " more";

            // Prop readouts
            if (_propLabels.TryGetValue("crystal", out var cl)) WorldLabels.SetDetail(cl, string.IsNullOrEmpty(_lastCrystal) ? "random container · 6 clips" : _lastCrystal);
            if (_propLabels.TryGetValue("bell", out var bl)) WorldLabels.SetDetail(bl, "instances " + bell.ActiveInstances + " / " + bell.maxInstances + " (oldest stolen)");
            if (_propLabels.TryGetValue("gong", out var gl))
            {
                var cooling = gong.IsCoolingDown(Time.unscaledTime);
                WorldLabels.SetDetail(gl, _gongFlash > 0f ? "COOLDOWN - blocked!" : cooling ? "cooling down..." : "cooldown " + gong.cooldown.ToString("0.0") + " s · ready",
                    _gongFlash > 0f ? DemoUI.Bad : cooling ? DemoUI.Muted : DemoUI.Amber);
            }
            if (_propLabels.TryGetValue("swarm", out var sl)) WorldLabels.SetDetail(sl, "40 blips · priority " + blip.priority);
            if (_propLabels.TryGetValue("alarm", out var al)) WorldLabels.SetDetail(al, "priority " + alarm.priority);
            if (_propLabels.TryGetValue("crates", out var crl)) WorldLabels.SetDetail(crl, "collision sounds · " + _crates.FindAll(g => g != null).Count + " crates");
            if (_radioLabel != null && radioOcclusion != null)
                WorldLabels.SetDetail(_radioLabel, radio.IsPlaying ? "occlusion " + Mathf.RoundToInt(radioOcclusion.Occlusion * 100) + "%  ·  low-pass " + Mathf.RoundToInt(radioOcclusion.CurrentCutoff) + " Hz" : "paused (R)");
            if (_bubble != null && _bubble.Target == null) _bubble.Element.style.display = DisplayStyle.None;
        }

        private string SurfaceUnderPlayer()
        {
            if (player == null) return "-";
            if (Physics.Raycast(player.transform.position + Vector3.up * 0.2f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                var m = hit.collider.sharedMaterial;
                return m != null ? m.name : "Default";
            }
            return "airborne";
        }

        // ---- auto-pilot ---------------------------------------------------------------------------

        /// <inheritdoc />
        public override void Step(int step)
        {
            switch (step)
            {
                case 0: player.AutoMove = new Vector2(-0.35f, -1f); break;
                case 1: Activate("crystal"); break;
                case 2: Activate("crates"); break;
                case 3: player.AutoMove = new Vector2(1f, 0f); break;
                case 5: Activate("gong"); break;
                case 6: Activate("gong"); player.AutoMove = new Vector2(0f, 0.6f); break;
                case 7: _lab.Generate(StefanWebb.Cadence.Sfxr.SfxrPreset.LaserShoot); break;
                case 8: player.AutoMove = Vector2.zero; break;
                case 9: Swarm(); Talk(); break;
                case 10: Activate("bell"); Activate("bell"); break;
                case 11: Alarm(); Activate("crystal"); break;
            }
        }
    }
}
