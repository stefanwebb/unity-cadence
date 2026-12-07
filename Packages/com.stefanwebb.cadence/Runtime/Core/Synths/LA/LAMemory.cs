// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.LA
{
    /// <summary>
    /// The MT-32 parameter memory as raw bytes, laid out exactly like the unit's address map
    /// (see <see cref="LAAddress"/>): patch temp, rhythm setup temp, timbre temp, patch memory,
    /// timbre memory, system area and display. SysEx DT1/RQ1 read and write these bytes directly;
    /// the synthesizer decodes them when notes start.
    /// <para>Not thread-safe: owned by the synthesizer's audio thread. Read from other threads only
    /// for non-critical display purposes (values may be mid-update).</para>
    /// </summary>
    public sealed class LAMemory
    {
        /// <summary>Patch temp: 9 entries × 16 bytes (parts 1–8, rhythm).</summary>
        public readonly byte[] PatchTemp = new byte[LAAddress.PatchTempCount * LAAddress.PatchTempSize];
        /// <summary>Rhythm setup temp: 85 keys × 4 bytes (keys 24–108).</summary>
        public readonly byte[] RhythmSetup = new byte[LAAddress.RhythmKeyCount * LAAddress.RhythmKeySize];
        /// <summary>Timbre temp: 8 parts × 246 bytes.</summary>
        public readonly byte[] TimbreTemp = new byte[LAAddress.TimbreTempCount * LATimbre.Size];
        /// <summary>Patch memory: 128 × 8 bytes.</summary>
        public readonly byte[] PatchMemory = new byte[LAAddress.PatchCount * LAAddress.PatchSize];
        /// <summary>Timbre memory: 64 × 256 bytes (246 used per slot).</summary>
        public readonly byte[] TimbreMemory = new byte[LAAddress.TimbreMemoryCount * LAAddress.TimbreMemoryStride];
        /// <summary>System area: 23 bytes.</summary>
        public readonly byte[] System = new byte[LAAddress.SystemSize];
        /// <summary>Display area: 20 ASCII bytes.</summary>
        public readonly byte[] Display = new byte[LAAddress.DisplaySize];

        /// <summary>Default MIDI channels (0-based) of parts 1–8 and rhythm for the standard mapping.</summary>
        public static readonly byte[] StandardChannels = { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
        /// <summary>Default MIDI channels (0-based) of parts 1–8 and rhythm for the alternate mapping.</summary>
        public static readonly byte[] AlternateChannels = { 0, 1, 2, 3, 4, 5, 6, 7, 9 };
        /// <summary>The power-on partial reserve of parts 1–8 and rhythm (sums to 32).</summary>
        public static readonly byte[] DefaultPartialReserve = { 3, 10, 6, 4, 3, 0, 0, 0, 6 };
        /// <summary>The power-on programs of parts 1–8.</summary>
        public static readonly byte[] DefaultPrograms = { 0, 48, 64, 88, 72, 59, 97, 24 };

        /// <summary>Creates memory initialised to power-on defaults.</summary>
        public LAMemory() { InitializeDefaults(); }

        /// <summary>Restores every area to its power-on state.</summary>
        public void InitializeDefaults()
        {
            // Patch memory: patch n selects preset A/B n.
            for (var p = 0; p < LAAddress.PatchCount; p++)
                LAPatch.Default(p).Write(PatchMemory.AsSpan(p * LAAddress.PatchSize, LAAddress.PatchSize));

            // Timbre memory starts as a copy of preset group A (a convenient starting point for editing).
            Array.Clear(TimbreMemory, 0, TimbreMemory.Length);
            for (var t = 0; t < LAAddress.TimbreMemoryCount; t++)
                LAPresets.GetPresetBytes(t).CopyTo(TimbreMemory.AsSpan(t * LAAddress.TimbreMemoryStride, LATimbre.Size));

            // Patch temp: default programs, level 80, centred, reverb on.
            Array.Clear(PatchTemp, 0, PatchTemp.Length);
            for (var part = 0; part < 8; part++)
            {
                var o = part * LAAddress.PatchTempSize;
                PatchMemory.AsSpan(DefaultPrograms[part] * LAAddress.PatchSize, LAAddress.PatchSize).CopyTo(PatchTemp.AsSpan(o));
                PatchTemp[o + LAPatchOffset.OutputLevel] = 80;
                PatchTemp[o + LAPatchOffset.Panpot] = 7;
                LoadTimbreTemp(part);
            }
            var r = 8 * LAAddress.PatchTempSize;
            PatchTemp[r + LAPatchOffset.TimbreGroup] = (byte)LATimbreGroup.Rhythm;
            PatchTemp[r + LAPatchOffset.KeyShift] = 24;
            PatchTemp[r + LAPatchOffset.FineTune] = 50;
            PatchTemp[r + LAPatchOffset.ReverbSwitch] = 1;
            PatchTemp[r + LAPatchOffset.OutputLevel] = 80;
            PatchTemp[r + LAPatchOffset.Panpot] = 7;

            // Rhythm setup: the default drum kit.
            Array.Clear(RhythmSetup, 0, RhythmSetup.Length);
            for (var key = LAAddress.RhythmFirstKey; key < LAAddress.RhythmFirstKey + LAAddress.RhythmKeyCount; key++)
                LARhythmBank.DefaultKey(key).Write(RhythmSetup.AsSpan((key - LAAddress.RhythmFirstKey) * 4, 4));

            // System area.
            System[LASystemOffset.MasterTune] = 64;
            System[LASystemOffset.ReverbMode] = (byte)LAReverbMode.Room;
            System[LASystemOffset.ReverbTime] = 5;
            System[LASystemOffset.ReverbLevel] = 3;
            DefaultPartialReserve.CopyTo(System, LASystemOffset.PartialReserve);
            StandardChannels.CopyTo(System, LASystemOffset.MidiChannel);
            System[LASystemOffset.MasterVolume] = 100;

            for (var i = 0; i < Display.Length; i++) Display[i] = (byte)' ';
        }

        /// <summary>
        /// Copies the timbre selected by a part's patch temp (group/number) into its timbre temp area,
        /// as a program change or a patch temp write does. Part 0–7.
        /// </summary>
        public void LoadTimbreTemp(int part)
        {
            var o = part * LAAddress.PatchTempSize;
            var group = PatchTemp[o + LAPatchOffset.TimbreGroup] & 3;
            var number = PatchTemp[o + LAPatchOffset.TimbreNumber] & 63;
            GetTimbreSource(group, number).CopyTo(TimbreTemp.AsSpan(part * LATimbre.Size, LATimbre.Size));
        }

        /// <summary>The 246 bytes of a timbre by group (0 A, 1 B, 2 memory, 3 rhythm) and number 0–63.</summary>
        public ReadOnlySpan<byte> GetTimbreSource(int group, int number)
        {
            switch (group & 3)
            {
                case 0: return LAPresets.GetPresetBytes(number & 63);
                case 1: return LAPresets.GetPresetBytes(64 + (number & 63));
                case 2: return TimbreMemory.AsSpan((number & 63) * LAAddress.TimbreMemoryStride, LATimbre.Size);
                default: return LARhythmBank.GetTimbreBytes(number & 63);
            }
        }

        /// <summary>The timbre a rhythm setup entry refers to: 0–63 timbre memory, 64–127 rhythm bank.</summary>
        public ReadOnlySpan<byte> GetRhythmTimbre(int timbre) =>
            timbre < 64 ? GetTimbreSource(2, timbre) : GetTimbreSource(3, timbre - 64);

        /// <summary>The 16-byte patch temp entry of part 0–8.</summary>
        public Span<byte> GetPatchTemp(int part) => PatchTemp.AsSpan(part * LAAddress.PatchTempSize, LAAddress.PatchTempSize);

        /// <summary>The 246-byte timbre temp area of part 0–7.</summary>
        public Span<byte> GetTimbreTemp(int part) => TimbreTemp.AsSpan(part * LATimbre.Size, LATimbre.Size);

        /// <summary>The 8-byte patch memory entry 0–127.</summary>
        public Span<byte> GetPatch(int patch) => PatchMemory.AsSpan(patch * LAAddress.PatchSize, LAAddress.PatchSize);

        /// <summary>The 246 bytes of timbre memory slot 0–63.</summary>
        public Span<byte> GetMemoryTimbre(int slot) => TimbreMemory.AsSpan(slot * LAAddress.TimbreMemoryStride, LATimbre.Size);

        /// <summary>The 4-byte rhythm setup entry for a key 24–108.</summary>
        public Span<byte> GetRhythmKey(int key) => RhythmSetup.AsSpan((key - LAAddress.RhythmFirstKey) * LAAddress.RhythmKeySize, LAAddress.RhythmKeySize);

        /// <summary>Locates the byte at a packed address. Returns false for unmapped addresses and the reset area.</summary>
        public bool TryLocate(int address, out byte[] array, out int index, out LAArea area)
        {
            area = LAAddress.Decode(address, out var entry, out var offset);
            switch (area)
            {
                case LAArea.PatchTemp: array = PatchTemp; index = entry * LAAddress.PatchTempSize + offset; return true;
                case LAArea.RhythmSetupTemp: array = RhythmSetup; index = (entry - LAAddress.RhythmFirstKey) * 4 + offset; return true;
                case LAArea.TimbreTemp: array = TimbreTemp; index = entry * LATimbre.Size + offset; return true;
                case LAArea.PatchMemory: array = PatchMemory; index = entry * LAAddress.PatchSize + offset; return true;
                case LAArea.TimbreMemory: array = TimbreMemory; index = entry * LAAddress.TimbreMemoryStride + offset; return true;
                case LAArea.System: array = System; index = offset; return true;
                case LAArea.Display: array = Display; index = offset; return true;
                default: array = null; index = 0; return false;
            }
        }

        /// <summary>
        /// Reads up to <c>dest.Length</c> bytes starting at a packed address, stopping at the first
        /// unmapped address (the padding between timbre memory slots reads as zero). Returns the number of bytes read.
        /// </summary>
        public int Read(int address, Span<byte> dest)
        {
            for (var i = 0; i < dest.Length; i++)
            {
                var a = address + i;
                if (TryLocate(a, out var arr, out var idx, out _)) dest[i] = arr[idx];
                else if (a >= LAAddress.TimbreMemory && a < LAAddress.TimbreMemory + LAAddress.TimbreMemoryCount * LAAddress.TimbreMemoryStride)
                    dest[i] = 0; // the unused tail of a 256-byte timbre memory slot reads as zero
                else return i;
            }
            return dest.Length;
        }

        /// <summary>Reads one byte (0 if unmapped).</summary>
        public byte ReadByte(int address) => TryLocate(address, out var arr, out var idx, out _) ? arr[idx] : (byte)0;
    }
}
