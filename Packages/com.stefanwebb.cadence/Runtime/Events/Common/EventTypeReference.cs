// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Events;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// A serializable reference to a Zero-Alloc Events event type (a struct implementing <see cref="IEvent"/>).
    /// In the Inspector it shows a searchable dropdown of every event struct in the project. Stored as
    /// "Namespace.Type, AssemblyName", so renaming or moving the struct breaks the reference (the Inspector then
    /// shows it as missing).
    /// </summary>
    [Serializable]
    [TypeReferenceFilter("StefanWebb.Events.IEvent", StructsOnly = true)]
    public sealed class EventTypeReference : SerializableTypeReference
    {
        /// <summary>Creates an empty reference.</summary>
        public EventTypeReference() { }

        /// <summary>Creates a reference to <paramref name="eventType"/>.</summary>
        public EventTypeReference(Type eventType) { Type = eventType; }

        /// <summary>True if the type resolves to a non-generic struct implementing <see cref="IEvent"/>.</summary>
        public bool IsValidEventType => IsEventType(Type);

        /// <summary>True if <paramref name="t"/> is a non-generic struct implementing <see cref="IEvent"/>.</summary>
        public static bool IsEventType(Type t) =>
            t != null && t.IsValueType && !t.IsGenericTypeDefinition && !t.ContainsGenericParameters && typeof(IEvent).IsAssignableFrom(t);

        /// <summary>Creates a reference to <typeparamref name="T"/>.</summary>
        public static EventTypeReference Of<T>() where T : struct, IEvent => new EventTypeReference(typeof(T));
    }
}
