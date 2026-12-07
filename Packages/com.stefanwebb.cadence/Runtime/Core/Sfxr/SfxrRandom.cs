// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>
    /// A small, fast, deterministic pseudo-random generator (xorshift32 with a SplitMix-style seed
    /// scramble). Identical sequences on every platform and runtime, unlike <see cref="System.Random"/>.
    /// A struct so it can live in fields and arrays without allocation; pass it by <c>ref</c>.
    /// </summary>
    public struct SfxrRandom
    {
        private uint _state;

        /// <summary>Creates a generator from a seed. Any seed (including 0) is valid.</summary>
        public SfxrRandom(int seed)
        {
            _state = 0;
            Reseed(seed);
        }

        /// <summary>Restarts the sequence from <paramref name="seed"/>.</summary>
        public void Reseed(int seed)
        {
            var z = (uint)seed + 0x9E3779B9u;
            z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
            z = (z ^ (z >> 13)) * 0xC2B2AE35u;
            z ^= z >> 16;
            _state = z == 0 ? 0x6D2B79F5u : z;
        }

        /// <summary>Next raw 32-bit value.</summary>
        public uint NextUInt()
        {
            if (_state == 0) _state = 0x6D2B79F5u; // default(SfxrRandom) still works
            var x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        /// <summary>Uniform float in [<paramref name="min"/>, <paramref name="max"/>).</summary>
        public float Range(float min, float max) => min + (max - min) * NextFloat();

        /// <summary>Uniform float in [−1, 1).</summary>
        public float NextSigned() => NextFloat() * 2f - 1f;

        /// <summary>Uniform integer in [0, <paramref name="maxExclusive"/>); returns 0 when maxExclusive ≤ 1.</summary>
        public int NextInt(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextUInt() % (uint)maxExclusive);

        /// <summary>True with probability <paramref name="p"/>.</summary>
        public bool Chance(float p) => NextFloat() < p;

        /// <summary>A new non-negative seed drawn from this generator.</summary>
        public int NextSeed() => (int)(NextUInt() & 0x7FFFFFFF);
    }
}
