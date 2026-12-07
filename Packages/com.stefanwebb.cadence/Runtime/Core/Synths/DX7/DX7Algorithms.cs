// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// The 32 DX7 algorithms: which operators modulate which, which are carriers, and where the
    /// feedback loop sits. Operators are indexed 0–5 for OP1–OP6. On the DX7 every modulator has
    /// a higher operator number than the operator it modulates, so rendering OP6 → OP1 in order
    /// always has the modulation inputs ready.
    /// </summary>
    public static class DX7Algorithms
    {
        /// <summary>Number of algorithms.</summary>
        public const int Count = 32;

        // Each entry: modulator masks for OP1..OP6 (bit k set = OP(k+1) modulates this operator),
        // carrier mask, feedback target (op index that receives feedback), feedback source op index.
        private static readonly byte[,] Mods = new byte[Count, 6];
        private static readonly byte[] CarrierMasks = new byte[Count];
        private static readonly sbyte[] FeedbackTargets = new sbyte[Count];
        private static readonly sbyte[] FeedbackSources = new sbyte[Count];

        static DX7Algorithms()
        {
            // Notation: Def(alg, carriers, fbTarget, fbSource, pairs...) where pairs are (modulator, target) in 1-based op numbers.
            Def(1, "13", 6, 6, 2, 1, 4, 3, 5, 4, 6, 5);
            Def(2, "13", 2, 2, 2, 1, 4, 3, 5, 4, 6, 5);
            Def(3, "14", 6, 6, 2, 1, 3, 2, 5, 4, 6, 5);
            Def(4, "14", 6, 4, 2, 1, 3, 2, 5, 4, 6, 5);
            Def(5, "135", 6, 6, 2, 1, 4, 3, 6, 5);
            Def(6, "135", 6, 5, 2, 1, 4, 3, 6, 5);
            Def(7, "13", 6, 6, 2, 1, 4, 3, 5, 3, 6, 5);
            Def(8, "13", 4, 4, 2, 1, 4, 3, 5, 3, 6, 5);
            Def(9, "13", 2, 2, 2, 1, 4, 3, 5, 3, 6, 5);
            Def(10, "14", 3, 3, 2, 1, 3, 2, 5, 4, 6, 4);
            Def(11, "14", 6, 6, 2, 1, 3, 2, 5, 4, 6, 4);
            Def(12, "13", 2, 2, 2, 1, 4, 3, 5, 3, 6, 3);
            Def(13, "13", 6, 6, 2, 1, 4, 3, 5, 3, 6, 3);
            Def(14, "13", 6, 6, 2, 1, 4, 3, 5, 4, 6, 4);
            Def(15, "13", 2, 2, 2, 1, 4, 3, 5, 4, 6, 4);
            Def(16, "1", 6, 6, 2, 1, 3, 1, 4, 3, 5, 1, 6, 5);
            Def(17, "1", 2, 2, 2, 1, 3, 1, 4, 3, 5, 1, 6, 5);
            Def(18, "1", 3, 3, 2, 1, 3, 1, 4, 1, 5, 4, 6, 5);
            Def(19, "145", 6, 6, 2, 1, 3, 2, 6, 4, 6, 5);
            Def(20, "124", 3, 3, 3, 1, 3, 2, 5, 4, 6, 4);
            Def(21, "1245", 3, 3, 3, 1, 3, 2, 6, 4, 6, 5);
            Def(22, "1345", 6, 6, 2, 1, 6, 3, 6, 4, 6, 5);
            Def(23, "1245", 6, 6, 3, 2, 6, 4, 6, 5);
            Def(24, "12345", 6, 6, 6, 3, 6, 4, 6, 5);
            Def(25, "12345", 6, 6, 6, 4, 6, 5);
            Def(26, "124", 6, 6, 3, 2, 5, 4, 6, 4);
            Def(27, "124", 3, 3, 3, 2, 5, 4, 6, 4);
            Def(28, "136", 5, 5, 2, 1, 4, 3, 5, 4);
            Def(29, "1235", 6, 6, 4, 3, 6, 5);
            Def(30, "1236", 5, 5, 4, 3, 5, 4);
            Def(31, "12345", 6, 6, 6, 5);
            Def(32, "123456", 6, 6);
        }

        private static void Def(int alg, string carriers, int fbTarget, int fbSource, params int[] pairs)
        {
            var a = alg - 1;
            byte cm = 0;
            foreach (var c in carriers) cm |= (byte)(1 << (c - '1'));
            CarrierMasks[a] = cm;
            FeedbackTargets[a] = (sbyte)(fbTarget - 1);
            FeedbackSources[a] = (sbyte)(fbSource - 1);
            for (var i = 0; i < pairs.Length; i += 2)
                Mods[a, pairs[i + 1] - 1] |= (byte)(1 << (pairs[i] - 1));
        }

        /// <summary>Bit mask of the operators that modulate operator <paramref name="op"/> (bit k = OP(k+1)) in algorithm 0–31.</summary>
        public static int ModulatorMask(int algorithm, int op) => Mods[algorithm & 31, op];

        /// <summary>Bit mask of the carrier operators (bit k = OP(k+1)) in algorithm 0–31.</summary>
        public static int CarrierMask(int algorithm) => CarrierMasks[algorithm & 31];

        /// <summary>True if operator <paramref name="op"/> (0–5) is a carrier in algorithm 0–31.</summary>
        public static bool IsCarrier(int algorithm, int op) => (CarrierMasks[algorithm & 31] & (1 << op)) != 0;

        /// <summary>Number of carriers in algorithm 0–31.</summary>
        public static int CarrierCount(int algorithm)
        {
            var m = CarrierMasks[algorithm & 31];
            var c = 0;
            for (var i = 0; i < 6; i++) if ((m & (1 << i)) != 0) c++;
            return c;
        }

        /// <summary>Operator index 0–5 that receives the feedback in algorithm 0–31 (always OP6, OP4, OP3 or OP2… per the chart).</summary>
        public static int FeedbackTarget(int algorithm) => FeedbackTargets[algorithm & 31];

        /// <summary>
        /// Operator index 0–5 whose output is fed back. Equal to <see cref="FeedbackTarget"/> except
        /// in algorithms 4 (OP4 → OP6) and 6 (OP5 → OP6), which have multi-operator feedback loops.
        /// </summary>
        public static int FeedbackSource(int algorithm) => FeedbackSources[algorithm & 31];

        /// <summary>
        /// The operators that modulate <paramref name="op"/>, as 0-based indices (allocates; for editors).
        /// </summary>
        public static int[] Modulators(int algorithm, int op)
        {
            var m = ModulatorMask(algorithm, op);
            var n = 0;
            for (var i = 0; i < 6; i++) if ((m & (1 << i)) != 0) n++;
            var r = new int[n];
            n = 0;
            for (var i = 0; i < 6; i++) if ((m & (1 << i)) != 0) r[n++] = i;
            return r;
        }
    }
}
