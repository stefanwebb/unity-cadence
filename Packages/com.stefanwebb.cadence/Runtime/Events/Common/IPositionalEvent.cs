// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// Optional interface for game event structs that happen at a place. Sounds bound to such events
    /// (<see cref="SoundOnEvent{TEvent}"/>, <see cref="SoundEventTrigger"/>, <see cref="EventSoundMap"/>) play at
    /// <see cref="Position"/>. Implementing it is the fastest, allocation-free way to expose a position; a public
    /// <c>Vector3 Position</c> property or field also works without the interface.
    /// </summary>
    /// <example><code>
    /// public struct EnemyKilled : IEvent, IPositionalEvent
    /// {
    ///     public Vector3 Where;
    ///     public Vector3 Position => Where;
    /// }
    /// </code></example>
    public interface IPositionalEvent
    {
        /// <summary>World position where the event happened.</summary>
        Vector3 Position { get; }
    }
}
