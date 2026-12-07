// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Globalization;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Scripting;

namespace StefanWebb.Cadence.Events
{
    /// <summary>A compiled <see cref="EventFieldFilter"/> for one event type. Evaluating it does not allocate
    /// (unless the member can only be read by boxing; see <see cref="EventMembers"/>).</summary>
    public abstract class EventFilter<TEvent> where TEvent : struct
    {
        /// <summary>True if the event passes the filter.</summary>
        public abstract bool Match(ref TEvent e);

        /// <summary>
        /// Compiles a filter. Returns null (and logs a warning with <paramref name="context"/>) if the member
        /// doesn't exist, its type isn't supported, or the value can't be parsed; also null, without a warning, for
        /// an empty filter (no member). Callers that must not run unfiltered when a filter is broken should use
        /// <see cref="TryCompile"/>, as the event → sound bindings do.
        /// </summary>
        public static EventFilter<TEvent> Compile(EventFieldFilter filter, UnityEngine.Object context = null)
        {
            if (TryCompile(filter, out var compiled, out var error)) return compiled;
            Debug.LogWarning($"[Cadence] {error}", context);
            return null;
        }

        /// <summary>
        /// Compiles a filter without logging. Returns true with <paramref name="compiled"/> set, or true with a null
        /// <paramref name="compiled"/> for an empty filter (no member: it matches everything). Returns false, with a
        /// human-readable <paramref name="error"/> naming the event type and member, if the member doesn't exist, its
        /// type isn't supported, or the value can't be parsed.
        /// </summary>
        public static bool TryCompile(EventFieldFilter filter, out EventFilter<TEvent> compiled, out string error)
        {
            compiled = null;
            error = null;
            if (filter == null || string.IsNullOrEmpty(filter.member)) return true;
            var member = EventMembers.FindMember(typeof(TEvent), filter.member);
            if (member == null)
            {
                error = $"Event '{typeof(TEvent).Name}' has no public field or property '{filter.member}'.";
                return false;
            }
            var mt = EventMembers.GetMemberType(member);
            var name = member.Name;
            var inv = CultureInfo.InvariantCulture;
            var text = filter.value ?? "";
            try
            {
                if (mt == typeof(int) || mt == typeof(long) || mt == typeof(short) || mt == typeof(byte) || mt == typeof(uint) || mt == typeof(float) || mt == typeof(double))
                {
                    if (!double.TryParse(text, NumberStyles.Float, inv, out var number)) return Fail(filter, "a number", out error);
                    var t = typeof(NumberFilter<,>).MakeGenericType(typeof(TEvent), mt);
                    compiled = (EventFilter<TEvent>)Activator.CreateInstance(t, name, filter.op, number);
                    return true;
                }
                if (mt == typeof(bool))
                {
                    if (!bool.TryParse(text, out var b)) return Fail(filter, "true or false", out error);
                    compiled = new BoolFilter(EventMembers.CreateReader<TEvent, bool>(name), filter.op, b);
                    return true;
                }
                if (mt == typeof(string))
                {
                    compiled = new StringFilter(EventMembers.CreateReader<TEvent, string>(name), filter.op, text);
                    return true;
                }
                if (mt.IsEnum)
                {
                    object parsed;
                    try { parsed = Enum.Parse(mt, text, true); }
                    catch (ArgumentException) { return Fail(filter, "a value of " + mt.Name, out error); }
                    var t = typeof(EnumFilter<,>).MakeGenericType(typeof(TEvent), mt);
                    compiled = (EventFilter<TEvent>)Activator.CreateInstance(t, name, filter.op, Convert.ToInt64(parsed, inv));
                    return true;
                }
                if (typeof(UnityEngine.Object).IsAssignableFrom(mt))
                {
                    var t = typeof(ObjectFilter<,>).MakeGenericType(typeof(TEvent), mt);
                    compiled = (EventFilter<TEvent>)Activator.CreateInstance(t, name, filter.op, filter.objectValue);
                    return true;
                }
            }
            catch (Exception ex)
            {
                compiled = null;
                error = $"Could not compile the filter on '{typeof(TEvent).Name}.{filter.member}': {ex.Message}";
                return false;
            }
            error = $"Filter on '{typeof(TEvent).Name}.{filter.member}': member type {mt.Name} is not supported " +
                    "(use int, float, double, bool, enum, string or an object reference).";
            return false;
        }

        private static bool Fail(EventFieldFilter f, string expected, out string error)
        {
            error = $"Filter on '{typeof(TEvent).Name}.{f.member}': '{f.value}' is not {expected}.";
            return false;
        }

        internal static bool Compare(double a, FilterOperator op, double b)
        {
            switch (op)
            {
                case FilterOperator.NotEqual: return a != b;
                case FilterOperator.Less: return a < b;
                case FilterOperator.LessOrEqual: return a <= b;
                case FilterOperator.Greater: return a > b;
                case FilterOperator.GreaterOrEqual: return a >= b;
                default: return a == b;
            }
        }

