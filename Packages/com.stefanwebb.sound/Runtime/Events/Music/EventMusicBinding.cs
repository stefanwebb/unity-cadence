// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using UnityEngine;
using UnityEngine.Scripting;

namespace StefanWebb.Sound.Events
{
    /// <summary>What an <see cref="EventMusicBinding"/> does to the music.</summary>
    public enum MusicEventAction
    {
        /// <summary>Set the base state to <see cref="EventMusicBinding.target"/>.</summary>
        SetState,
        /// <summary>Activate the overlay state <see cref="EventMusicBinding.target"/>.</summary>
        ActivateState,
        /// <summary>Deactivate the overlay state <see cref="EventMusicBinding.target"/>.</summary>
        DeactivateState,
        /// <summary>Set parameter <see cref="EventMusicBinding.target"/> to <see cref="EventMusicBinding.value"/>.</summary>
        SetParameter,
        /// <summary>Set parameter <see cref="EventMusicBinding.target"/> from the event's numeric member <see cref="EventMusicBinding.valueMember"/>.</summary>
        SetParameterFromEvent,
        /// <summary>Set hook <see cref="EventMusicBinding.target"/> to (int)<see cref="EventMusicBinding.value"/>.</summary>
        SetHook,
        /// <summary>Request cue / segment <see cref="EventMusicBinding.target"/>.</summary>
        RequestCue,
        /// <summary>Play <see cref="EventMusicBinding.stinger"/> (or the library stinger named <see cref="EventMusicBinding.target"/>).</summary>
        PlayStinger,
        /// <summary>Trigger the command <see cref="EventMusicBinding.target"/>.</summary>
        TriggerCommand,
        /// <summary>Stop the music (fading over <see cref="EventMusicBinding.value"/> seconds).</summary>
        StopMusic,
    }

    /// <summary>
    /// "When game event X is raised (and its fields match), change the music": e.g. <c>EnemySpotted</c> →
    /// activate state Battle, <c>EnemiesCleared</c> → deactivate Battle, <c>PlayerHealthChanged</c> → parameter
    /// "danger" from the event's <c>Danger</c> field. The event type is picked from a dropdown of every
    /// <see cref="IEvent"/> struct in the project. Used by <see cref="MusicEventMap"/>.
    /// </summary>
    [Serializable]
    public sealed class EventMusicBinding
    {
        /// <summary>The game event type.</summary>
        [Tooltip("The game event that changes the music.")]
        public EventTypeReference eventType = new EventTypeReference();

        /// <summary>Conditions on the event's fields; all must match.</summary>
        [Tooltip("Conditions on the event's fields; all must match.")]
        public List<EventFieldFilter> filters = new List<EventFieldFilter>();

        /// <summary>What to do.</summary>
        public MusicEventAction action = MusicEventAction.ActivateState;

        /// <summary>State, parameter, hook, cue, command or stinger name.</summary>
        [Tooltip("State, parameter, hook, cue, command or stinger name.")]
        public string target;

        /// <summary>Parameter / hook value or fade seconds.</summary>
        [Tooltip("Parameter or hook value; fade seconds for Stop Music.")]
        public float value = 1f;

        /// <summary>Numeric member of the event read by <see cref="MusicEventAction.SetParameterFromEvent"/>.</summary>
        [Tooltip("For Set Parameter From Event: a numeric public field/property of the event.")]
        public string valueMember;

        /// <summary>Stinger for <see cref="MusicEventAction.PlayStinger"/>.</summary>
        public MusicStinger stinger;

        /// <summary>
        /// Subscribes the binding; dispose the result to unsubscribe. Returns null (with a warning) if the event type
        /// is invalid, or null (with an error) if a filter is invalid: a broken filter disables the rule rather than
        /// letting it fire for every event.
        /// </summary>
        public IDisposable Subscribe(Func<MusicDirector> director, UnityEngine.Object context = null)
        {
            var t = eventType != null ? eventType.Type : null;
            if (!EventTypeReference.IsEventType(t))
            {
                if (eventType != null && eventType.HasValue)
                    Debug.LogWarning($"[Sonority] Event type '{eventType.TypeName}' was not found or is not an IEvent struct; music binding ignored.", context);
                return null;
            }
            try
            {
                var relayType = typeof(EventMusicRelay<>).MakeGenericType(t);
                var relay = (IEventMusicRelay)Activator.CreateInstance(relayType, this, director, context);
                if (relay.IsSubscribed) return relay;
                return null; // a filter failed to compile; the relay logged the error and did not subscribe
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Sonority] Could not subscribe music binding to '{t.Name}': {ex.Message}", context);
                return null;
            }
        }

