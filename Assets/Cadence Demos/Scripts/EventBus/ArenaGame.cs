// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Events;
using UnityEngine;

namespace Cadence.Demos
{
    /// <summary>
    /// An auto-playing mini game that knows nothing about audio: a ball chases coins, bumps enemies, jumps,
    /// and doors open on their own. Everything it does is raised as a Zero-Alloc Event. Doors and the power-up
    /// orb ask for their sounds directly with <see cref="PlaySoundRequest"/>/<see cref="StopSoundRequest"/>.
    /// Music events from the bus (beats, bars, markers) drive the floor lights, gems and the arena colour.
    /// </summary>
    public sealed class ArenaGame : MonoBehaviour
    {
        private const float HalfX = 11f, HalfZ = 7f;
        private const int PowerUpSoundId = 4242;

        [SerializeField] private SoundEvent doorOpenSound;
        [SerializeField] private SoundEvent doorCloseSound;
        [SerializeField] private SoundEvent powerUpLoop;
        [SerializeField] private SoundEvent powerUpCollect;
        [SerializeField] private string musicPlayerId = "Arena Music";

        private sealed class Coin { public Transform T; public bool Active; public float Respawn; public bool Gem; public Material Mat; }
        private sealed class Enemy { public Transform T; public string Name; public int Hp = 100; public Vector3 Target; public float Cooldown; public float Respawn; public float Flash; public Material Mat; }
        private sealed class Door { public Transform T; public string Name; public float Timer; public bool Open; public float Lift; }

        private Transform _ball;
        private Material _ballMat;
        private Vector3 _vel;
        private float _hop, _hopHeight, _hopTime, _nextJump = 2f;
        private readonly List<Coin> _coins = new List<Coin>();
        private readonly List<Enemy> _enemies = new List<Enemy>();
        private readonly List<Door> _doors = new List<Door>();
        private Transform[] _tiles;
        private Material[] _tileMats;
        private float[] _tileGlow;
        private readonly List<Material> _edgeMats = new List<Material>();
        private Color _accent = DemoUI.Violet, _accentTarget = DemoUI.Violet;
        private int _combo;
        private float _lastCoin = -10f;
        private Transform _orb;
        private float _orbTimer = 6f, _boost;
        private float _squash;
        private readonly List<IDisposable> _subs = new List<IDisposable>();

        /// <summary>Paused?</summary>
        public bool Paused { get; set; }
        /// <summary>Total score.</summary>
        public int Score { get; private set; }
        /// <summary>Last marker heard from the music.</summary>
        public string Section { get; private set; } = "-";
        /// <summary>Current bar / beat from the music (zero-based).</summary>
        public int Bar { get; private set; }
        /// <summary>Current beat from the music (zero-based).</summary>
        public int Beat { get; private set; }
        /// <summary>Time of the last beat (for pulse displays).</summary>
        public float LastBeatTime { get; private set; } = -10f;
        /// <summary>The ball (for the camera).</summary>
        public Transform Ball => _ball;

        private void Start()
        {
            BuildWorld();
            _subs.Add(EventBus.SubscribeTo<MidiBeat>(OnBeat));
            _subs.Add(EventBus.SubscribeTo<MidiBarStarted>(OnBar));
            _subs.Add(EventBus.SubscribeTo<MidiMarkerReached>(OnMarker));
        }

        private void OnDestroy()
        {
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
        }

        // ---- world --------------------------------------------------------------------------------

