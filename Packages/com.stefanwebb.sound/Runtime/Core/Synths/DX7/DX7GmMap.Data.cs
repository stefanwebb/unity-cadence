// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Sound.Synths.DX7
{
    public static partial class DX7GmMap
    {
        // bank << 5 | voice
        private static readonly byte[] Melodic = new byte[128];
        // 0 = none, else 0x8000 | bank << 13 | voice << 8 | pitch note
        private static readonly ushort[] Drums = new ushort[128];
    }
}
