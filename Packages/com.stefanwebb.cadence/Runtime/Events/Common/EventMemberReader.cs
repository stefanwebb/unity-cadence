// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Scripting;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// Reads a member of type <typeparamref name="TValue"/> from an event struct passed by reference, without
    /// boxing where possible. Created once per event type and member by <see cref="EventMembers"/>.
    /// </summary>
    public abstract class EventMemberReader<TEvent, TValue> where TEvent : struct
    {
        /// <summary>Name of the member being read.</summary>
        public string MemberName { get; protected set; }

        /// <summary>True if reading allocates (boxing fallback for fields of structs that contain references).</summary>
        public virtual bool Allocates => false;

        /// <summary>Reads the member.</summary>
        public abstract TValue Read(ref TEvent e);
    }

    /// <summary>Open-instance getter over a struct passed by reference.</summary>
    public delegate TValue RefGetter<TEvent, TValue>(ref TEvent e) where TEvent : struct;

    /// <summary>
    /// Builds cached member readers for event structs: through <see cref="IPositionalEvent"/> (constrained call),
    /// a property getter (open-instance delegate), an unmanaged field (direct memory read at the field offset),
    /// or, as a last resort, reflection with boxing (logs a one-time warning).
    /// </summary>
    public static class EventMembers
    {
        private static readonly HashSet<string> s_warned = new HashSet<string>();

        /// <summary>Names accepted for an event's position member, in order of preference.</summary>
        public static readonly string[] PositionMemberNames = { "Position", "WorldPosition", "Point" };

        /// <summary>
        /// A reader for the event's world position: <see cref="IPositionalEvent.Position"/>, else a public
        /// <c>Vector3</c> property or field named Position / WorldPosition / Point; null if none.
        /// </summary>
        public static EventMemberReader<TEvent, Vector3> CreatePositionReader<TEvent>() where TEvent : struct
        {
            if (typeof(IPositionalEvent).IsAssignableFrom(typeof(TEvent)))
            {
                var t = typeof(PositionalInterfaceReader<>).MakeGenericType(typeof(TEvent));
                return (EventMemberReader<TEvent, Vector3>)Activator.CreateInstance(t);
            }
            foreach (var n in PositionMemberNames)
            {
                var r = CreateReader<TEvent, Vector3>(n);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>
        /// Finds a public instance property or field named <paramref name="memberName"/> (exact match first, then
        /// case-insensitive) whose type is exactly <typeparamref name="TValue"/>; null if none.
        /// </summary>
        public static EventMemberReader<TEvent, TValue> CreateReader<TEvent, TValue>(string memberName) where TEvent : struct
        {
            if (string.IsNullOrEmpty(memberName)) return null;
            var member = FindMember(typeof(TEvent), memberName);
            if (member == null || GetMemberType(member) != typeof(TValue)) return null;

            if (member is PropertyInfo prop)
            {
                var getter = prop.GetGetMethod(false);
                if (getter == null) return null;
                try
                {
                    var del = (RefGetter<TEvent, TValue>)Delegate.CreateDelegate(typeof(RefGetter<TEvent, TValue>), getter);
                    return new PropertyReader<TEvent, TValue>(prop.Name, del);
                }
                catch (ArgumentException)
                {
                    return new BoxedReader<TEvent, TValue>(member);
                }
            }

            var field = (FieldInfo)member;
            if (!RuntimeHelpers.IsReferenceOrContainsReferences<TEvent>() && typeof(TValue).IsValueType)
            {
                var t = typeof(UnmanagedFieldReader<,>).MakeGenericType(typeof(TEvent), typeof(TValue));
                return (EventMemberReader<TEvent, TValue>)Activator.CreateInstance(t, field.Name, UnsafeUtility.GetFieldOffset(field));
            }

            var key = typeof(TEvent).FullName + "." + field.Name;
            if (s_warned.Add(key))
                Debug.LogWarning($"[Cadence] Reading field '{field.Name}' of event '{typeof(TEvent).Name}' boxes the event on every raise " +
                                 "(the struct contains references). Expose it as a property (or implement IPositionalEvent) for allocation-free access.");
            return new BoxedReader<TEvent, TValue>(member);
        }

        /// <summary>A public instance field or readable property by name (exact, then case-insensitive), or null.</summary>
        public static MemberInfo FindMember(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            MemberInfo m = type.GetProperty(name, flags);
            if (m is PropertyInfo p && (!p.CanRead || p.GetIndexParameters().Length > 0)) m = null;
            if (m == null) m = type.GetField(name, flags);
            if (m != null) return m;
            foreach (var pi in type.GetProperties(flags))
                if (pi.CanRead && pi.GetIndexParameters().Length == 0 && string.Equals(pi.Name, name, StringComparison.OrdinalIgnoreCase)) return pi;
            foreach (var fi in type.GetFields(flags))
                if (string.Equals(fi.Name, name, StringComparison.OrdinalIgnoreCase)) return fi;
            return null;
        }

        /// <summary>Type of a field or property.</summary>
        public static Type GetMemberType(MemberInfo m) => m is PropertyInfo p ? p.PropertyType : m is FieldInfo f ? f.FieldType : null;

        [Preserve]
        private sealed class PropertyReader<TEvent, TValue> : EventMemberReader<TEvent, TValue> where TEvent : struct
        {
            private readonly RefGetter<TEvent, TValue> _getter;
            public PropertyReader(string name, RefGetter<TEvent, TValue> getter) { MemberName = name; _getter = getter; }
            public override TValue Read(ref TEvent e) => _getter(ref e);
        }

        [Preserve]
        private sealed class BoxedReader<TEvent, TValue> : EventMemberReader<TEvent, TValue> where TEvent : struct
        {
            private readonly MemberInfo _member;
            public BoxedReader(MemberInfo member) { MemberName = member.Name; _member = member; }
            public override bool Allocates => true;
            public override TValue Read(ref TEvent e)
            {
                object boxed = e;
                var v = _member is FieldInfo f ? f.GetValue(boxed) : ((PropertyInfo)_member).GetValue(boxed);
                return v is TValue t ? t : default;
            }
        }
    }

    [Preserve]
    internal sealed class PositionalInterfaceReader<TEvent> : EventMemberReader<TEvent, Vector3> where TEvent : struct, IPositionalEvent
    {
        [Preserve] public PositionalInterfaceReader() { MemberName = nameof(IPositionalEvent.Position); }
        public override Vector3 Read(ref TEvent e) => e.Position; // constrained call: no boxing
    }

    [Preserve]
    internal sealed class UnmanagedFieldReader<TEvent, TValue> : EventMemberReader<TEvent, TValue>
        where TEvent : struct where TValue : struct
    {
        private readonly int _offset;

        [Preserve]
        public UnmanagedFieldReader(string name, int offset) { MemberName = name; _offset = offset; }

        public override TValue Read(ref TEvent e)
        {
            var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref e, 1));
            return MemoryMarshal.Read<TValue>(bytes.Slice(_offset));
        }
    }

    /// <summary>Per-event-type cache of the position reader (see <see cref="EventMembers.CreatePositionReader{TEvent}"/>).</summary>
    public static class EventPosition<TEvent> where TEvent : struct
    {
        private static bool s_resolved;
        private static EventMemberReader<TEvent, Vector3> s_reader;

        /// <summary>The cached reader, or null if the event exposes no position.</summary>
        public static EventMemberReader<TEvent, Vector3> Reader
        {
            get
            {
                if (!s_resolved) { s_reader = EventMembers.CreatePositionReader<TEvent>(); s_resolved = true; }
                return s_reader;
            }
        }

        /// <summary>True if the event exposes a position.</summary>
        public static bool Exists => Reader != null;

        /// <summary>Reads the position if the event has one.</summary>
        public static bool TryGet(ref TEvent e, out Vector3 position)
        {
            var r = Reader;
            if (r == null) { position = default; return false; }
            position = r.Read(ref e);
            return true;
        }
    }
}
