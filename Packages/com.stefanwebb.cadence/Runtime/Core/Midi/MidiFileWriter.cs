// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>Standard MIDI File serialiser behind <see cref="MidiFile.Write"/>.</summary>
    internal static class MidiFileWriter
    {
        public static void Write(MidiFile file, Stream stream, bool useRunningStatus)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            var format = file.Format;
            if (format == 0 && file.Tracks.Count > 1) format = 1;
            if (format < 0 || format > 2) format = 1;

            WriteId(stream, "MThd");
            WriteBE32(stream, 6);
            WriteBE16(stream, format);
            WriteBE16(stream, file.Tracks.Count);
            WriteBE16(stream, file.TicksPerQuarterNote & 0x7FFF);

            using (var body = new MemoryStream())
            {
                foreach (var track in file.Tracks)
                {
                    body.SetLength(0);
                    WriteTrack(track, body, useRunningStatus);
                    WriteId(stream, "MTrk");
                    WriteBE32(stream, (int)body.Length);
                    body.Position = 0;
                    body.CopyTo(stream);
                }
            }
        }

        private static void WriteTrack(MidiTrack track, Stream s, bool useRunningStatus)
        {
            var events = track.Events;
            // Tolerate unsorted lists by sorting a copy.
            var sorted = true;
            for (var i = 1; i < events.Count; i++) if (events[i].Tick < events[i - 1].Tick) { sorted = false; break; }
            if (!sorted)
            {
                track = track.Clone();
                track.Sort();
                events = track.Events;
            }

            long last = 0, end = 0;
            byte running = 0;
            foreach (var e in events)
            {
                if (e.Tick > end) end = e.Tick;
                if (e.IsEndOfTrack) continue;
                var tick = Math.Max(last, e.Tick);
                WriteVlq(s, tick - last);
                last = tick;

                switch (e.Kind)
                {
                    case MidiEventKind.Channel:
                    {
                        var status = e.Message.Status;
                        if (status < 0x80 || status >= 0xF0)
                        {
                            // Not representable as a channel event; write as an escape packet.
                            s.WriteByte(0xF7);
                            var n = 1 + MidiMessage.DataLength(status);
                            WriteVlq(s, n);
                            s.WriteByte(status);
                            if (n > 1) s.WriteByte((byte)(e.Message.Data1 & 0x7F));
                            if (n > 2) s.WriteByte((byte)(e.Message.Data2 & 0x7F));
                            running = 0;
                            break;
                        }
                        if (!useRunningStatus || status != running) s.WriteByte(status);
                        running = status;
                        var count = MidiMessage.DataLength(status);
                        if (count > 0) s.WriteByte((byte)(e.Message.Data1 & 0x7F));
                        if (count > 1) s.WriteByte((byte)(e.Message.Data2 & 0x7F));
                        break;
                    }
                    case MidiEventKind.Meta:
                    {
                        var data = e.Data ?? Array.Empty<byte>();
                        s.WriteByte(0xFF);
                        s.WriteByte(e.MetaType);
                        WriteVlq(s, data.Length);
                        s.Write(data, 0, data.Length);
                        running = 0; // meta events cancel running status
                        break;
                    }
                    case MidiEventKind.SysEx:
                    {
                        var data = e.Data ?? Array.Empty<byte>();
                        var skip = data.Length > 0 && data[0] == 0xF0 ? 1 : 0;
                        s.WriteByte(0xF0);
                        WriteVlq(s, data.Length - skip);
                        s.Write(data, skip, data.Length - skip);
                        running = 0;
                        break;
                    }
                    case MidiEventKind.SysExEscape:
                    {
                        var data = e.Data ?? Array.Empty<byte>();
                        s.WriteByte(0xF7);
                        WriteVlq(s, data.Length);
                        s.Write(data, 0, data.Length);
                        running = 0;
                        break;
                    }
                }
            }

            WriteVlq(s, Math.Max(0, end - last));
            s.WriteByte(0xFF);
            s.WriteByte(MetaEventType.EndOfTrack);
            s.WriteByte(0);
        }

        /// <summary>Writes a variable-length quantity (max 0x0FFFFFFF; larger values are clamped).</summary>
        internal static void WriteVlq(Stream s, long value)
        {
            if (value < 0) value = 0;
            if (value > 0x0FFFFFFF) value = 0x0FFFFFFF;
            var v = (uint)value;
            var buffer = v & 0x7F;
            while ((v >>= 7) > 0)
            {
                buffer <<= 8;
                buffer |= (v & 0x7F) | 0x80;
            }
            while (true)
            {
                s.WriteByte((byte)buffer);
                if ((buffer & 0x80) != 0) buffer >>= 8;
                else break;
            }
        }

        private static void WriteId(Stream s, string id)
        {
            foreach (var c in id) s.WriteByte((byte)c);
        }

        private static void WriteBE32(Stream s, int v)
        {
            s.WriteByte((byte)(v >> 24));
            s.WriteByte((byte)(v >> 16));
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)v);
        }

        private static void WriteBE16(Stream s, int v)
        {
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)v);
        }
    }
}