        private sealed class BoolFilter : EventFilter<TEvent>
        {
            private readonly EventMemberReader<TEvent, bool> _r; private readonly bool _want;
            public BoolFilter(EventMemberReader<TEvent, bool> r, FilterOperator op, bool v) { _r = r; _want = op == FilterOperator.NotEqual ? !v : v; }
            public override bool Match(ref TEvent e) => _r != null && _r.Read(ref e) == _want;
        }

        private sealed class StringFilter : EventFilter<TEvent>
        {
            private readonly EventMemberReader<TEvent, string> _r; private readonly bool _equal; private readonly string _v;
            public StringFilter(EventMemberReader<TEvent, string> r, FilterOperator op, string v) { _r = r; _v = v; _equal = op != FilterOperator.NotEqual; }
            public override bool Match(ref TEvent e) => _r != null && string.Equals(_r.Read(ref e) ?? "", _v, StringComparison.Ordinal) == _equal;
        }
    }

    [Preserve]
    internal sealed class NumberFilter<TEvent, TValue> : EventFilter<TEvent> where TEvent : struct where TValue : struct
    {
        private readonly EventMemberReader<TEvent, TValue> _r; private readonly FilterOperator _op; private readonly double _v;

        [Preserve]
        public NumberFilter(string member, FilterOperator op, double value)
        {
            _r = EventMembers.CreateReader<TEvent, TValue>(member); _op = op; _v = value;
        }

        public override bool Match(ref TEvent e)
        {
            if (_r == null) return false;
            var x = _r.Read(ref e);
            double d;
            // Typed branches the JIT/AOT folds per instantiation: no boxing.
            if (typeof(TValue) == typeof(int)) d = UnsafeUtility.As<TValue, int>(ref x);
            else if (typeof(TValue) == typeof(float)) d = UnsafeUtility.As<TValue, float>(ref x);
            else if (typeof(TValue) == typeof(double)) d = UnsafeUtility.As<TValue, double>(ref x);
            else if (typeof(TValue) == typeof(long)) d = UnsafeUtility.As<TValue, long>(ref x);
            else if (typeof(TValue) == typeof(uint)) d = UnsafeUtility.As<TValue, uint>(ref x);
            else if (typeof(TValue) == typeof(short)) d = UnsafeUtility.As<TValue, short>(ref x);
            else if (typeof(TValue) == typeof(byte)) d = UnsafeUtility.As<TValue, byte>(ref x);
            else return false;
            return Compare(d, _op, _v);
        }
    }

    [Preserve]
    internal sealed class EnumFilter<TEvent, TEnum> : EventFilter<TEvent> where TEvent : struct where TEnum : struct
    {
        private readonly EventMemberReader<TEvent, TEnum> _r; private readonly FilterOperator _op; private readonly long _v;
        private readonly int _size;

        [Preserve]
        public EnumFilter(string member, FilterOperator op, long value)
        {
            _r = EventMembers.CreateReader<TEvent, TEnum>(member); _op = op; _v = value;
            _size = UnsafeUtility.SizeOf<TEnum>();
        }

        public override bool Match(ref TEvent e)
        {
            if (_r == null) return false;
            var x = _r.Read(ref e);
            long n;
            switch (_size)
            {
                case 1: n = UnsafeUtility.As<TEnum, byte>(ref x); break;
                case 2: n = UnsafeUtility.As<TEnum, short>(ref x); break;
                case 8: n = UnsafeUtility.As<TEnum, long>(ref x); break;
                default: n = UnsafeUtility.As<TEnum, int>(ref x); break;
            }
            return Compare(n, _op, _v);
        }
    }

    [Preserve]
    internal sealed class ObjectFilter<TEvent, TObject> : EventFilter<TEvent> where TEvent : struct where TObject : UnityEngine.Object
    {
        private readonly EventMemberReader<TEvent, TObject> _r; private readonly bool _equal; private readonly UnityEngine.Object _v;

        [Preserve]
        public ObjectFilter(string member, FilterOperator op, UnityEngine.Object value)
        {
            _r = EventMembers.CreateReader<TEvent, TObject>(member); _equal = op != FilterOperator.NotEqual; _v = value;
        }

        public override bool Match(ref TEvent e)
        {
            if (_r == null) return false;
            UnityEngine.Object x = _r.Read(ref e);
            bool same;
            if (_v == null) same = x == null;
            else if (x == null) same = false;
            else if (x == _v) same = true;
            else
            {
                // Let a GameObject match any of its components and vice versa.
                var gx = x is Component cx ? cx.gameObject : x as GameObject;
                var gv = _v is Component cv ? cv.gameObject : _v as GameObject;
                same = gx != null && gx == gv;
            }
            return same == _equal;
        }
    }
}
