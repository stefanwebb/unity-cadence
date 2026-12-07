// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Text;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>What a <see cref="MidiEvent"/> carries.</summary>
    public enum MidiEventKind : byte
    {
        /// <summary>A channel voice message (note, controller, program, bend, pressure) in <see cref="MidiEvent.Message"/>.</summary>
        Channel = 0,
        /// <summary>A meta event (tempo, marker, text...): <see cref="MidiEvent.MetaType"/> plus <see cref="MidiEvent.Data"/>.</summary>
        Meta = 1,
        /// <summary>A System Exclusive message (SMF "F0" event). <see cref="MidiEvent.Data"/> starts with 0xF0.</summary>
        SysEx = 2,
        /// <summary>
        /// An SMF "F7" escape packet: either the continuation of a SysEx message split over several
        /// events, or arbitrary bytes to send verbatim. <see cref="MidiEvent.Data"/> holds the raw bytes.
        /// </summary>
        SysExEscape = 3,
    }

    /// <summary>Standard MIDI File meta event type numbers (the byte after 0xFF).</summary>
    public static class MetaEventType
    {
        /// <summary>Sequence number (2 bytes).</summary>
        public const byte SequenceNumber = 0x00;
        /// <summary>Any text.</summary>
        public const byte Text = 0x01;
        /// <summary>Copyright notice.</summary>
        public const byte Copyright = 0x02;
        /// <summary>Sequence/track name.</summary>
        public const byte TrackName = 0x03;
        /// <summary>Instrument name.</summary>
        public const byte InstrumentName = 0x04;
        /// <summary>Lyric (one syllable per event, usually).</summary>
        public const byte Lyric = 0x05;
        /// <summary>Marker (rehearsal letter, section name, loop point).</summary>
        public const byte Marker = 0x06;
        /// <summary>Cue point (something happening on stage/screen at this time).</summary>
        public const byte CuePoint = 0x07;
        /// <summary>Program name.</summary>
        public const byte ProgramName = 0x08;
        /// <summary>Device (port) name.</summary>
        public const byte DeviceName = 0x09;
        /// <summary>MIDI channel prefix (1 byte).</summary>
        public const byte ChannelPrefix = 0x20;
        /// <summary>MIDI port (1 byte).</summary>
        public const byte Port = 0x21;
        /// <summary>End of track (no data).</summary>
        public const byte EndOfTrack = 0x2F;
        /// <summary>Set tempo: 3 bytes, microseconds per quarter note.</summary>
        public const byte Tempo = 0x51;
        /// <summary>SMPTE offset (5 bytes).</summary>
        public const byte SmpteOffset = 0x54;
        /// <summary>Time signature: numerator, log2(denominator), MIDI clocks per click, 32nds per quarter.</summary>
        public const byte TimeSignature = 0x58;
        /// <summary>Key signature: sharps/flats (signed, −7..7), major (0) / minor (1).</summary>
        public const byte KeySignature = 0x59;
        /// <summary>Sequencer-specific data.</summary>
        public const byte SequencerSpecific = 0x7F;

        /// <summary>True for the meta types 0x01–0x0F whose payload is text.</summary>
        public static bool IsText(byte type) => type >= 0x01 && type <= 0x0F;
    }

    /// <summary>
    /// One timed event of a MIDI track: a channel message, a meta event or a SysEx packet, positioned
    /// at an absolute tick (not a delta time). A small value type; <see cref="Data"/> is shared, not copied.
    /// </summary>
    [Serializable]
    public struct MidiEvent
    {
        /// <summary>Absolute position in ticks (pulses) from the start of the track.</summary>
        public long Tick;

        /// <summary>The kind of event.</summary>
        public MidiEventKind Kind;

        /// <summary>The message, for <see cref="MidiEventKind.Channel"/> events.</summary>
        public MidiMessage Message;

        /// <summary>The meta type (see <see cref="MetaEventType"/>), for <see cref="MidiEventKind.Meta"/> events.</summary>
        public byte MetaType;

        /// <summary>
        /// Payload: meta data bytes, the complete SysEx message (starting with 0xF0) or the raw escape
        /// bytes. Null for channel events. Treat as immutable once the event is in a track.
        /// </summary>
        public byte[] Data;

        /// <summary>Index of the track this event came from (set by <see cref="MidiFile.GetMergedEvents"/>).</summary>
        public int Track;

        // ---- Factories -------------------------------------------------------------------------

        /// <summary>A channel message at a tick.</summary>
        public static MidiEvent FromMessage(long tick, MidiMessage message) =>
            new MidiEvent { Tick = tick, Kind = MidiEventKind.Channel, Message = message };

        /// <summary>A meta event with raw payload.</summary>
        public static MidiEvent Meta(long tick, byte metaType, byte[] data) =>
            new MidiEvent { Tick = tick, Kind = MidiEventKind.Meta, MetaType = metaType, Data = data ?? Array.Empty<byte>() };

        /// <summary>A text-type meta event (text, marker, lyric, track name...), encoded as UTF-8 if needed (ASCII otherwise).</summary>
        public static MidiEvent TextMeta(long tick, byte metaType, string text) =>
            Meta(tick, metaType, EncodeText(text));

        /// <summary>A Set Tempo meta event in microseconds per quarter note.</summary>
        public static MidiEvent Tempo(long tick, int microsecondsPerQuarter)
        {
            if (microsecondsPerQuarter < 1) microsecondsPerQuarter = 1;
            if (microsecondsPerQuarter > 0xFFFFFF) microsecondsPerQuarter = 0xFFFFFF;
            return Meta(tick, MetaEventType.Tempo, new[]
            {
                (byte)(microsecondsPerQuarter >> 16), (byte)(microsecondsPerQuarter >> 8), (byte)microsecondsPerQuarter,
            });
        }

        /// <summary>A Set Tempo meta event from beats (quarter notes) per minute.</summary>
        public static MidiEvent TempoBpm(long tick, double bpm) => Tempo(tick, (int)Math.Round(60000000.0 / Math.Max(1e-3, bpm)));

        /// <summary>A Time Signature meta event, e.g. (6, 8) for 6/8. The denominator must be a power of two.</summary>
        public static MidiEvent TimeSignature(long tick, int numerator, int denominator, int clocksPerClick = 24, int thirtySecondsPerQuarter = 8)
        {
            var log2 = 0;
            while ((1 << log2) < denominator && log2 < 7) log2++;
            return Meta(tick, MetaEventType.TimeSignature, new[]
            {
                (byte)Math.Max(1, Math.Min(255, numerator)), (byte)log2, (byte)clocksPerClick, (byte)thirtySecondsPerQuarter,
            });
        }

        /// <summary>A Key Signature meta event: <paramref name="sharpsOrFlats"/> −7 (7 flats) … +7 (7 sharps).</summary>
        public static MidiEvent KeySignature(long tick, int sharpsOrFlats, bool minor) =>
            Meta(tick, MetaEventType.KeySignature, new[] { (byte)(sbyte)Math.Max(-7, Math.Min(7, sharpsOrFlats)), (byte)(minor ? 1 : 0) });

        /// <summary>An End of Track meta event.</summary>
        public static MidiEvent EndOfTrack(long tick) => Meta(tick, MetaEventType.EndOfTrack, Array.Empty<byte>());

        /// <summary>A complete SysEx message. <paramref name="message"/> must start with 0xF0 (it is added if missing).</summary>
        public static MidiEvent SysExMessage(long tick, byte[] message)
        {
            if (message == null || message.Length == 0) message = new byte[] { 0xF0, 0xF7 };
            else if (message[0] != 0xF0)
            {
                var m = new byte[message.Length + 1];
                m[0] = 0xF0;
                Array.Copy(message, 0, m, 1, message.Length);
                message = m;
            }
            return new MidiEvent { Tick = tick, Kind = MidiEventKind.SysEx, Data = message };
        }

        /// <summary>An F7 escape packet with raw bytes.</summary>
        public static MidiEvent Escape(long tick, byte[] bytes) =>
            new MidiEvent { Tick = tick, Kind = MidiEventKind.SysExEscape, Data = bytes ?? Array.Empty<byte>() };

        // ---- Accessors -------------------------------------------------------------------------

        /// <summary>True if this is a meta event of the given type.</summary>
        public bool IsMeta(byte metaType) => Kind == MidiEventKind.Meta && MetaType == metaType;

        /// <summary>True for a Note On with velocity &gt; 0.</summary>
        public bool IsNoteOn => Kind == MidiEventKind.Channel && Message.IsNoteOn;

        /// <summary>True for a Note Off or a Note On with velocity 0.</summary>
        public bool IsNoteOff => Kind == MidiEventKind.Channel && Message.IsNoteOff;

        /// <summary>True for an End of Track meta event.</summary>
        public bool IsEndOfTrack => IsMeta(MetaEventType.EndOfTrack);

        /// <summary>True for a text-type meta event (0x01–0x0F).</summary>
        public bool IsTextMeta => Kind == MidiEventKind.Meta && MetaEventType.IsText(MetaType);

        /// <summary>Microseconds per quarter note of a Set Tempo event (500000 if malformed).</summary>
        public int TempoMicroseconds =>
            Data != null && Data.Length >= 3 ? (Data[0] << 16) | (Data[1] << 8) | Data[2] : 500000;

        /// <summary>Time signature numerator (Time Signature events).</summary>
        public int TimeSignatureNumerator => Data != null && Data.Length >= 1 && Data[0] > 0 ? Data[0] : 4;

        /// <summary>Time signature denominator, e.g. 8 for 6/8 (Time Signature events).</summary>
        public int TimeSignatureDenominator => Data != null && Data.Length >= 2 && Data[1] < 8 ? 1 << Data[1] : 4;

        /// <summary>Key signature sharps (positive) or flats (negative) (Key Signature events).</summary>
        public int KeySharpsOrFlats => Data != null && Data.Length >= 1 ? (sbyte)Data[0] : 0;

        /// <summary>True for a minor key (Key Signature events).</summary>
        public bool KeyIsMinor => Data != null && Data.Length >= 2 && Data[1] != 0;

        /// <summary>Decodes the payload of a text-type meta event (UTF-8 if valid, otherwise Latin-1). Allocates.</summary>
        public string Text => DecodeText(Data);

        /// <summary>Human-readable description, for debugging and inspectors.</summary>
        public override string ToString()
        {
            switch (Kind)
            {
                case MidiEventKind.Channel: return $"{Tick}: {Message}";
                case MidiEventKind.SysEx: return $"{Tick}: SysEx ({Data?.Length ?? 0} bytes)";
                case MidiEventKind.SysExEscape: return $"{Tick}: Escape ({Data?.Length ?? 0} bytes)";
            }
            switch (MetaType)
            {
                case MetaEventType.Tempo: return $"{Tick}: Tempo {60000000.0 / TempoMicroseconds:0.##} bpm";
                case MetaEventType.TimeSignature: return $"{Tick}: Time {TimeSignatureNumerator}/{TimeSignatureDenominator}";
                case MetaEventType.KeySignature: return $"{Tick}: Key {KeySharpsOrFlats} {(KeyIsMinor ? "minor" : "major")}";
                case MetaEventType.EndOfTrack: return $"{Tick}: End of Track";
            }
            return MetaEventType.IsText(MetaType)
                ? $"{Tick}: Meta 0x{MetaType:X2} \"{Text}\""
                : $"{Tick}: Meta 0x{MetaType:X2} ({Data?.Length ?? 0} bytes)";
        }

        // ---- Text encoding ---------------------------------------------------------------------

        /// <summary>
        /// Decodes meta-event text. SMF text has no declared encoding: valid UTF-8 containing non-ASCII
        /// bytes is decoded as UTF-8, anything else as Latin-1 (every byte maps to one char).
        /// Trailing NULs are dropped.
        /// </summary>
        public static string DecodeText(byte[] data)
        {
            if (data == null || data.Length == 0) return string.Empty;
            var len = data.Length;
            while (len > 0 && data[len - 1] == 0) len--;
            var ascii = true;
            for (var i = 0; i < len; i++) if (data[i] >= 0x80) { ascii = false; break; }
            if (!ascii && IsValidUtf8(data, len)) return Encoding.UTF8.GetString(data, 0, len);
            var chars = new char[len];
            for (var i = 0; i < len; i++) chars[i] = (char)data[i];
            return new string(chars);
        }

        /// <summary>Encodes text for a meta event: ASCII/Latin-1 when every char fits in a byte, otherwise UTF-8.</summary>
        public static byte[] EncodeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return Array.Empty<byte>();
            var latin = true;
            foreach (var c in text) if (c > 0x7F) { latin = false; break; }
            if (!latin) return Encoding.UTF8.GetBytes(text);
            var b = new byte[text.Length];
            for (var i = 0; i < text.Length; i++) b[i] = (byte)text[i];
            return b;
        }

        private static bool IsValidUtf8(byte[] d, int len)
        {
            var i = 0;
            while (i < len)
            {
                var b = d[i];
                int extra;
                if (b < 0x80) extra = 0;
                else if ((b & 0xE0) == 0xC0 && b >= 0xC2) extra = 1;
                else if ((b & 0xF0) == 0xE0) extra = 2;
                else if ((b & 0xF8) == 0xF0 && b <= 0xF4) extra = 3;
                else return false;
                for (var k = 1; k <= extra; k++)
                {
                    if (i + k >= len || (d[i + k] & 0xC0) != 0x80) return false;
                }
                i += extra + 1;
            }
            return true;
        }
    }
}
