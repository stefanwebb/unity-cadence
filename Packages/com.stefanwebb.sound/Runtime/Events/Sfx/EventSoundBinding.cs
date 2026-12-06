// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using UnityEngine;
using UnityEngine.Scripting;

namespace StefanWebb.Sound.Events
{
    /// <summary>
    /// "When event type X is raised (and the filters match), play sound Y" — the designer-facing rule used by
    /// <see cref="SoundEventTrigger"/> and <see cref="EventSoundMap"/>. The event type is picked from a searchable
    /// dropdown of every <see cref="IEvent"/> struct in the project.
    /// </summary>
    [Serializable]
    public sealed class EventSoundBinding
    {
        /// <summary>The game event type that triggers the sound.</summary>
        [Tooltip("The game event that triggers the sound.")]
        public EventTypeReference eventType = new EventTypeReference();

        /// <summary>The sound to play.</summary>
        [Tooltip("The sound to play.")]
        public SoundEvent sound;

        /// <summary>Where the sound plays.</summary>
        [Tooltip("Where the sound plays. Event Position uses IPositionalEvent or a Vector3 'Position' member of the event.")]
        public SoundPositionMode position = SoundPositionMode.EventPosition;

        /// <summary>Volume multiplier.</summary>
        [Range(0f, 2f)] public float volume = 1f;

        /// <summary>Pitch multiplier.</summary>
        [Range(0.1f, 3f)] public float pitch = 1f;

        /// <summary>
        /// All filters must match for the sound to play. A filter with an empty member is ignored; a filter that is
        /// invalid (unknown member, unsupported type, unparsable value) disables the whole binding.
        /// </summary>
        [Tooltip("Conditions on the event's fields; all must match. An invalid filter disables the binding (an error is logged).")]
        public List<EventFieldFilter> filters = new List<EventFieldFilter>();

        /// <summary>
        /// Subscribes this binding to the event bus. <paramref name="owner"/> is used for the transform-based
        /// position modes (null: they fall back to 2D). Returns null (with a warning) if the event type is invalid.
        /// If a filter cannot be compiled the binding is <b>disabled</b>: an error naming the event type and member
        /// is logged once and null is returned, so the sound never plays unfiltered.
        /// Dispose the result to unsubscribe.
        /// </summary>
        public IDisposable Subscribe(Transform owner, UnityEngine.Object context = null)
        {
            var t = eventType != null ? eventType.Type : null;
            if (!EventTypeReference.IsEventType(t))
            {
                if (eventType != null && eventType.HasValue)
                    Debug.LogWarning($"[Sonority] Event type '{eventType.TypeName}' was not found or is not an IEvent struct; binding ignored.", context);
                return null;
            }
            try
            {
                var relayType = typeof(EventSoundRelay<>).MakeGenericType(t);
                var relay = (IEventSoundRelay)Activator.CreateInstance(relayType, this, owner, context);
                if (relay.IsSubscribed) return relay;
                return null; // a filter failed to compile; the relay logged the error and did not subscribe
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Sonority] Could not subscribe to '{t.Name}': {ex.Message}", context);
                return null;
            }
        }
    }

    internal interface IEventSoundRelay : IDisposable
    {
        bool IsSubscribed { get; }
    }

    /// <summary>
    /// Subscribes one <see cref="EventSoundBinding"/> to <typeparamref name="TEvent"/> through a typed <c>ref</c>
    /// handler (created once with MakeGenericType), so raising the event never boxes it.
    /// </summary>
    [Preserve]
    internal sealed class EventSoundRelay<TEvent> : IEventSoundRelay where TEvent : struct, IEvent
    {
        private readonly EventSoundBinding _binding;
        private readonly Transform _owner;
        private readonly EventFilter<TEvent>[] _filters;
        private readonly EventBus.EventHandler<TEvent> _handler;
        private IDisposable _subscription;

        [Preserve]
        public EventSoundRelay(EventSoundBinding binding, Transform owner, UnityEngine.Object context)
        {
            _binding = binding;
            _owner = owner;
            var list = new List<EventFilter<TEvent>>();
            if (binding.filters != null)
                foreach (var f in binding.filters)
                {
                    if (!EventFilter<TEvent>.TryCompile(f, out var compiled, out var error))
                    {
                        var sound = binding.sound != null ? binding.sound.name : "(no sound)";
                        Debug.LogError($"[Sonority] Event sound binding '{typeof(TEvent).Name}' → '{sound}' is DISABLED because its filter on " +
                                       $"member '{f.member}' is invalid: {error} Fix the filter (or remove it) to enable the binding.", context);
                        _filters = Array.Empty<EventFilter<TEvent>>();
                        return; // not subscribed: never fire unfiltered
                    }
                    if (compiled != null) list.Add(compiled);
                }
            _filters = list.ToArray();
            _handler = OnEvent;
            _subscription = EventBus.SubscribeTo(_handler);
        }

        public bool IsSubscribed => _subscription != null;

        private void OnEvent(ref TEvent e)
        {
            for (var i = 0; i < _filters.Length; i++) if (!_filters[i].Match(ref e)) return;
            var sound = _binding.sound;
            if (sound == null) return;
            var mgr = SoundManager.Instance;
            if (mgr == null) return;
            var hasOwner = _owner != null;
            switch (_binding.position)
            {
                case SoundPositionMode.AtThisTransform:
                    if (hasOwner) mgr.Play(sound, _owner.position, _binding.volume, _binding.pitch);
                    else mgr.Play(sound, _binding.volume, _binding.pitch);
                    break;
                case SoundPositionMode.FollowThisTransform:
                    if (hasOwner) mgr.Play(sound, _owner, _binding.volume, _binding.pitch);
                    else mgr.Play(sound, _binding.volume, _binding.pitch);
                    break;
                case SoundPositionMode.NonPositional:
                    mgr.Play(sound, _binding.volume, _binding.pitch);
                    break;
                case SoundPositionMode.UI:
                    mgr.PlayUI(sound, _binding.volume, _binding.pitch);
                    break;
                default:
                    if (EventPosition<TEvent>.TryGet(ref e, out var p)) mgr.Play(sound, p, _binding.volume, _binding.pitch);
                    else if (hasOwner) mgr.Play(sound, _owner.position, _binding.volume, _binding.pitch);
                    else mgr.Play(sound, _binding.volume, _binding.pitch);
                    break;
            }
        }

        public void Dispose()
        {
            _subscription?.Dispose();
            _subscription = null;
        }
    }
}
