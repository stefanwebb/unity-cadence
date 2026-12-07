// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Threading;

namespace StefanWebb.Cadence.Synths.DX7
{
    internal enum DX7CommandKind : byte
    {
        VoiceParameter,
        FunctionParameter,
        SetPatch,
        SetBanks,
        SelectVoice,
    }

    internal struct DX7Command
    {
        public DX7CommandKind Kind;
        public int Channel;
        public int Parameter;
        public int Value;
        public object Payload;
    }

    /// <summary>
    /// Bounded lock-free multi-producer / single-consumer queue (Vyukov style). Producers are game
    /// or editor threads; the consumer is the audio thread. Never allocates after construction.
    /// </summary>
    internal sealed class DX7CommandQueue
    {
        private struct Cell
        {
            public int Sequence;
            public DX7Command Value;
        }

        private readonly Cell[] _cells;
        private readonly int _mask;
        private int _enqueuePos;
        private int _dequeuePos;

        public DX7CommandQueue(int capacityPowerOfTwo = 1024)
        {
            var cap = 1;
            while (cap < capacityPowerOfTwo) cap <<= 1;
            _cells = new Cell[cap];
            _mask = cap - 1;
            for (var i = 0; i < cap; i++) _cells[i].Sequence = i;
        }

        /// <summary>Adds a command; returns false if the queue is full.</summary>
        public bool TryEnqueue(in DX7Command cmd)
        {
            var pos = Volatile.Read(ref _enqueuePos);
            while (true)
            {
                ref var cell = ref _cells[pos & _mask];
                var seq = Volatile.Read(ref cell.Sequence);
                var dif = seq - pos;
                if (dif == 0)
                {
                    if (Interlocked.CompareExchange(ref _enqueuePos, pos + 1, pos) == pos)
                    {
                        cell.Value = cmd;
                        Volatile.Write(ref cell.Sequence, pos + 1);
                        return true;
                    }
                    pos = Volatile.Read(ref _enqueuePos);
                }
                else if (dif < 0) return false;
                else pos = Volatile.Read(ref _enqueuePos);
            }
        }

        /// <summary>Removes the oldest command (single consumer only).</summary>
        public bool TryDequeue(out DX7Command cmd)
        {
            var pos = _dequeuePos;
            ref var cell = ref _cells[pos & _mask];
            var seq = Volatile.Read(ref cell.Sequence);
            if (seq - (pos + 1) != 0) { cmd = default; return false; }
            _dequeuePos = pos + 1;
            cmd = cell.Value;
            cell.Value = default;
            Volatile.Write(ref cell.Sequence, pos + _mask + 1);
            return true;
        }
    }
}
