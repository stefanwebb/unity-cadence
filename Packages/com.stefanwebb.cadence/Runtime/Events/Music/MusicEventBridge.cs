// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// Connects a <see cref="MusicDirector"/> to the Zero-Alloc Events bus. Handles
    /// <see cref="SetMusicStateRequest"/>, <see cref="SetMusicParameterRequest"/>, <see cref="SetMusicHookRequest"/>,
    /// <see cref="PlayCueRequest"/>, <see cref="PlayStingerRequest"/>, <see cref="TriggerMusicCommandRequest"/> and
    /// <see cref="PlayMusicRequest"/>, and raises <see cref="MusicStateChanged"/>, <see cref="MusicCueChanged"/>,
    /// <see cref="MusicBeat"/>, <see cref="MusicBar"/>, <see cref="MusicMarker"/> and <see cref="MusicStingerPlayed"/>.
    /// <example>
    /// <code>
    /// EventBus.Raise(new SetMusicStateRequest { State = "Battle", Mode = MusicStateMode.Activate });
    /// EventBus.Raise(new SetMusicParameterRequest { Parameter = "danger", Value = 0.8f });
    /// EventBus.Raise(new PlayStingerRequest { StingerName = "ItemGet" });
    /// var sub = EventBus.SubscribeTo&lt;MusicBar&gt;((ref MusicBar e) =&gt; FlashLights());
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Events/Music Event Bridge")]
    [RequireComponent(typeof(MusicDirector))]
    [DisallowMultipleComponent]
    public sealed class MusicEventBridge : MonoBehaviour
    {
        [Tooltip("Handle music requests raised on the event bus (can be toggled at runtime).")]
        [SerializeField] private bool handleRequests = true;

        [Tooltip("Raise MusicStateChanged, MusicCueChanged, MusicMarker and MusicStingerPlayed.")]
        [SerializeField] private bool raiseNotifications = true;

        [Tooltip("Raise MusicBeat and MusicBar (frequent; needs a MusicClock, created if missing).")]
        [SerializeField] private bool raiseBeats = true;

        private MusicDirector _director;
        private MusicClock _clock;
        private readonly List<IDisposable> _subs = new List<IDisposable>();

        /// <summary>The bridged director.</summary>
        public MusicDirector Director => _director != null ? _director : (_director = GetComponent<MusicDirector>());

        /// <summary>Whether music requests raised on the bus are handled. Takes effect immediately, also at runtime.</summary>
        public bool HandleRequests
        {
            get => handleRequests;
            set => handleRequests = value;
        }

        /// <summary>
        /// Whether <see cref="MusicStateChanged"/>, <see cref="MusicCueChanged"/>, <see cref="MusicMarker"/> and
        /// <see cref="MusicStingerPlayed"/> are raised. Takes effect immediately, also at runtime.
        /// </summary>
        public bool RaiseNotifications
        {
            get => raiseNotifications;
            set => raiseNotifications = value;
        }

        /// <summary>
        /// Whether <see cref="MusicBeat"/> and <see cref="MusicBar"/> are raised. Takes effect immediately, also at
        /// runtime (turning it on adds a <see cref="MusicClock"/> if there is none).
        /// </summary>
        public bool RaiseBeats
        {
            get => raiseBeats;
            set
            {
                raiseBeats = value;
                if (value && isActiveAndEnabled) EnsureClock();
            }
        }

        private void OnEnable()
        {
            _director = GetComponent<MusicDirector>();
            // Always subscribed; each handler checks its toggle, so changing them at runtime works.
            _director.StateChanged += OnState;
            _director.CueChanged += OnCue;
            _director.MusicMarker += OnMarker;
            _director.StingerPlayed += OnStinger;
            if (raiseBeats) EnsureClock();
            _subs.Add(EventBus.SubscribeTo<SetMusicStateRequest>(OnSetState));
            _subs.Add(EventBus.SubscribeTo<SetMusicParameterRequest>(OnSetParameter));
            _subs.Add(EventBus.SubscribeTo<SetMusicHookRequest>(OnSetHook));
            _subs.Add(EventBus.SubscribeTo<PlayCueRequest>(OnPlayCue));
            _subs.Add(EventBus.SubscribeTo<PlayStingerRequest>(OnPlayStinger));
            _subs.Add(EventBus.SubscribeTo<TriggerMusicCommandRequest>(OnTrigger));
            _subs.Add(EventBus.SubscribeTo<PlayMusicRequest>(OnPlayMusic));
        }

        private void EnsureClock()
        {
            if (_clock != null) return;
            _clock = GetComponent<MusicClock>();
            if (_clock == null) _clock = gameObject.AddComponent<MusicClock>();
            _clock.Source = Director;
            _clock.BeatReached += OnBeat;
            _clock.BarReached += OnBar;
        }

        private void OnDisable()
        {
            if (_director != null)
            {
                _director.StateChanged -= OnState;
                _director.CueChanged -= OnCue;
                _director.MusicMarker -= OnMarker;
                _director.StingerPlayed -= OnStinger;
            }
            if (_clock != null)
            {
                _clock.BeatReached -= OnBeat;
                _clock.BarReached -= OnBar;
                _clock = null;
            }
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
        }

        // ---- Requests ---------------------------------------------------------------------------

        private void OnSetState(ref SetMusicStateRequest e)
        {
            if (!handleRequests) return;
            if (string.IsNullOrEmpty(e.State)) return;
            switch (e.Mode)
            {
                case MusicStateMode.Activate: _director.SetStateActive(e.State, true); break;
                case MusicStateMode.Deactivate: _director.SetStateActive(e.State, false); break;
                default: _director.SetState(e.State); break;
            }
        }

        private void OnSetParameter(ref SetMusicParameterRequest e)
        {
            if (!handleRequests) return;
            if (!string.IsNullOrEmpty(e.Parameter)) _director.SetParameter(e.Parameter, e.Value);
        }

        private void OnSetHook(ref SetMusicHookRequest e)
        {
            if (!handleRequests) return;
            if (!string.IsNullOrEmpty(e.Hook)) _director.SetHook(e.Hook, e.Value);
        }

        private void OnPlayCue(ref PlayCueRequest e)
        {
            if (!handleRequests) return;
            if (!string.IsNullOrEmpty(e.Cue)) _director.RequestCue(e.Cue);
        }

        private void OnPlayStinger(ref PlayStingerRequest e)
        {
            if (!handleRequests) return;
            if (e.Stinger != null) _director.PlayStinger(e.Stinger);
            else if (!string.IsNullOrEmpty(e.StingerName)) _director.PlayStinger(e.StingerName);
        }

        private void OnTrigger(ref TriggerMusicCommandRequest e)
        {
            if (!handleRequests) return;
            if (!string.IsNullOrEmpty(e.CommandId)) _director.Trigger(e.CommandId);
        }

        private void OnPlayMusic(ref PlayMusicRequest e)
        {
            if (!handleRequests) return;
            if (e.Stop)
            {
                _director.Stop(e.FadeSeconds);
                return;
            }
            if (!string.IsNullOrEmpty(e.Player)) _director.SwitchTo(e.Player);
            else _director.Play();
        }

        // ---- Notifications ----------------------------------------------------------------------

        private void OnState(string prev, string now)
        {
            if (raiseNotifications) EventBus.Raise(new MusicStateChanged { Previous = prev, Current = now });
        }

        private void OnCue(string prev, string now)
        {
            if (raiseNotifications) EventBus.Raise(new MusicCueChanged { Previous = prev, Current = now });
        }

        private void OnMarker(string name)
        {
            if (raiseNotifications) EventBus.Raise(new MusicMarker { Name = name });
        }

        private void OnStinger(MusicStinger s, double t)
        {
            if (raiseNotifications) EventBus.Raise(new MusicStingerPlayed { Stinger = s, DspTime = t });
        }

        private void OnBeat(MusicPosition p)
        {
            if (raiseBeats) EventBus.Raise(new MusicBeat { Bar = p.Bar, Beat = p.Beat, Bpm = (float)p.Bpm, Position = p });
        }

        private void OnBar(MusicPosition p)
        {
            if (raiseBeats) EventBus.Raise(new MusicBar { Bar = p.Bar, Position = p });
        }
    }
}
