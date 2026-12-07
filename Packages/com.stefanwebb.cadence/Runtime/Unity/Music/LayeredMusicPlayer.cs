// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using UnityEngine;
using UnityEngine.Events;

namespace StefanWebb.Cadence
{
    /// <summary>A song a <see cref="LayeredMusicPlayer"/> can switch to (referenced by states through its id).</summary>
    [Serializable]
    public sealed class LayeredSongEntry
    {
        /// <summary>Id used by <see cref="MusicStateDefinition.song"/>.</summary>
        public string id = "song";

        /// <summary>The MIDI file.</summary>
        public MidiFileAsset song;

        /// <summary>Loop the song.</summary>
        public bool loop = true;
    }

    /// <summary>Which MIDI channels make up a layer.</summary>
    [Serializable]
    public sealed class LayerChannelsDefinition
    {
        /// <summary>Layer name (as in the profile).</summary>
        public string layer = "layer";

        /// <summary>Zero-based MIDI channels.</summary>
        [Tooltip("Zero-based MIDI channels of this layer (9 = GM drums).")]
        public List<int> channels = new List<int>();
    }

    /// <summary>
    /// Zelda-64-style vertical layering for MIDI: one song whose channels are grouped into named layers; music
    /// states and continuous parameters (from a <see cref="MusicStateProfile"/>) fade layers in and out while
    /// everything stays in sync, scale the tempo, transpose, and switch to other songs at musical boundaries
    /// keeping the position (e.g. the field theme turns into the battle variation at the next bar).
    /// <example>
    /// <code>
    /// var music = GetComponent&lt;LayeredMusicPlayer&gt;();
    /// music.SetState("Riding");                 // percussion layer comes in
    /// music.SetStateActive("EnemyNear", true);  // danger layer on top (higher priority)
    /// music.SetParameter("danger", 0.7f);       // continuous parameter through a curve
    /// music.SetStateActive("Battle", true);     // switches to the battle song at the next bar
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Music/Layered Music Player")]
    [RequireComponent(typeof(MidiPlayer))]
    [DisallowMultipleComponent]
    public sealed class LayeredMusicPlayer : MonoBehaviour, IMusicPlayer
    {
        [Tooltip("Layers, states and parameters.")]
        [SerializeField] private MusicStateProfile profile;

        [Tooltip("Songs. The first one (or the profile's default song) plays first; states may switch to others by id.")]
        [SerializeField] private List<LayeredSongEntry> songs = new List<LayeredSongEntry>();

        [Tooltip("MIDI channels of each layer. Channels not listed always play at full volume.")]
        [SerializeField] private List<LayerChannelsDefinition> layerChannels = new List<LayerChannelsDefinition>();

        [Tooltip("Start playing on Start.")]
        [SerializeField] private bool playOnStart = true;

        [Tooltip("The state changed (new state name).")]
        [SerializeField] private UnityEvent<string> onStateChanged = new UnityEvent<string>();

        private MidiPlayer _player;
        private InteractiveMusicEngine _music;
        private MusicStateMachine _sm;
        private MidiClockTracker _clock;
        private int[][] _channels = Array.Empty<int[]>();
        private readonly float[] _applied = new float[16];
        private double _appliedTempo = -1;
        private int _appliedTranspose = int.MinValue;
        private float _baseTempo = 1f;
        private string _currentSong;
        private Action _stopMusic;
        private readonly List<MusicState> _overlays = new List<MusicState>();
        private readonly List<string> _paramNames = new List<string>();

        /// <inheritdoc/>
        public event Action<string, string> StateChanged;

        /// <inheritdoc/>
        public event Action<string, string> CueChanged;

        /// <inheritdoc/>
        public event Action<string> MusicMarker;

        /// <summary>The profile. Assign before the component is enabled (or call <see cref="Rebuild"/>).</summary>
        public MusicStateProfile Profile
        {
            get => profile;
            set
            {
                profile = value;
                if (_sm != null) Rebuild();
            }
        }

        /// <summary>The songs.</summary>
        public List<LayeredSongEntry> Songs => songs;

        /// <summary>Layer → channels. Call <see cref="Rebuild"/> after changing at runtime.</summary>
        public List<LayerChannelsDefinition> LayerChannels => layerChannels;

        /// <summary>The state machine (null until enabled).</summary>
        public MusicStateMachine StateMachine => _sm;

        /// <summary>The engine used for song switching.</summary>
        public InteractiveMusicEngine Engine => _music;

        /// <summary>The MIDI player used for output.</summary>
        public MidiPlayer MidiPlayer => _player != null ? _player : (_player = GetComponent<MidiPlayer>());

        /// <inheritdoc/>
        public string PlayerName => name;

        /// <inheritdoc/>
        public bool IsPlaying => MidiPlayer.IsPlaying;

        /// <inheritdoc/>
        public string CurrentStateName => _sm?.CurrentStateName;

        /// <inheritdoc/>
        public string CurrentCueName => _music?.CurrentCue?.Name ?? _currentSong;

