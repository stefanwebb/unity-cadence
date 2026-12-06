// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>
    /// The MT-32 parameter memory as raw bytes, laid out exactly like the unit's address map
    /// (see <see cref="MT32Address"/>): patch temp, rhythm setup temp, timbre temp, patch memory,
    /// timbre memory, system area and display. SysEx DT1/RQ1 read and write these bytes directly;
    /// the synthesizer decodes them when notes start.
    /// <para>Not thread-safe: owned by the synthesizer's audio thread. Read from other threads only
    /// for non-critical display purposes (values may be mid-update).</para>
    /// </summary>
    public sealed class MT32Memory
    {
        /// <summary>Patch temp: 9 entries × 16 bytes (parts 1–8, rhythm).</summary>
        public readonly byte[] PatchTemp = new byte[MT32Address.PatchTempCount * MT32Address.PatchTempSize];
        /// <summary>Rhythm setup temp: 85 keys × 4 bytes (keys 24–108).</summary>
        public readonly byte[] RhythmSetup = new byte[MT32Address.RhythmKeyCount * MT32Address.RhythmKeySize];
        /// <summary>Timbre temp: 8 parts × 246 bytes.</summary>
        public readonly byte[] TimbreTemp = new byte[MT32Address.TimbreTempCount * MT32Timbre.Size];
        /// <summary>Patch memory: 128 × 8 bytes.</summary>
        public readonly byte[] PatchMemory = new byte[MT32Address.PatchCount * MT32Address.PatchSize];
        /// <summary>Timbre memory: 64 × 256 bytes (246 used per slot).</summary>
        public readonly byte[] TimbreMemory = new byte[MT32Address.TimbreMemoryCount * MT32Address.TimbreMemoryStride];
        /// <summary>System area: 23 bytes.</summary>
        public readonly byte[] System = new byte[MT32Address.SystemSize];
        /// <summary>Display area: 20 ASCII bytes.</summary>
        public readonly byte[] Display = new byte[MT32Address.DisplaySize];

        /// <summary>Default MIDI channels (0-based) of parts 1–8 and rhythm for the standard mapping.</summary>
        public static readonly byte[] StandardChannels = { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
        /// <summary>Default MIDI channels (0-based) of parts 1–8 and rhythm for the alternate mapping.</summary>
        public static readonly byte[] AlternateChannels = { 0, 1, 2, 3, 4, 5, 6, 7, 9 };
        /// <summary>The power-on partial reserve of parts 1–8 and rhythm (sums to 32).</summary>
        public static readonly byte[] DefaultPartialReserve = { 3, 10, 6, 4, 3, 0, 0, 0, 6 };
        /// <summary>The power-on programs of parts 1–8.</summary>
        public static readonly byte[] DefaultPrograms = { 0, 48, 64, 88, 72, 59, 97, 24 };

        /// <summary>Creates memory initialised to power-on defaults.</summary>
        public MT32Memory() { InitializeDefaults(); }

        /// <summary>Restores every area to its power-on state.</summary>
        public void InitializeDefaults()
        {
            // Patch memory: patch n selects preset A/B n.
            for (var p = 0; p < MT32Address.PatchCount; p++)
                MT32Patch.Default(p).Write(PatchMemory.AsSpan(p * MT32Address.PatchSize, MT32Address.PatchSize));

            // Timbre memory starts as a copy of preset group A (a convenient starting point for editing).
            Array.Clear(TimbreMemory, 0, TimbreMemory.Length);
            for (var t = 0; t < MT32Address.TimbreMemoryCount; t++)
                MT32Presets.GetPresetBytes(t).CopyTo(TimbreMemory.AsSpan(t * MT32Address.TimbreMemoryStride, MT32Timbre.Size));

            // Patch temp: default programs, level 80, centred, reverb on.
            Array.Clear(PatchTemp, 0, PatchTemp.Length);
            for (var part = 0; part < 8; part++)
            {
                var o = part * MT32Address.PatchTempSize;
                PatchMemory.AsSpan(DefaultPrograms[part] * MT32Address.PatchSize, MT32Address.PatchSize).CopyTo(PatchTemp.AsSpan(o));
                PatchTemp[o + MT32PatchOffset.OutputLevel] = 80;
                PatchTemp[o + MT32PatchOffset.Panpot] = 7;
                LoadTimbreTemp(part);
            }
            var r = 8 * MT32Address.PatchTempSize;
            PatchTemp[r + MT32PatchOffset.TimbreGroup] = (byte)MT32TimbreGroup.Rhythm;
            PatchTemp[r + MT32PatchOffset.KeyShift] = 24;
            PatchTemp[r + MT32PatchOffset.FineTune] = 50;
            PatchTemp[r + MT32PatchOffset.ReverbSwitch] = 1;
            PatchTemp[r + MT32PatchOffset.OutputLevel] = 80;
            PatchTemp[r + MT32PatchOffset.Panpot] = 7;

            // Rhythm setup: the default drum kit.
            Array.Clear(RhythmSetup, 0, RhythmSetup.Length);
            for (var key = MT32Address.RhythmFirstKey; key < MT32Address.RhythmFirstKey + MT32Address.RhythmKeyCount; key++)
                MT32RhythmBank.DefaultKey(key).Write(RhythmSetup.AsSpan((key - MT32Address.RhythmFirstKey) * 4, 4));

            // System area.
            System[MT32SystemOffset.MasterTune] = 64;
            System[MT32SystemOffset.ReverbMode] = (byte)MT32ReverbMode.Room;
            System[MT32SystemOffset.ReverbTime] = 5;
            System[MT32SystemOffset.ReverbLevel] = 3;
            DefaultPartialReserve.CopyTo(System, MT32SystemOffset.PartialReserve);
            StandardChannels.CopyTo(System, MT32SystemOffset.MidiChannel);
            System[MT32SystemOffset.MasterVolume] = 100;

            for (var i = 0; i < Display.Length; i++) Display[i] = (byte)' ';
        }

        /// <summary>
        /// Copies the timbre selected by a part's patch temp (group/number) into its timbre temp area,
        /// as a program change or a patch temp write does. Part 0–7.
        /// </summary>
        public void LoadTimbreTemp(int part)
        {
            var o = part * MT32Address.PatchTempSize;
            var group = PatchTemp[o + MT32PatchOffset.TimbreGroup] & 3;
            var number = PatchTemp[o + MT32PatchOffset.TimbreNumber] & 63;
            GetTimbreSource(group, number).CopyTo(TimbreTemp.AsSpan(part * MT32Timbre.Size, MT32Timbre.Size));
        }

        /// <summary>The 246 bytes of a timbre by group (0 A, 1 B, 2 memory, 3 rhythm) and number 0–63.</summary>
        public ReadOnlySpan<byte> GetTimbreSource(int group, int number)
        {
            switch (group & 3)
            {
                case 0: return MT32Presets.GetPresetBytes(number & 63);
                case 1: return MT32Presets.GetPresetBytes(64 + (number & 63));
                case 2: return TimbreMemory.AsSpan((number & 63) * MT32Address.TimbreMemoryStride, MT32Timbre.Size);
                default: return MT32RhythmBank.GetTimbreBytes(number & 63);
            }
        }

        /// <summary>The timbre a rhythm setup entry refers to: 0–63 timbre memory, 64–127 rhythm bank.</summary>
        public ReadOnlySpan<byte> GetRhythmTimbre(int timbre) =>
            timbre < 64 ? GetTimbreSource(2, timbre) : GetTimbreSource(3, timbre - 64);

        /// <summary>The 16-byte patch temp entry of part 0–8.</summary>
        public Span<byte> GetPatchTemp(int part) => PatchTemp.AsSpan(part * MT32Address.PatchTempSize, MT32Address.PatchTempSize);

        /// <summary>The 246-byte timbre temp area of part 0–7.</summary>
        public Span<byte> GetTimbreTemp(int part) => TimbreTemp.AsSpan(part * MT32Timbre.Size, MT32Timbre.Size);

        /// <summary>The 8-byte patch memory entry 0–127.</summary>
        public Span<byte> GetPatch(int patch) => PatchMemory.AsSpan(patch * MT32Address.PatchSize, MT32Address.PatchSize);

        /// <summary>The 246 bytes of timbre memory slot 0–63.</summary>
        public Span<byte> GetMemoryTimbre(int slot) => TimbreMemory.AsSpan(slot * MT32Address.TimbreMemoryStride, MT32Timbre.Size);

        /// <summary>The 4-byte rhythm setup entry for a key 24–108.</summary>
        public Span<byte> GetRhythmKey(int key) => RhythmSetup.AsSpan((key - MT32Address.RhythmFirstKey) * MT32Address.RhythmKeySize, MT32Address.RhythmKeySize);

        /// <summary>Locates the byte at a packed address. Returns false for unmapped addresses and the reset area.</summary>
        public bool TryLocate(int address, out byte[] array, out int index, out MT32Area area)
        {
            area = MT32Address.Decode(address, out var entry, out var offset);
            switch (area)
            {
                case MT32Area.PatchTemp: array = PatchTemp; index = entry * MT32Address.PatchTempSize + offset; return true;
                case MT32Area.RhythmSetupTemp: array = RhythmSetup; index = (entry - MT32Address.RhythmFirstKey) * 4 + offset; return true;
                case MT32Area.TimbreTemp: array = TimbreTemp; index = entry * MT32Timbre.Size + offset; return true;
                case MT32Area.PatchMemory: array = PatchMemory; index = entry * MT32Address.PatchSize + offset; return true;
                case MT32Area.TimbreMemory: array = TimbreMemory; index = entry * MT32Address.TimbreMemoryStride + offset; return true;
                case MT32Area.System: array = System; index = offset; return true;
                case MT32Area.Display: array = Display; index = offset; return true;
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
                else if (a >= MT32Address.TimbreMemory && a < MT32Address.TimbreMemory + MT32Address.TimbreMemoryCount * MT32Address.TimbreMemoryStride)
                    dest[i] = 0; // the unused tail of a 256-byte timbre memory slot reads as zero
                else return i;
            }
            return dest.Length;
        }

        /// <summary>Reads one byte (0 if unmapped).</summary>
        public byte ReadByte(int address) => TryLocate(address, out var arr, out var idx, out _) ? arr[idx] : (byte)0;
    }
}
