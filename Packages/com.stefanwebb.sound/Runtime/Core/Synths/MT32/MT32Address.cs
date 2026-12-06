// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>The memory areas of the MT-32-style parameter address space.</summary>
    public enum MT32Area
    {
        /// <summary>Address not mapped to anything.</summary>
        None,
        /// <summary>Patch temporary area: the live settings of parts 1–8 and the rhythm part (16 bytes each).</summary>
        PatchTemp,
        /// <summary>Rhythm setup temporary area: per-key timbre, level, pan and reverb switch (4 bytes per key).</summary>
        RhythmSetupTemp,
        /// <summary>Timbre temporary area: the live, editable timbre of each melodic part (246 bytes each).</summary>
        TimbreTemp,
        /// <summary>Patch memory: 128 program-change entries (8 bytes each).</summary>
        PatchMemory,
        /// <summary>Timbre memory: 64 user timbres (246 bytes each on a 256-byte stride).</summary>
        TimbreMemory,
        /// <summary>System area: master tune, reverb, partial reserve, MIDI channels, master volume.</summary>
        System,
        /// <summary>Display: writing ASCII here shows a 20-character message on the LCD.</summary>
        Display,
        /// <summary>Writing anything here resets all parameters to their power-on values.</summary>
        Reset,
    }

    /// <summary>
    /// The MT-32 parameter address map, as documented in the unit's MIDI implementation. Roland
    /// addresses are three 7-bit bytes <c>aa bb cc</c>; this API "packs" them into one linear integer
    /// <c>(aa &lt;&lt; 14) | (bb &lt;&lt; 7) | cc</c>, so consecutive bytes have consecutive packed addresses.
    /// </summary>
    public static class MT32Address
    {
        /// <summary>Roland manufacturer ID.</summary>
        public const byte RolandId = 0x41;
        /// <summary>Model ID of the MT-32 family (LA sound module).</summary>
        public const byte ModelId = 0x16;
        /// <summary>The device ID the MT-32 answers to by default (unit 17).</summary>
        public const byte DefaultDeviceId = 0x10;
        /// <summary>Roland command: request data 1 (RQ1).</summary>
        public const byte CommandRq1 = 0x11;
        /// <summary>Roland command: data set 1 (DT1).</summary>
        public const byte CommandDt1 = 0x12;

        /// <summary>Patch temp area, part 1 (03 00 00). Parts 1–8 then the rhythm part, 16 bytes apart.</summary>
        public const int PatchTemp = 0x03 << 14;
        /// <summary>Size of one patch temp entry.</summary>
        public const int PatchTempSize = 16;
        /// <summary>Number of patch temp entries (8 melodic parts + rhythm part).</summary>
        public const int PatchTempCount = 9;

        /// <summary>Rhythm setup temp area, key 24 (03 01 10). 4 bytes per key.</summary>
        public const int RhythmSetupTemp = (0x03 << 14) | (0x01 << 7) | 0x10;
        /// <summary>Size of one rhythm key entry.</summary>
        public const int RhythmKeySize = 4;
        /// <summary>Lowest key of the rhythm setup map.</summary>
        public const int RhythmFirstKey = 24;
        /// <summary>Number of rhythm keys (24–108; the original MT-32 only uses 24–87).</summary>
        public const int RhythmKeyCount = 85;

        /// <summary>Timbre temp area, part 1 (04 00 00). 246 bytes per part.</summary>
        public const int TimbreTemp = 0x04 << 14;
        /// <summary>Number of timbre temp areas (one per melodic part).</summary>
        public const int TimbreTempCount = 8;

        /// <summary>Patch memory, patch 1 (05 00 00). 8 bytes per patch.</summary>
        public const int PatchMemory = 0x05 << 14;
        /// <summary>Size of one patch memory entry.</summary>
        public const int PatchSize = 8;
        /// <summary>Number of patches.</summary>
        public const int PatchCount = 128;

        /// <summary>Timbre memory, timbre I-1 (08 00 00). 256-byte stride (02 00 in 7-bit addressing).</summary>
        public const int TimbreMemory = 0x08 << 14;
        /// <summary>Address stride of one timbre memory slot.</summary>
        public const int TimbreMemoryStride = 256;
        /// <summary>Number of user timbre memory slots.</summary>
        public const int TimbreMemoryCount = 64;

        /// <summary>System area (10 00 00).</summary>
        public const int System = 0x10 << 14;
        /// <summary>Size of the system area.</summary>
        public const int SystemSize = 0x17;

        /// <summary>Display area (20 00 00): up to 20 ASCII characters.</summary>
        public const int Display = 0x20 << 14;
        /// <summary>Number of LCD characters.</summary>
        public const int DisplaySize = 20;

        /// <summary>All parameters reset (7F 00 00).</summary>
        public const int Reset = 0x7F << 14;

        /// <summary>Packs three 7-bit address bytes into a linear address.</summary>
        public static int Pack(int a, int b, int c) => ((a & 0x7F) << 14) | ((b & 0x7F) << 7) | (c & 0x7F);

        /// <summary>Splits a packed address into its three 7-bit bytes.</summary>
        public static void Unpack(int address, out byte a, out byte b, out byte c)
        {
            a = (byte)((address >> 14) & 0x7F);
            b = (byte)((address >> 7) & 0x7F);
            c = (byte)(address & 0x7F);
        }

        /// <summary>Formats a packed address as "aa bb cc" hex.</summary>
        public static string ToHex(int address)
        {
            Unpack(address, out var a, out var b, out var c);
            return a.ToString("X2") + " " + b.ToString("X2") + " " + c.ToString("X2");
        }

        /// <summary>Patch temp address of a part (0–7 melodic, 8 rhythm) plus a byte offset (see <see cref="MT32PatchOffset"/>).</summary>
        public static int PatchTempAddress(int part, int offset = 0) => PatchTemp + part * PatchTempSize + offset;

        /// <summary>Rhythm setup address of a key (24–108) plus a byte offset (0 timbre, 1 level, 2 pan, 3 reverb).</summary>
        public static int RhythmKeyAddress(int key, int offset = 0) => RhythmSetupTemp + (key - RhythmFirstKey) * RhythmKeySize + offset;

        /// <summary>Timbre temp address of a melodic part (0–7) plus a byte offset within the timbre.</summary>
        public static int TimbreTempAddress(int part, int offset = 0) => TimbreTemp + part * MT32Timbre.Size + offset;

        /// <summary>Patch memory address of a patch (0–127) plus a byte offset.</summary>
        public static int PatchMemoryAddress(int patch, int offset = 0) => PatchMemory + patch * PatchSize + offset;

        /// <summary>Timbre memory address of a slot (0–63) plus a byte offset within the timbre.</summary>
        public static int TimbreMemoryAddress(int slot, int offset = 0) => TimbreMemory + slot * TimbreMemoryStride + offset;

        /// <summary>System area address of a parameter (see <see cref="MT32SystemOffset"/>).</summary>
        public static int SystemAddress(int offset) => System + offset;

        /// <summary>
        /// Classifies a packed address. Returns the area and the index of the entry within it
        /// (part, key, patch or slot; 0 for single-block areas) and the byte offset within the entry.
        /// </summary>
        public static MT32Area Decode(int address, out int index, out int offset)
        {
            index = 0;
            offset = 0;
            int rel;
            if ((rel = address - PatchTemp) >= 0 && rel < PatchTempCount * PatchTempSize)
            {
                index = rel / PatchTempSize; offset = rel % PatchTempSize; return MT32Area.PatchTemp;
            }
            if ((rel = address - RhythmSetupTemp) >= 0 && rel < RhythmKeyCount * RhythmKeySize)
            {
                index = RhythmFirstKey + rel / RhythmKeySize; offset = rel % RhythmKeySize; return MT32Area.RhythmSetupTemp;
            }
            if ((rel = address - TimbreTemp) >= 0 && rel < TimbreTempCount * MT32Timbre.Size)
            {
                index = rel / MT32Timbre.Size; offset = rel % MT32Timbre.Size; return MT32Area.TimbreTemp;
            }
            if ((rel = address - PatchMemory) >= 0 && rel < PatchCount * PatchSize)
            {
                index = rel / PatchSize; offset = rel % PatchSize; return MT32Area.PatchMemory;
            }
            if ((rel = address - TimbreMemory) >= 0 && rel < TimbreMemoryCount * TimbreMemoryStride)
            {
                index = rel / TimbreMemoryStride; offset = rel % TimbreMemoryStride;
                return offset < MT32Timbre.Size ? MT32Area.TimbreMemory : MT32Area.None;
            }
            if ((rel = address - System) >= 0 && rel < SystemSize) { offset = rel; return MT32Area.System; }
            if ((rel = address - Display) >= 0 && rel < DisplaySize) { offset = rel; return MT32Area.Display; }
            if (address >= Reset && address < Reset + 0x4000) { offset = address - Reset; return MT32Area.Reset; }
            return MT32Area.None;
        }
    }

    /// <summary>Byte offsets within a patch (patch memory entry or the first 8 bytes of a patch temp entry).</summary>
    public static class MT32PatchOffset
    {
        /// <summary>Timbre group 0–3 (A, B, I = memory, R = rhythm).</summary>
        public const int TimbreGroup = 0;
        /// <summary>Timbre number 0–63.</summary>
        public const int TimbreNumber = 1;
        /// <summary>Key shift 0–48 (−24..+24 semitones).</summary>
        public const int KeyShift = 2;
        /// <summary>Fine tune 0–100 (−50..+50 cents).</summary>
        public const int FineTune = 3;
        /// <summary>Bender range 0–24 semitones.</summary>
        public const int BenderRange = 4;
        /// <summary>Assign mode 0–3 (POLY 1–4).</summary>
        public const int AssignMode = 5;
        /// <summary>Reverb switch 0–1.</summary>
        public const int ReverbSwitch = 6;
        /// <summary>Patch temp only: part output level 0–100 (also set by CC 7).</summary>
        public const int OutputLevel = 8;
        /// <summary>Patch temp only: panpot 0–14 (0 = right, 7 = centre, 14 = left; also set by CC 10).</summary>
        public const int Panpot = 9;
    }

    /// <summary>Byte offsets within the system area.</summary>
    public static class MT32SystemOffset
    {
        /// <summary>Master tune 0–127 (64 = A 440 Hz, about 0.8 cent per step).</summary>
        public const int MasterTune = 0x00;
        /// <summary>Reverb mode 0–3 (Room, Hall, Plate, Tap delay).</summary>
        public const int ReverbMode = 0x01;
        /// <summary>Reverb time 0–7.</summary>
        public const int ReverbTime = 0x02;
        /// <summary>Reverb level 0–7.</summary>
        public const int ReverbLevel = 0x03;
        /// <summary>Partial reserve for parts 1–8 and rhythm (9 bytes, 0–32 each).</summary>
        public const int PartialReserve = 0x04;
        /// <summary>MIDI channel of parts 1–8 and rhythm (9 bytes, 0–15, 16 = off).</summary>
        public const int MidiChannel = 0x0D;
        /// <summary>Master volume 0–100.</summary>
        public const int MasterVolume = 0x16;
    }

    /// <summary>Byte offsets of the timbre common parameters (the 14 bytes before the four partials).</summary>
    public static class MT32TimbreOffset
    {
        /// <summary>Timbre name, 10 ASCII characters.</summary>
        public const int Name = 0x00;
        /// <summary>Structure of partials 1 and 2 (0–12 = structure 1–13).</summary>
        public const int Structure12 = 0x0A;
        /// <summary>Structure of partials 3 and 4 (0–12 = structure 1–13).</summary>
        public const int Structure34 = 0x0B;
        /// <summary>Partial mute: bit n set = partial n+1 sounds (0–15).</summary>
        public const int PartialMute = 0x0C;
        /// <summary>Envelope mode: 0 normal, 1 no sustain.</summary>
        public const int EnvMode = 0x0D;
        /// <summary>Offset of partial 1's parameters; partial n starts at <c>FirstPartial + n * 58</c>.</summary>
        public const int FirstPartial = 0x0E;
    }
}
