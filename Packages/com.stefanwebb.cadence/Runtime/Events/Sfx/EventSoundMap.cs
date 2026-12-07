// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// A reusable asset listing game events and the sounds they trigger (event type → sound, with optional
    /// filters). Activate it by adding it to a <see cref="SoundEventTrigger"/>'s Maps list (active while that
    /// component is enabled), to the SoundManager's Global Event Sound Maps (active for the whole session), or
    /// from code with <see cref="Activate"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Event Sound Map", fileName = "New Event Sound Map", order = 1120)]
    public sealed class EventSoundMap : ScriptableObject
    {
        /// <summary>The event → sound rules.</summary>
        [Tooltip("Event → sound rules.")]
        public List<EventSoundBinding> bindings = new List<EventSoundBinding>();

        /// <summary>
        /// Subscribes every binding; dispose the result to unsubscribe. <paramref name="owner"/> is used for the
        /// transform-based position modes (null: those fall back to 2D).
        /// </summary>
        public IDisposable Activate(Transform owner)
        {
            var group = new SubscriptionGroup();
            foreach (var b in bindings)
            {
                var s = b?.Subscribe(owner, this);
                if (s != null) group.Items.Add(s);
            }
            return group;
        }

        internal sealed class SubscriptionGroup : IDisposable
        {
            public readonly List<IDisposable> Items = new List<IDisposable>();

            public void Dispose()
            {
                for (var i = 0; i < Items.Count; i++) Items[i].Dispose();
                Items.Clear();
            }
        }
    }
}
