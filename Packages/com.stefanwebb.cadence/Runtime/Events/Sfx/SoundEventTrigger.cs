// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// No-code "play a sound when a game event happens": pick event types from a dropdown of every
    /// <c>IEvent</c> struct in the project, assign sounds, optionally add field filters (e.g. PlayerId == 1).
    /// Subscribed while the component is enabled. Can also activate shared <see cref="EventSoundMap"/> assets.
    /// Transform-based position modes use this GameObject.
    /// </summary>
    [AddComponentMenu("Cadence/Sound Event Trigger")]
    public sealed class SoundEventTrigger : MonoBehaviour
    {
        [Tooltip("Event → sound rules.")]
        [SerializeField] private List<EventSoundBinding> bindings = new List<EventSoundBinding>();

        [Tooltip("Shared Event Sound Map assets to activate while this component is enabled.")]
        [SerializeField] private List<EventSoundMap> maps = new List<EventSoundMap>();

        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();

        /// <summary>The inline bindings (changes apply on the next enable or <see cref="Resubscribe"/>).</summary>
        public List<EventSoundBinding> Bindings => bindings;

        /// <summary>The maps (changes apply on the next enable or <see cref="Resubscribe"/>).</summary>
        public List<EventSoundMap> Maps => maps;

        /// <summary>Re-applies bindings and maps after changing them at runtime.</summary>
        public void Resubscribe()
        {
            Unsubscribe();
            if (isActiveAndEnabled) Subscribe();
        }

        private void OnEnable() => Subscribe();
        private void OnDisable() => Unsubscribe();

        private void Subscribe()
        {
            foreach (var b in bindings)
            {
                var s = b?.Subscribe(transform, this);
                if (s != null) _subscriptions.Add(s);
            }
            foreach (var m in maps)
                if (m != null) _subscriptions.Add(m.Activate(transform));
        }

        private void Unsubscribe()
        {
            for (var i = 0; i < _subscriptions.Count; i++) _subscriptions[i].Dispose();
            _subscriptions.Clear();
        }
    }
}
