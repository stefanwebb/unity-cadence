// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using StefanWebb.Sound.Music;
using UnityEngine;

namespace StefanWebb.Sound.Events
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
    [AddComponentMenu("Sonority/Events/Music Event Bridge")]
    [RequireComponent(typeof(MusicDirector))]
    [DisallowMultipleComponent]
    public sealed class MusicEventBridge : MonoBehaviour
    {
        [Tooltip("Handle music requests raised on the event bus.")]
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

        private void OnEnable()
        {
            _director = GetComponent<MusicDirector>();
            if (raiseNotifications)
            {
                _director.StateChanged += OnState;
                _director.CueChanged += OnCue;
                _director.MusicMarker += OnMarker;
                _director.StingerPlayed += OnStinger;
            }
            if (raiseBeats)
            {
                _clock = GetComponent<MusicClock>();
                if (_clock == null) _clock = gameObject.AddComponent<MusicClock>();
                _clock.Source = _director;
                _clock.BeatReached += OnBeat;
                _clock.BarReached += OnBar;
            }
            if (!handleRequests) return;
            _subs.Add(EventBus.SubscribeTo<SetMusicStateRequest>(OnSetState));
            _subs.Add(EventBus.SubscribeTo<SetMusicParameterRequest>(OnSetParameter));
            _subs.Add(EventBus.SubscribeTo<SetMusicHookRequest>(OnSetHook));
            _subs.Add(EventBus.SubscribeTo<PlayCueRequest>(OnPlayCue));
            _subs.Add(EventBus.SubscribeTo<PlayStingerRequest>(OnPlayStinger));
            _subs.Add(EventBus.SubscribeTo<TriggerMusicCommandRequest>(OnTrigger));
            _subs.Add(EventBus.SubscribeTo<PlayMusicRequest>(OnPlayMusic));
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
            }
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
        }

        // ---- Requests ---------------------------------------------------------------------------

        private void OnSetState(ref SetMusicStateRequest e)
        {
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
            if (!string.IsNullOrEmpty(e.Parameter)) _director.SetParameter(e.Parameter, e.Value);
        }

        private void OnSetHook(ref SetMusicHookRequest e)
        {
            if (!string.IsNullOrEmpty(e.Hook)) _director.SetHook(e.Hook, e.Value);
        }

        private void OnPlayCue(ref PlayCueRequest e)
        {
            if (!string.IsNullOrEmpty(e.Cue)) _director.RequestCue(e.Cue);
        }

        private void OnPlayStinger(ref PlayStingerRequest e)
        {
            if (e.Stinger != null) _director.PlayStinger(e.Stinger);
            else if (!string.IsNullOrEmpty(e.StingerName)) _director.PlayStinger(e.StingerName);
        }

        private void OnTrigger(ref TriggerMusicCommandRequest e)
        {
            if (!string.IsNullOrEmpty(e.CommandId)) _director.Trigger(e.CommandId);
        }

        private void OnPlayMusic(ref PlayMusicRequest e)
        {
            if (e.Stop)
            {
                _director.Stop(e.FadeSeconds);
                return;
            }
            if (!string.IsNullOrEmpty(e.Player)) _director.SwitchTo(e.Player);
            else _director.Play();
        }

        // ---- Notifications ----------------------------------------------------------------------

        private void OnState(string prev, string now) => EventBus.Raise(new MusicStateChanged { Previous = prev, Current = now });

        private void OnCue(string prev, string now) => EventBus.Raise(new MusicCueChanged { Previous = prev, Current = now });

        private void OnMarker(string name) => EventBus.Raise(new MusicMarker { Name = name });

        private void OnStinger(MusicStinger s, double t) => EventBus.Raise(new MusicStingerPlayed { Stinger = s, DspTime = t });

        private void OnBeat(MusicPosition p) => EventBus.Raise(new MusicBeat { Bar = p.Bar, Beat = p.Beat, Bpm = (float)p.Bpm, Position = p });

        private void OnBar(MusicPosition p) => EventBus.Raise(new MusicBar { Bar = p.Bar, Position = p });
    }
}
