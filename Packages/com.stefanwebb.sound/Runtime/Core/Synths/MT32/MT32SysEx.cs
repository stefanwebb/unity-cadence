// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Sound.Midi;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>What to include in a setup dump built by <see cref="MT32SysEx.CreateDump"/>.</summary>
    [Flags]
    public enum MT32DumpContent
    {
        /// <summary>Nothing.</summary>
        None = 0,
        /// <summary>The 64 user timbres (timbre memory).</summary>
        TimbreMemory = 1,
        /// <summary>The 128 patches (patch memory).</summary>
        PatchMemory = 2,
        /// <summary>The rhythm setup (key map).</summary>
        RhythmSetup = 4,
        /// <summary>The system area (reverb, partial reserve, MIDI channels, master volume).</summary>
        System = 8,
        /// <summary>The live part settings (patch temp) and their timbres (timbre temp).</summary>
        Parts = 16,
        /// <summary>Everything a game setup file usually contains: timbres, patches, rhythm and system.</summary>
        Setup = TimbreMemory | PatchMemory | RhythmSetup | System,
        /// <summary>Everything.</summary>
        All = Setup | Parts,
    }

    /// <summary>
    /// Builds Roland MT-32 SysEx messages: DT1 data sets for every area of the address map, RQ1
    /// requests, LCD display messages and complete setup dumps (.syx files).
    /// </summary>
    public static class MT32SysEx
    {
        /// <summary>Largest data payload per DT1 message produced by the builders (larger writes are split).</summary>
        public const int MaxDataPerMessage = 256;

        /// <summary>A DT1 (data set) message writing <paramref name="data"/> at a packed address.</summary>
        public static byte[] DataSet(int address, ReadOnlySpan<byte> data, byte deviceId = MT32Address.DefaultDeviceId) =>
            SysEx.RolandDataSet(deviceId, MT32Address.ModelId, address, data);

        /// <summary>DT1 messages writing <paramref name="data"/>, split into chunks of at most <see cref="MaxDataPerMessage"/> bytes.</summary>
        public static List<byte[]> DataSetSplit(int address, ReadOnlySpan<byte> data, byte deviceId = MT32Address.DefaultDeviceId)
        {
            var list = new List<byte[]>();
            for (var pos = 0; pos < data.Length; pos += MaxDataPerMessage)
                list.Add(DataSet(address + pos, data.Slice(pos, Math.Min(MaxDataPerMessage, data.Length - pos)), deviceId));
            return list;
        }

        /// <summary>An RQ1 (request data) message for <paramref name="size"/> bytes at a packed address.</summary>
        public static byte[] Request(int address, int size, byte deviceId = MT32Address.DefaultDeviceId)
        {
            var msg = new byte[13];
            msg[0] = 0xF0; msg[1] = MT32Address.RolandId; msg[2] = deviceId; msg[3] = MT32Address.ModelId; msg[4] = MT32Address.CommandRq1;
            MT32Address.Unpack(address, out msg[5], out msg[6], out msg[7]);
            MT32Address.Unpack(size, out msg[8], out msg[9], out msg[10]);
            msg[11] = SysEx.RolandChecksum(msg.AsSpan(5, 6));
            msg[12] = 0xF7;
            return msg;
        }

        /// <summary>A message that shows <paramref name="text"/> (padded/truncated to 20 ASCII characters) on the LCD.</summary>
        public static byte[] DisplayMessage(string text, byte deviceId = MT32Address.DefaultDeviceId)
        {
            var b = new byte[MT32Address.DisplaySize];
            for (var i = 0; i < b.Length; i++)
            {
                var c = text != null && i < text.Length ? text[i] : ' ';
                b[i] = (byte)(c >= 32 && c < 127 ? c : '?');
            }
            return DataSet(MT32Address.Display, b, deviceId);
        }

        /// <summary>The "all parameters reset" message (restores power-on state).</summary>
        public static byte[] AllParametersReset(byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.Reset, new byte[] { 0x01 }, deviceId);

        /// <summary>Uploads a timbre into part 0–7's timbre temp area: the part plays it immediately (what Sierra games do).</summary>
        public static byte[] TimbreTemp(int part, MT32Timbre timbre, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.TimbreTempAddress(part), timbre.ToBytes(), deviceId);

        /// <summary>Stores a timbre in user timbre memory slot 0–63 (select it with group <see cref="MT32TimbreGroup.Memory"/>).</summary>
        public static byte[] TimbreMemory(int slot, MT32Timbre timbre, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.TimbreMemoryAddress(slot), timbre.ToBytes(), deviceId);

        /// <summary>Writes patch memory entry 0–127 (what program change <paramref name="program"/> selects).</summary>
        public static byte[] PatchMemory(int program, MT32Patch patch, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.PatchMemoryAddress(program), patch.ToBytes(), deviceId);

        /// <summary>Writes a part's (0–7) live patch: selects a timbre and settings without a program change.</summary>
        public static byte[] PatchTemp(int part, MT32Patch patch, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.PatchTempAddress(part), patch.ToBytes(), deviceId);

        /// <summary>Sets a part's (0–8) output level 0–100 and panpot 0–14 (0 = right, 7 = centre, 14 = left).</summary>
        public static byte[] PartLevelPan(int part, int level, int panpot, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.PatchTempAddress(part, MT32PatchOffset.OutputLevel),
                new[] { (byte)Math.Max(0, Math.Min(100, level)), (byte)Math.Max(0, Math.Min(14, panpot)) }, deviceId);

        /// <summary>Maps a rhythm key 24–108.</summary>
        public static byte[] RhythmKey(int key, MT32RhythmKey mapping, byte deviceId = MT32Address.DefaultDeviceId)
        {
            var b = new byte[MT32Address.RhythmKeySize];
            mapping.Write(b);
            return DataSet(MT32Address.RhythmKeyAddress(key), b, deviceId);
        }

        /// <summary>Sets reverb mode, time 0–7 and level 0–7.</summary>
        public static byte[] Reverb(MT32ReverbMode mode, int time, int level, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.SystemAddress(MT32SystemOffset.ReverbMode),
                new[] { (byte)((int)mode & 3), (byte)Math.Max(0, Math.Min(7, time)), (byte)Math.Max(0, Math.Min(7, level)) }, deviceId);

        /// <summary>Sets the partial reserve of parts 1–8 and rhythm (9 values, 0–32, should sum to ≤ 32).</summary>
        public static byte[] PartialReserve(ReadOnlySpan<byte> reserve9, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.SystemAddress(MT32SystemOffset.PartialReserve), reserve9.Slice(0, 9), deviceId);

        /// <summary>Sets the MIDI channels (0–15, 16 = off) of parts 1–8 and rhythm.</summary>
        public static byte[] MidiChannels(ReadOnlySpan<byte> channels9, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.SystemAddress(MT32SystemOffset.MidiChannel), channels9.Slice(0, 9), deviceId);

        /// <summary>Sets the MIDI channels for a standard mapping.</summary>
        public static byte[] MidiChannels(MT32ChannelMapping mapping, byte deviceId = MT32Address.DefaultDeviceId) =>
            MidiChannels(mapping == MT32ChannelMapping.Alternate ? MT32Memory.AlternateChannels : MT32Memory.StandardChannels, deviceId);

        /// <summary>Sets the master volume 0–100.</summary>
        public static byte[] MasterVolume(int volume, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.SystemAddress(MT32SystemOffset.MasterVolume), new[] { (byte)Math.Max(0, Math.Min(100, volume)) }, deviceId);

        /// <summary>Sets master tune 0–127 (64 = 440 Hz).</summary>
        public static byte[] MasterTune(int value, byte deviceId = MT32Address.DefaultDeviceId) =>
            DataSet(MT32Address.SystemAddress(MT32SystemOffset.MasterTune), new[] { (byte)Math.Max(0, Math.Min(127, value)) }, deviceId);

        /// <summary>
        /// Builds a setup dump of <paramref name="memory"/>: DT1 messages (≤ 256 data bytes each) that
        /// recreate the selected areas when sent to an MT-32-compatible device. Concatenate with
        /// <see cref="Concat"/> to write a .syx file.
        /// </summary>
        public static List<byte[]> CreateDump(MT32Memory memory, MT32DumpContent content = MT32DumpContent.Setup,
            byte deviceId = MT32Address.DefaultDeviceId, string displayMessage = null)
        {
            var list = new List<byte[]>();
            if ((content & MT32DumpContent.System) != 0)
                list.Add(DataSet(MT32Address.System, memory.System, deviceId));
            if ((content & MT32DumpContent.TimbreMemory) != 0)
                for (var t = 0; t < MT32Address.TimbreMemoryCount; t++)
                    list.Add(DataSet(MT32Address.TimbreMemoryAddress(t), memory.GetMemoryTimbre(t), deviceId));
            if ((content & MT32DumpContent.PatchMemory) != 0)
                list.AddRange(DataSetSplit(MT32Address.PatchMemory, memory.PatchMemory, deviceId));
            if ((content & MT32DumpContent.RhythmSetup) != 0)
                list.AddRange(DataSetSplit(MT32Address.RhythmSetupTemp, memory.RhythmSetup, deviceId));
            if ((content & MT32DumpContent.Parts) != 0)
            {
                list.AddRange(DataSetSplit(MT32Address.PatchTemp, memory.PatchTemp, deviceId));
                for (var p = 0; p < MT32Address.TimbreTempCount; p++)
                    list.Add(DataSet(MT32Address.TimbreTempAddress(p), memory.GetTimbreTemp(p), deviceId));
            }
            if (displayMessage != null) list.Add(DisplayMessage(displayMessage, deviceId));
            return list;
        }

        /// <summary>Concatenates messages into one byte stream (the contents of a .syx file).</summary>
        public static byte[] Concat(IEnumerable<byte[]> messages)
        {
            var total = 0;
            foreach (var m in messages) total += m.Length;
            var result = new byte[total];
            var pos = 0;
            foreach (var m in messages) { Array.Copy(m, 0, result, pos, m.Length); pos += m.Length; }
            return result;
        }

        /// <summary>True if <paramref name="message"/> is a Roland MT-32 (model 0x16) message with a valid checksum.</summary>
        public static bool IsValidMT32Message(ReadOnlySpan<byte> message)
        {
            if (message.Length < 10 || message[0] != 0xF0 || message[1] != MT32Address.RolandId || message[3] != MT32Address.ModelId) return false;
            if (message[message.Length - 1] != 0xF7) return false;
            var sum = 0;
            for (var i = 5; i < message.Length - 1; i++) sum += message[i];
            return (sum & 0x7F) == 0;
        }

        /// <summary>The packed address of an MT-32 DT1/RQ1 message (bytes 5–7).</summary>
        public static int GetAddress(ReadOnlySpan<byte> message) => MT32Address.Pack(message[5], message[6], message[7]);
    }
}
