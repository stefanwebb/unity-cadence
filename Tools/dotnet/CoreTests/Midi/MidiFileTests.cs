using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StefanWebb.Cadence.Midi;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class MidiFileTests
    {
        // ---- helpers ---------------------------------------------------------------------------

        private static byte[] Header(int format, int tracks, int division) => new byte[]
        {
            (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6,
            0, (byte)format, (byte)(tracks >> 8), (byte)tracks, (byte)(division >> 8), (byte)division,
        };

        private static byte[] Chunk(string id, byte[] body, int? declaredLength = null)
        {
            var len = declaredLength ?? body.Length;
            var r = new List<byte> { (byte)id[0], (byte)id[1], (byte)id[2], (byte)id[3], (byte)(len >> 24), (byte)(len >> 16), (byte)(len >> 8), (byte)len };
            r.AddRange(body);
            return r.ToArray();
        }

        private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

        private static readonly byte[] RunningStatusTrack =
        {
            0x00, 0x90, 0x3C, 0x64,       // note on C4
            0x60, 0x3C, 0x00,             // running status: note on vel 0 (= off) after 96 ticks
            0x00, 0x40, 0x64,             // running status: note on E4
            0x60, 0x80, 0x40, 0x40,       // explicit note off
            0x00, 0xFF, 0x2F, 0x00,
        };

        // ---- tests -----------------------------------------------------------------------------

        [Fact]
        public void Reads_RunningStatus()
        {
            var data = Concat(Header(0, 1, 96), Chunk("MTrk", RunningStatusTrack));
            var f = MidiFile.Read(data);
            Assert.Empty(f.Warnings);
            Assert.Equal(0, f.Format);
            Assert.Equal(96, f.TicksPerQuarterNote);
            var ev = f.Tracks[0].Events;
            Assert.Equal(5, ev.Count);
            Assert.True(ev[0].IsNoteOn);
            Assert.Equal(0x3C, ev[0].Message.Data1);
            Assert.True(ev[1].IsNoteOff);
            Assert.Equal(96, ev[1].Tick);
            Assert.True(ev[2].IsNoteOn);
            Assert.Equal(0x40, ev[2].Message.Data1);
            Assert.Equal(96, ev[2].Tick);
            Assert.True(ev[3].IsNoteOff);
            Assert.Equal(192, ev[3].Tick);
            Assert.True(ev[4].IsEndOfTrack);
        }

        [Fact]
        public void Reads_RmidWrapper()
        {
            var smf = Concat(Header(0, 1, 96), Chunk("MTrk", RunningStatusTrack));
            var dataChunk = new List<byte> { (byte)'d', (byte)'a', (byte)'t', (byte)'a' };
            dataChunk.AddRange(BitConverter.GetBytes(smf.Length));
            dataChunk.AddRange(smf);
            var riff = new List<byte> { (byte)'R', (byte)'I', (byte)'F', (byte)'F' };
            riff.AddRange(BitConverter.GetBytes(4 + dataChunk.Count));
            riff.AddRange(new[] { (byte)'R', (byte)'M', (byte)'I', (byte)'D' });
            riff.AddRange(dataChunk);
            var f = MidiFile.Read(riff.ToArray());
            Assert.Equal(2, f.NoteCount);
            Assert.Empty(f.Warnings);
        }

        [Fact]
        public void Recovers_MissingEndOfTrack_AndTruncation()
        {
            var track = RunningStatusTrack.Take(RunningStatusTrack.Length - 4).ToArray(); // no EOT
            var f = MidiFile.Read(Concat(Header(0, 1, 96), Chunk("MTrk", track)));
            Assert.Equal(2, f.NoteCount);
            Assert.True(f.Tracks[0].Events.Last().IsEndOfTrack);
            Assert.Contains(f.Warnings, w => w.Contains("End of Track"));

            // Declared length longer than the file, data cut mid-event.
            var cut = Concat(Header(0, 1, 96), Chunk("MTrk", RunningStatusTrack.Take(9).ToArray(), declaredLength: 500));
            var g = MidiFile.Read(cut);
            Assert.Single(g.Tracks);
            Assert.True(g.Tracks[0].Events.Count >= 2);
            Assert.NotEmpty(g.Warnings);
        }

        [Fact]
        public void Recovers_TooShortChunkLength()
        {
            var data = Concat(Header(1, 2, 96), Chunk("MTrk", RunningStatusTrack, declaredLength: 5), Chunk("MTrk", RunningStatusTrack));
            var f = MidiFile.Read(data);
            Assert.Equal(2, f.Tracks.Count);
            Assert.Equal(2, f.Tracks[0].NoteCount);
            Assert.Equal(2, f.Tracks[1].NoteCount);
        }

        [Fact]
        public void Recovers_TooLongChunkLength()
        {
            // First track claims to be 4 bytes longer than it is: those bytes are the next chunk's header.
            var data = Concat(Header(1, 2, 96), Chunk("MTrk", RunningStatusTrack, declaredLength: RunningStatusTrack.Length + 4), Chunk("MTrk", RunningStatusTrack));
            var f = MidiFile.Read(data);
            Assert.Equal(2, f.Tracks.Count);
            Assert.Equal(4, f.NoteCount);
        }

        [Fact]
        public void Skips_UnknownChunks_AndJunkBeforeHeader()
        {
            var junk = new byte[128];
            junk[3] = 0x42;
            var data = Concat(junk, Header(1, 1, 96), Chunk("XFIH", new byte[] { 1, 2, 3, 4, 5 }), Chunk("MTrk", RunningStatusTrack));
            var f = MidiFile.Read(data);
            Assert.Single(f.Tracks);
            Assert.Equal(2, f.NoteCount);
            Assert.Contains(f.Warnings, w => w.Contains("XFIH"));
        }

        [Fact]
        public void Throws_OnNonMidiData()
        {
            Assert.Throws<InvalidDataException>(() => MidiFile.Read(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
            Assert.False(MidiFile.TryRead(new byte[10], out _, out var err));
            Assert.NotNull(err);
        }

        [Fact]
        public void Converts_SmpteDivision_ToPpqAndTempo()
        {
            // 25 fps, 40 ticks per frame = 1000 ticks per second.
            var track = new byte[] { 0x00, 0x90, 0x3C, 0x64, 0x87, 0x68, 0x80, 0x3C, 0x00, 0x00, 0xFF, 0x2F, 0x00 }; // off after 1000 ticks
            var f = MidiFile.Read(Concat(Header(0, 1, 0xE728), Chunk("MTrk", track)));
            Assert.Equal(25, f.SmpteFramesPerSecond);
            Assert.Equal(40, f.SmpteTicksPerFrame);
            Assert.Equal(1000, f.TicksPerQuarterNote);
            var map = f.CreateTempoMap();
            Assert.Equal(1.0, map.TicksToSeconds(1000), 9);

            // 29.97 drop frame
            var g = MidiFile.Read(Concat(Header(0, 1, 0xE350), Chunk("MTrk", track))); // -29, 80 tpf
            Assert.Equal(29.97, g.SmpteFramesPerSecond, 3);
            Assert.Equal(1.0, g.CreateTempoMap().TicksToSeconds(29.97 * 80), 4);
        }

        [Fact]
        public void Reads_SysEx_AndJoinsDividedPackets()
        {
            var track = new byte[]
            {
                0x00, 0xF0, 0x05, 0x7E, 0x7F, 0x09, 0x01, 0xF7,        // GM on (complete)
                0x10, 0xF0, 0x03, 0x41, 0x10, 0x42,                   // first packet, no F7
                0x10, 0xF7, 0x03, 0x12, 0x00, 0xF7,                   // continuation with F7
                0x00, 0xF7, 0x02, 0xF8, 0xFA,                         // escape (real-time bytes)
                0x00, 0xFF, 0x2F, 0x00,
            };
            var f = MidiFile.Read(Concat(Header(0, 1, 96), Chunk("MTrk", track)));
            var ev = f.Tracks[0].Events;
            Assert.Equal(MidiEventKind.SysEx, ev[0].Kind);
            Assert.Equal(new byte[] { 0xF0, 0x7E, 0x7F, 0x09, 0x01, 0xF7 }, ev[0].Data);
            Assert.Equal(MidiEventKind.SysEx, ev[1].Kind);
            Assert.Equal(MidiEventKind.SysExEscape, ev[2].Kind);

            var seq = f.ToSequence();
            var sysex = Enumerable.Range(0, seq.EventCount).Select(seq.GetEvent).Where(e => e.Kind == MidiEventKind.SysEx).ToList();
            Assert.Equal(2, sysex.Count);
            Assert.Equal(new byte[] { 0xF0, 0x41, 0x10, 0x42, 0x12, 0x00, 0xF7 }, sysex[1].Data);
            Assert.Equal(32, sysex[1].Tick);

            // Round trip keeps the packets.
            var back = MidiFile.Read(f.ToBytes());
            Assert.Equal(ev.Count, back.Tracks[0].Events.Count);
            for (var i = 0; i < ev.Count; i++)
            {
                Assert.Equal(ev[i].Kind, back.Tracks[0].Events[i].Kind);
                Assert.Equal(ev[i].Tick, back.Tracks[0].Events[i].Tick);
                Assert.Equal(ev[i].Data ?? Array.Empty<byte>(), back.Tracks[0].Events[i].Data ?? Array.Empty<byte>());
            }
        }

        [Fact]
        public void WriteThenRead_RoundTripsEveryEventKind()
        {
            var file = new MidiFile(960, 1);
            var t0 = new MidiTrack("Song");
            t0.Add(MidiEvent.Tempo(0, 600000));
            t0.Add(MidiEvent.TimeSignature(0, 6, 8));
            t0.Add(MidiEvent.KeySignature(0, -3, true));
            t0.Add(MidiEvent.TextMeta(0, MetaEventType.Copyright, "(c) nobody"));
            t0.Add(MidiEvent.TextMeta(960, MetaEventType.Marker, "Verse"));
            t0.Add(MidiEvent.TextMeta(1920, MetaEventType.CuePoint, "Explosion"));
            t0.Add(MidiEvent.TextMeta(100, MetaEventType.Text, "Grüße")); // UTF-8
            t0.Add(MidiEvent.Meta(200, MetaEventType.SequencerSpecific, new byte[] { 0x00, 0x00, 0x41, 1, 2 }));
            t0.Add(MidiEvent.Tempo(3840, 400000));
            file.Tracks.Add(t0);
            var t1 = new MidiTrack("Lead");
            t1.Add(MidiEvent.TextMeta(0, MetaEventType.InstrumentName, "Flute"));
            t1.Add(0, MidiMessage.ProgramChange(2, 73));
            t1.Add(0, MidiMessage.ControlChange(2, 7, 90));
            t1.Add(0, MidiMessage.NoteOn(2, 72, 100));
            t1.Add(MidiEvent.TextMeta(0, MetaEventType.Lyric, "La"));
            t1.Add(480, MidiMessage.NoteOff(2, 72, 64));
            t1.Add(480, MidiMessage.PitchBend(2, 12000));
            t1.Add(500, MidiMessage.ChannelPressure(2, 33));
            t1.Add(510, MidiMessage.PolyPressure(2, 72, 44));
            t1.Add(MidiEvent.SysExMessage(600, new byte[] { 0xF0, 0x43, 0x10, 0x4C, 0x00, 0x00, 0x7E, 0x00, 0xF7 }));
            t1.Add(MidiEvent.EndOfTrack(5000));
            file.Tracks.Add(t1);

            foreach (var running in new[] { true, false })
            {
                var bytes = file.ToBytes(running);
                var back = MidiFile.Read(bytes);
                Assert.Empty(back.Warnings);
                Assert.Equal(1, back.Format);
                Assert.Equal(960, back.TicksPerQuarterNote);
                Assert.Equal(2, back.Tracks.Count);
                for (var ti = 0; ti < 2; ti++)
                {
                    var a = file.Tracks[ti].Events;
                    var b = back.Tracks[ti].Events;
                    var expectedCount = a.Count + (a.Last().IsEndOfTrack ? 0 : 1);
                    Assert.Equal(expectedCount, b.Count);
                    for (var i = 0; i < a.Count; i++)
                    {
                        Assert.Equal(a[i].Tick, b[i].Tick);
                        Assert.Equal(a[i].Kind, b[i].Kind);
                        Assert.Equal(a[i].Message, b[i].Message);
                        Assert.Equal(a[i].MetaType, b[i].MetaType);
                        Assert.Equal(a[i].Data ?? Array.Empty<byte>(), b[i].Data ?? Array.Empty<byte>());
                    }
                }
                Assert.Equal("Grüße", back.Tracks[0].Events.First(e => e.IsMeta(MetaEventType.Text)).Text);
                Assert.Equal("Song", back.Name);
                Assert.Equal(5000, back.LengthTicks);
                // Bytes are stable: writing again gives identical output.
                Assert.Equal(bytes, back.ToBytes(running));
            }
            var scale = new MidiBuilder().Track("c", 0).Chord(0, 1, "Cmaj7").Chord(1, 1, "Dm7").Build();
            Assert.True(scale.ToBytes(true).Length < scale.ToBytes(false).Length);
        }

        [Fact]
        public void MergedEvents_AreTimeOrdered_TrackOrderedWithinTick_EndsWithEndOfTrack()
        {
            var b = new MidiBuilder(480).Tempo(100).Marker(1, "A");
            b.Track("x", 0).Note(0, 1, 60).Note(1, 1, 62);
            b.Track("y", 1).Note(0.5, 1, 64).Note(1, 1, 65);
            var f = b.Build();
            var m = f.GetMergedEvents();
            for (var i = 1; i < m.Length; i++) Assert.True(m[i].Tick >= m[i - 1].Tick);
            Assert.True(m.Last().IsEndOfTrack);
            Assert.Single(m, e => e.IsEndOfTrack);
            // At beat 1 the conductor's marker comes before track 1 and 2 events.
            var atBeat1 = m.Where(e => e.Tick == 480).ToList();
            Assert.True(atBeat1[0].IsMeta(MetaEventType.Marker));
            Assert.True(atBeat1.Select(e => e.Track).SequenceEqual(atBeat1.Select(e => e.Track).OrderBy(x => x)));
        }

        [Fact]
        public void Format2_PlaysPatternsInSequence()
        {
            var f = new MidiFile(96, 2);
            for (var p = 0; p < 2; p++)
            {
                var t = new MidiTrack();
                t.Add(0, MidiMessage.NoteOn(0, 60 + p, 100));
                t.Add(96, MidiMessage.NoteOff(0, 60 + p));
                t.Add(MidiEvent.EndOfTrack(192));
                f.Tracks.Add(t);
            }
            var m = f.GetMergedEvents();
            Assert.Equal(192, m.First(e => e.IsNoteOn && e.Message.Data1 == 61).Tick);
            Assert.Equal(384, f.LengthTicks);
            Assert.Equal(384, m.Last().Tick);
        }

        [Fact]
        public void ConvertToFormat0_KeepsAllEvents()
        {
            var f = MidiTestUtil.Scale(8).Build();
            var notes = f.NoteCount;
            f.ConvertToFormat0();
            Assert.Equal(0, f.Format);
            Assert.Single(f.Tracks);
            Assert.Equal(notes, f.NoteCount);
            var back = MidiFile.Read(f.ToBytes());
            Assert.Equal(notes, back.NoteCount);
        }

        [Fact]
        public void TextDecoding_FallsBackToLatin1()
        {
            Assert.Equal("café", MidiEvent.DecodeText(new byte[] { (byte)'c', (byte)'a', (byte)'f', 0xE9 }));
            Assert.Equal("café", MidiEvent.DecodeText(System.Text.Encoding.UTF8.GetBytes("café")));
            Assert.Equal("abc", MidiEvent.DecodeText(new byte[] { (byte)'a', (byte)'b', (byte)'c', 0 }));
        }
    }
}
