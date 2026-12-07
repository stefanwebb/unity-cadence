// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A SoundFont 2 bank in the project: the raw .sf2 bytes (imported by the .sf2 importer, or created in
    /// code with <see cref="Create(byte[])"/>/<see cref="Create(SoundFontFile)"/>). The bytes are parsed lazily on
    /// first use; the parsed <see cref="SoundFontFile"/> is immutable and shared, thread-safely, by every
    /// synthesizer that plays this asset.
    /// </summary>
    public sealed class SoundFontAsset : ScriptableObject
    {
        [SerializeField, HideInInspector] private byte[] bytes = Array.Empty<byte>();

        [NonSerialized] private SoundFontFile _parsed;
        [NonSerialized] private string _error;
        [NonSerialized] private bool _attempted;
        private readonly object _lock = new object();

        /// <summary>The .sf2 file contents.</summary>
        public byte[] Bytes => bytes;

        /// <summary>Size of the .sf2 data in bytes.</summary>
        public int ByteCount => bytes?.Length ?? 0;

        /// <summary>True once the bytes have been parsed (successfully or not).</summary>
        public bool IsParsed
        {
            get { lock (_lock) return _attempted; }
        }

        /// <summary>
        /// The parsed bank. Parses on first access (any thread; expect a short delay for large banks).
        /// Throws <see cref="SoundFontException"/> if the data is not a valid SoundFont.
        /// </summary>
        public SoundFontFile SoundFont
        {
            get
            {
                if (TryGetSoundFont(out var sf, out var error)) return sf;
                throw new SoundFontException($"SoundFont asset '{SafeName}' could not be parsed: {error}");
            }
        }

        /// <summary>The parse error message, or null if the bank parsed (or has not been parsed yet).</summary>
        public string Error
        {
            get { lock (_lock) return _error; }
        }

        /// <summary>Parses (once) and returns the bank, or false with an error message. Thread-safe.</summary>
        public bool TryGetSoundFont(out SoundFontFile soundFont, out string error)
        {
            lock (_lock)
            {
                if (!_attempted)
                {
                    _attempted = true;
                    try
                    {
                        if (bytes == null || bytes.Length == 0) throw new SoundFontException("The asset contains no data.");
                        _parsed = SoundFontReader.Read(bytes);
                        _error = null;
                    }
                    catch (Exception e)
                    {
                        _parsed = null;
                        _error = e.Message;
                    }
                }
                soundFont = _parsed;
                error = _error;
                return _parsed != null;
            }
        }

        /// <summary>
        /// Parses the bank and builds its playback data now (e.g. during a loading screen), so the first
        /// synthesizer does not pay for it. Safe to call from a worker thread.
        /// </summary>
        public bool Preload()
        {
            if (!TryGetSoundFont(out var sf, out _)) return false;
            sf.Prepare();
            return true;
        }

        /// <summary>Replaces the contents and discards the parsed bank (used by the importer and by tools).</summary>
        public void SetBytes(byte[] data)
        {
            lock (_lock)
            {
                bytes = data ?? Array.Empty<byte>();
                _parsed = null;
                _error = null;
                _attempted = false;
            }
        }

        /// <summary>Creates an in-memory asset from .sf2 bytes.</summary>
        public static SoundFontAsset Create(byte[] data)
        {
            var asset = CreateInstance<SoundFontAsset>();
            asset.SetBytes(data);
            return asset;
        }

        /// <summary>Creates an in-memory asset from a bank (serialized to .sf2; the given instance is reused for playback).</summary>
        public static SoundFontAsset Create(SoundFontFile soundFont)
        {
            if (soundFont == null) throw new ArgumentNullException(nameof(soundFont));
            var asset = Create(SoundFontWriter.Write(soundFont));
            lock (asset._lock)
            {
                asset._parsed = soundFont;
                asset._attempted = true;
            }
            asset.name = soundFont.Info.Name;
            return asset;
        }

        private string SafeName
        {
            get
            {
                try { return name; }
                catch (Exception) { return "(unnamed)"; } // name is main-thread only
            }
        }
    }
}