        private void BuildWorld()
        {
            var cols = 11;
            var rows = 7;
            _tiles = new Transform[cols * rows];
            _tileMats = new Material[_tiles.Length];
            _tileGlow = new float[_tiles.Length];
            for (var z = 0; z < rows; z++)
                for (var x = 0; x < cols; x++)
                {
                    var i = z * cols + x;
                    _tileMats[i] = DemoMaterials.Create(new Color(0.07f, 0.05f, 0.14f), Color.black, 0.85f);
                    var t = DemoMaterials.Primitive(PrimitiveType.Cube, transform, new Vector3(-HalfX + 1f + x * 2f, -0.1f, -HalfZ + 1f + z * 2f), new Vector3(1.92f, 0.2f, 1.92f), _tileMats[i], false);
                    t.name = "Tile";
                    _tiles[i] = t.transform;
                }
            for (var i = 0; i < 4; i++)
            {
                var m = DemoMaterials.Create(DemoUI.Violet * 0.3f, DemoUI.Violet * 2f, 0.6f);
                _edgeMats.Add(m);
                var horizontal = i < 2;
                var pos = horizontal ? new Vector3(0f, 0.3f, i == 0 ? HalfZ + 0.2f : -HalfZ - 0.2f) : new Vector3(i == 2 ? HalfX + 0.2f : -HalfX - 0.2f, 0.3f, 0f);
                var scale = horizontal ? new Vector3(HalfX * 2f + 0.8f, 0.6f, 0.4f) : new Vector3(0.4f, 0.6f, HalfZ * 2f + 0.8f);
                DemoMaterials.Primitive(PrimitiveType.Cube, transform, pos, scale, m, false).name = "Edge";
            }

            _ballMat = DemoMaterials.Create(DemoUI.Amber * 0.4f, DemoUI.Amber * 1f, 0.9f);
            _ball = DemoMaterials.Primitive(PrimitiveType.Sphere, transform, new Vector3(0f, 0.5f, 0f), Vector3.one, _ballMat, false).transform;
            _ball.name = "Ball";
            var light = new GameObject("Ball Light").AddComponent<Light>();
            light.type = LightType.Point;
            light.color = DemoUI.Amber;
            light.range = 6f;
            light.intensity = 2.5f;
            light.transform.SetParent(_ball, false);
            _vel = new Vector3(5f, 0f, 3f);

            for (var i = 0; i < 6; i++)
            {
                var mat = DemoMaterials.Create(new Color(0.6f, 0.45f, 0.1f), DemoUI.Amber * 0.9f, 0.9f, 0.8f);
                var t = DemoMaterials.Primitive(PrimitiveType.Cylinder, transform, RandomPoint(), new Vector3(0.6f, 0.06f, 0.6f), mat, false).transform;
                t.name = "Coin";
                t.rotation = Quaternion.Euler(90f, 0f, 0f);
                _coins.Add(new Coin { T = t, Active = true, Mat = mat });
            }
            string[] names = { "Grumble", "Snapjaw", "Wobbler" };
            for (var i = 0; i < 3; i++)
            {
                var mat = DemoMaterials.Create(new Color(0.5f, 0.08f, 0.15f), DemoUI.Bad * 1.4f, 0.6f);
                var t = DemoMaterials.Primitive(PrimitiveType.Cube, transform, RandomPoint(), new Vector3(1.1f, 1.1f, 1.1f), mat, false).transform;
                t.name = names[i];
                _enemies.Add(new Enemy { T = t, Name = names[i], Target = RandomPoint(), Mat = mat });
            }
            for (var i = 0; i < 2; i++)
            {
                var mat = DemoMaterials.Create(new Color(0.1f, 0.3f, 0.4f), DemoUI.Cyan * 0.8f, 0.7f);
                var x = i == 0 ? -HalfX - 0.2f : HalfX + 0.2f;
                var t = DemoMaterials.Primitive(PrimitiveType.Cube, transform, new Vector3(x, 1f, 0f), new Vector3(0.5f, 2f, 3f), mat, false).transform;
                t.name = i == 0 ? "West Gate" : "East Gate";
                _doors.Add(new Door { T = t, Name = t.name, Timer = 3f + i * 3.5f });
            }
        }

        private static Vector3 RandomPoint() =>
            new Vector3(UnityEngine.Random.Range(-HalfX + 1.5f, HalfX - 1.5f), 0.5f, UnityEngine.Random.Range(-HalfZ + 1.5f, HalfZ - 1.5f));

        // ---- simulation ---------------------------------------------------------------------------

        private void Update()
        {
            var dt = Paused ? 0f : Time.deltaTime;
            UpdateBall(dt);
            UpdateCoins(dt);
            UpdateEnemies(dt);
            UpdateDoors(dt);
            UpdateOrb(dt);
            UpdateVisuals(Time.deltaTime);
        }

