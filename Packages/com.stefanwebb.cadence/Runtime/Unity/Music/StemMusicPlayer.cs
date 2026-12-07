// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Events;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Adaptive music from audio files: plays the time-aligned stems of a <see cref="StemMusicSet"/> in sync on
    /// the DSP clock (<c>AudioSource.PlayScheduled</c>), fades layers with the same states and parameters as
    /// the MIDI layered player (<see cref="MusicStateProfile"/>), and re-sequences segments horizontally
    /// (intro → loops → transitions → outro) at the next beat, bar, decision bar or segment end, with
    /// sample-accurate hard cuts or crossfades, lead-ins and overlapping tails.
    /// <example>
    /// <code>
    /// var stems = GetComponent&lt;StemMusicPlayer&gt;();
    /// stems.Play();                               // initial segment, initial state
    /// stems.SetState("Riding");                   // fades the riding stem in
    /// stems.SetParameter("danger", 0.8f);         // danger stem follows its curve
    /// stems.RequestSegment("Battle");             // via the table: e.g. at the next bar through "ToBattle"
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Music/Stem Music Player")]
    [DisallowMultipleComponent]
    public sealed class StemMusicPlayer : MonoBehaviour, IMusicPlayer
    {
        private sealed class Voice
        {
            public AudioSource Source;
            public int Instance, Layer, Segment;
            public bool Busy;
            public double Start, End;
            public double FadeInStart, FadeInLength;
            public double FadeOutStart = double.MaxValue, FadeOutLength;
        }

        [Tooltip("Segments and transitions.")]
        [SerializeField] private StemMusicSet music;

        [Tooltip("Layers, states and parameters (layer names match the stems' layers). Optional: without it every stem plays at full volume.")]
        [SerializeField] private MusicStateProfile profile;

        [Tooltip("Start on Start.")]
        [SerializeField] private bool playOnStart = true;

        [Tooltip("Output volume.")]
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        [Tooltip("Bus whose volume, mute and ducking apply (usually Music).")]
        [SerializeField] private SoundBus bus;

        [Tooltip("Optional mixer group for the stem sources (else the bus's).")]
        [SerializeField] private AudioMixerGroup outputGroup;

        [Tooltip("Seconds between a request and the earliest scheduled audio (DSP buffer headroom).")]
        [SerializeField, Range(0.02f, 0.5f)] private float scheduleLead = 0.1f;

        [Tooltip("The segment changed (new segment name).")]
        [SerializeField] private UnityEvent<string> onSegmentChanged = new UnityEvent<string>();

        private SegmentScheduler _sched;
        private MusicStateMachine _sm;
        private readonly List<StemSegmentDefinition> _defs = new List<StemSegmentDefinition>();
        private readonly List<string> _layerNames = new List<string>();
        private int[] _layerToSm = Array.Empty<int>();
        private readonly List<Voice> _voices = new List<Voice>();
        private Transform _voiceRoot;
        private int _currentSegment = -1;
        private readonly List<MusicState> _overlays = new List<MusicState>();
        private readonly List<string> _paramNames = new List<string>();

        /// <inheritdoc/>
        public event Action<string, string> StateChanged;

        /// <inheritdoc/>
        public event Action<string, string> CueChanged;

        /// <inheritdoc/>
        public event Action<string> MusicMarker;

        /// <summary>The music set. Assign before playing (or call <see cref="Rebuild"/>).</summary>
        public StemMusicSet Music
        {
            get => music;
            set { music = value; if (_sched != null) Rebuild(); }
        }

        /// <summary>The state profile.</summary>
        public MusicStateProfile Profile
        {
            get => profile;
            set { profile = value; if (_sched != null) Rebuild(); }
        }

        /// <summary>Output volume.</summary>
        public float Volume { get => volume; set => volume = Mathf.Clamp01(value); }

        /// <summary>The scheduler (segment timing logic).</summary>
        public SegmentScheduler Scheduler => _sched;

        /// <summary>The state machine.</summary>
        public MusicStateMachine StateMachine => _sm;

        /// <inheritdoc/>
        public string PlayerName => name;

        /// <inheritdoc/>
        public bool IsPlaying => _sched != null && _sched.IsActive;

        /// <inheritdoc/>
        public string CurrentStateName => _sm?.CurrentStateName;

        /// <inheritdoc/>
        public string CurrentCueName => _currentSegment >= 0 && _currentSegment < _defs.Count ? _defs[_currentSegment].name : null;

        /// <summary>UnityEvent: segment changed.</summary>
        public UnityEvent<string> OnSegmentChanged => onSegmentChanged;

        // ---- API ------------------------------------------------------------------------------

        /// <summary>Starts the initial segment (or the profile's default song / segment).</summary>
        public void Play()
        {
            EnsureBuilt();
            var seg = _sm != null && !string.IsNullOrEmpty(_sm.Song) && _sched.IndexOf(_sm.Song) >= 0 ? _sm.Song : music != null ? music.InitialSegment : null;
            Play(seg);
        }

        /// <summary>Starts a segment now (hard), at the next possible moment.</summary>
        public void Play(string segment)
        {
            EnsureBuilt();
            var i = _sched.IndexOf(segment);
            if (i < 0)
            {
                Debug.LogWarning($"[Cadence] {name}: no segment '{segment}'.", this);
                return;
            }
            _sm?.TryConsumeSongChange(out _, out _);
            _sched.Start(i, AudioSettings.dspTime);
            Pump();
        }

        /// <summary>Stops the music, fading out over <paramref name="fadeSeconds"/>.</summary>
        public void Stop(float fadeSeconds = 0.5f)
        {
            if (_sched == null) return;
            _sched.Stop(AudioSettings.dspTime, fadeSeconds);
            Pump();
        }

        /// <summary>Requests a segment through the transitions table. Returns the DSP time its music starts (−1 if unknown).</summary>
        public double RequestSegment(string segment)
        {
            EnsureBuilt();
            var i = _sched.IndexOf(segment);
            if (i < 0) return -1;
            var t = _sched.Request(i, AudioSettings.dspTime);
            Pump();
            return t;
        }

        /// <summary>Requests a segment with explicit timing and crossfade (no bridge).</summary>
        public double RequestSegment(string segment, MusicTiming timing, float crossfadeSeconds = 0f, PositionMapping mapping = PositionMapping.Start)
        {
            EnsureBuilt();
            var i = _sched.IndexOf(segment);
            if (i < 0) return -1;
            var t = _sched.Request(i, AudioSettings.dspTime, new TransitionRule { Timing = timing, CrossfadeSeconds = crossfadeSeconds, Mapping = mapping });
            Pump();
            return t;
        }

        /// <inheritdoc/>
        public bool RequestCue(string cue) => RequestSegment(cue) >= 0 || (_sched != null && _sched.IndexOf(cue) >= 0);

        /// <inheritdoc/>
        public bool SetState(string state)
        {
            EnsureBuilt();
            return _sm != null && _sm.SetState(state);
        }

        /// <inheritdoc/>
        public bool SetStateActive(string state, bool active)
        {
            EnsureBuilt();
            return _sm != null && _sm.SetStateActive(state, active);
        }

        /// <inheritdoc/>
        public void SetParameter(string parameter, float value)
        {
            EnsureBuilt();
            _sm?.SetParameter(parameter, value);
        }

        /// <inheritdoc/>
        public float GetParameter(string parameter) => _sm?.GetParameter(parameter) ?? 0f;

        void IMusicPlayer.SetHook(string hook, int value) { }

        bool IMusicPlayer.Trigger(string commandId) => false;

        /// <inheritdoc/>
        public void SetOutputBus(SoundBus outputBus)
        {
            bus = outputBus;
            var group = outputGroup != null ? outputGroup : bus != null ? bus.ResolveMixerGroup() : null;
            foreach (var v in _voices) v.Source.outputAudioMixerGroup = group;
        }

        /// <summary>A layer's current volume from the state machine (1 without a profile).</summary>
        public float GetLayerVolume(string layer)
        {
            if (_sm == null) return 1f;
            var i = _sm.IndexOfLayer(layer);
            return i < 0 ? 1f : _sm.GetLayerVolume(i);
        }

        /// <summary>Recreates the scheduler and state machine (stops playback).</summary>
        public void Rebuild()
        {
            foreach (var v in _voices) { v.Source.Stop(); v.Busy = false; }
            _defs.Clear();
            if (music != null) foreach (var s in music.Segments) if (s != null) _defs.Add(s);
            _sched = music != null ? music.CreateScheduler() : new SegmentScheduler(null);
            _sched.MinLeadTime = scheduleLead;
            _sched.ScheduleAhead = Math.Max(0.25, scheduleLead * 3);
            if (_sm != null) _sm.StateChanged -= OnSmStateChanged;
            _sm = profile != null ? profile.CreateStateMachine() : null;
            if (_sm != null) _sm.StateChanged += OnSmStateChanged;
            _layerNames.Clear();
            if (music != null) music.GetLayers(_layerNames);
            _layerToSm = new int[_layerNames.Count];
            for (var i = 0; i < _layerNames.Count; i++) _layerToSm[i] = _sm?.IndexOfLayer(_layerNames[i]) ?? -1;
            _currentSegment = -1;
        }

        // ---- Clock ----------------------------------------------------------------------------

        /// <inheritdoc/>
        public bool TryGetMusicPosition(out MusicPosition position)
        {
            if (_sched == null) { position = default; return false; }
            position = _sched.PositionAt(AudioSettings.dspTime);
            return position.IsPlaying;
        }

        /// <inheritdoc/>
        public double GetDspTimeOf(MusicTiming timing) => _sched?.NextBoundary(AudioSettings.dspTime, timing) ?? -1;

        /// <inheritdoc/>
        public void GetDebugInfo(MusicDebugInfo info)
        {
            info.Clear();
            info.Kind = "Stems";
            if (_sched == null) return;
            info.Cue = CurrentCueName;
            if (_sched.PendingSegment >= 0 && _sched.PendingSegment < _defs.Count)
            {
                info.PendingCue = _defs[_sched.PendingSegment].name;
                info.PendingWhen = $"in {Math.Max(0, _sched.PendingTime - AudioSettings.dspTime):0.00} s";
            }
            foreach (var d in _defs) info.Cues.Add(d.name);
            if (_sm != null)
            {
                info.State = _sm.CurrentStateName;
                _sm.GetActiveOverlays(_overlays);
                foreach (var s in _overlays) info.ActiveStates.Add(s.Name);
                if (_sm.BaseState != null) info.ActiveStates.Add(_sm.BaseState + " (base)");
                foreach (var s in _sm.States) info.States.Add(s.Name);
                for (var i = 0; i < _sm.Layers.Count; i++)
                    info.Layers.Add(new MusicDebugInfo.Layer { Name = _sm.Layers[i].Name, Volume = _sm.GetLayerVolume(i), Target = _sm.GetLayerTarget(i) });
                _sm.GetParameterNames(_paramNames);
                foreach (var p in _paramNames)
                {
                    var def = profile != null ? profile.FindParameter(p) : null;
                    info.Parameters.Add(new MusicDebugInfo.Parameter { Name = p, Value = _sm.GetParameter(p), Min = def?.min ?? 0f, Max = def?.max ?? 1f });
                }
            }
        }

        // ---- Lifecycle ------------------------------------------------------------------------

        private void OnEnable() => EnsureBuilt();

        private void OnDisable()
        {
            foreach (var v in _voices) { if (v.Source != null) v.Source.Stop(); v.Busy = false; }
            _sched = null;
        }

        private void Start()
        {
            if (playOnStart && music != null) Play();
        }

        private void EnsureBuilt()
        {
            if (_sched == null) Rebuild();
        }

        private void Update()
        {
            if (_sched == null) return;
            var dsp = AudioSettings.dspTime;
            if (_sm != null)
            {
                var pos = _sched.PositionAt(dsp);
                var spb = pos.Bpm > 0 ? 60.0 / pos.Bpm : 0.5;
                _sm.Update(Time.unscaledDeltaTime, spb, pos.BeatsPerBar > 0 ? pos.BeatsPerBar : 4);
                if (_sm.TryConsumeSongChange(out var song, out _) && !string.IsNullOrEmpty(song) && _sched.IsActive) RequestSegment(song);
            }
            Pump();

            // Segment change notifications.
            var cur = _sched.CurrentSegmentAt(dsp);
            if (cur != _currentSegment)
            {
                var prev = CurrentCueName;
                _currentSegment = cur;
                var now = CurrentCueName;
                try
                {
                    CueChanged?.Invoke(prev, now);
                    if (now != null)
                    {
                        MusicMarker?.Invoke(now);
                        onSegmentChanged.Invoke(now);
                    }
                }
                catch (Exception ex) { Debug.LogException(ex, this); }
            }

            // Volumes: master × bus × layer × fades.
            if (bus != null) bus.MarkActive();
            var master = volume * SoundBus.GetEffectiveVolume(bus);
            for (var i = 0; i < _voices.Count; i++)
            {
                var v = _voices[i];
                if (!v.Busy) continue;
                if (dsp > v.End + 0.05)
                {
                    v.Busy = false;
                    v.Source.Stop();
                    continue;
                }
                var layer = 1f;
                if (_sm != null && v.Layer >= 0 && v.Layer < _layerToSm.Length && _layerToSm[v.Layer] >= 0) layer = _sm.GetLayerVolume(_layerToSm[v.Layer]);
                var fade = 1.0;
                if (v.FadeInLength > 0 && dsp < v.FadeInStart + v.FadeInLength) fade *= Math.Max(0, (dsp - v.FadeInStart) / v.FadeInLength);
                if (dsp > v.FadeOutStart) fade *= v.FadeOutLength > 0 ? Math.Max(0, 1 - (dsp - v.FadeOutStart) / v.FadeOutLength) : 0;
                v.Source.volume = master * layer * (float)fade;
            }
        }

        /// <summary>Executes the scheduler's pending instructions.</summary>
        private void Pump()
        {
            while (_sched.TryDequeue(out var e))
            {
                switch (e.Type)
                {
                    case SegmentEventType.Play: PlayInstance(e); break;
                    case SegmentEventType.Stop:
                        foreach (var v in _voices)
                        {
                            if (!v.Busy || v.Instance != e.Instance) continue;
                            if (e.FadeSeconds <= 0)
                            {
                                v.Source.SetScheduledEndTime(e.Time);
                                v.End = Math.Min(v.End, e.Time);
                                v.FadeOutStart = double.MaxValue;
                            }
                            else
                            {
                                v.FadeOutStart = e.Time;
                                v.FadeOutLength = e.FadeSeconds;
                                v.Source.SetScheduledEndTime(e.Time + e.FadeSeconds);
                                v.End = Math.Min(v.End, e.Time + e.FadeSeconds);
                            }
                        }
                        break;
                    case SegmentEventType.Cancel:
                        foreach (var v in _voices)
                        {
                            if (!v.Busy || v.Instance != e.Instance) continue;
                            v.Source.Stop();
                            v.Busy = false;
                        }
                        break;
                }
            }
        }

        private void PlayInstance(SegmentEvent e)
        {
            if (e.Segment < 0 || e.Segment >= _defs.Count) return;
            var def = _defs[e.Segment];
            if (def.stems == null) return;
            foreach (var stem in def.stems)
            {
                if (stem == null || stem.clip == null) continue;
                var v = GetVoice();
                var clip = stem.clip;
                v.Instance = e.Instance;
                v.Segment = e.Segment;
                v.Layer = _layerNames.FindIndex(l => string.Equals(l, stem.layer, StringComparison.OrdinalIgnoreCase));
                v.Busy = true;
                v.Start = e.Time;
                v.End = e.Time + Math.Max(0, clip.length - e.ClipOffset);
                v.FadeInStart = e.Time;
                v.FadeInLength = e.FadeSeconds;
                v.FadeOutStart = double.MaxValue;
                v.FadeOutLength = 0;
                var src = v.Source;
                src.Stop();
                src.clip = clip;
                src.timeSamples = Mathf.Clamp((int)Math.Round(e.ClipOffset * clip.frequency), 0, Math.Max(0, clip.samples - 1));
                src.volume = e.FadeSeconds > 0 ? 0f : volume * SoundBus.GetEffectiveVolume(bus);
                src.PlayScheduled(e.Time);
            }
        }

        private Voice GetVoice()
        {
            foreach (var v in _voices) if (!v.Busy) return v;
            if (_voiceRoot == null)
            {
                var go = new GameObject("Stem Voices") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                _voiceRoot = go.transform;
            }
            var src = _voiceRoot.gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.priority = 0;
            src.outputAudioMixerGroup = outputGroup != null ? outputGroup : bus != null ? bus.ResolveMixerGroup() : null;
            var voice = new Voice { Source = src };
            _voices.Add(voice);
            return voice;
        }

        private void OnSmStateChanged(string prev, string now)
        {
            try { StateChanged?.Invoke(prev, now); } catch (Exception ex) { Debug.LogException(ex, this); }
        }
    }
}
