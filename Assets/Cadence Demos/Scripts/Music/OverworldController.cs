// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Events;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// Adaptive Overworld: a small field in the style of a 64-bit era adventure. Running adds the riding
    /// layer (speed parameter), nearby enemies raise the danger parameter, touching one raises
    /// <see cref="EnemyEngaged"/> which a MusicEventMap turns into the Battle state plus a stinger, and night
    /// toggles an additive overlay state. Lamps pulse on the MusicClock's beat.
    /// </summary>
    public sealed class OverworldController : DemoAutoPilot
    {
        private static readonly string[] Layers = { "base", "melody", "riding", "danger", "night" };
        private static readonly string[] LayerInfo = { "bass, strings, harp", "flute", "pizzicato + drums", "horns, tremolo strings", "celesta, choir" };

        [SerializeField] private DemoShell shell;
        [SerializeField] private PlayerMover player;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Light sun;
        [SerializeField] private MusicDirector director;
        [SerializeField] private LayeredMusicPlayer music;
        [SerializeField] private MusicClock clock;
        [SerializeField] private SoundEvent hitSound;
        [SerializeField] private SoundEvent swingSound;

        private sealed class Enemy { public Transform T; public Material Mat; public Vector3 Home, Target; public int Hp = 3; public float Respawn; public float Flash; }

        private readonly List<Enemy> _enemies = new List<Enemy>();
        private readonly List<(Light light, Material mat)> _lamps = new List<(Light, Material)>();
        private readonly List<Transform> _items = new List<Transform>();
        private readonly List<Transform> _fireflies = new List<Transform>();
        private Enemy _battle;
        private bool _night;
        private float _nightBlend;
        private float _paramTimer;
        private float _danger;
        private readonly List<IDisposable> _subs = new List<IDisposable>();
        private LogPanel _log;
        private Label _state, _overlays, _pos, _battleLabel;
        private readonly VisualElement[] _layerFills = new VisualElement[5];
        private readonly Label[] _layerValues = new Label[5];
        private VisualElement _dangerFill, _speedFill;
        private readonly VisualElement[] _dots = new VisualElement[4];
        private WorldLabels _labels;
        private Material _groundMat;
        private float _attackCooldown;

        private void OnEnable()
        {
            _subs.Add(EventBus.SubscribeTo<EnemyEngaged>((ref EnemyEngaged e) => _log?.Add("EnemyEngaged", "enemy #" + (e.Enemy + 1), DemoUI.Bad)));
            _subs.Add(EventBus.SubscribeTo<BattleEnded>((ref BattleEnded e) => _log?.Add("BattleEnded", e.Victory ? "Victory = true" : "escaped", DemoUI.Good)));
            _subs.Add(EventBus.SubscribeTo<ItemFound>((ref ItemFound e) => _log?.Add("ItemFound", e.Secret ? "Secret = true" : "gem", DemoUI.Cyan)));
            _subs.Add(EventBus.SubscribeTo<SetMusicStateRequest>((ref SetMusicStateRequest e) => _log?.Add("SetMusicStateRequest", e.State + " (" + e.Mode + ")", DemoUI.VioletLight)));
            _subs.Add(EventBus.SubscribeTo<MusicStateChanged>((ref MusicStateChanged e) => _log?.Add("MusicStateChanged", (e.Previous ?? "-") + " → " + e.Current, DemoUI.Amber)));
            _subs.Add(EventBus.SubscribeTo<MusicCueChanged>((ref MusicCueChanged e) => _log?.Add("MusicCueChanged", (e.Previous ?? "-") + " → " + e.Current, DemoUI.Amber)));
            _subs.Add(EventBus.SubscribeTo<MusicStingerPlayed>((ref MusicStingerPlayed e) => _log?.Add("MusicStingerPlayed", e.Stinger != null ? e.Stinger.name : "-", new Color(1f, 0.43f, 0.9f))));
        }

        private void OnDisable()
        {
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
        }

        private void Start()
        {
            shell.EnsureBuilt();
            BuildWorld();
            BuildUi();
        }

        // ---- world ----------------------------------------------------------------------------

        private void BuildWorld()
        {
            var root = new GameObject("Field").transform;
            _groundMat = DemoMaterials.Create(new Color(0.16f, 0.36f, 0.18f), new Color(0.02f, 0.06f, 0.03f), 0.25f);
            var ground = DemoMaterials.Primitive(PrimitiveType.Cube, root, new Vector3(0f, -0.5f, 0f), new Vector3(90f, 1f, 90f), _groundMat);
            ground.name = "Ground";
            var rnd = new System.Random(64);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var trunk = DemoMaterials.Create(new Color(0.3f, 0.18f, 0.1f), Color.black, 0.2f);
            var leaves = new[] { DemoMaterials.Create(new Color(0.12f, 0.45f, 0.2f), new Color(0.02f, 0.1f, 0.04f), 0.3f), DemoMaterials.Create(new Color(0.2f, 0.55f, 0.18f), new Color(0.03f, 0.12f, 0.03f), 0.3f) };
            var rock = DemoMaterials.Create(new Color(0.45f, 0.43f, 0.5f), Color.black, 0.2f);
            for (var i = 0; i < 70; i++)
            {
                var p = new Vector3(R(-42f, 42f), 0f, R(-42f, 42f));
                if (p.magnitude < 9f) continue;
                if (i % 5 == 4)
                {
                    var rk = DemoMaterials.Primitive(PrimitiveType.Sphere, root, p + Vector3.up * 0.3f, new Vector3(R(1f, 2.4f), R(0.6f, 1.4f), R(1f, 2.2f)), rock);
                    rk.name = "Rock";
                    continue;
                }
                var h = R(1.4f, 2.6f);
                DemoMaterials.Primitive(PrimitiveType.Cylinder, root, p + Vector3.up * h * 0.5f, new Vector3(0.35f, h * 0.5f, 0.35f), trunk).name = "Tree";
                DemoMaterials.Primitive(PrimitiveType.Sphere, root, p + Vector3.up * (h + 0.9f), Vector3.one * R(2f, 3.2f), leaves[i & 1], false);
            }
            // Path of lamps that pulse on the beat.
            for (var i = 0; i < 12; i++)
            {
                var a = i / 12f * Mathf.PI * 2f;
                var p = new Vector3(Mathf.Cos(a) * 14f, 0f, Mathf.Sin(a) * 14f);
                DemoMaterials.Primitive(PrimitiveType.Cylinder, root, p + Vector3.up * 1.2f, new Vector3(0.18f, 1.2f, 0.18f), rock);
                var mat = DemoMaterials.Create(DemoUI.Amber * 0.4f, DemoUI.Amber, 0.8f);
                var bulb = DemoMaterials.Primitive(PrimitiveType.Sphere, root, p + Vector3.up * 2.55f, Vector3.one * 0.55f, mat, false);
                var l = new GameObject("Lamp Light").AddComponent<Light>();
                l.type = LightType.Point;
                l.color = DemoUI.Amber;
                l.range = 7f;
                l.transform.SetParent(bulb.transform, false);
                _lamps.Add((l, mat));
            }
            // Enemies.
            for (var i = 0; i < 4; i++)
            {
                var a = (i + 0.5f) / 4f * Mathf.PI * 2f;
                var home = new Vector3(Mathf.Cos(a) * 26f, 0.6f, Mathf.Sin(a) * 26f);
                var mat = DemoMaterials.Create(new Color(0.5f, 0.08f, 0.15f), DemoUI.Bad * 0.6f, 0.7f);
                var t = DemoMaterials.Primitive(PrimitiveType.Sphere, root, home, new Vector3(1.3f, 1.1f, 1.3f), mat, false).transform;
                t.name = "Enemy";
                var eyeMat = DemoMaterials.Neon(Color.white, 2f);
                DemoMaterials.Primitive(PrimitiveType.Sphere, t, new Vector3(-0.2f, 0.15f, 0.42f), Vector3.one * 0.18f, eyeMat, false);
                DemoMaterials.Primitive(PrimitiveType.Sphere, t, new Vector3(0.2f, 0.15f, 0.42f), Vector3.one * 0.18f, eyeMat, false);
                _enemies.Add(new Enemy { T = t, Mat = mat, Home = home, Target = home });
            }
            // Items: gems and one secret.
            for (var i = 0; i < 6; i++)
            {
                var secret = i == 5;
                var p = secret ? new Vector3(-36f, 0.8f, 34f) : new Vector3(R(-30f, 30f), 0.8f, R(-30f, 30f));
                var t = DemoMaterials.Primitive(PrimitiveType.Cube, root, p, Vector3.one * (secret ? 0.9f : 0.6f), DemoMaterials.Neon(secret ? new Color(1f, 0.35f, 0.9f) : DemoUI.Cyan, 1.6f), false).transform;
                t.name = secret ? "Secret" : "Gem";
                _items.Add(t);
            }
            for (var i = 0; i < 40; i++)
            {
                var f = DemoMaterials.Primitive(PrimitiveType.Sphere, root, new Vector3(R(-30f, 30f), R(0.5f, 3f), R(-30f, 30f)), Vector3.one * 0.12f, DemoMaterials.Neon(new Color(0.8f, 1f, 0.4f), 3f), false).transform;
                f.gameObject.SetActive(false);
                _fireflies.Add(f);
            }
        }

        // ---- UI ---------------------------------------------------------------------------------

        private void BuildUi()
        {
            var st = DemoUI.Panel("music state", "A LayeredMusicPlayer: one MIDI song, channels grouped into layers; states and parameters fade them.");
            _state = DemoUI.Text("", "sd-huge");
            st.Add(_state);
            _overlays = DemoUI.Text("", "sd-small", "sd-amber");
            st.Add(_overlays);
            var row = DemoUI.Row();
            row.style.marginTop = 6;
            _pos = DemoUI.Text("", "sd-big");
            row.Add(_pos);
            row.Add(DemoUI.Spacer());
            for (var i = 0; i < 4; i++)
            {
                _dots[i] = DemoUI.Box("sd-led");
                _dots[i].style.width = _dots[i].style.height = 14;
                _dots[i].style.marginLeft = 5;
                row.Add(_dots[i]);
            }
            st.Add(row);
            var lt = DemoUI.Text("LAYERS", "sd-panel__title");
            lt.style.marginTop = 8;
            st.Add(lt);
            for (var i = 0; i < Layers.Length; i++)
            {
                var r = DemoUI.Row();
                r.style.marginBottom = 3;
                var name = DemoUI.Text(Layers[i], "sd-small");
                name.style.width = 62;
                r.Add(name);
                var m = DemoUI.Box();
                m.style.flexGrow = 1;
                DemoUI.Meter(m, out _layerFills[i], 10);
                r.Add(m);
                _layerValues[i] = DemoUI.Text("", "sd-tiny", "sd-amber");
                _layerValues[i].style.width = 40;
                _layerValues[i].style.unityTextAlign = TextAnchor.MiddleRight;
                r.Add(_layerValues[i]);
                st.Add(r);
                var info = DemoUI.Text(LayerInfo[i], "sd-tiny", "sd-muted");
                info.style.marginLeft = 62;
                info.style.marginTop = -3;
                info.style.marginBottom = 2;
                st.Add(info);
            }
            var pt = DemoUI.Text("PARAMETERS", "sd-panel__title");
            pt.style.marginTop = 8;
            st.Add(pt);
            AddParam(st, "danger", out _dangerFill);
            AddParam(st, "speed", out _speedFill);
            _battleLabel = DemoUI.Text("", "sd-small", "sd-bad");
            st.Add(_battleLabel);
            shell.Left.Add(st);

            _log = new LogPanel("event bus → music", "Gameplay raises its own events; a MusicEventMap maps them to music: EnemyEngaged → Battle + Danger stinger, BattleEnded → Explore (+ fanfare if Victory), ItemFound → ItemGet / SecretFound.");
            shell.Right.Add(_log.Panel);
            var bt = DemoUI.Panel(null);
            bt.Add(DemoUI.Button("Toggle night (N)", ToggleNight));
            bt.Add(DemoUI.Button("Start a battle", StartBattleNearby));
            shell.Right.Add(bt);

            var f = shell.Footer;
            f.Add(DemoUI.Key("WASD", "Walk"));
            f.Add(DemoUI.Key("Shift", "Run (riding layer)"));
            f.Add(DemoUI.Key("N", "Night overlay"));
            f.Add(DemoUI.Key("F / Click", "Attack in battle"));
            f.Add(DemoUI.Key("Space", "Jump"));
            f.Add(DemoUI.Text("Walk toward a red blob to raise danger; touch it to fight. Pick up cyan gems (the pink one is secret).", "sd-small", "sd-muted"));

            _labels = new WorldLabels(shell.Root);
            for (var i = 0; i < _enemies.Count; i++) _labels.Add(_enemies[i].T, "Enemy", Vector3.up * 1.4f, DemoUI.Bad).MaxDistance = 40f;
        }

        private static void AddParam(VisualElement parent, string name, out VisualElement fill)
        {
            var r = DemoUI.Row();
            var l = DemoUI.Text(name, "sd-small");
            l.style.width = 62;
            r.Add(l);
            var m = DemoUI.Box();
            m.style.flexGrow = 1;
            DemoUI.Meter(m, out fill, 8);
            r.Add(m);
            parent.Add(r);
        }

        // ---- gameplay -----------------------------------------------------------------------------

        private Enemy NearestEnemy()
        {
            Enemy best = null;
            var bd = float.MaxValue;
            foreach (var e in _enemies)
            {
                if (e.Hp <= 0) continue;
                var d = (e.T.position - player.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        private void StartBattleNearby()
        {
            var e = NearestEnemy();
            if (e == null || _battle != null) return;
            var fwd = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.transform.forward, Vector3.up).normalized : Vector3.forward;
            e.T.position = player.transform.position + fwd * 3f + Vector3.up * 0.6f;
            Engage(e);
        }

        private void Engage(Enemy e)
        {
            if (e == null || _battle != null) return;
            _battle = e;
            EventBus.Raise(new EnemyEngaged { Position = e.T.position, Enemy = _enemies.IndexOf(e) });
        }

        private void EndBattle(bool victory)
        {
            if (_battle == null) return;
            _battle = null;
            EventBus.Raise(new BattleEnded { Victory = victory });
        }

        private void Attack()
        {
            if (_battle == null || _attackCooldown > 0f) return;
            _attackCooldown = 0.35f;
            if (swingSound != null) SoundManager.Instance.Play(swingSound, player.transform.position);
            var d = _battle.T.position - player.transform.position;
            d.y = 0f;
            if (d.magnitude > 3.2f) return;
            _battle.Hp--;
            _battle.Flash = 1f;
            _battle.T.position += d.normalized * 2f;
            if (hitSound != null) SoundManager.Instance.Play(hitSound, _battle.T.position);
            if (_battle.Hp <= 0)
            {
                _battle.Respawn = 8f;
                _battle.T.gameObject.SetActive(false);
                EndBattle(true);
            }
        }

        private void ToggleNight()
        {
            _night = !_night;
            EventBus.Raise(new SetMusicStateRequest { State = "Night", Mode = _night ? MusicStateMode.Activate : MusicStateMode.Deactivate });
            shell.Toast(_night ? "Night: additive overlay state (celesta + choir in, riding out)" : "Day returns", DemoUI.VioletLight);
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            _attackCooldown -= dt;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.nKey.wasPressedThisFrame) ToggleNight();
                if (kb.fKey.wasPressedThisFrame) Attack();
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !shell.IsPointerOverUI()) Attack();

            var pp = player.transform.position;
            var nearest = float.MaxValue;
            foreach (var e in _enemies)
            {
                if (e.Hp <= 0)
                {
                    e.Respawn -= dt;
                    if (e.Respawn <= 0f)
                    {
                        e.Hp = 3;
                        e.T.position = e.Home;
                        e.T.gameObject.SetActive(true);
                    }
                    continue;
                }
                var chasing = _battle == e;
                if (!chasing && (e.Target - e.T.position).sqrMagnitude < 1f) e.Target = e.Home + new Vector3(UnityEngine.Random.Range(-7f, 7f), 0f, UnityEngine.Random.Range(-7f, 7f));
                var goal = chasing ? pp : e.Target;
                var to = goal - e.T.position;
                to.y = 0f;
                var speed = chasing ? 3.2f : 1.4f;
                if (to.magnitude > 1.6f || !chasing) e.T.position += to.normalized * (speed * dt);
                var bob = Mathf.Abs(Mathf.Sin(Time.time * (chasing ? 9f : 4f) + e.Home.x));
                var p = e.T.position;
                p.y = 0.6f + bob * 0.35f;
                e.T.position = p;
                if (to.sqrMagnitude > 0.01f) e.T.rotation = Quaternion.Slerp(e.T.rotation, Quaternion.LookRotation(to.normalized), dt * 6f);
                e.Flash = Mathf.Max(0f, e.Flash - dt * 3f);
                DemoMaterials.SetEmission(e.Mat, Color.Lerp(DemoUI.Bad * 0.6f, Color.white * 3f, e.Flash));
                var d = Vector3.Distance(new Vector3(pp.x, 0f, pp.z), new Vector3(e.T.position.x, 0f, e.T.position.z));
                nearest = Mathf.Min(nearest, d);
                if (_battle == null && d < 1.7f) Engage(e);
            }
            if (_battle != null && Vector3.Distance(pp, _battle.T.position) > 18f) EndBattle(false);

            foreach (var it in _items)
            {
                if (!it.gameObject.activeSelf) continue;
                it.Rotate(0f, 120f * dt, 0f);
                if (Vector3.Distance(new Vector3(pp.x, 0.8f, pp.z), it.position) < 1.3f)
                {
                    it.gameObject.SetActive(false);
                    EventBus.Raise(new ItemFound { Position = it.position, Secret = it.name == "Secret" });
                }
            }

            // Continuous parameters go through the bus too (throttled).
            _danger = _battle != null ? 1f : Mathf.Clamp01(1f - (nearest - 3f) / 10f);
            _paramTimer -= dt;
            if (_paramTimer <= 0f)
            {
                _paramTimer = 0.1f;
                EventBus.Raise(new SetMusicParameterRequest { Parameter = "danger", Value = _danger });
                EventBus.Raise(new SetMusicParameterRequest { Parameter = "speed", Value = player.Running ? player.Speed : 0f });
            }
            UpdateLook(dt);
        }

        private void UpdateLook(float dt)
        {
            _nightBlend = Mathf.MoveTowards(_nightBlend, _night ? 1f : 0f, dt * 0.4f);
            var dayBg = new Color(0.3f, 0.42f, 0.62f);
            var nightBg = new Color(0.02f, 0.02f, 0.07f);
            var bg = Color.Lerp(dayBg, nightBg, _nightBlend);
            if (viewCamera != null) viewCamera.backgroundColor = bg;
            RenderSettings.fogColor = bg;
            RenderSettings.ambientLight = Color.Lerp(new Color(0.55f, 0.55f, 0.65f), new Color(0.2f, 0.22f, 0.42f), _nightBlend);
            if (sun != null)
            {
                sun.intensity = Mathf.Lerp(1.3f, 0.5f, _nightBlend);
                sun.color = Color.Lerp(new Color(1f, 0.94f, 0.82f), new Color(0.5f, 0.6f, 1f), _nightBlend);
            }
            DemoMaterials.SetEmission(_groundMat, Color.Lerp(new Color(0.02f, 0.06f, 0.03f), new Color(0.0f, 0.01f, 0.02f), _nightBlend));
            var pulse = clock != null ? clock.BeatPulse : 0f;
            var downbeat = clock != null && clock.Beat == 0 ? 1.6f : 1f;
            var lampBase = Mathf.Lerp(0.35f, 0.8f, _nightBlend);
            var c = _battle != null ? DemoUI.Bad : DemoUI.Amber;
            foreach (var (light, mat) in _lamps)
            {
                var k = pulse * pulse * downbeat;
                light.intensity = lampBase * 2f + k * 4f;
                light.color = c;
                DemoMaterials.SetEmission(mat, c * (lampBase * 0.8f + k * 1.3f));
            }
            for (var i = 0; i < _fireflies.Count; i++)
            {
                var f = _fireflies[i];
                f.gameObject.SetActive(_nightBlend > 0.5f);
                if (!f.gameObject.activeSelf) continue;
                f.position += new Vector3(Mathf.Sin(Time.time * 0.7f + i), Mathf.Sin(Time.time * 1.3f + i * 2f) * 0.5f, Mathf.Cos(Time.time * 0.6f + i)) * (dt * 0.6f);
            }
        }

        private void LateUpdate()
        {
            _labels?.Update(viewCamera);
            if (music == null) return;
            _state.text = music.CurrentStateName ?? "-";
            _state.style.color = _battle != null ? DemoUI.Bad : Color.white;
            _overlays.text = (music.IsStateActive("Night") ? "overlay: Night  ·  " : "") + "song: " + (music.CurrentCueName ?? "-");
            for (var i = 0; i < Layers.Length; i++)
            {
                var v = music.GetLayerVolume(Layers[i]);
                DemoUI.SetMeter(_layerFills[i], v, DemoUI.Gradient(i / 4f));
                _layerValues[i].text = Mathf.RoundToInt(v * 100) + "%";
            }
            DemoUI.SetMeter(_dangerFill, music.GetParameter("danger"), DemoUI.Bad);
            DemoUI.SetMeter(_speedFill, music.GetParameter("speed") / 10f, DemoUI.Cyan);
            if (clock != null)
            {
                _pos.text = "bar " + (clock.Bar + 1) + " · beat " + (clock.Beat + 1);
                for (var i = 0; i < 4; i++)
                    _dots[i].style.backgroundColor = i == clock.Beat ? Color.Lerp(new Color(0.16f, 0.12f, 0.3f), i == 0 ? DemoUI.Amber : DemoUI.VioletLight, 0.3f + 0.7f * clock.BeatPulse) : new Color(0.16f, 0.12f, 0.3f);
            }
            _battleLabel.text = _battle != null ? "BATTLE! Attack with F or click (hits left: " + _battle.Hp + "), or run away." : "";
        }

        /// <inheritdoc />
        public override void Step(int step)
        {
            switch (step)
            {
                case 0: player.AutoMove = new Vector2(0.7f, 0.7f); break;
                case 3: player.AutoMove = new Vector2(1f, 0.2f); break;
                case 6: StartBattleNearby(); player.AutoMove = Vector2.zero; break;
                case 9: Attack(); break;
            }
        }

        /// <inheritdoc />
        public override string[] Variants => new[] { "Night" };

        /// <inheritdoc />
        public override void ShowVariant(int index)
        {
            EndBattle(false);
            if (!_night) ToggleNight();
            _nightBlend = 1f;
        }
    }
}