        private void UpdateBall(float dt)
        {
            if (dt <= 0f) return;
            // Steer toward the nearest coin (or orb), with a little wander.
            Vector3? target = null;
            var best = float.MaxValue;
            foreach (var c in _coins)
            {
                if (!c.Active) continue;
                var d = (c.T.position - _ball.position).sqrMagnitude * (c.Gem ? 0.4f : 1f);
                if (d < best) { best = d; target = c.T.position; }
            }
            if (_orb != null) target = _orb.position;
            var speed = _boost > 0f ? 9.5f : 6.5f;
            if (target.HasValue)
            {
                var want = target.Value - _ball.position;
                want.y = 0f;
                _vel = Vector3.Lerp(_vel, want.normalized * speed, 1f - Mathf.Exp(-dt * 2.2f));
            }
            _vel = _vel.normalized * speed;
            var p = _ball.position + _vel * dt;
            if (p.x > HalfX - 0.5f || p.x < -HalfX + 0.5f) { _vel.x = -_vel.x; p.x = Mathf.Clamp(p.x, -HalfX + 0.5f, HalfX - 0.5f); _squash = 1f; }
            if (p.z > HalfZ - 0.5f || p.z < -HalfZ + 0.5f) { _vel.z = -_vel.z; p.z = Mathf.Clamp(p.z, -HalfZ + 0.5f, HalfZ - 0.5f); _squash = 1f; }

            _nextJump -= dt;
            if (_nextJump <= 0f && _hop <= 0f) Jump(UnityEngine.Random.Range(0.6f, 2.6f));
            if (_hop > 0f)
            {
                _hopTime += dt;
                var dur = Mathf.Sqrt(_hopHeight) * 0.75f;
                var t = _hopTime / dur;
                if (t >= 1f) { _hop = 0f; p.y = 0.5f; _squash = 1f; }
                else p.y = 0.5f + 4f * _hopHeight * t * (1f - t);
            }
            _ball.position = p;
            if (_boost > 0f) _boost -= dt;
        }

        /// <summary>Makes the ball jump (raises <see cref="PlayerJumped"/>).</summary>
        public void Jump(float height)
        {
            if (_hop > 0f) return;
            _hop = 1f;
            _hopHeight = height;
            _hopTime = 0f;
            _nextJump = UnityEngine.Random.Range(2.5f, 5f);
            EventBus.Raise(new PlayerJumped { Position = _ball.position, Height = height });
        }

        private void UpdateCoins(float dt)
        {
            foreach (var c in _coins)
            {
                c.T.Rotate(0f, 0f, 0f);
                c.T.rotation = Quaternion.Euler(90f, 0f, Time.time * 160f) * Quaternion.identity;
                if (!c.Active)
                {
                    c.Respawn -= dt;
                    if (c.Respawn <= 0f)
                    {
                        c.Active = true;
                        c.T.position = RandomPoint();
                        c.T.gameObject.SetActive(true);
                    }
                    continue;
                }
                var d = c.T.position - _ball.position;
                d.y *= 0.5f;
                if (d.magnitude < 1f && dt > 0f)
                {
                    c.Active = false;
                    c.Respawn = 1.5f;
                    c.T.gameObject.SetActive(false);
                    _combo = Time.time - _lastCoin < 1.6f ? _combo + 1 : 0;
                    _lastCoin = Time.time;
                    var value = c.Gem ? 50 : 10;
                    Score += value;
                    EventBus.Raise(new CoinCollected { Where = c.T.position, Value = value, Combo = _combo });
                    SetGem(c, false);
                }
            }
        }

        private void SetGem(Coin c, bool gem)
        {
            c.Gem = gem;
            DemoMaterials.SetEmission(c.Mat, gem ? DemoUI.Cyan * 1.6f : DemoUI.Amber * 0.9f);
            c.T.localScale = gem ? new Vector3(0.8f, 0.08f, 0.8f) : new Vector3(0.6f, 0.06f, 0.6f);
        }

