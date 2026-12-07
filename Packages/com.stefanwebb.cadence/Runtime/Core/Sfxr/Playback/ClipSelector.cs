// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>How a sound event chooses among its clips each time it plays.</summary>
    public enum SoundPlaybackMode
    {
        /// <summary>Weighted random; the same clip may repeat.</summary>
        Random,
        /// <summary>Weighted random, but never the same clip twice in a row (when there are 2+ clips).</summary>
        RandomNoRepeat,
        /// <summary>In list order, wrapping around.</summary>
        Sequential,
        /// <summary>
        /// Every clip once in random order, then reshuffle (never repeating across the reshuffle boundary).
        /// Weights only enable/disable entries in this mode.
        /// </summary>
        Shuffle,
    }

    /// <summary>
    /// Picks an entry index according to a <see cref="SoundPlaybackMode"/> and per-entry weights.
    /// Entries with weight ≤ 0 are never picked. Deterministic for a seed; allocation-free except when
    /// the shuffle bag has to grow.
    /// </summary>
    public sealed class ClipSelector
    {
        private SfxrRandom _rng;
        private int _last = -1;
        private int _sequence = -1;
        private int[] _bag = Array.Empty<int>();
        private int _bagCount, _bagPos;

        /// <summary>Creates a selector with a random seed.</summary>
        public ClipSelector(int seed = 0) { _rng = new SfxrRandom(seed); }

        /// <summary>The selection mode.</summary>
        public SoundPlaybackMode Mode { get; set; }

        /// <summary>The index returned by the previous <see cref="Next"/> call, or −1.</summary>
        public int LastIndex => _last;

        /// <summary>Forgets history (sequence position, shuffle bag, last pick) and optionally reseeds.</summary>
        public void Reset(int? seed = null)
        {
            if (seed.HasValue) _rng.Reseed(seed.Value);
            _last = -1;
            _sequence = -1;
            _bagCount = 0;
            _bagPos = 0;
        }

        /// <summary>Returns the next index into <paramref name="weights"/>, or −1 if no entry has a positive weight.</summary>
        public int Next(ReadOnlySpan<float> weights)
        {
            var count = weights.Length;
            var enabled = 0;
            var only = -1;
            for (var i = 0; i < count; i++) if (weights[i] > 0f) { enabled++; only = i; }
            if (enabled == 0) return _last = -1;
            if (enabled == 1) { _sequence = only; return _last = only; }

            int pick;
            switch (Mode)
            {
                case SoundPlaybackMode.RandomNoRepeat:
                    pick = Weighted(weights, _last >= 0 && _last < count ? _last : -1);
                    break;
                case SoundPlaybackMode.Sequential:
                    pick = _sequence;
                    for (var n = 0; n < count; n++)
                    {
                        pick = (pick + 1) % count;
                        if (pick < 0) pick = 0;
                        if (weights[pick] > 0f) break;
                    }
                    _sequence = pick;
                    break;
                case SoundPlaybackMode.Shuffle:
                    pick = NextFromBag(weights, enabled);
                    break;
                default:
                    pick = Weighted(weights, -1);
                    break;
            }
            return _last = pick;
        }

        private int Weighted(ReadOnlySpan<float> weights, int exclude)
        {
            var total = 0f;
            for (var i = 0; i < weights.Length; i++) if (i != exclude && weights[i] > 0f) total += weights[i];
            var x = _rng.NextFloat() * total;
            var lastValid = -1;
            for (var i = 0; i < weights.Length; i++)
            {
                if (i == exclude || weights[i] <= 0f) continue;
                lastValid = i;
                x -= weights[i];
                if (x < 0f) return i;
            }
            return lastValid;
        }

        private int NextFromBag(ReadOnlySpan<float> weights, int enabled)
        {
            // Refill when exhausted, or when the set of enabled entries changed size.
            var valid = _bagPos < _bagCount;
            if (valid)
            {
                if (enabled != _bagCount) valid = false;
                else
                    for (var i = _bagPos; i < _bagCount; i++)
                        if (_bag[i] >= weights.Length || weights[_bag[i]] <= 0f) { valid = false; break; }
            }
            if (!valid)
            {
                if (_bag.Length < weights.Length) _bag = new int[weights.Length];
                _bagCount = 0;
                for (var i = 0; i < weights.Length; i++) if (weights[i] > 0f) _bag[_bagCount++] = i;
                // Fisher–Yates.
                for (var i = _bagCount - 1; i > 0; i--)
                {
                    var j = _rng.NextInt(i + 1);
                    var t = _bag[i]; _bag[i] = _bag[j]; _bag[j] = t;
                }
                // Avoid repeating the previous clip across the reshuffle boundary.
                if (_bagCount > 1 && _bag[0] == _last)
                {
                    var j = 1 + _rng.NextInt(_bagCount - 1);
                    var t = _bag[0]; _bag[0] = _bag[j]; _bag[j] = t;
                }
                _bagPos = 0;
            }
            return _bag[_bagPos++];
        }
    }
}
