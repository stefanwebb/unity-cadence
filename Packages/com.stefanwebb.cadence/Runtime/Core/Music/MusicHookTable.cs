// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Threading;

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// The game-controlled hook variables of the interactive music system (in the spirit of iMUSE hooks).
    /// The game arms a hook by giving it a non-zero value (<see cref="Set(string,int)"/>); when playback
    /// reaches a marker whose <c>hook:</c> condition matches, the marker's actions run sample-accurately and
    /// the hook is reset to 0 (unless the marker says <c>keep</c>).
    /// <para>
    /// Names are case-insensitive. <see cref="Set(string,int)"/>, <see cref="Get(string)"/> and registration may be
    /// called from any thread; the audio thread reads and consumes values by index without locking or
    /// allocating. Capacity is <see cref="Capacity"/> hooks.
    /// </para>
    /// </summary>
    public sealed class MusicHookTable
    {
        /// <summary>Maximum number of distinct hooks.</summary>
        public const int Capacity = 256;

        private readonly int[] _values = new int[Capacity];
        private readonly string[] _names = new string[Capacity];
        private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();
        private int _count;

        /// <summary>Number of registered hooks.</summary>
        public int Count => Volatile.Read(ref _count);

        /// <summary>Raised (on the calling thread) when a hook is set through this table's API.</summary>
        public event Action<string, int> HookSet;

        /// <summary>Registers a hook name (if new) and returns its index, or −1 if the table is full or the name is empty.</summary>
        public int Register(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            lock (_lock)
            {
                if (_index.TryGetValue(name, out var i)) return i;
                if (_count >= Capacity) return -1;
                i = _count;
                _names[i] = name;
                _index[name] = i;
                Volatile.Write(ref _count, i + 1);
                return i;
            }
        }

        /// <summary>The index of a hook, or −1 if it was never registered.</summary>
        public int IndexOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            lock (_lock) return _index.TryGetValue(name, out var i) ? i : -1;
        }

        /// <summary>The name of the hook at <paramref name="index"/>.</summary>
        public string GetName(int index) => index >= 0 && index < Count ? _names[index] : null;

        /// <summary>Arms (non-zero) or disarms (0) a hook, registering it if needed.</summary>
        public void Set(string name, int value)
        {
            var i = Register(name);
            if (i < 0) return;
            Volatile.Write(ref _values[i], value);
            HookSet?.Invoke(_names[i], value);
        }

        /// <summary>Sets a hook by index (any thread, no allocation).</summary>
        public void Set(int index, int value)
        {
            if (index < 0 || index >= Capacity) return;
            Volatile.Write(ref _values[index], value);
        }

        /// <summary>The value of a hook (0 if unknown or disarmed).</summary>
        public int Get(string name)
        {
            var i = IndexOf(name);
            return i < 0 ? 0 : Volatile.Read(ref _values[i]);
        }

        /// <summary>The value of a hook by index.</summary>
        public int Get(int index) => index < 0 || index >= Capacity ? 0 : Volatile.Read(ref _values[index]);

        /// <summary>Disarms a hook.</summary>
        public void Clear(string name) => Set(name, 0);

        /// <summary>Disarms every hook.</summary>
        public void ClearAll()
        {
            for (var i = 0; i < Capacity; i++) Volatile.Write(ref _values[i], 0);
        }

        /// <summary>
        /// Tests a hook condition and, if it matches, consumes it (resets it to 0) unless <paramref name="keep"/>.
        /// <paramref name="required"/> is a value or <see cref="MarkerScript.AnyValue"/> (any non-zero value).
        /// Lock-free and allocation-free; returns true if the condition matched.
        /// </summary>
        public bool TryFire(int index, int required, bool keep)
        {
            if (index < 0 || index >= Capacity) return false;
            var v = Volatile.Read(ref _values[index]);
            var match = required == MarkerScript.AnyValue ? v != 0 : v == required;
            if (!match) return false;
            if (!keep && v != 0) Interlocked.CompareExchange(ref _values[index], 0, v);
            return true;
        }

        /// <summary>Copies the registered names into <paramref name="names"/> (cleared first).</summary>
        public void GetNames(List<string> names)
        {
            names.Clear();
            var n = Count;
            for (var i = 0; i < n; i++) names.Add(_names[i]);
        }
    }
}