        private void UpdateEnemies(float dt)
        {
            foreach (var e in _enemies)
            {
                e.Flash = Mathf.Max(0f, e.Flash - Time.deltaTime * 3f);
                if (e.Hp <= 0)
                {
                    e.Respawn -= dt;
                    e.T.localScale = Vector3.one * Mathf.Max(0.01f, 1.1f * Mathf.Clamp01(1f - e.Respawn));
                    if (e.Respawn <= 0f)
                    {
                        e.Hp = 100;
                        e.T.position = RandomPoint();
                        e.T.localScale = Vector3.one * 1.1f;
                    }
                    continue;
                }
                if (dt <= 0f) continue;
                var to = e.Target - e.T.position;
                to.y = 0f;
                if (to.magnitude < 0.5f) e.Target = RandomPoint();
                e.T.position += to.normalized * (1.6f * dt);
                e.T.rotation = Quaternion.Euler(0f, Time.time * 40f, 0f);
                e.Cooldown -= dt;
                var d = e.T.position - _ball.position;
                d.y = 0f;
                if (d.magnitude < 1.15f && e.Cooldown <= 0f && _ball.position.y < 1.3f)
                {
                    e.Cooldown = 0.8f;
                    var crit = UnityEngine.Random.value < 0.35f;
                    var dmg = crit ? UnityEngine.Random.Range(50, 99) : UnityEngine.Random.Range(10, 49);
                    Hit(e, dmg);
                    _vel = -d.normalized * _vel.magnitude;
                    _squash = 1f;
                }
            }
        }

        private void Hit(Enemy e, int damage)
        {
            e.Hp -= damage;
            e.Flash = 1f;
            var defeated = e.Hp <= 0;
            if (defeated) e.Respawn = 2.5f;
            EventBus.Raise(new EnemyHit { Position = e.T.position, Damage = damage, Enemy = e.Name, Defeated = defeated });
        }

