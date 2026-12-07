// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// A bank of 32 DX7 voices (one cartridge / one 32-voice bulk dump).
    /// </summary>
    public sealed class DX7Bank
    {
        /// <summary>A display name (not stored in the SysEx data; taken from the file name or set by code).</summary>
        public string Name;

        /// <summary>The 32 voices.</summary>
        public readonly DX7Patch[] Voices = new DX7Patch[DX7SysEx.BankSize];

        /// <summary>
        /// False if the bank was decoded from data whose checksum was missing or wrong (the voices
        /// were still loaded; values were clamped into range).
        /// </summary>
        public bool ChecksumValid = true;

        /// <summary>Creates a bank of 32 INIT VOICEs.</summary>
        public DX7Bank(string name = "Init")
        {
            Name = name;
            for (var i = 0; i < Voices.Length; i++) Voices[i] = new DX7Patch();
        }

        /// <summary>Number of voices (always 32).</summary>
        public int Count => Voices.Length;

        /// <summary>The voice at <paramref name="index"/> 0–31.</summary>
        public DX7Patch this[int index] => Voices[index];

        /// <summary>Returns a deep copy.</summary>
        public DX7Bank Clone()
        {
            var b = new DX7Bank(Name) { ChecksumValid = ChecksumValid };
            for (var i = 0; i < Voices.Length; i++) b.Voices[i].CopyFrom(Voices[i]);
            return b;
        }

        /// <summary>Encodes the bank as a 4104-byte 32-voice bulk dump.</summary>
        public byte[] ToSysEx(int deviceChannel = 0) => DX7SysEx.CreateBulkDump(Voices, deviceChannel);

        /// <summary>
        /// Decodes a 32-voice bulk dump message (or raw 4096-byte VMEM data). Returns null if the data
        /// is not a bulk dump.
        /// </summary>
        public static DX7Bank FromSysEx(ReadOnlySpan<byte> data, string name = "Bank")
        {
            var bank = new DX7Bank(name);
            if (!DX7SysEx.TryParseBulkDump(data, bank.Voices, out var ok)) return null;
            bank.ChecksumValid = ok;
            return bank;
        }

        /// <summary>
        /// Extracts every DX7 bank from the contents of a .syx file: each 32-voice bulk dump becomes
        /// one bank; single-voice dumps are collected into extra banks of up to 32 voices. A
        /// headerless 4096-byte file is read as raw VMEM data. Returns an empty list if nothing is found.
        /// </summary>
        public static List<DX7Bank> LoadAll(byte[] fileData, string name = "Bank")
        {
            var result = new List<DX7Bank>();
            if (fileData == null || fileData.Length == 0) return result;
            if (fileData.Length == DX7SysEx.BulkDataSize && fileData[0] != 0xF0)
            {
                var raw = FromSysEx(fileData, name);
                if (raw != null) { raw.ChecksumValid = false; result.Add(raw); }
                return result;
            }

            var messages = SysEx.Split(fileData);
            // A bulk dump whose F7 is missing is dropped by Split; try the start of the file directly.
            if (messages.Count == 0 && DX7SysEx.IsBulkDump(fileData)) messages.Add(fileData);

            DX7Bank singles = null;
            var singleCount = 0;
            foreach (var msg in messages)
            {
                if (DX7SysEx.IsBulkDump(msg))
                {
                    var b = FromSysEx(msg, result.Count == 0 ? name : name + " " + (result.Count + 1));
                    if (b != null) result.Add(b);
                }
                else if (DX7SysEx.IsSingleVoiceDump(msg))
                {
                    if (singles == null || singleCount == DX7SysEx.BankSize)
                    {
                        singles = new DX7Bank(name + " (voices)");
                        singleCount = 0;
                        result.Add(singles);
                    }
                    DX7SysEx.TryParseSingleVoiceDump(msg, singles.Voices[singleCount++], out var ok);
                    if (!ok) singles.ChecksumValid = false;
                }
            }
            return result;
        }
    }
}
