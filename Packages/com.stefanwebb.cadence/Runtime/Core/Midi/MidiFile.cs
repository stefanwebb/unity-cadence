// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// A Standard MIDI File (SMF) in memory: format, timing division and tracks of absolute-tick events.
    /// <para>
    /// Read files with <see cref="Read(byte[])"/> (tolerant of the usual real-world damage: running
    /// status, RIFF RMID wrappers, missing End of Track, truncated tracks, wrong chunk lengths, unknown
    /// chunks), write them with <see cref="ToBytes"/>, build them in code with <see cref="MidiBuilder"/>,
    /// and play them by converting to a <see cref="MidiSequence"/> (<see cref="ToSequence"/>).
    /// </para>
    /// <para>
    /// Timing is always expressed in pulses per quarter note (<see cref="TicksPerQuarterNote"/>). Files
    /// using SMPTE division are converted on load to an equivalent PPQ plus a fixed tempo (see
    /// <see cref="SmpteFramesPerSecond"/>), so the rest of the system never has to care.
    /// </para>
    /// </summary>
    public sealed class MidiFile
    {
        /// <summary>The default division used by <see cref="MidiBuilder"/> and new files.</summary>
        public const int DefaultTicksPerQuarterNote = 480;

        private int _ppq = DefaultTicksPerQuarterNote;

        /// <summary>SMF format: 0 (one multi-channel track), 1 (simultaneous tracks) or 2 (independent patterns).</summary>
        public int Format { get; set; } = 1;

        /// <summary>Timing division in ticks (pulses) per quarter note, 1–32767.</summary>
        public int TicksPerQuarterNote
        {
            get => _ppq;
            set => _ppq = Math.Max(1, Math.Min(32767, value));
        }

        /// <summary>
        /// If the file on disk used SMPTE division, its frame rate (24, 25, 29.97 or 30); otherwise 0.
        /// Such files are converted to PPQ = frames × <see cref="SmpteTicksPerFrame"/> (×30/29.97 for drop
        /// frame) with a fixed tempo of one quarter note per second, and their tempo events are dropped.
        /// </summary>
        public double SmpteFramesPerSecond { get; internal set; }

        /// <summary>Ticks per SMPTE frame of the original file (0 for PPQ files).</summary>
        public int SmpteTicksPerFrame { get; internal set; }

        /// <summary>The tracks, in file order. In format 1, track 0 is conventionally the tempo ("conductor") track.</summary>
        public readonly List<MidiTrack> Tracks = new List<MidiTrack>();

        /// <summary>Problems the reader recovered from (empty for a clean file). Useful to show in importers.</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>Creates an empty format-1 file with the given division.</summary>
        public MidiFile(int ticksPerQuarterNote = DefaultTicksPerQuarterNote, int format = 1)
        {
            TicksPerQuarterNote = ticksPerQuarterNote;
            Format = format;
        }

        // ---- Reading / writing ------------------------------------------------------------------

        /// <summary>Parses SMF (.mid/.kar) or RIFF RMID (.rmi) data. Throws <see cref="InvalidDataException"/> if no MIDI data is found.</summary>
        public static MidiFile Read(byte[] data) => MidiFileReader.Read(data);

        /// <summary>Parses SMF or RMID data from a stream (read to the end).</summary>
        public static MidiFile Read(Stream stream)
        {
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return Read(ms.ToArray());
            }
        }

        /// <summary>Loads and parses a file from disk.</summary>
        public static MidiFile Load(string path) => Read(File.ReadAllBytes(path));

        /// <summary>Parses data without throwing. Returns false and an error message on failure.</summary>
        public static bool TryRead(byte[] data, out MidiFile file, out string error)
        {
            try
            {
                file = Read(data);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                file = null;
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Serialises the file as SMF bytes. Running status is used for compactness unless disabled.</summary>
        public byte[] ToBytes(bool useRunningStatus = true)
        {
            using (var ms = new MemoryStream())
            {
                Write(ms, useRunningStatus);
                return ms.ToArray();
            }
        }

        /// <summary>Writes the file as SMF to a stream.</summary>
        public void Write(Stream stream, bool useRunningStatus = true) => MidiFileWriter.Write(this, stream, useRunningStatus);

        /// <summary>Writes the file as SMF to disk.</summary>
        public void Save(string path, bool useRunningStatus = true)
        {
            using (var f = File.Create(path)) Write(f, useRunningStatus);
        }

        // ---- Views -----------------------------------------------------------------------------

        /// <summary>
        /// All events of all tracks merged into one time-ordered array, ready for playback.
        /// Events at the same tick are ordered by track index, then by their order within the track,
        /// so conductor-track events (tempo, markers) come before notes at the same tick.
        /// <see cref="MidiEvent.Track"/> is set to the source track. End of Track events are omitted,
        /// except one final End of Track at <see cref="LengthTicks"/>.
        /// <para>Format 2 files (independent patterns) are played one pattern after another.</para>
        /// </summary>
        public MidiEvent[] GetMergedEvents()
        {
            var total = 0;
            foreach (var t in Tracks) total += t.Events.Count;
            var result = new List<MidiEvent>(total + 1);

            if (Format == 2)
            {
                long offset = 0;
                for (var ti = 0; ti < Tracks.Count; ti++)
                {
                    long end = 0;
                    foreach (var e in Tracks[ti].Events)
                    {
                        if (e.Tick > end) end = e.Tick;
                        if (e.IsEndOfTrack) continue;
                        var c = e;
                        c.Tick += offset;
                        c.Track = ti;
                        result.Add(c);
                    }
                    offset += end;
                }
                result.Add(new MidiEvent { Tick = offset, Kind = MidiEventKind.Meta, MetaType = MetaEventType.EndOfTrack, Data = Array.Empty<byte>() });
                return result.ToArray();
            }

            // k-way merge by (tick, track, index).
            var pos = new int[Tracks.Count];
            long length = 0;
            while (true)
            {
                var best = -1;
                long bestTick = long.MaxValue;
                for (var ti = 0; ti < Tracks.Count; ti++)
                {
                    var evs = Tracks[ti].Events;
                    while (pos[ti] < evs.Count && evs[pos[ti]].IsEndOfTrack)
                    {
                        if (evs[pos[ti]].Tick > length) length = evs[pos[ti]].Tick;
                        pos[ti]++;
                    }
                    if (pos[ti] >= evs.Count) continue;
                    var t = evs[pos[ti]].Tick;
                    if (t < bestTick) { bestTick = t; best = ti; }
                }
                if (best < 0) break;
                var ev = Tracks[best].Events[pos[best]++];
                ev.Track = best;
                if (ev.Tick > length) length = ev.Tick;
                result.Add(ev);
            }
            result.Add(new MidiEvent { Tick = length, Kind = MidiEventKind.Meta, MetaType = MetaEventType.EndOfTrack, Data = Array.Empty<byte>(), Track = 0 });
            return result.ToArray();
        }

        /// <summary>Builds the tempo/time-signature map of the file. Allocates; cache it.</summary>
        public TempoMap CreateTempoMap() => new TempoMap(TicksPerQuarterNote, GetMergedEvents());

        /// <summary>Compiles the file into an immutable, playback-ready <see cref="MidiSequence"/>. Allocates; cache it.</summary>
        public MidiSequence ToSequence() => new MidiSequence(this);

        /// <summary>Length in ticks: the latest event or End of Track of any track (sum of tracks for format 2).</summary>
        public long LengthTicks
        {
            get
            {
                long l = 0;
                if (Format == 2)
                {
                    foreach (var t in Tracks) l += t.EndTick;
                    return l;
                }
                foreach (var t in Tracks) l = Math.Max(l, t.EndTick);
                return l;
            }
        }

        /// <summary>Duration in seconds at the file's own tempo. Allocates (builds a tempo map).</summary>
        public double DurationSeconds => CreateTempoMap().TicksToSeconds(LengthTicks);

        /// <summary>The name of the first track (the song title by convention), or null.</summary>
        public string Name => Tracks.Count > 0 ? Tracks[0].Name : null;

        /// <summary>Total number of notes in all tracks.</summary>
        public int NoteCount
        {
            get
            {
                var n = 0;
                foreach (var t in Tracks) n += t.NoteCount;
                return n;
            }
        }

        /// <summary>
        /// Converts the file to format 0 (all events in one track) in place. Useful before exporting to
        /// hardware or software that only reads format 0.
        /// </summary>
        public void ConvertToFormat0()
        {
            if (Format == 0 && Tracks.Count <= 1) return;
            var merged = GetMergedEvents();
            var track = new MidiTrack();
            foreach (var e in merged)
            {
                var c = e;
                c.Track = 0;
                track.Events.Add(c);
            }
            Tracks.Clear();
            Tracks.Add(track);
            Format = 0;
        }

        /// <summary>A deep-enough copy: new track lists (payload arrays are shared, they are treated as immutable).</summary>
        public MidiFile Clone()
        {
            var f = new MidiFile(TicksPerQuarterNote, Format)
            {
                SmpteFramesPerSecond = SmpteFramesPerSecond,
                SmpteTicksPerFrame = SmpteTicksPerFrame,
            };
            foreach (var t in Tracks) f.Tracks.Add(t.Clone());
            return f;
        }

        /// <inheritdoc/>
        public override string ToString() => $"MidiFile format {Format}, {Tracks.Count} tracks, {TicksPerQuarterNote} PPQ";
    }
}