        /// <summary>Forces a heavy hit on the nearest living enemy (for the "H" key).</summary>
        public void ForceHeavyHit()
        {
            Enemy best = null;
            var bd = float.MaxValue;
            foreach (var e in _enemies)
            {
                if (e.Hp <= 0) continue;
                var d = (e.T.position - _ball.position).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            if (best != null) Hit(best, UnityEngine.Random.Range(60, 99));
        }

        private void UpdateDoors(float dt)
        {
            foreach (var d in _doors)
            {
                d.Timer -= dt;
                if (d.Timer <= 0f) ToggleDoor(d);
                var target = d.Open ? 1f : 0f;
                d.Lift = Mathf.MoveTowards(d.Lift, target, Time.deltaTime * 2.5f);
                var p = d.T.localPosition;
                p.y = 1f + d.Lift * 2.1f;
                d.T.localPosition = p;
            }
        }

        private void ToggleDoor(Door d)
        {
            d.Open = !d.Open;
            d.Timer = d.Open ? 2.2f : UnityEngine.Random.Range(4f, 8f);
            EventBus.Raise(new DoorOpened { Position = d.T.position, Door = d.Name, Open = d.Open });
            // Binding #3: the door asks for its own sound with a request event.
            var snd = d.Open ? doorOpenSound : doorCloseSound;
            if (snd != null) EventBus.Raise(PlaySoundRequest.At(snd, d.T.position));
        }

        /// <summary>Opens every closed door now.</summary>
        public void OpenDoors()
        {
            foreach (var d in _doors) if (!d.Open) ToggleDoor(d);
        }

        private void UpdateOrb(float dt)
        {
            if (_orb == null)
            {
                _orbTimer -= dt;
                if (_orbTimer <= 0f) SpawnOrb();
                return;
            }
            _orb.Rotate(80f * Time.deltaTime, 120f * Time.deltaTime, 0f);
            var d = _orb.position - _ball.position;
            if (d.magnitude < 1.1f && dt > 0f)
            {
                EventBus.Raise(new PowerUpCollected { Position = _orb.position, Duration = 3f });
                EventBus.Raise(StopSoundRequest.ById(PowerUpSoundId, 0.2f));
                if (powerUpCollect != null) EventBus.Raise(PlaySoundRequest.At(powerUpCollect, _orb.position));
                Destroy(_orb.gameObject);
                _orb = null;
                _orbTimer = UnityEngine.Random.Range(8f, 12f);
                _boost = 3f;
            }
        }

        /// <summary>Spawns the power-up orb with a looping sound attached via a request with an id.</summary>
        public void SpawnOrb()
        {
            if (_orb != null) return;
            var mat = DemoMaterials.Neon(new Color(1f, 0.35f, 0.9f), 1.5f);
            _orb = DemoMaterials.Primitive(PrimitiveType.Cube, transform, RandomPoint() + Vector3.up * 0.3f, Vector3.one * 0.6f, mat, false).transform;
            _orb.name = "Power-up";
            if (powerUpLoop != null) EventBus.Raise(PlaySoundRequest.Following(powerUpLoop, _orb).WithId(PowerUpSoundId));
        }

        // ---- music → game ---------------------------------------------------------------------------

        private void OnBeat(ref MidiBeat e)
        {
            if (e.PlayerId != musicPlayerId) return;
            Bar = e.Bar;
            Beat = e.Beat;
            LastBeatTime = Time.time;
            var cols = 11;
            var strong = e.Beat == 0;
            // Ripple: light a column (beats walk across the floor), whole floor flash on the downbeat.
            var col = (e.Bar * 4 + e.Beat) % cols;
            for (var i = 0; i < _tiles.Length; i++)
            {
                var x = i % cols;
                var dist = Mathf.Abs(x - col);
                var g = dist == 0 ? 1f : dist == 1 ? 0.45f : 0f;
                if (strong) g = Mathf.Max(g, 0.35f);
                _tileGlow[i] = Mathf.Max(_tileGlow[i], g);
            }
            _squash = Mathf.Max(_squash, strong ? 0.8f : 0.4f);
        }

        private void OnBar(ref MidiBarStarted e)
        {
            if (e.PlayerId != musicPlayerId) return;
            // Every bar one coin turns into a gem worth 50: the music feeds the gameplay.
            var candidates = _coins.FindAll(c => c.Active && !c.Gem);
            foreach (var c in _coins) if (c.Gem) SetGem(c, false);
            if (candidates.Count > 0) SetGem(candidates[UnityEngine.Random.Range(0, candidates.Count)], true);
        }

        private void OnMarker(ref MidiMarkerReached e)
        {
            if (e.PlayerId != musicPlayerId) return;
            if (e.Name.StartsWith("loop")) return;
            Section = e.Name;
            switch (e.Name)
            {
                case "A": _accentTarget = DemoUI.Amber; break;
                case "B": _accentTarget = DemoUI.Cyan; break;
                default: _accentTarget = DemoUI.Violet; break;
            }
        }

        private void UpdateVisuals(float dt)
        {
            _accent = Color.Lerp(_accent, _accentTarget, 1f - Mathf.Exp(-dt * 3f));
            for (var i = 0; i < _tiles.Length; i++)
            {
                _tileGlow[i] = Mathf.Max(0f, _tileGlow[i] - dt * 2.2f);
                DemoMaterials.SetEmission(_tileMats[i], _accent * (_tileGlow[i] * 1.6f));
            }
            var pulse = Mathf.Clamp01(1f - (Time.time - LastBeatTime) * 4f);
            foreach (var m in _edgeMats) DemoMaterials.SetEmission(m, _accent * (0.55f + pulse * 0.9f));
            _squash = Mathf.Max(0f, _squash - dt * 5f);
            var s = _squash * 0.25f;
            _ball.localScale = new Vector3(1f + s, 1f - s, 1f + s);
            DemoMaterials.SetEmission(_ballMat, (_boost > 0f ? Color.Lerp(DemoUI.Amber, Color.white, 0.5f) : DemoUI.Amber) * (0.9f + pulse * 0.8f));
            foreach (var e in _enemies) DemoMaterials.SetEmission(e.Mat, Color.Lerp(DemoUI.Bad * 0.8f, Color.white * 3f, e.Flash));
        }
    }
}