        internal void Apply(MusicDirector d, float eventValue)
        {
            if (d == null) return;
            switch (action)
            {
                case MusicEventAction.SetState: d.SetState(target); break;
                case MusicEventAction.ActivateState: d.SetStateActive(target, true); break;
                case MusicEventAction.DeactivateState: d.SetStateActive(target, false); break;
                case MusicEventAction.SetParameter: d.SetParameter(target, value); break;
                case MusicEventAction.SetParameterFromEvent: d.SetParameter(target, eventValue); break;
                case MusicEventAction.SetHook: d.SetHook(target, Mathf.RoundToInt(value)); break;
                case MusicEventAction.RequestCue: d.RequestCue(target); break;
                case MusicEventAction.PlayStinger:
                    if (stinger != null) d.PlayStinger(stinger);
                    else if (!string.IsNullOrEmpty(target)) d.PlayStinger(target);
                    break;
                case MusicEventAction.TriggerCommand: d.Trigger(target); break;
                case MusicEventAction.StopMusic: d.Stop(value); break;
            }
        }
    }

    internal interface IEventMusicRelay : IDisposable
    {
        bool IsSubscribed { get; }
    }

    /// <summary>Typed, non-boxing subscription for one <see cref="EventMusicBinding"/>.</summary>
    [Preserve]
    internal sealed class EventMusicRelay<TEvent> : IEventMusicRelay where TEvent : struct, IEvent
    {
        private readonly EventMusicBinding _binding;
        private readonly Func<MusicDirector> _director;
        private readonly EventFilter<TEvent>[] _filters;
        private readonly EventMemberReader<TEvent, float> _float;
        private readonly EventMemberReader<TEvent, int> _int;
        private readonly EventMemberReader<TEvent, double> _double;
        private IDisposable _subscription;

        [Preserve]
        public EventMusicRelay(EventMusicBinding binding, Func<MusicDirector> director, UnityEngine.Object context)
        {
            _binding = binding;
            _director = director;
            var list = new List<EventFilter<TEvent>>();
            if (binding.filters != null)
                foreach (var f in binding.filters)
                {
                    if (!EventFilter<TEvent>.TryCompile(f, out var compiled, out var error))
                    {
                        Debug.LogError($"[Sonority] Event music binding '{typeof(TEvent).Name}' → {binding.action} '{binding.target}' is DISABLED because its filter on " +
                                       $"member '{f.member}' is invalid: {error} Fix the filter (or remove it) to enable the binding.", context);
                        _filters = Array.Empty<EventFilter<TEvent>>();
                        return; // not subscribed: never fire unfiltered
                    }
                    if (compiled != null) list.Add(compiled);
                }
            _filters = list.ToArray();
            if (binding.action == MusicEventAction.SetParameterFromEvent && !string.IsNullOrEmpty(binding.valueMember))
            {
                var m = EventMembers.FindMember(typeof(TEvent), binding.valueMember);
                var mt = m != null ? EventMembers.GetMemberType(m) : null;
                if (mt == typeof(float)) _float = EventMembers.CreateReader<TEvent, float>(binding.valueMember);
                else if (mt == typeof(int)) _int = EventMembers.CreateReader<TEvent, int>(binding.valueMember);
                else if (mt == typeof(double)) _double = EventMembers.CreateReader<TEvent, double>(binding.valueMember);
                else Debug.LogWarning($"[Sonority] '{typeof(TEvent).Name}.{binding.valueMember}' is not a float, int or double member.", context);
            }
            _subscription = EventBus.SubscribeTo<TEvent>(OnEvent);
        }

        /// <summary>False if a filter was invalid and the binding did not subscribe.</summary>
        public bool IsSubscribed => _subscription != null;

        private void OnEvent(ref TEvent e)
        {
            for (var i = 0; i < _filters.Length; i++) if (!_filters[i].Match(ref e)) return;
            var v = _binding.value;
            if (_float != null) v = _float.Read(ref e);
            else if (_int != null) v = _int.Read(ref e);
            else if (_double != null) v = (float)_double.Read(ref e);
            _binding.Apply(_director(), v);
        }

        public void Dispose()
        {
            _subscription?.Dispose();
            _subscription = null;
        }
    }
}
