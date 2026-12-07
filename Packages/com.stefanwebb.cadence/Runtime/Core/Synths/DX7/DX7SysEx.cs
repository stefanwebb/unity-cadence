// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// Encoding and decoding of the DX7 System Exclusive formats:
    /// <list type="bullet">
    /// <item>32-voice bulk dump (VMEM): <c>F0 43 0n 09 20 00</c> + 32 × 128 packed bytes + checksum + <c>F7</c> (4104 bytes).</item>
    /// <item>Single-voice dump (VCED): <c>F0 43 0n 00 01 1B</c> + 155 unpacked bytes + checksum + <c>F7</c> (163 bytes).</item>
    /// <item>Parameter change: <c>F0 43 1n gp pp vv F7</c> (group 0 = voice, group 2 = function).</item>
    /// </list>
    /// The decoders are tolerant: out-of-range values are clamped, a wrong or missing checksum is
    /// reported but does not prevent loading, and headerless 4096-byte VMEM blobs are accepted.
    /// Decoding into existing <see cref="DX7Patch"/> objects never allocates, so it is safe on the audio thread.
    /// </summary>
    public static class DX7SysEx
    {
        /// <summary>Yamaha manufacturer ID.</summary>
        public const byte YamahaId = 0x43;
        /// <summary>Size of one packed voice in a bulk dump.</summary>
        public const int PackedVoiceSize = 128;
        /// <summary>Size of the unpacked single-voice data.</summary>
        public const int UnpackedVoiceSize = 155;
        /// <summary>Number of voices in a bulk dump.</summary>
        public const int BankSize = 32;
        /// <summary>Size of the bulk dump payload (32 × 128).</summary>
        public const int BulkDataSize = BankSize * PackedVoiceSize;
        /// <summary>Total size of a bulk dump message.</summary>
        public const int BulkDumpSize = BulkDataSize + 8;
        /// <summary>Total size of a single-voice dump message.</summary>
        public const int SingleVoiceDumpSize = UnpackedVoiceSize + 8;

        /// <summary>The DX7 checksum: two's complement of the 7-bit sum of the data bytes.</summary>
        public static byte Checksum(ReadOnlySpan<byte> data)
        {
            var sum = 0;
            for (var i = 0; i < data.Length; i++) sum += data[i];
            return (byte)((128 - (sum & 0x7F)) & 0x7F);
        }

        // ---- Unpacked (VCED, 155 bytes) ------------------------------------------------------

        /// <summary>Writes the 155-byte unpacked (VCED) representation of a patch.</summary>
        public static void ToUnpacked(DX7Patch patch, Span<byte> dest)
        {
            if (dest.Length < UnpackedVoiceSize) throw new ArgumentException("Need 155 bytes", nameof(dest));
            for (var i = 0; i < UnpackedVoiceSize; i++) dest[i] = (byte)(patch.GetParameter(i) & 0x7F);
        }

        /// <summary>Reads a 155-byte unpacked (VCED) voice into <paramref name="patch"/>, clamping values.</summary>
        public static void FromUnpacked(ReadOnlySpan<byte> src, DX7Patch patch)
        {
            if (src.Length < UnpackedVoiceSize) throw new ArgumentException("Need 155 bytes", nameof(src));
            for (var i = 0; i < UnpackedVoiceSize; i++) patch.SetParameter(i, src[i] & 0x7F);
        }

        // ---- Packed (VMEM, 128 bytes) --------------------------------------------------------

        /// <summary>Writes the 128-byte packed (bulk dump) representation of a patch.</summary>
        public static void Pack(DX7Patch patch, Span<byte> dest)
        {
            if (dest.Length < PackedVoiceSize) throw new ArgumentException("Need 128 bytes", nameof(dest));
            for (var n = 0; n < 6; n++)
            {
                var op = patch.Operators[5 - n]; // OP6 first
                var o = n * 17;
                for (var i = 0; i < 4; i++)
                {
                    dest[o + i] = (byte)Clamp(op.Rates[i], 99);
                    dest[o + 4 + i] = (byte)Clamp(op.Levels[i], 99);
                }
                dest[o + 8] = (byte)Clamp(op.BreakPoint, 99);
                dest[o + 9] = (byte)Clamp(op.LeftDepth, 99);
                dest[o + 10] = (byte)Clamp(op.RightDepth, 99);
                dest[o + 11] = (byte)((Clamp((int)op.RightCurve, 3) << 2) | Clamp((int)op.LeftCurve, 3));
                dest[o + 12] = (byte)((Clamp(op.Detune, 14) << 3) | Clamp(op.RateScaling, 7));
                dest[o + 13] = (byte)((Clamp(op.VelocitySensitivity, 7) << 2) | Clamp(op.AmpModSensitivity, 3));
                dest[o + 14] = (byte)Clamp(op.OutputLevel, 99);
                dest[o + 15] = (byte)((Clamp(op.FrequencyCoarse, 31) << 1) | (op.FixedFrequency ? 1 : 0));
                dest[o + 16] = (byte)Clamp(op.FrequencyFine, 99);
            }
            for (var i = 0; i < 4; i++)
            {
                dest[102 + i] = (byte)Clamp(patch.PitchRates[i], 99);
                dest[106 + i] = (byte)Clamp(patch.PitchLevels[i], 99);
            }
            dest[110] = (byte)Clamp(patch.Algorithm, 31);
            dest[111] = (byte)(((patch.OscillatorSync ? 1 : 0) << 3) | Clamp(patch.Feedback, 7));
            dest[112] = (byte)Clamp(patch.LfoSpeed, 99);
            dest[113] = (byte)Clamp(patch.LfoDelay, 99);
            dest[114] = (byte)Clamp(patch.LfoPitchModDepth, 99);
            dest[115] = (byte)Clamp(patch.LfoAmpModDepth, 99);
            dest[116] = (byte)((Clamp(patch.PitchModSensitivity, 7) << 4) | (Clamp((int)patch.LfoWave, 5) << 1) | (patch.LfoSync ? 1 : 0));
            dest[117] = (byte)Clamp(patch.Transpose, 48);
            for (var i = 0; i < 10; i++) dest[118 + i] = (byte)(patch.NameBytes[i] & 0x7F);
        }

        /// <summary>Reads a 128-byte packed (bulk dump) voice into <paramref name="patch"/>, clamping values. Does not allocate.</summary>
        public static void Unpack(ReadOnlySpan<byte> src, DX7Patch patch)
        {
            if (src.Length < PackedVoiceSize) throw new ArgumentException("Need 128 bytes", nameof(src));
            for (var n = 0; n < 6; n++)
            {
                var op = patch.Operators[5 - n];
                var o = n * 17;
                for (var i = 0; i < 4; i++)
                {
                    op.Rates[i] = Clamp(src[o + i] & 0x7F, 99);
                    op.Levels[i] = Clamp(src[o + 4 + i] & 0x7F, 99);
                }
                op.BreakPoint = Clamp(src[o + 8] & 0x7F, 99);
                op.LeftDepth = Clamp(src[o + 9] & 0x7F, 99);
                op.RightDepth = Clamp(src[o + 10] & 0x7F, 99);
                op.LeftCurve = (DX7ScalingCurve)(src[o + 11] & 3);
                op.RightCurve = (DX7ScalingCurve)((src[o + 11] >> 2) & 3);
                op.RateScaling = src[o + 12] & 7;
                op.Detune = Clamp((src[o + 12] >> 3) & 15, 14);
                op.AmpModSensitivity = src[o + 13] & 3;
                op.VelocitySensitivity = (src[o + 13] >> 2) & 7;
                op.OutputLevel = Clamp(src[o + 14] & 0x7F, 99);
                op.FixedFrequency = (src[o + 15] & 1) != 0;
                op.FrequencyCoarse = (src[o + 15] >> 1) & 31;
                op.FrequencyFine = Clamp(src[o + 16] & 0x7F, 99);
            }
            for (var i = 0; i < 4; i++)
            {
                patch.PitchRates[i] = Clamp(src[102 + i] & 0x7F, 99);
                patch.PitchLevels[i] = Clamp(src[106 + i] & 0x7F, 99);
            }
            patch.Algorithm = src[110] & 31;
            patch.Feedback = src[111] & 7;
            patch.OscillatorSync = (src[111] & 8) != 0;
            patch.LfoSpeed = Clamp(src[112] & 0x7F, 99);
            patch.LfoDelay = Clamp(src[113] & 0x7F, 99);
            patch.LfoPitchModDepth = Clamp(src[114] & 0x7F, 99);
            patch.LfoAmpModDepth = Clamp(src[115] & 0x7F, 99);
            patch.LfoSync = (src[116] & 1) != 0;
            patch.LfoWave = (DX7LfoWave)Clamp((src[116] >> 1) & 7, 5);
            patch.PitchModSensitivity = (src[116] >> 4) & 7;
            patch.Transpose = Clamp(src[117] & 0x7F, 48);
            for (var i = 0; i < 10; i++) patch.NameBytes[i] = (byte)(src[118 + i] & 0x7F);
        }

        // ---- Bulk dump -----------------------------------------------------------------------

        /// <summary>
        /// Builds a complete 4104-byte 32-voice bulk dump. Missing patches (fewer than 32, or nulls)
        /// are filled with INIT VOICE.
        /// </summary>
        public static byte[] CreateBulkDump(System.Collections.Generic.IReadOnlyList<DX7Patch> patches, int deviceChannel = 0)
        {
            var msg = new byte[BulkDumpSize];
            msg[0] = 0xF0; msg[1] = YamahaId; msg[2] = (byte)(deviceChannel & 0x0F); msg[3] = 0x09; msg[4] = 0x20; msg[5] = 0x00;
            DX7Patch init = null;
            for (var v = 0; v < BankSize; v++)
            {
                var p = patches != null && v < patches.Count ? patches[v] : null;
                if (p == null) p = init ?? (init = new DX7Patch());
                Pack(p, msg.AsSpan(6 + v * PackedVoiceSize, PackedVoiceSize));
            }
            msg[6 + BulkDataSize] = Checksum(msg.AsSpan(6, BulkDataSize));
            msg[7 + BulkDataSize] = 0xF7;
            return msg;
        }

        /// <summary>True if <paramref name="msg"/> starts like a DX7 32-voice bulk dump (any device channel).</summary>
        public static bool IsBulkDump(ReadOnlySpan<byte> msg) =>
            msg.Length >= 6 + BulkDataSize && msg[0] == 0xF0 && msg[1] == YamahaId && (msg[2] & 0xF0) == 0x00 && msg[3] == 0x09;

        /// <summary>
        /// Decodes a 32-voice bulk dump into <paramref name="voices"/> (32 existing patches). Accepts
        /// a full message (checksum and F7 optional) or a raw headerless 4096-byte VMEM block.
        /// Never allocates. Returns false if the data is not a bulk dump.
        /// </summary>
        /// <param name="msg">The message or raw data.</param>
        /// <param name="voices">At least 32 patches to fill.</param>
        /// <param name="checksumValid">True if a checksum was present and correct.</param>
        public static bool TryParseBulkDump(ReadOnlySpan<byte> msg, DX7Patch[] voices, out bool checksumValid)
        {
            checksumValid = false;
            if (voices == null || voices.Length < BankSize) return false;
            ReadOnlySpan<byte> data;
            if (IsBulkDump(msg))
            {
                data = msg.Slice(6, BulkDataSize);
                if (msg.Length > 6 + BulkDataSize && msg[6 + BulkDataSize] != 0xF7)
                    checksumValid = msg[6 + BulkDataSize] == Checksum(data);
            }
            else if (msg.Length == BulkDataSize && msg[0] != 0xF0)
            {
                data = msg; // headerless VMEM
            }
            else return false;

            for (var v = 0; v < BankSize; v++) Unpack(data.Slice(v * PackedVoiceSize, PackedVoiceSize), voices[v]);
            return true;
        }

        // ---- Single voice --------------------------------------------------------------------

        /// <summary>Builds a 163-byte single-voice (VCED) dump.</summary>
        public static byte[] CreateSingleVoiceDump(DX7Patch patch, int deviceChannel = 0)
        {
            var msg = new byte[SingleVoiceDumpSize];
            msg[0] = 0xF0; msg[1] = YamahaId; msg[2] = (byte)(deviceChannel & 0x0F); msg[3] = 0x00; msg[4] = 0x01; msg[5] = 0x1B;
            ToUnpacked(patch, msg.AsSpan(6, UnpackedVoiceSize));
            msg[6 + UnpackedVoiceSize] = Checksum(msg.AsSpan(6, UnpackedVoiceSize));
            msg[7 + UnpackedVoiceSize] = 0xF7;
            return msg;
        }

        /// <summary>True if <paramref name="msg"/> starts like a DX7 single-voice dump.</summary>
        public static bool IsSingleVoiceDump(ReadOnlySpan<byte> msg) =>
            msg.Length >= 6 + UnpackedVoiceSize && msg[0] == 0xF0 && msg[1] == YamahaId && (msg[2] & 0xF0) == 0x00 && msg[3] == 0x00;

        /// <summary>
        /// Decodes a single-voice dump into <paramref name="patch"/>. Checksum and F7 are optional.
        /// Never allocates. Returns false if the data is not a single-voice dump.
        /// </summary>
        public static bool TryParseSingleVoiceDump(ReadOnlySpan<byte> msg, DX7Patch patch, out bool checksumValid)
        {
            checksumValid = false;
            if (patch == null || !IsSingleVoiceDump(msg)) return false;
            var data = msg.Slice(6, UnpackedVoiceSize);
            if (msg.Length > 6 + UnpackedVoiceSize && msg[6 + UnpackedVoiceSize] != 0xF7)
                checksumValid = msg[6 + UnpackedVoiceSize] == Checksum(data);
            FromUnpacked(data, patch);
            return true;
        }

        /// <summary>Device channel 0–15 of a dump or parameter-change message (low nibble of byte 2).</summary>
        public static int DeviceChannel(ReadOnlySpan<byte> msg) => msg.Length > 2 ? msg[2] & 0x0F : 0;

        // ---- Parameter change ----------------------------------------------------------------

        /// <summary>Builds a voice parameter-change message (group 0) for VCED parameter 0–155.</summary>
        public static byte[] CreateVoiceParameterChange(int deviceChannel, int parameter, int value) =>
            CreateParameterChange(deviceChannel, 0, parameter, value);

        /// <summary>Builds a function parameter-change message (group 2) for function parameter 64–77.</summary>
        public static byte[] CreateFunctionParameterChange(int deviceChannel, int parameter, int value) =>
            CreateParameterChange(deviceChannel, 2, parameter, value);

        /// <summary>Builds a parameter-change message: F0 43 1n (group&lt;&lt;2 | param&gt;&gt;7) (param &amp; 7F) value F7.</summary>
        public static byte[] CreateParameterChange(int deviceChannel, int group, int parameter, int value)
        {
            return new byte[]
            {
                0xF0, YamahaId, (byte)(0x10 | (deviceChannel & 0x0F)),
                (byte)(((group & 0x1F) << 2) | ((parameter >> 7) & 3)),
                (byte)(parameter & 0x7F), (byte)(value & 0x7F), 0xF7,
            };
        }

        /// <summary>Decodes a parameter-change message. Returns false for anything else.</summary>
        public static bool TryParseParameterChange(ReadOnlySpan<byte> msg, out int deviceChannel, out int group, out int parameter, out int value)
        {
            deviceChannel = group = parameter = value = 0;
            if (msg.Length < 6 || msg[0] != 0xF0 || msg[1] != YamahaId || (msg[2] & 0xF0) != 0x10) return false;
            deviceChannel = msg[2] & 0x0F;
            group = (msg[3] >> 2) & 0x1F;
            parameter = ((msg[3] & 3) << 7) | (msg[4] & 0x7F);
            value = msg[5] & 0x7F;
            return true;
        }

        private static int Clamp(int v, int max) => v < 0 ? 0 : v > max ? max : v;
    }
}
