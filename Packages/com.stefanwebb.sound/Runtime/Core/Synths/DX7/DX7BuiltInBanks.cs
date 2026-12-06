// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.DX7
{
    /// <summary>
    /// The original voice banks shipped with Sonority, embedded as DX7 32-voice bulk dumps so the
    /// synth works without any assets. The same data is in
    /// <c>SoundBanks/DX7/Sonority FM 1.syx</c> and <c>Sonority FM 2.syx</c>.
    /// </summary>
    public static partial class DX7BuiltInBanks
    {
        /// <summary>Display names of the built-in banks, in order.</summary>
        public static readonly string[] Names = { "Sonority FM 1", "Sonority FM 2" };

        /// <summary>Number of built-in banks.</summary>
        public static int Count => Names.Length;

        private static byte[] Data(int index) => index == 0 ? SonorityFm1 : SonorityFm2;

        /// <summary>The raw 4104-byte bulk dump of built-in bank <paramref name="index"/> (a copy).</summary>
        public static byte[] GetSysEx(int index)
        {
            var src = Data(index);
            if (src == null) return new DX7Bank(Names[index]).ToSysEx();
            var copy = new byte[src.Length];
            Buffer.BlockCopy(src, 0, copy, 0, src.Length);
            return copy;
        }

        /// <summary>Decodes built-in bank <paramref name="index"/> into a new <see cref="DX7Bank"/>.</summary>
        public static DX7Bank Create(int index)
        {
            var src = Data(index);
            var bank = src == null ? null : DX7Bank.FromSysEx(src, Names[index]);
            return bank ?? new DX7Bank(Names[index]);
        }

        /// <summary>Decodes every built-in bank into new <see cref="DX7Bank"/> objects.</summary>
        public static DX7Bank[] CreateAll()
        {
            var banks = new DX7Bank[Count];
            for (var i = 0; i < banks.Length; i++) banks[i] = Create(i);
            return banks;
        }
    }
}
