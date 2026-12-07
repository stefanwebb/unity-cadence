// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A Standard MIDI File in the project (.mid, .midi, .rmi, .kar import as this), or created at
    /// runtime from a <see cref="MidiFile"/> (e.g. a song written with <see cref="MidiBuilder"/>).
    /// Stores the raw SMF bytes and parses them lazily; the parsed <see cref="File"/> and the
    /// playback-ready <see cref="Sequence"/> are cached.
    /// <para>Access <see cref="File"/> and <see cref="Sequence"/> from the main thread. The returned
    /// <see cref="MidiSequence"/> is immutable and may then be used on any thread.</para>
    /// </summary>
    [PreferBinarySerialization]
    public sealed class MidiFileAsset : ScriptableObject
    {
        [SerializeField, HideInInspector] private byte[] bytes = Array.Empty<byte>();

        [NonSerialized] private MidiFile _file;
        [NonSerialized] private MidiSequence _sequence;
        [NonSerialized] private string _error;
        [NonSerialized] private bool _parsed;

        /// <summary>The raw file contents (SMF or RMID).</summary>
        public byte[] Bytes => bytes;

        /// <summary>
        /// The parsed file, or null if the bytes are not valid MIDI (see <see cref="ParseError"/>).
        /// Treat it as read-only: <see cref="Sequence"/> is compiled from it once.
        /// </summary>
        public MidiFile File
        {
            get
            {
                EnsureParsed();
                return _file;
            }
        }

        /// <summary>The playback-ready sequence (cached), or null if the file could not be parsed.</summary>
        public MidiSequence Sequence
        {
            get
            {
                EnsureParsed();
                if (_sequence == null && _file != null) _sequence = _file.ToSequence();
                return _sequence;
            }
        }

        /// <summary>Why parsing failed, or null.</summary>
        public string ParseError
        {
            get
            {
                EnsureParsed();
                return _error;
            }
        }

        /// <summary>Duration in seconds at the song's own tempo (0 if invalid).</summary>
        public double DurationSeconds => Sequence?.DurationSeconds ?? 0;

        /// <summary>Replaces the contents and clears the caches.</summary>
        public void SetBytes(byte[] data)
        {
            bytes = data ?? Array.Empty<byte>();
            Invalidate();
        }

        /// <summary>Creates an in-memory asset from a file (serialised immediately, so later changes to <paramref name="file"/> are not reflected).</summary>
        public static MidiFileAsset Create(MidiFile file, string assetName = null)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            var asset = CreateInstance<MidiFileAsset>();
            asset.name = assetName ?? file.Name ?? "MIDI Song";
            asset.SetBytes(file.ToBytes());
            return asset;
        }

        /// <summary>Creates an in-memory asset from a builder.</summary>
        public static MidiFileAsset Create(MidiBuilder builder, string assetName = null) => Create(builder.Build(), assetName);

        private void EnsureParsed()
        {
            if (_parsed) return;
            _parsed = true;
            if (bytes == null || bytes.Length == 0)
            {
                _error = "Empty MIDI data.";
                return;
            }
            if (!MidiFile.TryRead(bytes, out _file, out _error)) _file = null;
        }

        private void Invalidate()
        {
            _parsed = false;
            _file = null;
            _sequence = null;
            _error = null;
        }

        private void OnValidate() => Invalidate();
    }
}
