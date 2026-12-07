// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// Tolerant Standard MIDI File parser behind <see cref="MidiFile.Read(byte[])"/>. Recovers from
    /// running status, RIFF RMID wrappers, junk before the header, missing End of Track, truncated
    /// tracks, chunk lengths that are too short or too long, unknown chunks, stray system bytes and
    /// messages with missing data bytes. Every recovery is recorded in <see cref="MidiFile.Warnings"/>.
    /// </summary>
    internal static class MidiFileReader
    {
        private const int MaxWarnings = 50;

        public static MidiFile Read(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var warnings = new List<string>();
            int start = 0, end = data.Length;

            // RIFF RMID wrapper: "RIFF" size "RMID" { chunks } with the SMF in the "data" chunk.
            if (end >= 12 && Match(data, 0, "RIFF") && Match(data, 8, "RMID"))
            {
                var found = false;
                var p = 12;
                while (p + 8 <= end)
                {
                    var size = (int)Math.Min(int.MaxValue, (uint)(data[p + 4] | (data[p + 5] << 8) | (data[p + 6] << 16) | (data[p + 7] << 24)));
                    if (Match(data, p, "data"))
                    {
                        start = p + 8;
                        if ((long)start + size > end) Warn(warnings, "RMID data chunk is longer than the file; truncated.");
                        else end = start + size;
                        found = true;
                        break;
                    }
                    var next = (long)p + 8 + size + (size & 1);
                    if (next > end) break;
                    p = (int)next;
                }
                if (!found) Warn(warnings, "RMID file has no 'data' chunk; searching for MThd.");
            }

            var h = IndexOf(data, "MThd", start, end);
            if (h < 0) throw new InvalidDataException("Not a MIDI file: no 'MThd' header found.");
            if (h != start) Warn(warnings, $"Skipped {h - start} bytes before the MThd header.");
            if (h + 14 > end) throw new InvalidDataException("MIDI header is truncated.");

            var headerLen = ReadBE32(data, h + 4);
            var format = (data[h + 8] << 8) | data[h + 9];
            var declaredTracks = (data[h + 10] << 8) | data[h + 11];
            var division = (data[h + 12] << 8) | data[h + 13];

            long pos;
            if (headerLen < 6 || headerLen > 1024 || h + 8 + headerLen > end)
            {
                Warn(warnings, $"Unusual MThd length {headerLen}; assuming 6.");
                pos = h + 14;
            }
            else pos = h + 8 + headerLen;

            var file = new MidiFile();
            var tracks = new List<MidiTrack>();

            while (pos + 8 <= end)
            {
                var p = (int)pos;
                var len = ReadBE32(data, p + 4);
                if (Match(data, p, "MTrk"))
                {
                    var track = ParseTrack(data, p + 8, len, end, warnings, tracks.Count, out var next);
                    tracks.Add(track);
                    pos = next;
                }
                else if (IsChunkId(data, p))
                {
                    var next = (long)p + 8 + len;
                    if (len < 0 || next > end) break;
                    if (!Match(data, p, "MThd")) Warn(warnings, $"Skipped unknown chunk '{(char)data[p]}{(char)data[p + 1]}{(char)data[p + 2]}{(char)data[p + 3]}'.");
                    pos = next;
                }
                else
                {
                    // Garbage between chunks (e.g. an MTrk length that was too long): resynchronise.
                    var m = IndexOf(data, "MTrk", p + 1, end);
                    if (m < 0) break;
                    Warn(warnings, $"Skipped {m - p} bytes of junk between chunks.");
                    pos = m;
                }
            }

            if (tracks.Count == 0) throw new InvalidDataException("MIDI file contains no tracks.");
            if (tracks.Count != declaredTracks)
                Warn(warnings, $"Header declares {declaredTracks} tracks but {tracks.Count} were found.");

            if (format > 2)
            {
                Warn(warnings, $"Unknown SMF format {format}; treating as format 1.");
                format = 1;
            }
            if (format == 0 && tracks.Count > 1)
            {
                Warn(warnings, "Format 0 file with several tracks; treating as format 1.");
                format = 1;
            }
            file.Format = format;
            file.Tracks.AddRange(tracks);

            if ((division & 0x8000) != 0)
            {
                // SMPTE: high byte is the negative frame rate, low byte ticks per frame.
                var fps = -(sbyte)(division >> 8);
                var tpf = division & 0xFF;
                if (tpf == 0) tpf = 1;
                double realFps = fps == 29 ? 29.97 : fps;
                var nominal = fps == 29 ? 30 : fps;
                if (nominal <= 0) { nominal = 25; realFps = 25; Warn(warnings, "Invalid SMPTE frame rate; assuming 25."); }
                file.SmpteFramesPerSecond = realFps;
                file.SmpteTicksPerFrame = tpf;
                file.TicksPerQuarterNote = nominal * tpf;
                // One quarter note = nominal frames => tempo = nominal / realFps seconds per quarter.
                var micros = (int)Math.Round(1000000.0 * nominal / realFps);
                foreach (var t in file.Tracks) t.Events.RemoveAll(e => e.IsMeta(MetaEventType.Tempo));
                file.Tracks[0].Events.Insert(0, MidiEvent.Tempo(0, micros));
            }
            else if (division == 0)
            {
                Warn(warnings, "Division is 0; assuming 96 PPQ.");
                file.TicksPerQuarterNote = 96;
            }
            else file.TicksPerQuarterNote = division;

            file.Warnings.AddRange(warnings);
            return file;
        }

        private static MidiTrack ParseTrack(byte[] d, int start, int declaredLen, int fileEnd, List<string> warnings, int trackIndex, out long next)
        {
            var track = new MidiTrack();
            var events = track.Events;
            long declaredEnd = declaredLen < 0 ? long.MaxValue : (long)start + declaredLen;
            var chunkEnd = (int)Math.Min(fileEnd, declaredEnd);
            if (declaredEnd > fileEnd) Warn(warnings, $"Track {trackIndex}: chunk length runs past the end of the file.");

            var p = start;
            long tick = 0;
            byte running = 0;
            var sawEnd = false;
            var warnedSystem = false;

            // If the bytes after the declared end are not a chunk header, the declared length is probably
            // too short: parse on to the end of the file, stopping at End of Track or an "MTrk" header.
            var extended = declaredEnd < fileEnd && !IsChunkId(d, (int)declaredEnd);
            if (extended) chunkEnd = fileEnd;
            var warnedShort = false;

            while (true)
            {
                if (p >= chunkEnd) break;
                if (extended && p >= declaredEnd)
                {
                    if (p + 4 <= fileEnd && Match(d, p, "MTrk")) break;
                    if (!warnedShort) { Warn(warnings, $"Track {trackIndex}: chunk length too short; reading on."); warnedShort = true; }
                }

                if (!ReadVlq(d, ref p, chunkEnd, out var delta)) break;
                tick += delta;
                if (p >= chunkEnd) break;

                var b = d[p];
                if (b == 0xFF)
                {
                    p++;
                    if (p >= chunkEnd) break;
                    var type = d[p++];
                    if (!ReadVlq(d, ref p, chunkEnd, out var len)) break;
                    var payload = Slice(d, p, (int)Math.Min(len, chunkEnd - p));
                    if (payload.Length < len) Warn(warnings, $"Track {trackIndex}: truncated meta event.");
                    p += payload.Length;
                    if (type == MetaEventType.EndOfTrack)
                    {
                        events.Add(MidiEvent.EndOfTrack(tick));
                        sawEnd = true;
                        break;
                    }
                    events.Add(MidiEvent.Meta(tick, type, payload));
                }
                else if (b == 0xF0 || b == 0xF7)
                {
                    p++;
                    if (!ReadVlq(d, ref p, chunkEnd, out var len)) break;
                    var n = (int)Math.Min(len, chunkEnd - p);
                    if (n < len) Warn(warnings, $"Track {trackIndex}: truncated SysEx event.");
                    if (b == 0xF0)
                    {
                        var msg = new byte[n + 1];
                        msg[0] = 0xF0;
                        Array.Copy(d, p, msg, 1, n);
                        events.Add(new MidiEvent { Tick = tick, Kind = MidiEventKind.SysEx, Data = msg });
                    }
                    else events.Add(MidiEvent.Escape(tick, Slice(d, p, n)));
                    p += n;
                }
                else
                {
                    byte status;
                    if (b >= 0x80)
                    {
                        status = b;
                        p++;
                        if (b >= 0xF0)
                        {
                            // System common / real-time bytes are not legal in an SMF track; skip them.
                            if (!warnedSystem) { Warn(warnings, $"Track {trackIndex}: skipped illegal system byte 0x{b:X2}."); warnedSystem = true; }
                            var skip = MidiMessage.DataLength(b);
                            while (skip-- > 0 && p < chunkEnd && d[p] < 0x80) p++;
                            continue;
                        }
                        running = b;
                    }
                    else
                    {
                        if (running == 0)
                        {
                            if (!warnedSystem) { Warn(warnings, $"Track {trackIndex}: data byte without status; skipped."); warnedSystem = true; }
                            p++;
                            continue;
                        }
                        status = running;
                    }

                    var count = MidiMessage.DataLength(status);
                    byte d1 = 0, d2 = 0;
                    var ok = true;
                    for (var k = 0; k < count; k++)
                    {
                        if (p >= chunkEnd || d[p] >= 0x80) { ok = false; break; }
                        if (k == 0) d1 = d[p]; else d2 = d[p];
                        p++;
                    }
                    if (!ok)
                    {
                        Warn(warnings, $"Track {trackIndex}: message 0x{status:X2} is missing data bytes; dropped.");
                        continue;
                    }
                    events.Add(MidiEvent.FromMessage(tick, new MidiMessage(status, d1, d2)));
                }
            }

            if (!sawEnd)
            {
                Warn(warnings, $"Track {trackIndex}: missing End of Track; added.");
                events.Add(MidiEvent.EndOfTrack(tick));
            }

            // Decide where the next chunk starts.
            if ((extended && p > declaredEnd) || declaredEnd > fileEnd) next = p;
            else if (declaredEnd >= fileEnd || IsChunkId(d, (int)declaredEnd)) next = declaredEnd;
            else if (p + 8 <= fileEnd && IsChunkId(d, p)) next = p; // declared length too long
            else next = declaredEnd;
            return track;
        }

        // ---- Helpers ---------------------------------------------------------------------------

        private static bool ReadVlq(byte[] d, ref int p, int end, out long value)
        {
            value = 0;
            for (var i = 0; i < 4; i++)
            {
                if (p >= end) return false;
                var b = d[p++];
                value = (value << 7) | (uint)(b & 0x7F);
                if ((b & 0x80) == 0) return true;
            }
            return true; // over-long VLQ: accept the 4 bytes read
        }

        private static int ReadBE32(byte[] d, int p) =>
            (int)Math.Min(int.MaxValue, ((uint)d[p] << 24) | ((uint)d[p + 1] << 16) | ((uint)d[p + 2] << 8) | d[p + 3]);

        private static byte[] Slice(byte[] d, int p, int n)
        {
            if (n <= 0) return Array.Empty<byte>();
            var r = new byte[n];
            Array.Copy(d, p, r, 0, n);
            return r;
        }

        private static bool Match(byte[] d, int p, string id)
        {
            if (p < 0 || p + id.Length > d.Length) return false;
            for (var i = 0; i < id.Length; i++) if (d[p + i] != id[i]) return false;
            return true;
        }

        private static bool IsChunkId(byte[] d, int p)
        {
            if (p < 0 || p + 8 > d.Length) return false;
            for (var i = 0; i < 4; i++)
            {
                var c = d[p + i];
                var letter = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == ' ';
                if (!letter) return false;
            }
            return true;
        }

        private static int IndexOf(byte[] d, string id, int from, int end)
        {
            for (var i = Math.Max(0, from); i + id.Length <= end; i++)
                if (Match(d, i, id)) return i;
            return -1;
        }

        private static void Warn(List<string> warnings, string message)
        {
            if (warnings.Count < MaxWarnings) warnings.Add(message);
            else if (warnings.Count == MaxWarnings) warnings.Add("(further warnings suppressed)");
        }
    }
}
