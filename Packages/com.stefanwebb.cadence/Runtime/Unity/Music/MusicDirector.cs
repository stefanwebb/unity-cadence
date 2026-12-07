// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// The music front door: one component the game talks to (<see cref="SetState"/>, <see cref="SetParameter"/>,
    /// <see cref="SetHook"/>, <see cref="RequestCue"/>, <see cref="PlayStinger(MusicStinger)"/>...), routing every call to
    /// whichever music player is active (interactive MIDI, layered MIDI or stems), sending all music through the
    /// Music <see cref="SoundBus"/>, and exposing the active player's clock. <see cref="Instance"/> is the most
    /// recently enabled director.
    /// <example>
    /// <code>
    /// MusicDirector.Instance.SetState("Explore");
    /// MusicDirector.Instance.SetStateActive("Battle", true);
    /// MusicDirector.Instance.SetParameter("danger", 0.4f);
    /// MusicDirector.Instance.PlayStinger("ItemGet");
    /// MusicDirector.Instance.SwitchTo("Town");          // another player becomes active
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Music/Music Director")]
    [DefaultExecutionOrder(-50)]
    public sealed class MusicDirector : MonoBehaviour, IMusicClockSource
    {
        [Tooltip("Bus for all music (volume, mute, ducking by voice/stingers).")]
        [SerializeField] private SoundBus musicBus;

        [Tooltip("Music players (InteractiveMusicPlayer, LayeredMusicPlayer, StemMusicPlayer components).")]
        [SerializeField] private List<MonoBehaviour> players = new List<MonoBehaviour>();

        [Tooltip("Index of the player active at start.")]
        [SerializeField, Min(0)] private int activePlayer;

        [Tooltip("Start the active player on Start.")]
        [SerializeField] private bool playOnStart;

        [Tooltip("Stinger player (created on this GameObject if empty).")]
        [SerializeField] private StingerPlayer stingerPlayer;

        [Tooltip("Stingers addressable by name with PlayStinger(name).")]
        [SerializeField] private List<MusicStinger> stingers = new List<MusicStinger>();

        [Tooltip("Fade-out when switching players (seconds).")]
        [SerializeField, Min(0f)] private float switchFade = 1f;

        private static MusicDirector s_instance;
        private IMusicPlayer _active;
        private readonly List<IMusicPlayer> _players = new List<IMusicPlayer>();

        /// <summary>The most recently enabled director, or null.</summary>
        public static MusicDirector Instance => s_instance;

        /// <summary>The active state changed: (previous, current).</summary>
        public event Action<string, string> StateChanged;

        /// <summary>The active cue/segment/song changed: (previous, current).</summary>
        public event Action<string, string> CueChanged;

        /// <summary>A different player became active.</summary>
        public event Action<IMusicPlayer> ActivePlayerChanged;

        /// <summary>A stinger was played (stinger, DSP start time).</summary>
        public event Action<MusicStinger, double> StingerPlayed;

        /// <inheritdoc/>
        public event Action<string> MusicMarker;

        /// <summary>The music bus.</summary>
        public SoundBus MusicBus
        {
            get => musicBus;
            set
            {
                musicBus = value;
                RouteAll();
            }
        }

        /// <summary>The players (resolved from the inspector list).</summary>
        public IReadOnlyList<IMusicPlayer> Players
        {
            get
            {
                EnsurePlayers();
                return _players;
            }
        }

        /// <summary>The active player (may be null).</summary>
        public IMusicPlayer ActivePlayer
        {
            get
            {
                EnsurePlayers();
                return _active;
            }
        }

        /// <summary>The stinger player.</summary>
        public StingerPlayer Stingers => stingerPlayer;

        /// <summary>Named stingers.</summary>
        public List<MusicStinger> StingerLibrary => stingers;

        /// <summary>True if the active player is playing.</summary>
        public bool IsPlaying => ActivePlayer != null && ActivePlayer.IsPlaying;

        /// <summary>The active player's current state.</summary>
        public string CurrentState => ActivePlayer?.CurrentStateName;

        /// <summary>The active player's current cue / segment / song.</summary>
        public string CurrentCue => ActivePlayer?.CurrentCueName;

        // ---- Routing --------------------------------------------------------------------------

        /// <summary>Adds a player at runtime.</summary>
        public void AddPlayer(IMusicPlayer player)
        {
            EnsurePlayers();
            if (player == null || _players.Contains(player)) return;
            _players.Add(player);
            if (player is MonoBehaviour mb && !players.Contains(mb)) players.Add(mb);
            player.SetOutputBus(musicBus);
            if (_active == null) SetActive(player);
        }

        /// <summary>Makes a player active (without starting it).</summary>
        public void SetActive(IMusicPlayer player)
        {
            if (player == _active) return;
            if (_active != null)
            {
                _active.StateChanged -= OnStateChanged;
                _active.CueChanged -= OnCueChanged;
                _active.MusicMarker -= OnMarker;
            }
            _active = player;
            if (_active != null)
            {
                _active.StateChanged += OnStateChanged;
                _active.CueChanged += OnCueChanged;
                _active.MusicMarker += OnMarker;
            }
            ActivePlayerChanged?.Invoke(_active);
        }

        /// <summary>Stops the active player (fading) and starts another one by index.</summary>
        public void SwitchTo(int index)
        {
            EnsurePlayers();
            if (index < 0 || index >= _players.Count) return;
            SwitchTo(_players[index]);
        }

        /// <summary>Stops the active player and starts the player with this GameObject or player name.</summary>
        public bool SwitchTo(string playerName)
        {
            EnsurePlayers();
            foreach (var p in _players)
                if (string.Equals(p.PlayerName, playerName, StringComparison.OrdinalIgnoreCase)) { SwitchTo(p); return true; }
            return false;
        }

        /// <summary>Stops the active player and starts <paramref name="player"/>.</summary>
        public void SwitchTo(IMusicPlayer player)
        {
            if (player == null) return;
            if (_active != null && _active != player && _active.IsPlaying) _active.Stop(switchFade);
            SetActive(player);
            if (!player.IsPlaying) player.Play();
        }

        // ---- Game API -------------------------------------------------------------------------

        /// <summary>Starts the active player.</summary>
        public void Play() => ActivePlayer?.Play();

        /// <summary>Stops the active player.</summary>
        public void Stop(float fadeSeconds = 1f) => ActivePlayer?.Stop(fadeSeconds);

        /// <summary>Sets the base state.</summary>
        public bool SetState(string state) => ActivePlayer != null && ActivePlayer.SetState(state);

        /// <summary>Activates or deactivates a stacked state.</summary>
        public bool SetStateActive(string state, bool active) => ActivePlayer != null && ActivePlayer.SetStateActive(state, active);

        /// <summary>Sets a parameter.</summary>
        public void SetParameter(string parameter, float value) => ActivePlayer?.SetParameter(parameter, value);

        /// <summary>A parameter's value.</summary>
        public float GetParameter(string parameter) => ActivePlayer?.GetParameter(parameter) ?? 0f;

        /// <summary>Arms or disarms a hook.</summary>
        public void SetHook(string hook, int value) => ActivePlayer?.SetHook(hook, value);

        /// <summary>Requests a cue / segment / song.</summary>
        public bool RequestCue(string cue) => ActivePlayer != null && ActivePlayer.RequestCue(cue);

        /// <summary>Triggers a named command.</summary>
        public bool Trigger(string commandId) => ActivePlayer != null && ActivePlayer.Trigger(commandId);

        /// <summary>Plays a stinger aligned to the music. Returns the DSP start time (−1 if it could not play).</summary>
        public double PlayStinger(MusicStinger stinger)
        {
            if (stinger == null) return -1;
            EnsureStingerPlayer();
            var t = stingerPlayer.Play(stinger);
            if (t >= 0) StingerPlayed?.Invoke(stinger, t);
            return t;
        }

        /// <summary>Plays a stinger from the library by asset name (case-insensitive).</summary>
        public double PlayStinger(string stingerName)
        {
            foreach (var s in stingers)
                if (s != null && string.Equals(s.name, stingerName, StringComparison.OrdinalIgnoreCase)) return PlayStinger(s);
            Debug.LogWarning($"[Cadence] MusicDirector: no stinger '{stingerName}'.", this);
            return -1;
        }

        // ---- IMusicClockSource ----------------------------------------------------------------

        /// <inheritdoc/>
        public bool TryGetMusicPosition(out MusicPosition position)
        {
            var a = ActivePlayer;
            if (a == null) { position = default; return false; }
            return a.TryGetMusicPosition(out position);
        }

        /// <inheritdoc/>
        public double GetDspTimeOf(MusicTiming timing) => ActivePlayer?.GetDspTimeOf(timing) ?? -1;

        // ---- Lifecycle ------------------------------------------------------------------------

        private void OnEnable()
        {
            s_instance = this;
            EnsurePlayers();
            RouteAll();
        }

        private void OnDisable()
        {
            if (s_instance == this) s_instance = null;
        }

        private void Start()
        {
            if (playOnStart) Play();
        }

        private void EnsurePlayers()
        {
            if (_players.Count > 0 || players == null) return;
            foreach (var mb in players)
            {
                if (mb is IMusicPlayer p && !_players.Contains(p)) _players.Add(p);
                else if (mb != null) Debug.LogWarning($"[Cadence] MusicDirector: {mb.GetType().Name} is not a music player.", this);
            }
            if (_active == null && _players.Count > 0) SetActive(_players[Mathf.Clamp(activePlayer, 0, _players.Count - 1)]);
        }

        private void RouteAll()
        {
            foreach (var p in _players) p.SetOutputBus(musicBus);
            EnsureStingerPlayer();
            if (stingerPlayer.DuckBus == null) stingerPlayer.DuckBus = musicBus;
        }

        private void EnsureStingerPlayer()
        {
            if (stingerPlayer != null) return;
            stingerPlayer = GetComponent<StingerPlayer>();
            if (stingerPlayer == null) stingerPlayer = gameObject.AddComponent<StingerPlayer>();
            stingerPlayer.Clock = this;
            if (stingerPlayer.DuckBus == null) stingerPlayer.DuckBus = musicBus;
        }

        private void OnStateChanged(string a, string b) => StateChanged?.Invoke(a, b);

        private void OnCueChanged(string a, string b) => CueChanged?.Invoke(a, b);

        private void OnMarker(string m) => MusicMarker?.Invoke(m);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_instance = null;
    }
}
