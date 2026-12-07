// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using StefanWebb.Cadence.Midi;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Summary of a MIDI file for inspectors (computed once per asset and cached).</summary>
    internal sealed class MidiFileSummary
    {
        public sealed class TrackInfo
        {
            public string Name;
            public string Instrument;
            public string Channels;
            public string Programs;
            public int Notes;
            public int Events;
        }

        public string Error;
        public int Format, Ppq, TrackCount, NoteCount, SysExCount, LyricCount, BarCount;
        public double SmpteFps;
        public double Duration;
        public long LengthTicks;
        public double InitialBpm, MinBpm, MaxBpm;
        public int TempoChanges;
        public string TimeSignature, KeySignature, Copyright, Title;
        public string LoopInfo;
        public readonly List<TrackInfo> Tracks = new List<TrackInfo>();
        public readonly List<string> Markers = new List<string>();
        public readonly List<string> Warnings = new List<string>();

        private static readonly string[] MajorKeys = { "Cb", "Gb", "Db", "Ab", "Eb", "Bb", "F", "C", "G", "D", "A", "E", "B", "F#", "C#" };
        private static readonly string[] MinorKeys = { "Ab", "Eb", "Bb", "F", "C", "G", "D", "A", "E", "B", "F#", "C#", "G#", "D#", "A#" };

        public static MidiFileSummary Create(MidiFileAsset asset)
        {
            var s = new MidiFileSummary();
            var file = asset.File;
            if (file == null)
            {
                s.Error = asset.ParseError ?? "Not a MIDI file.";
                return s;
            }
            var seq = asset.Sequence;
            var map = seq.TempoMap;
            s.Format = file.Format;
            s.Ppq = file.TicksPerQuarterNote;
            s.SmpteFps = file.SmpteFramesPerSecond;
            s.TrackCount = file.Tracks.Count;
            s.NoteCount = seq.NoteCount;
            s.Duration = seq.DurationSeconds;
            s.LengthTicks = seq.LengthTicks;
            s.BarCount = seq.BarCount;
            s.Title = seq.Name;
            s.Warnings.AddRange(file.Warnings);

            s.InitialBpm = map.InitialBpm;
            s.MinBpm = s.MaxBpm = s.InitialBpm;
            for (var i = 0; i < map.TempoCount; i++)
            {
                if (map.GetTempoTick(i) > seq.LengthTicks) break;
                var bpm = 60000000.0 / map.GetTempoMicroseconds(i);
                s.MinBpm = Math.Min(s.MinBpm, bpm);
                s.MaxBpm = Math.Max(s.MaxBpm, bpm);
            }
            s.TempoChanges = map.TempoCount - 1;
            s.TimeSignature = map.GetTimeSignature(0) + (map.TimeSignatureCount > 1 ? $" (+{map.TimeSignatureCount - 1} changes)" : "");

            foreach (var t in file.Tracks)
            {
                var info = new TrackInfo { Name = t.Name, Instrument = t.InstrumentName, Notes = t.NoteCount, Events = t.Events.Count };
                var channels = new SortedSet<int>();
                var programs = new List<string>();
                foreach (var e in t.Events)
                {
                    if (e.Kind == MidiEventKind.Channel)
                    {
                        channels.Add(e.Message.Channel);
                        if (e.Message.Command == MidiCommand.ProgramChange)
                        {
                            var name = e.Message.Channel == GeneralMidi.PercussionChannel
                                ? $"Drum kit {e.Message.Data1}"
                                : $"{e.Message.Data1}: {GeneralMidi.GetProgramName(e.Message.Data1)}";
                            if (!programs.Contains(name)) programs.Add(name);
                        }
                    }
                    else if (e.Kind == MidiEventKind.SysEx) s.SysExCount++;
                    else if (e.IsMeta(MetaEventType.Lyric)) s.LyricCount++;
                    else if (e.IsMeta(MetaEventType.Copyright) && s.Copyright == null) s.Copyright = e.Text;
                    else if (e.IsMeta(MetaEventType.KeySignature) && s.KeySignature == null)
                    {
                        var k = Math.Max(-7, Math.Min(7, e.KeySharpsOrFlats)) + 7;
                        s.KeySignature = e.KeyIsMinor ? MinorKeys[k] + " minor" : MajorKeys[k] + " major";
                    }
                }
                if (channels.Contains(GeneralMidi.PercussionChannel) && programs.Count == 0 && info.Notes > 0) programs.Add("Drums");
                info.Channels = channels.Count == 0 ? "–" : string.Join(", ", channels.Select(c => (c + 1).ToString()));
                info.Programs = programs.Count == 0 ? (channels.Count == 0 ? "" : "(default)") : string.Join(", ", programs.Take(4)) + (programs.Count > 4 ? ", …" : "");
                s.Tracks.Add(info);
            }

            foreach (var m in seq.Markers)
            {
                var pos = map.TicksToMusicalPosition(m.Tick);
                var kind = m.Kind == MidiMarkerKind.CuePoint ? "cue " : "";
                s.Markers.Add($"{kind}\"{m.Name}\"  bar {pos}  ({FormatTime(map.TicksToSeconds(m.Tick))})");
            }

            if (seq.HasLoopPoints)
            {
                var src = seq.LoopEndTick >= 0 || seq.FindMarker("loopStart") >= 0 ? "markers" : "CC 111";
                var end = seq.LoopEndTick >= 0 ? seq.LoopEndTick : seq.LengthTicks;
                s.LoopInfo = $"{map.TicksToMusicalPosition(seq.LoopStartTick)} → {map.TicksToMusicalPosition(end)}  ({FormatTime(map.TicksToSeconds(seq.LoopStartTick))} → {FormatTime(map.TicksToSeconds(end))}, from {src})";
            }
            return s;
        }

        public static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            var m = (int)(seconds / 60);
            return $"{m}:{seconds - m * 60:00.0}";
        }
    }

    /// <summary>Draws MIDI file information and the preview controls (shared by the importer and asset inspectors).</summary>
    internal static class MidiFileInfoGUI
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MidiFileAsset, Entry> Cache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<MidiFileAsset, Entry>();

        private sealed class Entry
        {
            public byte[] Bytes;
            public MidiFileSummary Summary;
        }
        private static bool _showTracks = true, _showMarkers = true, _showWarnings;

        public static MidiFileSummary GetSummary(MidiFileAsset asset)
        {
            var entry = Cache.GetOrCreateValue(asset);
            if (entry.Summary != null && ReferenceEquals(entry.Bytes, asset.Bytes)) return entry.Summary;
            entry.Bytes = asset.Bytes;
            entry.Summary = MidiFileSummary.Create(asset);
            return entry.Summary;
        }

        public static void Draw(MidiFileAsset asset)
        {
            if (asset == null) return;
            var s = GetSummary(asset);
            if (s.Error != null)
            {
                EditorGUILayout.HelpBox(s.Error, MessageType.Error);
                return;
            }

            MidiPreviewGUI.Draw(asset);
            EditorGUILayout.Space();

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (!string.IsNullOrEmpty(s.Title)) Row("Title", s.Title);
                Row("Format", s.Format + (s.SmpteFps > 0 ? $"  (SMPTE {s.SmpteFps} fps, converted)" : ""));
                Row("Division", $"{s.Ppq} PPQ");
                Row("Duration", $"{MidiFileSummary.FormatTime(s.Duration)}  ({s.BarCount} bars, {s.LengthTicks} ticks)");
                Row("Tempo", s.TempoChanges == 0
                    ? $"{s.InitialBpm:0.##} BPM"
                    : $"{s.InitialBpm:0.##} BPM  ({s.TempoChanges} changes, {s.MinBpm:0.#}–{s.MaxBpm:0.#})");
                Row("Time signature", s.TimeSignature);
                if (s.KeySignature != null) Row("Key", s.KeySignature);
                Row("Notes", $"{s.NoteCount} in {s.TrackCount} tracks");
                if (s.SysExCount > 0) Row("SysEx", s.SysExCount.ToString());
                if (s.LyricCount > 0) Row("Lyrics", $"{s.LyricCount} events (karaoke)");
                Row("Loop", s.LoopInfo ?? "none (loops the whole song)");
                if (s.Copyright != null) Row("Copyright", s.Copyright);
            }

            _showTracks = EditorGUILayout.Foldout(_showTracks, $"Tracks ({s.Tracks.Count})", true);
            if (_showTracks)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    for (var i = 0; i < s.Tracks.Count; i++)
                    {
                        var t = s.Tracks[i];
                        var title = $"{i + 1}. {(string.IsNullOrEmpty(t.Name) ? "(unnamed)" : t.Name)}";
                        if (!string.IsNullOrEmpty(t.Instrument)) title += $"  [{t.Instrument}]";
                        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
                        EditorGUI.indentLevel++;
                        EditorGUILayout.LabelField($"Channels {t.Channels} · {t.Notes} notes · {t.Events} events", EditorStyles.miniLabel);
                        if (!string.IsNullOrEmpty(t.Programs)) EditorGUILayout.LabelField(t.Programs, EditorStyles.wordWrappedMiniLabel);
                        EditorGUI.indentLevel--;
                    }
                }
            }

            if (s.Markers.Count > 0)
            {
                _showMarkers = EditorGUILayout.Foldout(_showMarkers, $"Markers ({s.Markers.Count})", true);
                if (_showMarkers)
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        foreach (var m in s.Markers.Take(100)) EditorGUILayout.LabelField(m, EditorStyles.miniLabel);
                        if (s.Markers.Count > 100) EditorGUILayout.LabelField($"… {s.Markers.Count - 100} more", EditorStyles.miniLabel);
                    }
                }
            }

            if (s.Warnings.Count > 0)
            {
                _showWarnings = EditorGUILayout.Foldout(_showWarnings, $"Reader warnings ({s.Warnings.Count})", true);
                if (_showWarnings)
                {
                    var sb = new StringBuilder();
                    foreach (var w in s.Warnings) sb.AppendLine(w);
                    EditorGUILayout.HelpBox(sb.ToString().TrimEnd(), MessageType.Warning);
                }
            }
        }

        private static void Row(string label, string value) => EditorGUILayout.LabelField(label, value);
    }
}
