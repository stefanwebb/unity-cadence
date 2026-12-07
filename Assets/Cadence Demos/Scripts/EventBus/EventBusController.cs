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
    /// The Event Bus Integration demo UI: a live log of every gameplay and music event with the sound it
    /// triggered (and how it was bound), counters for the three binding styles, the event bus's own debug
    /// table and the music position that drives the arena.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class EventBusController : DemoAutoPilot
    {
        [SerializeField] private DemoShell shell;
        [SerializeField] private ArenaGame game;
        [SerializeField] private MidiPlayer music;
        [SerializeField] private Camera viewCamera;

        [Header("Sounds (to label the log)")]
        [SerializeField] private SoundEvent coinSound;
        [SerializeField] private SoundEvent jumpSound;
        [SerializeField] private SoundEvent lightHit;
        [SerializeField] private SoundEvent heavyHit;
        [SerializeField] private SoundEvent defeatSound;
        [SerializeField] private SoundEvent doorOpen;
        [SerializeField] private SoundEvent doorClose;
        [SerializeField] private SoundEvent powerUpLoop;
        [SerializeField] private SoundEvent powerUpCollect;
        [SerializeField] private SoundEvent sectionWhoosh;

        private enum Binding { Typed, Trigger, Request, Map }

        private static readonly string[] BindingNames = { "TYPED", "TRIGGER", "REQUEST", "MAP" };
        private static readonly Color[] BindingColors = { DemoUI.Amber, DemoUI.Good, DemoUI.Cyan, new Color(1f, 0.43f, 0.71f) };

        private sealed class Entry
        {
            public VisualElement Row;
            public int Frame;
            public VisualElement Sounds;
        }

        private readonly List<IDisposable> _subs = new List<IDisposable>();
        private readonly Dictionary<SoundEvent, Binding> _binding = new Dictionary<SoundEvent, Binding>();
        private readonly int[] _counts = new int[4];
        private readonly Label[] _countLabels = new Label[4];
        private ScrollView _log;
        private Entry _last;
        private readonly List<(SoundEvent evt, int frame)> _pendingSounds = new List<(SoundEvent, int)>();
        private Label _score, _musicPos, _section;
        private readonly VisualElement[] _beatDots = new VisualElement[4];
        private VisualElement _busTable;
        private float _busRefresh;
        private readonly List<EventBus.EventTypeInfo> _busInfo = new List<EventBus.EventTypeInfo>();
        private readonly Dictionary<Type, int> _busBaseline = new Dictionary<Type, int>();

        private void OnEnable()
        {
            // EventBus raise counts are per session (they carry over from earlier scenes); remember them so the
            // table shows this scene's raises only.
            _busBaseline.Clear();
            EventBus.GetDebugInfo(_busInfo);
            foreach (var info in _busInfo) _busBaseline[info.EventType] = info.RaiseCount;
            // Subscribe before the sound bindings (execution order -500) so each log line appears before its sound.
            _subs.Add(EventBus.SubscribeTo<CoinCollected>((ref CoinCollected e) => Log("CoinCollected", "Value=" + e.Value + "  Combo=" + e.Combo, DemoUI.Amber)));
            _subs.Add(EventBus.SubscribeTo<EnemyHit>((ref EnemyHit e) => Log("EnemyHit", e.Enemy + "  Damage=" + e.Damage + (e.Defeated ? "  DEFEATED" : ""), e.Damage >= 50 ? DemoUI.Bad : new Color(1f, 0.6f, 0.65f))));
            _subs.Add(EventBus.SubscribeTo<DoorOpened>((ref DoorOpened e) => Log("DoorOpened", e.Door + (e.Open ? "  open" : "  closed"), DemoUI.Cyan)));
            _subs.Add(EventBus.SubscribeTo<PlayerJumped>((ref PlayerJumped e) => Log("PlayerJumped", "Height=" + e.Height.ToString("0.0") + " m", DemoUI.VioletLight)));
            _subs.Add(EventBus.SubscribeTo<PowerUpCollected>((ref PowerUpCollected e) => Log("PowerUpCollected", "Boost " + e.Duration.ToString("0") + " s", new Color(1f, 0.43f, 0.9f))));
            _subs.Add(EventBus.SubscribeTo<PlaySoundRequest>((ref PlaySoundRequest e) => Log("PlaySoundRequest", (e.Sound != null ? e.Sound.name : "-") + (e.Id != 0 ? "  Id=" + e.Id : ""), DemoUI.Cyan)));
            _subs.Add(EventBus.SubscribeTo<StopSoundRequest>((ref StopSoundRequest e) => Log("StopSoundRequest", "Id=" + e.Id + "  fade " + e.FadeOut.ToString("0.0") + " s", DemoUI.Cyan)));
            _subs.Add(EventBus.SubscribeTo<MidiMarkerReached>((ref MidiMarkerReached e) => Log("MidiMarkerReached", "\"" + e.Name + "\"  bar " + (e.Bar + 1), DemoUI.Good)));
            _subs.Add(EventBus.SubscribeTo<MidiBarStarted>((ref MidiBarStarted e) => { if (e.Bar % 4 == 0) Log("MidiBarStarted", "bar " + (e.Bar + 1) + " (every 4th shown)", DemoUI.Muted); }));
            SoundManager.SoundStarted += OnSoundStarted;
        }

        private void OnDisable()
        {
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
            SoundManager.SoundStarted -= OnSoundStarted;
        }

        private void Start()
        {
            shell.EnsureBuilt();
            Map(coinSound, Binding.Typed);
            Map(jumpSound, Binding.Typed);
            Map(lightHit, Binding.Trigger);
            Map(heavyHit, Binding.Trigger);
            Map(defeatSound, Binding.Trigger);
            Map(doorOpen, Binding.Request);
            Map(doorClose, Binding.Request);
            Map(powerUpLoop, Binding.Request);
            Map(powerUpCollect, Binding.Request);
            Map(sectionWhoosh, Binding.Map);
            BuildUi();
        }

        private void Map(SoundEvent e, Binding b)
        {
            if (e != null) _binding[e] = b;
        }

        private void BuildUi()
        {
            shell.Left.AddToClassList("sd-column--wide");
            var logPanel = DemoUI.Panel("live event log", "Every event raised on the bus, newest first, with the sound it triggered and how that sound was bound.");
            logPanel.style.flexGrow = 1;
            _log = DemoUI.Scroll();
            logPanel.Add(_log);
            shell.Left.Add(logPanel);

            var ways = DemoUI.Panel("three ways to bind sounds");
            AddWay(ways, Binding.Typed, "Typed component", "CoinSound : SoundOnEvent<CoinCollected> climbs a pentatonic scale with the combo; JumpSound scales volume by height.");
            AddWay(ways, Binding.Trigger, "Designer trigger", "A SoundEventTrigger with field filters: EnemyHit Damage < 50 = light hit, Damage >= 50 = heavy hit, Defeated == true = burst.");
            AddWay(ways, Binding.Request, "Sound requests", "Doors raise PlaySoundRequest.At(...); the power-up orb plays a loop with .WithId(4242) and stops it with StopSoundRequest.ById.");
            AddWay(ways, Binding.Map, "Event Sound Map", "A shared asset: MidiMarkerReached (from the music) plays a whoosh at each new section.");
            shell.Right.Add(ways);

            var musicPanel = DemoUI.Panel("music → gameplay", "A MidiPlayerEventBridge puts the song's beats, bars and markers on the bus. Beats light the floor, bars turn a coin into a gem, markers recolour the arena.");
            var row = DemoUI.Row();
            _musicPos = DemoUI.Text("bar 1 · beat 1", "sd-big");
            row.Add(_musicPos);
            row.Add(DemoUI.Spacer());
            for (var i = 0; i < 4; i++)
            {
                _beatDots[i] = DemoUI.Box("sd-led");
                _beatDots[i].style.width = _beatDots[i].style.height = 16;
                _beatDots[i].style.borderTopLeftRadius = _beatDots[i].style.borderTopRightRadius = _beatDots[i].style.borderBottomLeftRadius = _beatDots[i].style.borderBottomRightRadius = 8;
                _beatDots[i].style.marginLeft = 6;
                row.Add(_beatDots[i]);
            }
            musicPanel.Add(row);
            _section = DemoUI.Text("section: -", "sd-small", "sd-amber");
            musicPanel.Add(_section);
            _score = DemoUI.Text("score 0", "sd-small", "sd-muted");
            musicPanel.Add(_score);
            shell.Right.Add(musicPanel);

            var busPanel = DemoUI.Panel("event bus debugger", "EventBus.GetDebugInfo(): every event type, how often it was raised since this scene loaded and how many listeners it has.");
            _busTable = DemoUI.Box();
            busPanel.Add(_busTable);
            shell.Right.Add(busPanel);

            var f = shell.Footer;
            f.Add(DemoUI.Key("Space", "Jump"));
            f.Add(DemoUI.Key("H", "Heavy hit"));
            f.Add(DemoUI.Key("D", "Open doors"));
            f.Add(DemoUI.Key("O", "Spawn power-up"));
            f.Add(DemoUI.Key("P", "Pause game"));
            f.Add(DemoUI.Key("C", "Clear log"));
        }

        private void AddWay(VisualElement parent, Binding b, string title, string text)
        {
            var row = DemoUI.Row();
            row.style.marginTop = 4;
            var badge = DemoUI.Text(BindingNames[(int)b], "ev-badge");
            badge.style.backgroundColor = BindingColors[(int)b];
            badge.style.marginLeft = 0;
            badge.style.marginRight = 6;
            row.Add(badge);
            row.Add(DemoUI.Text(title, "sd-small", "sd-value"));
            row.Add(DemoUI.Spacer());
            _countLabels[(int)b] = DemoUI.Text("0", "sd-small", "sd-amber");
            row.Add(_countLabels[(int)b]);
            parent.Add(row);
            var t = DemoUI.Text(text, "sd-tiny", "sd-muted", "sd-text");
            t.style.marginBottom = 3;
            parent.Add(t);
        }

        private void Log(string name, string data, Color color)
        {
            if (_log == null) return;
            var row = DemoUI.Box("ev-line");
            var top = DemoUI.Row();
            top.Add(DemoUI.Text(Time.timeSinceLevelLoad.ToString("0.00") + "s", "ev-time")); // scene time, so it matches the song position
            var n = DemoUI.Text(name, "ev-name");
            n.style.color = color;
            top.Add(n);
            top.Add(DemoUI.Text(data, "ev-data"));
            row.Add(top);
            var sounds = DemoUI.Row();
            sounds.style.marginLeft = 54;
            row.Add(sounds);
            row.style.flexDirection = FlexDirection.Column;
            row.style.alignItems = Align.Stretch;
            _log.contentContainer.Insert(0, row);
            while (_log.contentContainer.childCount > 60) _log.contentContainer.RemoveAt(_log.contentContainer.childCount - 1);
            _last = new Entry { Row = row, Frame = Time.frameCount, Sounds = sounds };
            for (var i = _pendingSounds.Count - 1; i >= 0; i--)
                if (_pendingSounds[i].frame == Time.frameCount)
                {
                    AddSound(_last, _pendingSounds[i].evt);
                    _pendingSounds.RemoveAt(i);
                }
        }

        private void OnSoundStarted(SoundHandle h, SoundEvent evt, Vector3 pos)
        {
            if (evt == null || !_binding.ContainsKey(evt)) return;
            if (_last != null && _last.Frame == Time.frameCount) AddSound(_last, evt);
            else _pendingSounds.Add((evt, Time.frameCount));
        }

        private void AddSound(Entry entry, SoundEvent evt)
        {
            var b = _binding[evt];
            _counts[(int)b]++;
            entry.Sounds.Add(DemoUI.Text("→", "ev-arrow"));
            entry.Sounds.Add(DemoUI.Text(evt.name, "ev-sound"));
            var badge = DemoUI.Text(BindingNames[(int)b], "ev-badge");
            badge.style.backgroundColor = BindingColors[(int)b];
            entry.Sounds.Add(badge);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.spaceKey.wasPressedThisFrame) game.Jump(2.4f);
                if (kb.hKey.wasPressedThisFrame) game.ForceHeavyHit();
                if (kb.dKey.wasPressedThisFrame) game.OpenDoors();
                if (kb.oKey.wasPressedThisFrame) game.SpawnOrb();
                if (kb.pKey.wasPressedThisFrame)
                {
                    game.Paused = !game.Paused;
                    shell.Toast(game.Paused ? "Game paused (events stop, music keeps going)" : "Game resumed");
                }
                if (kb.cKey.wasPressedThisFrame) _log.contentContainer.Clear();
            }
            _pendingSounds.RemoveAll(p => p.frame < Time.frameCount - 1);

            for (var i = 0; i < 4; i++) if (_countLabels[i] != null) _countLabels[i].text = _counts[i] + " sounds";
            if (game != null && _musicPos != null)
            {
                _musicPos.text = "bar " + (game.Bar + 1) + " · beat " + (game.Beat + 1);
                _section.text = "section: " + game.Section;
                _score.text = "score " + game.Score;
                var pulse = Mathf.Clamp01(1f - (Time.time - game.LastBeatTime) * 3f);
                for (var i = 0; i < 4; i++)
                    _beatDots[i].style.backgroundColor = i == game.Beat ? Color.Lerp(new Color(0.16f, 0.12f, 0.3f), i == 0 ? DemoUI.Amber : DemoUI.VioletLight, 0.35f + 0.65f * pulse) : new Color(0.16f, 0.12f, 0.3f);
            }

            _busRefresh -= Time.unscaledDeltaTime;
            if (_busRefresh <= 0f && _busTable != null)
            {
                _busRefresh = 0.5f;
                RefreshBusTable();
            }
        }

        /// <summary>Raises of this event type since the scene loaded.</summary>
        private int Raised(EventBus.EventTypeInfo info) =>
            info.RaiseCount - (_busBaseline.TryGetValue(info.EventType, out var b) && b <= info.RaiseCount ? b : 0);

        private void RefreshBusTable()
        {
            _busInfo.Clear();
            EventBus.GetDebugInfo(_busInfo);
            _busInfo.Sort((a, b) => Raised(b).CompareTo(Raised(a)));
            _busTable.Clear();
            var header = DemoUI.Row();
            header.Add(DemoUI.Text("Event", "sd-tiny", "sd-muted", "sd-grow"));
            var hr = DemoUI.Text("raised", "sd-tiny", "sd-muted");
            hr.style.width = 56;
            header.Add(hr);
            var hl = DemoUI.Text("listeners", "sd-tiny", "sd-muted");
            hl.style.width = 56;
            header.Add(hl);
            _busTable.Add(header);
            var shown = 0;
            foreach (var info in _busInfo)
            {
                if (Raised(info) == 0 && (info.Handlers == null || info.Handlers.Length == 0)) continue;
                if (++shown > 12) break;
                var row = DemoUI.Row();
                row.Add(DemoUI.Text(info.EventType.Name, "sd-tiny", "sd-grow"));
                var r = DemoUI.Text(Raised(info).ToString(), "sd-tiny", "sd-amber");
                r.style.width = 56;
                row.Add(r);
                var l = DemoUI.Text((info.Handlers != null ? info.Handlers.Length : 0).ToString(), "sd-tiny", "sd-violet");
                l.style.width = 56;
                row.Add(l);
                _busTable.Add(row);
            }
        }

        private void LateUpdate()
        {
            if (viewCamera == null || game == null || game.Ball == null) return;
            // Gentle camera drift toward the ball.
            var target = new Vector3(-1.2f + game.Ball.position.x * 0.06f, 21f, -12.5f + game.Ball.position.z * 0.05f);
            viewCamera.transform.position = Vector3.Lerp(viewCamera.transform.position, target, 1f - Mathf.Exp(-Time.deltaTime * 1.5f));
            viewCamera.transform.rotation = Quaternion.Euler(57f, 0f, 0f);
        }

        /// <inheritdoc />
        public override void Step(int step)
        {
            if (step == 2) game.SpawnOrb();
            if (step == 4) game.OpenDoors();
            if (step == 6) game.ForceHeavyHit();
            if (step == 8) game.Jump(2.2f);
        }
    }
}