        /// <summary>UnityEvent: state changed.</summary>
        public UnityEvent<string> OnStateChanged => onStateChanged;

        /// <summary>A layer's current volume (0 if unknown).</summary>
        public float GetLayerVolume(string layer) => _sm?.GetLayerVolume(layer) ?? 0f;

        // ---- API ------------------------------------------------------------------------------

        /// <summary>Starts the default song in the profile's initial state.</summary>
        public void Play()
        {
            EnsureBuilt();
            var song = _sm.Song;
            if (string.IsNullOrEmpty(song) || _music.GetCue(song) == null) song = songs.Count > 0 ? songs[0].id : null;
            if (song == null || _music.GetCue(song) == null)
            {
                Debug.LogWarning($"[Cadence] {name}: no playable song.", this);
                return;
            }
            _sm.TryConsumeSongChange(out _, out _);
            MidiPlayer.CancelFadeOut(); // playing again during a fading Stop cancels the fade
            _music.Attach(MidiPlayer.Engine);
            _music.Play(song);
            ApplyMix(true);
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

        /// <summary>Sets the base state.</summary>
        public bool SetState(string state)
        {
            EnsureBuilt();
            return _sm.SetState(state);
        }

        /// <summary>Activates or deactivates a stacked state.</summary>
        public bool SetStateActive(string state, bool active)
        {
            EnsureBuilt();
            return _sm.SetStateActive(state, active);
        }

        /// <summary>True if the state is the base state or an active overlay.</summary>
        public bool IsStateActive(string state) => _sm != null && _sm.IsStateActive(state);

        /// <summary>Sets a parameter.</summary>
        public void SetParameter(string parameter, float value)
        {
            EnsureBuilt();
            _sm.SetParameter(parameter, value);
        }

        /// <summary>A parameter's value.</summary>
        public float GetParameter(string parameter) => _sm?.GetParameter(parameter) ?? 0f;

        /// <summary>Hooks of the underlying interactive engine (markers in the songs may use them).</summary>
        public void SetHook(string hook, int value)
        {
            EnsureBuilt();
            _music.SetHook(hook, value);
        }

        /// <summary>Switches to a song by id at the next bar, keeping the position.</summary>
        public bool RequestCue(string songId)
        {
            EnsureBuilt();
            if (_music.GetCue(songId) == null) return false;
            _music.RequestCue(songId, MusicTiming.NextBar, PositionMapping.KeepPosition);
            return true;
        }

        bool IMusicPlayer.Trigger(string commandId) => false;

        /// <summary>Rebuilds songs, layers and the state machine from the inspector settings.</summary>
        public void Rebuild()
        {
            _music?.Detach();
            _music = new InteractiveMusicEngine();
            foreach (var s in songs)
            {
                if (s == null || s.song == null || s.song.Sequence == null || string.IsNullOrEmpty(s.id)) continue;
                _music.AddCue(new InteractiveCue(s.id, s.song.Sequence, _music.Hooks) { Loop = s.loop });
            }
            _sm = profile != null ? profile.CreateStateMachine() : new MusicStateMachine(null, null);
            _sm.StateChanged += OnSmStateChanged;
            _channels = new int[_sm.Layers.Count][];
            for (var i = 0; i < _sm.Layers.Count; i++)
            {
                var list = new List<int>();
                foreach (var lc in layerChannels)
                    if (lc != null && string.Equals(lc.layer, _sm.Layers[i].Name, StringComparison.OrdinalIgnoreCase) && lc.channels != null)
                        foreach (var c in lc.channels) if (c >= 0 && c < 16) list.Add(c);
                _channels[i] = list.ToArray();
            }
            for (var c = 0; c < 16; c++) _applied[c] = -1f;
            _appliedTempo = -1;
            _appliedTranspose = int.MinValue;
            if (_player != null && _player.Engine != null) _music.Attach(_player.Engine);
        }

        // ---- IMusicPlayer ---------------------------------------------------------------------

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
            info.Kind = "Layered MIDI";
            if (_sm == null) return;
            info.Cue = CurrentCueName;
            info.State = _sm.CurrentStateName;
            var pending = _music?.PendingCue;
            if (pending != null)
            {
                info.PendingCue = pending.Name;
                var at = _music.PendingTransitionTick;
                var seq = _music.CurrentCue?.Sequence;
                info.PendingWhen = at >= 0 && seq != null ? "at " + seq.TempoMap.TicksToMusicalPosition(at) : at == -2 ? "at the end" : "now";
            }
            _sm.GetActiveOverlays(_overlays);
            foreach (var s in _overlays) info.ActiveStates.Add(s.Name);
            if (_sm.BaseState != null) info.ActiveStates.Add(_sm.BaseState + " (base)");
            foreach (var s in _sm.States) info.States.Add(s.Name);
            foreach (var s in songs) if (s != null) info.Cues.Add(s.id);
            for (var i = 0; i < _sm.Layers.Count; i++)
                info.Layers.Add(new MusicDebugInfo.Layer { Name = _sm.Layers[i].Name, Volume = _sm.GetLayerVolume(i), Target = _sm.GetLayerTarget(i) });
            _sm.GetParameterNames(_paramNames);
            foreach (var p in _paramNames)
            {
                var def = profile != null ? profile.FindParameter(p) : null;
                info.Parameters.Add(new MusicDebugInfo.Parameter { Name = p, Value = _sm.GetParameter(p), Min = def?.min ?? 0f, Max = def?.max ?? 1f });
            }
            var activity = MidiPlayer.Activity;
            for (var ch = 0; ch < 16; ch++)
            {
                string layer = null;
                for (var i = 0; i < _channels.Length; i++) if (Array.IndexOf(_channels[i], ch) >= 0) { layer = _sm.Layers[i].Name; break; }
                info.Parts.Add(new MusicDebugInfo.Part
                {
                    Name = layer,
                    Enabled = true,
                    Volume = MidiPlayer.GetChannelVolume(ch),
                    Program = -1,
                    Level = activity != null ? activity.GetLevel(ch) : 0f,
                });
            }
        }

