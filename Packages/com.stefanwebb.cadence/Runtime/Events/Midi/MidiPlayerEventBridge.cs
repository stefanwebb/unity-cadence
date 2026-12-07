// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using StefanWebb.Cadence.Midi;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// Connects a <see cref="MidiPlayer"/> to the Zero-Alloc Events bus: raises
    /// <see cref="MidiMarkerReached"/>, <see cref="MidiBeat"/>, <see cref="MidiSongFinished"/> and friends
    /// for the player's song events, and handles <see cref="PlayMidiRequest"/>,
    /// <see cref="StopMidiRequest"/>, <see cref="PauseMidiRequest"/>, <see cref="FadeMidiChannelRequest"/>,
    /// <see cref="MuteMidiChannelRequest"/> and <see cref="JumpMidiRequest"/> addressed to its
    /// <see cref="PlayerId"/> (or to everyone, with an empty id).
    /// <example>
    /// <code>
    /// EventBus.Raise(new PlayMidiRequest { PlayerId = "Music", Song = battleTheme, Timing = TransitionTiming.NextBar });
    /// EventBus.Raise(new FadeMidiChannelRequest { PlayerId = "Music", Channel = 4, TargetVolume = 1, Seconds = 2 });
    /// var sub = EventBus.SubscribeTo&lt;MidiMarkerReached&gt;((ref MidiMarkerReached e) => Debug.Log(e.Name));
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Events/MIDI Player Event Bridge")]
    [RequireComponent(typeof(MidiPlayer))]
    [DisallowMultipleComponent]
    public sealed class MidiPlayerEventBridge : MonoBehaviour
    {
        [Tooltip("Id used to address this player in requests and reported in events. Empty = the GameObject name.")]
        [SerializeField] private string playerId;

        [Tooltip("Raise MidiMarkerReached, MidiCuePointReached and MidiLyricReached.")]
        [SerializeField] private bool raiseMarkers = true;

        [Tooltip("Raise MidiBeat and MidiBarStarted (frequent).")]
        [SerializeField] private bool raiseBeats = true;

        [Tooltip("Raise MidiSongStarted, MidiSongLooped, MidiSongChanged and MidiSongFinished.")]
        [SerializeField] private bool raisePlaybackEvents = true;

        [Tooltip("Handle Play/Stop/Pause/Fade/Mute/Jump requests addressed to this player (can be toggled at runtime).")]
        [SerializeField] private bool handleRequests = true;

        private MidiPlayer _player;
        private string _id;
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();

        /// <summary>The id this bridge answers to.</summary>
        public string PlayerId
        {
            get => _id ?? (_id = string.IsNullOrEmpty(playerId) ? gameObject.name : playerId);
            set
            {
                playerId = value;
                _id = null;
            }
        }

        /// <summary>The bridged player.</summary>
        public MidiPlayer Player => _player != null ? _player : (_player = GetComponent<MidiPlayer>());

        /// <summary>Whether requests addressed to this player are handled. Takes effect immediately, also at runtime.</summary>
        public bool HandleRequests
        {
            get => handleRequests;
            set => handleRequests = value;
        }

        private void OnEnable()
        {
            _id = null;
            _player = GetComponent<MidiPlayer>();
            _player.SequencerEventRaised += OnSequencerEvent;
            // Always subscribed; each handler checks handleRequests, so toggling it at runtime works.
            _subscriptions.Add(EventBus.SubscribeTo<PlayMidiRequest>(OnPlay));
            _subscriptions.Add(EventBus.SubscribeTo<StopMidiRequest>(OnStop));
            _subscriptions.Add(EventBus.SubscribeTo<PauseMidiRequest>(OnPause));
            _subscriptions.Add(EventBus.SubscribeTo<FadeMidiChannelRequest>(OnFade));
            _subscriptions.Add(EventBus.SubscribeTo<MuteMidiChannelRequest>(OnMute));
            _subscriptions.Add(EventBus.SubscribeTo<JumpMidiRequest>(OnJump));
        }

        private void OnDisable()
        {
            if (_player != null) _player.SequencerEventRaised -= OnSequencerEvent;
            foreach (var s in _subscriptions) s.Dispose();
            _subscriptions.Clear();
        }

        private void OnValidate() => _id = null;

        private bool Matches(string id) => handleRequests && (string.IsNullOrEmpty(id) || id == PlayerId);

        private bool ValidTick(TransitionTiming timing, long tick, string request)
        {
            if (timing != TransitionTiming.AtTick || tick >= 0) return true;
            Debug.LogWarning($"[Cadence] {request} for '{PlayerId}' uses TransitionTiming.AtTick but Tick is {tick}; set Tick to the song position (>= 0). Request ignored.", this);
            return false;
        }

        // ---- Requests --------------------------------------------------------------------------

        private void OnPlay(ref PlayMidiRequest e)
        {
            if (!Matches(e.PlayerId)) return;
            if (e.Song == null) { _player.Play(); return; }
            if (e.Timing != TransitionTiming.Immediate && _player.IsPlaying)
            {
                if (!ValidTick(e.Timing, e.Tick, nameof(PlayMidiRequest))) return;
                _player.QueueSong(e.Song, e.Timing, 0, null, e.Timing == TransitionTiming.AtTick ? e.Tick : -1);
            }
            else _player.Play(e.Song);
        }

        private void OnStop(ref StopMidiRequest e)
        {
            if (Matches(e.PlayerId)) _player.Stop(e.Immediate);
        }

        private void OnPause(ref PauseMidiRequest e)
        {
            if (!Matches(e.PlayerId)) return;
            if (e.Paused) _player.Pause(); else _player.Resume();
        }

        private void OnFade(ref FadeMidiChannelRequest e)
        {
            if (Matches(e.PlayerId)) _player.FadeChannel(e.Channel, e.TargetVolume, e.Seconds);
        }

        private void OnMute(ref MuteMidiChannelRequest e)
        {
            if (Matches(e.PlayerId)) _player.SetChannelMute(e.Channel, e.Muted);
        }

        private void OnJump(ref JumpMidiRequest e)
        {
            if (!Matches(e.PlayerId) || string.IsNullOrEmpty(e.Marker)) return;
            if (!ValidTick(e.Timing, e.Tick, nameof(JumpMidiRequest))) return;
            var seq = _player.CurrentSequence;
            var engine = _player.Engine;
            if (seq == null || engine == null) return;
            var target = seq.FindMarker(e.Marker);
            if (target < 0) return;
            if (e.Timing == TransitionTiming.Immediate) engine.JumpTo(target);
            else engine.ScheduleJump(e.Timing, target, null, e.Timing == TransitionTiming.AtTick ? e.Tick : -1);
        }

        // ---- Notifications ---------------------------------------------------------------------

        private void OnSequencerEvent(SequencerEvent e)
        {
            var id = PlayerId;
            switch (e.Type)
            {
                case SequencerEventType.Marker:
                    if (raiseMarkers) EventBus.Raise(new MidiMarkerReached { Player = _player, PlayerId = id, Name = e.Text, Tick = e.Tick, Bar = e.Bar, Beat = e.Beat });
                    break;
                case SequencerEventType.CuePoint:
                    if (raiseMarkers) EventBus.Raise(new MidiCuePointReached { Player = _player, PlayerId = id, Text = e.Text, Tick = e.Tick });
                    break;
                case SequencerEventType.Lyric:
                    if (raiseMarkers) EventBus.Raise(new MidiLyricReached { Player = _player, PlayerId = id, Text = e.Text, Tick = e.Tick });
                    break;
                case SequencerEventType.Beat:
                    if (raiseBeats) EventBus.Raise(new MidiBeat { Player = _player, PlayerId = id, Bar = e.Bar, Beat = e.Beat, Tick = e.Tick });
                    break;
                case SequencerEventType.Bar:
                    if (raiseBeats) EventBus.Raise(new MidiBarStarted { Player = _player, PlayerId = id, Bar = e.Bar });
                    break;
                case SequencerEventType.Started:
                    if (raisePlaybackEvents) EventBus.Raise(new MidiSongStarted { Player = _player, PlayerId = id, Sequence = e.Sequence });
                    break;
                case SequencerEventType.Looped:
                    if (raisePlaybackEvents) EventBus.Raise(new MidiSongLooped { Player = _player, PlayerId = id, LoopCount = (int)e.Value });
                    break;
                case SequencerEventType.SequenceChanged:
                    if (raisePlaybackEvents) EventBus.Raise(new MidiSongChanged { Player = _player, PlayerId = id, Sequence = e.Sequence });
                    break;
                case SequencerEventType.Finished:
                    if (raisePlaybackEvents) EventBus.Raise(new MidiSongFinished { Player = _player, PlayerId = id, Sequence = e.Sequence });
                    break;
            }
        }
    }
}
