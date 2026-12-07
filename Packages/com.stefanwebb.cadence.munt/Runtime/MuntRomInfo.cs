// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Munt
{
    /// <summary>
    /// Identifiers and descriptions of MT-32-family ROM images as libmt32emu reports them. Fields are null for a ROM
    /// that was not identified (or, for a single file, for the other kind of ROM).
    /// </summary>
    public readonly struct MuntRomInfo
    {
        /// <summary>Control ROM identifier, e.g. "ctrl_mt32_1_07" or "ctrl_cm32l_1_02".</summary>
        public readonly string ControlRomId;

        /// <summary>Human-readable control ROM description.</summary>
        public readonly string ControlRomDescription;

        /// <summary>Control ROM SHA-1 digest (40 hex digits).</summary>
        public readonly string ControlRomSha1;

        /// <summary>PCM ROM identifier, e.g. "pcm_mt32" or "pcm_cm32l".</summary>
        public readonly string PcmRomId;

        /// <summary>Human-readable PCM ROM description.</summary>
        public readonly string PcmRomDescription;

        /// <summary>PCM ROM SHA-1 digest (40 hex digits).</summary>
        public readonly string PcmRomSha1;

        /// <summary>Creates a ROM description.</summary>
        public MuntRomInfo(string controlRomId, string controlRomDescription, string controlRomSha1,
            string pcmRomId, string pcmRomDescription, string pcmRomSha1)
        {
            ControlRomId = controlRomId;
            ControlRomDescription = controlRomDescription;
            ControlRomSha1 = controlRomSha1;
            PcmRomId = pcmRomId;
            PcmRomDescription = pcmRomDescription;
            PcmRomSha1 = pcmRomSha1;
        }

        /// <summary>True if a control ROM was identified.</summary>
        public bool HasControlRom => !string.IsNullOrEmpty(ControlRomId);

        /// <summary>True if a PCM ROM was identified.</summary>
        public bool HasPcmRom => !string.IsNullOrEmpty(PcmRomId);

        /// <summary>A one-line summary such as "Control: MT-32 Control v1.07 (ctrl_mt32_1_07)".</summary>
        public override string ToString()
        {
            if (HasControlRom && HasPcmRom)
                return $"Control: {ControlRomDescription} ({ControlRomId}); PCM: {PcmRomDescription} ({PcmRomId})";
            if (HasControlRom) return $"Control: {ControlRomDescription} ({ControlRomId})";
            if (HasPcmRom) return $"PCM: {PcmRomDescription} ({PcmRomId})";
            return "Not identified";
        }

        internal static MuntRomInfo FromNative(in MuntNative.RomInfo n) => new MuntRomInfo(
            MuntNative.ToManaged(n.ControlRomId), MuntNative.ToManaged(n.ControlRomDescription),
            MuntNative.ToManaged(n.ControlRomSha1Digest), MuntNative.ToManaged(n.PcmRomId),
            MuntNative.ToManaged(n.PcmRomDescription), MuntNative.ToManaged(n.PcmRomSha1Digest));
    }
}
