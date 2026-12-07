// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using UnityEngine;
using UnityEngine.Events;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Plays an <see cref="InteractiveSong"/> on the <see cref="MidiPlayer"/> next to it, iMUSE-style: cues change
    /// at decision points (optionally through composed bridges), hooks armed by the game fire sample-accurately at
    /// hooked markers, parts can be enabled, faded, transposed and re-orchestrated, and named commands run when a
    /// marker plays.
    /// <para>Leave the MidiPlayer's own song empty and its Play On Awake off; this component drives it.
    /// All methods are for the main thread.</para>
    /// <example>
    /// <code>
    /// var music = GetComponent&lt;InteractiveMusicPlayer&gt;();
    /// music.Play("Harbour");
    /// music.RequestCue("Market");            // at the next decision point, via the Harbour→Market bridge
    /// music.SetHook("suspicious", 1);         // the Market theme switches to its suspicious variation
    /// music.SetPartEnabled("bard", true);     // a named part
    /// music.SetPartVolume(3, 0.3f, 2f);       // fade channel 3 to 30 % over 2 s
    /// music.Trigger("bossIntro");             // a named command from the asset
    /// music.CueChanged += (from, to) =&gt; Debug.Log($"{from} → {to}");
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Music/Interactive Music Player")]
    [RequireComponent(typeof(MidiPlayer))]
    [DisallowMultipleComponent]
    public sealed class InteractiveMusicPlayer : MonoBehaviour, IMusicPlayer
    {
        [Tooltip("The interactive piece to play.")]
        [SerializeField] private InteractiveSong song;

        [Tooltip("Start the initial cue on Start.")]
        [SerializeField] private bool playOnStart = true;

        [Tooltip("Log marker-script warnings when the song is compiled.")]
        [SerializeField] private bool logWarnings = true;

        [Tooltip("The playing cue changed (new cue name).")]
        [SerializeField] private UnityEvent<string> onCueChanged = new UnityEvent<string>();

        [Tooltip("A hooked marker fired (hook name).")]
        [SerializeField] private UnityEvent<string> onHookFired = new UnityEvent<string>();

        [Tooltip("A notify: action ran (its text).")]
        [SerializeField] private UnityEvent<string> onNotify = new UnityEvent<string>();

        [Tooltip("A marker was reached (marker text).")]
        [SerializeField] private UnityEvent<string> onMarker = new UnityEvent<string>();

        private MidiPlayer _player;
        private InteractiveMusicEngine _music;
        private MidiClockTracker _clock;
        private InteractiveSong _builtFor;
        private Action _stopMusic;
        private readonly List<string> _warnings = new List<string>();
        private readonly List<MusicCommand> _commandScratch = new List<MusicCommand>();
        private readonly List<string> _hookNames = new List<string>();
        private string _currentCue;

        /// <summary>The playing cue changed: (previous, current).</summary>
        public event Action<string, string> CueChanged;

        /// <summary>A hook fired: (hook, value it had).</summary>
        public event Action<string, int> HookFired;

        /// <summary>A transition was scheduled: (destination cue).</summary>
        public event Action<string> TransitionScheduled;

        /// <summary>A bridge started: (bridge cue, destination cue).</summary>
        public event Action<string, string> BridgeStarted;

        /// <summary>A notify: action ran.</summary>
        public event Action<string> Notified;

        /// <summary>A queued command ran (its id).</summary>
        public event Action<string> CommandExecuted;

        /// <summary>A decision point was passed (marker text).</summary>
        public event Action<string> DecisionPointReached;

        /// <summary>Every engine notification, raw.</summary>
        public event Action<InteractiveMusicEvent> EngineEvent;

        /// <inheritdoc/>
        public event Action<string> MusicMarker;

        event Action<string, string> IMusicPlayer.StateChanged { add => CueChanged += value; remove => CueChanged -= value; }

        // ---- Properties -----------------------------------------------------------------------

        /// <summary>The interactive piece. Changing it at runtime rebuilds the cues (playback stops).</summary>
        public InteractiveSong Song
        {
            get => song;
            set
            {
                if (song == value) return;
                song = value;
                if (_music != null) Build();
            }
        }

        /// <summary>The underlying engine (cues, hooks, transitions, parts; thread-safe API).</summary>
        public InteractiveMusicEngine Engine
        {
            get
            {
                EnsureBuilt();
                return _music;
            }
        }

        /// <summary>The MIDI player used for output.</summary>
        public MidiPlayer MidiPlayer => _player != null ? _player : (_player = GetComponent<MidiPlayer>());

        /// <summary>The hook table.</summary>
        public MusicHookTable Hooks => Engine.Hooks;

        /// <inheritdoc/>
        public string PlayerName => name;

        /// <inheritdoc/>
        public bool IsPlaying => MidiPlayer.IsPlaying;

        /// <summary>The playing cue's name (a bridge's while one plays).</summary>
        public string CurrentCue => _music?.CurrentCue?.Name;

        /// <summary>The destination of a pending transition, or null.</summary>
        public string PendingCue => _music?.PendingCue?.Name;

        /// <summary>True while a bridge plays.</summary>
        public bool IsInBridge => _music != null && _music.IsInBridge;

        /// <inheritdoc/>
        public string CurrentStateName => CurrentCue;

        /// <inheritdoc/>
        public string CurrentCueName => CurrentCue;

        /// <summary>Warnings from compiling the song (missing files, marker script errors).</summary>
        public IReadOnlyList<string> Warnings => _warnings;

        /// <summary>UnityEvent: cue changed.</summary>
        public UnityEvent<string> OnCueChanged => onCueChanged;

        /// <summary>UnityEvent: hook fired.</summary>
        public UnityEvent<string> OnHookFired => onHookFired;

        /// <summary>UnityEvent: notify action.</summary>
        public UnityEvent<string> OnNotify => onNotify;

        /// <summary>UnityEvent: marker reached.</summary>
        public UnityEvent<string> OnMarker => onMarker;

        // ---- Playback -------------------------------------------------------------------------

        /// <summary>Starts the song's initial cue.</summary>
        public void Play() => Play(song != null ? song.InitialCue : null);

        /// <summary>Starts a cue immediately (from its entry, or from <paramref name="entryMarker"/>).</summary>
        public void Play(string cue, string entryMarker = null)
        {
            EnsureBuilt();
            if (string.IsNullOrEmpty(cue) || _music.GetCue(cue) == null)
            {
                Debug.LogWarning($"[Cadence] {name}: no cue '{cue}'.", this);
                return;
            }
            MidiPlayer.CancelFadeOut(); // playing again during a fading Stop cancels the fade
            Attach(MidiPlayer.Engine);
            _music.Play(cue, entryMarker);
        }

        /// <summary>Stops the music immediately (release tails continue).</summary>
        public void Stop()
        {
            var player = MidiPlayer;
            if (player != null) player.CancelFadeOut();
            _music?.Stop();
        }

        /// <summary>
        /// Fades the output out over <paramref name="fadeSeconds"/> (unscaled time), then stops. 0 = <see cref="Stop()"/>.
        /// Playing again during the fade cancels it.
        /// </summary>
        public void Stop(float fadeSeconds)
        {
            var player = MidiPlayer;
            if (player == null || _music == null) { Stop(); return; }
            player.FadeOutAndStop(fadeSeconds, _stopMusic ?? (_stopMusic = () => _music?.Stop()));
        }

        /// <summary>Requests a cue through the transitions table. Returns false if unknown.</summary>
        public bool RequestCue(string cue)
        {
            EnsureBuilt();
            if (_music.GetCue(cue) == null) return false;
            Attach(MidiPlayer.Engine);
            _music.RequestCue(cue);
            return true;
        }

        /// <summary>Requests a cue with an explicit timing (no bridge), overriding the table.</summary>
        public bool RequestCue(string cue, MusicTiming timing, PositionMapping mapping = PositionMapping.Start, string entryMarker = null)
        {
            EnsureBuilt();
            if (_music.GetCue(cue) == null) return false;
            Attach(MidiPlayer.Engine);
            _music.RequestCue(cue, timing, mapping, entryMarker);
            return true;
        }

        /// <summary>Cancels a pending transition.</summary>
        public void CancelTransition() => _music?.CancelTransition();

        // ---- Hooks, parts, commands -----------------------------------------------------------

        /// <summary>Arms (non-zero) or disarms (0) a hook.</summary>
        public void SetHook(string hook, int value) => Engine.SetHook(hook, value);

        /// <summary>A hook's value.</summary>
        public int GetHook(string hook) => Engine.GetHook(hook);

        /// <summary>Enables or disables a part (zero-based channel).</summary>
        public void SetPartEnabled(int channel, bool enabled) => Engine.SetPartEnabled(channel, enabled);

        /// <summary>Enables or disables a named part.</summary>
        public bool SetPartEnabled(string part, bool enabled) => ForPart(part, c => Engine.SetPartEnabled(c, enabled));

        /// <summary>Fades a part's volume (0–1) over seconds.</summary>
        public void SetPartVolume(int channel, float volume, float fadeSeconds = 0f) => Engine.SetPartVolume(channel, volume, fadeSeconds);

        /// <summary>Fades a named part's volume.</summary>
        public bool SetPartVolume(string part, float volume, float fadeSeconds = 0f) => ForPart(part, c => Engine.SetPartVolume(c, volume, fadeSeconds));

        /// <summary>Transposes a part by semitones.</summary>
        public void SetPartTranspose(int channel, int semitones) => Engine.SetPartTranspose(channel, semitones);

        /// <summary>Transposes a named part.</summary>
        public bool SetPartTranspose(string part, int semitones) => ForPart(part, c => Engine.SetPartTranspose(c, semitones));

        /// <summary>Changes a part's instrument (GM program; −1 = the song's).</summary>
        public void SetPartProgram(int channel, int program) => Engine.SetPartProgram(channel, program);

        /// <summary>Changes a named part's instrument.</summary>
        public bool SetPartProgram(string part, int program) => ForPart(part, c => Engine.SetPartProgram(c, program));

        /// <summary>Queues the song's named command <paramref name="commandId"/>. Returns false if unknown or invalid.</summary>
        public bool Trigger(string commandId)
        {
            EnsureBuilt();
            if (song == null) return false;
            var cmd = song.BuildCommand(commandId, out var error);
            if (cmd == null) return false;
            if (error != null) Debug.LogWarning($"[Cadence] {name}: command '{commandId}': {error}", this);
            _music.Enqueue(cmd);
            return true;
        }

        /// <summary>Queues a command built in code.</summary>
        public void Enqueue(MusicCommand command) => Engine.Enqueue(command);

        /// <summary>Runs an action at the start of the next audio block.</summary>
        public void Execute(MusicAction action) => Engine.Execute(action);

        private bool ForPart(string part, Action<int> act)
        {
            var mask = song != null ? song.ResolvePart(part) : -1;
            if (mask <= 0 && int.TryParse(part, out var ch) && ch >= 0 && ch < 16) mask = 1 << ch;
            if (mask <= 0) return false;
            for (var c = 0; c < 16; c++) if ((mask & (1 << c)) != 0) act(c);
            return true;
        }

        // ---- IMusicPlayer ---------------------------------------------------------------------

        /// <summary>For the director: a state name that matches a cue requests that cue.</summary>
        public bool SetState(string state) => RequestCue(state);

        bool IMusicPlayer.SetStateActive(string state, bool active) => active && RequestCue(state);

        /// <summary>For the director: parameters map to hooks (value rounded).</summary>
        public void SetParameter(string parameter, float value) => SetHook(parameter, Mathf.RoundToInt(value));

        /// <summary>A hook's value as a parameter.</summary>
        public float GetParameter(string parameter) => GetHook(parameter);

        /// <inheritdoc/>
        /// <remarks>Sets <see cref="StefanWebb.Cadence.MidiPlayer.Bus"/>; no <see cref="SoundBusRouting"/> is added, so the bus
        /// volume applies once. Don't also put a SoundBusRouting on this GameObject.</remarks>
        public void SetOutputBus(SoundBus bus)
        {
            var player = MidiPlayer;
            if (player != null) player.Bus = bus;
        }

        /// <inheritdoc/>
        public bool TryGetMusicPosition(out MusicPosition position)
        {
            if (_clock == null) { position = default; return false; }
            return _clock.TryGetPosition(out position);
        }

        /// <inheritdoc/>
        public double GetDspTimeOf(MusicTiming timing) => _clock?.GetDspTimeOf(timing) ?? -1;

        /// <inheritdoc/>
        public void GetDebugInfo(MusicDebugInfo info)
        {
            info.Clear();
            info.Kind = "Interactive MIDI";
            if (_music == null) return;
            info.Cue = CurrentCue;
            info.State = CurrentCue;
            var pending = _music.PendingCue;
            if (pending != null)
            {
                info.PendingCue = pending.Name;
                var at = _music.PendingTransitionTick;
                var seq = _music.CurrentCue?.Sequence;
                info.PendingWhen = _music.IsInBridge ? "after the bridge" :
                    at == -2 ? "at the end of the cue" :
                    at >= 0 && seq != null ? "at " + seq.TempoMap.TicksToMusicalPosition(at) : "now";
            }
            foreach (var c in _music.Cues) info.Cues.Add(c.Name + (c.IsBridge ? " (bridge)" : ""));
            _music.Hooks.GetNames(_hookNames);
            foreach (var h in _hookNames) info.Hooks.Add(new KeyValuePair<string, int>(h, _music.Hooks.Get(h)));
            _music.GetQueuedCommands(_commandScratch);
            foreach (var c in _commandScratch) info.Commands.Add(c.ToString());
            if (song != null) foreach (var c in song.Commands) if (c != null) info.CommandIds.Add(c.id);
            var activity = MidiPlayer.Activity;
            for (var ch = 0; ch < 16; ch++)
            {
                string partName = null;
                if (song != null) foreach (var p in song.Parts) if (p != null && (p.Mask & (1 << ch)) != 0) { partName = p.name; break; }
                info.Parts.Add(new MusicDebugInfo.Part
                {
                    Name = partName,
                    Enabled = _music.IsPartEnabled(ch),
                    Volume = _music.GetPartVolume(ch),
                    Transpose = _music.GetPartTranspose(ch),
                    Program = _music.GetPartProgram(ch),
                    Level = activity != null ? activity.GetLevel(ch) : 0f,
                });
            }
        }

        // ---- Lifecycle ------------------------------------------------------------------------

        private void Awake()
        {
            _player = GetComponent<MidiPlayer>();
            _player.PlayOnAwake = false;
            _clock = new MidiClockTracker(_player)
            {
                NextDecision = (seq, tick) =>
                {
                    var cue = _music?.CurrentCue;
                    return cue != null && cue.Sequence == seq ? cue.NextDecisionTick(tick) : -1;
                },
            };
        }

        private void OnEnable()
        {
            if (_player == null) Awake();
            EnsureBuilt();
            _player.EngineCreated += Attach;
            _player.MarkerReached += OnPlayerMarker;
            if (_player.Engine != null) Attach(_player.Engine);
        }

        private void OnDisable()
        {
            if (_player != null)
            {
                _player.EngineCreated -= Attach;
                _player.MarkerReached -= OnPlayerMarker;
            }
            _music?.Detach();
        }

        private void Start()
        {
            if (playOnStart && song != null) Play();
        }

        private void Update()
        {
            if (_music == null) return;
            var guard = 0;
            while (guard++ < 256 && _music.Events.TryDequeue(out var e)) Dispatch(e);
        }

        private void Attach(MidiPlaybackEngine engine)
        {
            if (engine == null || _music == null || _music.Engine == engine) return;
            _music.Attach(engine);
        }

        private void EnsureBuilt()
        {
            if (_music == null || _builtFor != song) Build();
        }

        private void Build()
        {
            var old = _music;
            old?.Detach();
            _music = new InteractiveMusicEngine();
            _builtFor = song;
            _warnings.Clear();
            if (song != null)
            {
                foreach (var cue in song.BuildCues(_music.Hooks, _warnings)) _music.AddCue(cue);
                foreach (var h in song.Hooks) if (h != null) _music.Hooks.Register(h.name);
                _music.Transitions = song.BuildTransitions();
                _music.RebuildTransitions();
                foreach (var t in song.Transitions)
                    if (t != null && !string.IsNullOrEmpty(t.bridge) && _music.GetCue(t.bridge) == null)
                        _warnings.Add($"Transition {t.from} → {t.to}: bridge cue '{t.bridge}' not found.");
                if (logWarnings) foreach (var w in _warnings) Debug.LogWarning($"[Cadence] {song.name}: {w}", this);
            }
            if (_player != null && _player.Engine != null && isActiveAndEnabled) _music.Attach(_player.Engine);
        }

        private void OnPlayerMarker(string marker)
        {
            try
            {
                MusicMarker?.Invoke(marker);
                onMarker.Invoke(marker);
            }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }

        private void Dispatch(InteractiveMusicEvent e)
        {
            try
            {
                EngineEvent?.Invoke(e);
                switch (e.Type)
                {
                    case InteractiveMusicEventType.CueStarted:
                    case InteractiveMusicEventType.CueChanged:
                    {
                        var now = _music.GetCue(e.CueId)?.Name;
                        if (now == _currentCue) break;
                        var prev = _currentCue;
                        _currentCue = now;
                        CueChanged?.Invoke(prev, now);
                        onCueChanged.Invoke(now);
                        break;
                    }
                    case InteractiveMusicEventType.HookFired:
                        HookFired?.Invoke(e.Text, e.Value);
                        onHookFired.Invoke(e.Text);
                        break;
                    case InteractiveMusicEventType.TransitionScheduled:
                        TransitionScheduled?.Invoke(_music.GetCue(e.TargetCueId)?.Name);
                        break;
                    case InteractiveMusicEventType.BridgeStarted:
                        BridgeStarted?.Invoke(_music.GetCue(e.CueId)?.Name, _music.GetCue(e.TargetCueId)?.Name);
                        break;
                    case InteractiveMusicEventType.Notify:
                        Notified?.Invoke(e.Text);
                        onNotify.Invoke(e.Text);
                        break;
                    case InteractiveMusicEventType.CommandExecuted:
                        CommandExecuted?.Invoke(e.Text);
                        break;
                    case InteractiveMusicEventType.DecisionPoint:
                        DecisionPointReached?.Invoke(e.Text);
                        break;
                    case InteractiveMusicEventType.Stopped:
                        if (_currentCue != null)
                        {
                            var prev = _currentCue;
                            _currentCue = null;
                            CueChanged?.Invoke(prev, null);
                        }
                        break;
                }
            }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }
    }
}
