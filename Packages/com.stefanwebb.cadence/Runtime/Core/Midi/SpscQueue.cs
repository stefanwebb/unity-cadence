// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>Head (consumer) and tail (producer) indices on separate cache lines to avoid false sharing.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    internal struct SpscIndices
    {
        [FieldOffset(64)] public long Head;
        [FieldOffset(128)] public long Tail;
    }

    /// <summary>
    /// A bounded, lock-free, allocation-free single-producer / single-consumer ring buffer.
    /// <para>
    /// Use it to pass value-type messages between exactly two threads, e.g. commands from the main
    /// thread to the audio thread and events from the audio thread back to the main thread.
    /// One thread may only call <see cref="TryEnqueue"/>, the other only <see cref="TryDequeue"/>,
    /// <see cref="TryPeek"/> and <see cref="Clear"/>. <see cref="Count"/> may be read from either side
    /// (it is a snapshot). Neither operation allocates, locks or blocks, so both are safe on the
    /// real-time audio thread.
    /// </para>
    /// <para>
    /// Items are copied in and out by value. Reference fields inside <typeparamref name="T"/> (strings,
    /// arrays) are fine, but allocate them on the non-real-time side. When the queue is full,
    /// <see cref="TryEnqueue"/> returns false and the item is not stored; the caller decides whether to
    /// drop it (events) or retry later (commands). <see cref="DroppedCount"/> counts failed enqueues.
    /// </para>
    /// <example>
    /// <code>
    /// var queue = new SpscQueue&lt;MidiMessage&gt;(256);          // main thread: create once
    /// queue.TryEnqueue(MidiMessage.NoteOn(0, 60, 100));           // producer thread
    /// while (queue.TryDequeue(out var m)) synth.ProcessMidiMessage(m); // consumer thread
    /// </code>
    /// </example>
    /// </summary>
    /// <typeparam name="T">The item type; normally a small struct.</typeparam>
    public sealed class SpscQueue<T>
    {
        private readonly T[] _items;
        private readonly int _mask;
        private SpscIndices _indices;
        private int _dropped;

        /// <summary>Creates a queue that holds at least <paramref name="capacity"/> items (rounded up to a power of two).</summary>
        public SpscQueue(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            var size = 1;
            while (size < capacity) size <<= 1;
            _items = new T[size];
            _mask = size - 1;
        }

        /// <summary>Maximum number of items the queue can hold.</summary>
        public int Capacity => _items.Length;

        /// <summary>Approximate number of queued items (exact when read by either endpoint while the other is idle).</summary>
        public int Count => (int)(Volatile.Read(ref _indices.Tail) - Volatile.Read(ref _indices.Head));

        /// <summary>True if no items are queued (snapshot).</summary>
        public bool IsEmpty => Count == 0;

        /// <summary>Number of items rejected because the queue was full, since creation.</summary>
        public int DroppedCount => Volatile.Read(ref _dropped);

        /// <summary>Producer only: appends an item. Returns false (and drops nothing already queued) if full.</summary>
        public bool TryEnqueue(in T item)
        {
            var tail = _indices.Tail; // only the producer writes Tail
            if (tail - Volatile.Read(ref _indices.Head) >= _items.Length)
            {
                Interlocked.Increment(ref _dropped);
                return false;
            }
            _items[tail & _mask] = item;
            Volatile.Write(ref _indices.Tail, tail + 1); // publish after the item is written
            return true;
        }

        /// <summary>Consumer only: removes the oldest item. Returns false if the queue is empty.</summary>
        public bool TryDequeue(out T item)
        {
            var head = _indices.Head; // only the consumer writes Head
            if (head >= Volatile.Read(ref _indices.Tail))
            {
                item = default;
                return false;
            }
            var slot = head & _mask;
            item = _items[slot];
            _items[slot] = default; // release references for the GC
            Volatile.Write(ref _indices.Head, head + 1);
            return true;
        }

        /// <summary>Consumer only: reads the oldest item without removing it.</summary>
        public bool TryPeek(out T item)
        {
            var head = _indices.Head;
            if (head >= Volatile.Read(ref _indices.Tail))
            {
                item = default;
                return false;
            }
            item = _items[head & _mask];
            return true;
        }

        /// <summary>Consumer only: discards every queued item.</summary>
        public void Clear()
        {
            while (TryDequeue(out _)) { }
        }
    }
}