        // ---- Lifecycle ------------------------------------------------------------------------

        private void Awake()
        {
            _player = GetComponent<MidiPlayer>();
            _player.PlayOnAwake = false;
            _baseTempo = _player.TempoScale;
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
            _player.EngineCreated += OnEngineCreated;
            _player.MarkerReached += OnPlayerMarker;
            if (_player.Engine != null) _music.Attach(_player.Engine);
        }

        private void OnDisable()
        {
            if (_player != null)
            {
                _player.EngineCreated -= OnEngineCreated;
                _player.MarkerReached -= OnPlayerMarker;
            }
            _music?.Detach();
        }

        private void Start()
        {
            if (playOnStart) Play();
        }

        private void OnEngineCreated(MidiPlaybackEngine engine)
        {
            _music?.Attach(engine);
            for (var c = 0; c < 16; c++) _applied[c] = -1f;
            _appliedTempo = -1;
            _appliedTranspose = int.MinValue;
        }

        private void EnsureBuilt()
        {
            if (_sm == null || _music == null) Rebuild();
        }

        private void Update()
        {
            if (_sm == null) return;
            while (_music.Events.TryDequeue(out var e))
            {
                if (e.Type != InteractiveMusicEventType.CueChanged && e.Type != InteractiveMusicEventType.CueStarted) continue;
                var now = _music.GetCue(e.CueId)?.Name;
                if (now == _currentSong) continue;
                var prev = _currentSong;
                _currentSong = now;
                try { CueChanged?.Invoke(prev, now); } catch (Exception ex) { Debug.LogException(ex, this); }
            }

            var spb = 0.5;
            var bpb = 4.0;
            if (_clock != null && _clock.TryGetPosition(out var pos) && pos.Bpm > 0)
            {
                spb = 60.0 / pos.Bpm;
                bpb = pos.BeatsPerBar;
            }
            _sm.Update(Time.unscaledDeltaTime, spb, bpb);
            if (_sm.TryConsumeSongChange(out var song, out var by) && !string.IsNullOrEmpty(song) && _music.GetCue(song) != null && IsPlaying)
            {
                var rule = new TransitionRule
                {
                    Timing = by?.SongTiming ?? MusicTiming.NextBar,
                    Mapping = by?.SongMapping ?? PositionMapping.KeepPosition,
                    EntryMarker = by?.EntryMarker,
                };
                _music.RequestCue(song, rule);
            }
            ApplyMix(false);
        }

        private void ApplyMix(bool force)
        {
            var player = MidiPlayer;
            if (player.Engine == null) return;
            var dt = Mathf.Max(0.02f, Time.unscaledDeltaTime * 1.5f);
            for (var i = 0; i < _channels.Length; i++)
            {
                var v = _sm.GetLayerVolume(i);
                foreach (var ch in _channels[i])
                {
                    if (!force && Mathf.Abs(_applied[ch] - v) < 0.002f) continue;
                    _applied[ch] = v;
                    if (force) player.SetChannelVolume(ch, v);
                    else player.FadeChannel(ch, v, dt);
                }
            }
            var tempo = _sm.TempoScale * _baseTempo;
            if (force || Math.Abs(tempo - _appliedTempo) > 1e-4)
            {
                _appliedTempo = tempo;
                player.TempoScale = (float)tempo;
            }
            if (force || _sm.Transpose != _appliedTranspose)
            {
                _appliedTranspose = _sm.Transpose;
                player.Transpose = _sm.Transpose;
            }
        }

        private void OnSmStateChanged(string prev, string now)
        {
            try
            {
                StateChanged?.Invoke(prev, now);
                onStateChanged.Invoke(now);
            }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }

        private void OnPlayerMarker(string marker)
        {
            try { MusicMarker?.Invoke(marker); } catch (Exception ex) { Debug.LogException(ex, this); }
        }
    }
}
