using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.LA;
using Xunit;
using static StefanWebb.Cadence.Tests.LA.LATestUtil;

namespace StefanWebb.Cadence.Tests.LA
{
    public class LASysExTests
    {
        [Fact]
        public void Checksum_MatchesRolandFormat()
        {
            // Master volume 100: 10 00 16 64 -> sum 0x8A -> checksum 0x76
            var msg = LASysEx.MasterVolume(100);
            Assert.Equal(new byte[] { 0xF0, 0x41, 0x10, 0x16, 0x12, 0x10, 0x00, 0x16, 0x64, 0x76, 0xF7 }, msg);
            Assert.True(LASysEx.IsValidLAMessage(msg));
            msg[8] = 0x63; // corrupt the data
            Assert.False(LASysEx.IsValidLAMessage(msg));
            Assert.True(LASysEx.IsValidLAMessage(LASysEx.DisplayMessage("Hello")));
            Assert.True(LASysEx.IsValidLAMessage(LASysEx.Request(LAAddress.System, 0x17)));
        }

        [Fact]
        public void AddressDecoding_CoversTheMap()
        {
            Assert.Equal(LAArea.PatchTemp, LAAddress.Decode(LAAddress.Pack(0x03, 0x00, 0x38), out var idx, out var off));
            Assert.Equal(3, idx); Assert.Equal(8, off);
            Assert.Equal(LAArea.PatchTemp, LAAddress.Decode(LAAddress.Pack(0x03, 0x01, 0x09), out idx, out off));
            Assert.Equal(8, idx); Assert.Equal(9, off); // rhythm part pan
            Assert.Equal(LAArea.RhythmSetupTemp, LAAddress.Decode(LAAddress.Pack(0x03, 0x01, 0x10), out idx, out off));
            Assert.Equal(24, idx); Assert.Equal(0, off);
            Assert.Equal(LAArea.RhythmSetupTemp, LAAddress.Decode(LAAddress.Pack(0x03, 0x01, 0x16), out idx, out off));
            Assert.Equal(25, idx); Assert.Equal(2, off);
            Assert.Equal(LAArea.TimbreTemp, LAAddress.Decode(LAAddress.Pack(0x04, 0x01, 0x76), out idx, out off));
            Assert.Equal(1, idx); Assert.Equal(0, off); // part 2 starts at 04 01 76 (246 bytes per part)
            Assert.Equal(LAArea.TimbreTemp, LAAddress.Decode(LAAddress.Pack(0x04, 0x00, 0x0E), out idx, out off));
            Assert.Equal(0, idx); Assert.Equal(LATimbreOffset.FirstPartial, off);
            Assert.Equal(LAArea.PatchMemory, LAAddress.Decode(LAAddress.Pack(0x05, 0x00, 0x08), out idx, out off));
            Assert.Equal(1, idx);
            Assert.Equal(LAArea.TimbreMemory, LAAddress.Decode(LAAddress.Pack(0x08, 0x02, 0x00), out idx, out off));
            Assert.Equal(1, idx); Assert.Equal(0, off);
            Assert.Equal(LAArea.None, LAAddress.Decode(LAAddress.Pack(0x08, 0x01, 0x77), out _, out _)); // slot padding
            Assert.Equal(LAArea.System, LAAddress.Decode(LAAddress.Pack(0x10, 0x00, 0x16), out _, out off));
            Assert.Equal(LASystemOffset.MasterVolume, off);
            Assert.Equal(LAArea.Display, LAAddress.Decode(LAAddress.Pack(0x20, 0x00, 0x00), out _, out _));
            Assert.Equal(LAArea.Reset, LAAddress.Decode(LAAddress.Pack(0x7F, 0x00, 0x00), out _, out _));
            Assert.Equal(LAArea.None, LAAddress.Decode(LAAddress.Pack(0x06, 0x00, 0x00), out _, out _));
            Assert.Equal("04 01 76", LAAddress.ToHex(LAAddress.TimbreTempAddress(1)));
            Assert.Equal("03 01 10", LAAddress.ToHex(LAAddress.RhythmKeyAddress(24)));
        }

        [Fact]
        public void PatchTempWrite_SelectsTimbreForPart()
        {
            var s = Create();
            // Part 1: group B (1), timbre 5 -> preset 69
            Send(s, LASysEx.DataSet(LAAddress.PatchTempAddress(0), new byte[] { 1, 5 }));
            Assert.Equal(LAPresets.Names[69], s.GetPartTimbreName(0));
            Assert.Equal(-1, s.GetPartProgram(0));
            // Level and pan
            Send(s, LASysEx.PartLevelPan(0, 55, 3));
            Assert.Equal(55, s.Memory.GetPatchTemp(0)[LAPatchOffset.OutputLevel]);
            Assert.Equal(3, s.Memory.GetPatchTemp(0)[LAPatchOffset.Panpot]);
        }

        [Fact]
        public void TimbreTempUpload_ThenNotesUseIt()
        {
            var s = Create();
            // Upload a near-sine one octave up into part 1's timbre temp (part 1 = MIDI channel 2).
            var t = SineTimbre("Uploaded", 12);
            Send(s, LASysEx.TimbreTemp(0, t));
            Assert.Equal("Uploaded", s.GetPartTimbreName(0));
            Note(s, 1, 57); // A3 + 12 = A4
            var (l, r) = TestUtil.Render(s, 0.6);
            Assert.Equal(1, s.ActivePartialCount);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 9600, 9600), 432, 448);
            TestUtil.SaveWav("la-timbre-upload", l, r, Rate);

            // Live edit: change the pitch coarse of partial 1 by one octave down via a single-byte DT1.
            Send(s, LASysEx.DataSet(LAAddress.TimbreTempAddress(0, LATimbreOffset.FirstPartial + LAPartialOffset.PitchCoarse), new byte[] { 36 }));
            Off(s, 1, 57);
            TestUtil.Render(s, 0.3);
            Note(s, 1, 57);
            (l, _) = TestUtil.Render(s, 0.6);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 9600, 9600), 216, 224);
        }

        [Fact]
        public void PatchAndTimbreMemory_ProgramChangeSelectsUserTimbre()
        {
            var s = Create();
            Send(s, LASysEx.TimbreMemory(3, SineTimbre("MemSine")));
            var patch = new LAPatch(LATimbreGroup.Memory, 3) { KeyShift = 12, BenderRange = 2 };
            Send(s, LASysEx.PatchMemory(10, patch));
            Assert.Equal("MemSine", LATimbre.ReadName(s.Memory.GetMemoryTimbre(3)));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 10));
            Assert.Equal("MemSine", s.GetPartTimbreName(0));
            Assert.Equal(10, s.GetPartProgram(0));
            Note(s, 1, 57); // key shift +12 -> A4
            var (l, _) = TestUtil.Render(s, 0.5);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 9600, 9600), 432, 448);

            // Pitch bend with the patch's bender range (2 semitones): full up -> B4 (493.9 Hz)
            s.ProcessMidiMessage(MidiMessage.PitchBend(1, 16383));
            (l, _) = TestUtil.Render(s, 0.3);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 4800, 4800), 485, 500);
        }

        [Fact]
        public void RhythmSetupWrite_RemapsKey()
        {
            var s = Create();
            // Key 36 -> rhythm timbre R-3 (Acou SD, index 2), level 100, pan centre, reverb off.
            Send(s, LASysEx.RhythmKey(36, new LARhythmKey(64 + 2, 100, 7, false)));
            var k = LARhythmKey.FromBytes(s.Memory.GetRhythmKey(36));
            Assert.Equal(66, k.Timbre);
            Assert.False(k.Reverb);
            Note(s, 9, 36);
            var (l, _) = TestUtil.Render(s, 0.3);
            Assert.True(TestUtil.Rms(l) > 0.005);
            // Silence a key by setting its level to 0
            Send(s, LASysEx.RhythmKey(38, new LARhythmKey(66, 0, 7, false)));
            var s2Before = s.ActivePartialCount;
            Note(s, 9, 38);
            Assert.Equal(s2Before, s.ActivePartialCount);
        }

        [Fact]
        public void SystemWrites_ChangeReverbReserveChannelsVolume()
        {
            var s = Create();
            Send(s, LASysEx.Reverb(LAReverbMode.Hall, 6, 4));
            Assert.Equal(LAReverbMode.Hall, s.ReverbMode);
            Assert.Equal(6, s.ReverbTime);
            Assert.Equal(4, s.ReverbLevel);
            Send(s, LASysEx.PartialReserve(new byte[] { 8, 4, 4, 4, 4, 0, 0, 0, 8 }));
            Assert.Equal(8, s.Memory.System[LASystemOffset.PartialReserve]);
            Send(s, LASysEx.MasterVolume(70));
            Assert.Equal(70, s.MasterLevel);
            Assert.Contains("Vol: 70", AfterPowerUp(s));
            Send(s, LASysEx.MidiChannels(LAChannelMapping.Alternate));
            Assert.Equal(0, s.GetPartChannel(0));
            Assert.Equal(9, s.GetPartChannel(8));
        }

        [Fact]
        public void WriteSpanningAreas_PatchTempIntoRhythmSetup()
        {
            var s = Create();
            // Start at the rhythm part's level (03 01 08) and run on into key 24's entry (03 01 10).
            var data = new byte[] { 90, 2, 0, 0, 0, 0, 0, 0, 64 + 3, 77, 11, 1 };
            Send(s, LASysEx.DataSet(LAAddress.PatchTempAddress(8, LAPatchOffset.OutputLevel), data));
            Assert.Equal(90, s.Memory.GetPatchTemp(8)[LAPatchOffset.OutputLevel]);
            Assert.Equal(2, s.Memory.GetPatchTemp(8)[LAPatchOffset.Panpot]);
            var k = LARhythmKey.FromBytes(s.Memory.GetRhythmKey(24));
            Assert.Equal(67, k.Timbre);
            Assert.Equal(77, k.Level);
            Assert.Equal(11, k.Pan);
            Assert.True(k.Reverb);

            // And a write spanning the end of patch memory into nothing: mapped bytes are written, the rest ignored.
            var last = new byte[16];
            for (var i = 0; i < 16; i++) last[i] = 2;
            Send(s, LASysEx.DataSet(LAAddress.PatchMemoryAddress(127), last));
            Assert.Equal(2, s.Memory.GetPatch(127)[LAPatchOffset.TimbreGroup]);
        }

        [Fact]
        public void AllParametersReset_RestoresDefaults()
        {
            var s = Create();
            Send(s, LASysEx.MasterVolume(20));
            Send(s, LASysEx.TimbreMemory(0, SineTimbre("Gone")));
            Send(s, LASysEx.AllParametersReset());
            Assert.Equal(100, s.MasterLevel);
            Assert.Equal(LAPresets.Names[0], LATimbre.ReadName(s.Memory.GetMemoryTimbre(0)));
            Assert.StartsWith(LALcd.DefaultPowerUpMessage, s.DisplayText);
        }

        [Fact]
        public void BadChecksum_IsRejectedAndShown()
        {
            var s = Create();
            var msg = LASysEx.MasterVolume(10);
            msg[msg.Length - 2] ^= 0x01;
            Send(s, msg);
            Assert.Equal(100, s.MasterLevel);
            Assert.Equal(1, s.ChecksumErrorCount);
            Assert.Contains("checksum", s.DisplayText);
            TestUtil.Render(s, 2.5); // the error notice times out back to the status line
            Assert.Equal("12345678R   |Vol:100", s.DisplayText);
        }

        [Fact]
        public void DeviceId_Filters()
        {
            var s = Create();
            Send(s, LASysEx.MasterVolume(10, 0x11));
            Assert.Equal(100, s.MasterLevel);
            s.AcceptAnyDeviceId = true;
            Send(s, LASysEx.MasterVolume(10, 0x11));
            Assert.Equal(10, s.MasterLevel);
            s.AcceptAnyDeviceId = false;
            s.DeviceId = 0x12;
            Send(s, LASysEx.MasterVolume(30, 0x12));
            Assert.Equal(30, s.MasterLevel);
        }

        [Fact]
        public void Rq1_RepliesWithChecksummedDataSets()
        {
            var s = Create();
            var seen = new List<byte[]>();
            s.ReplyHandler = span => seen.Add(span.ToArray());
            Send(s, LASysEx.Request(LAAddress.System, LAAddress.SystemSize));
            Assert.True(s.TryDequeueReply(out var reply));
            Assert.True(LASysEx.IsValidLAMessage(reply));
            Assert.Equal(LAAddress.System, LASysEx.GetAddress(reply));
            Assert.Equal(LAAddress.SystemSize + 10, reply.Length);
            for (var i = 0; i < LAAddress.SystemSize; i++) Assert.Equal(s.Memory.System[i], reply[8 + i]);
            Assert.Single(seen);
            Assert.False(s.TryDequeueReply(out _));

            // A 300-byte request is split into 256 + 44 bytes.
            Send(s, LASysEx.Request(LAAddress.TimbreMemory, 300));
            Assert.True(s.TryDequeueReply(out var a));
            Assert.True(s.TryDequeueReply(out var b));
            Assert.Equal(266, a.Length);
            Assert.Equal(54, b.Length);
            Assert.Equal(LAAddress.TimbreMemory + 256, LASysEx.GetAddress(b));

            // Replies can be fed back to another unit to clone its state.
            var s2 = Create();
            Send(s, LASysEx.MasterVolume(42));
            Send(s, LASysEx.Request(LAAddress.System, LAAddress.SystemSize));
            Assert.True(s.TryDequeueReply(out var sys));
            Send(s2, sys);
            Assert.Equal(42, s2.MasterLevel);
        }

        [Fact]
        public void Dump_RoundTripsThroughAnotherUnit()
        {
            var a = Create();
            Send(a, LASysEx.TimbreMemory(5, SineTimbre("Dumped")));
            Send(a, LASysEx.PatchMemory(7, new LAPatch(LATimbreGroup.Memory, 5)));
            Send(a, LASysEx.Reverb(LAReverbMode.Plate, 3, 6));
            var bytes = LASysEx.Concat(LASysEx.CreateDump(a.Memory, LADumpContent.Setup, displayMessage: "Loaded"));
            var b = Create();
            foreach (var m in SysEx.Split(bytes)) Send(b, m);
            Assert.Equal("Dumped", LATimbre.ReadName(b.Memory.GetMemoryTimbre(5)));
            Assert.Equal(LAReverbMode.Plate, b.ReverbMode);
            Assert.StartsWith("Loaded", b.DisplayText);
            Assert.Equal(0, b.ChecksumErrorCount);
        }

        [Fact]
        public void EnqueueSysEx_IsAppliedAtNextRender()
        {
            var s = Create();
            s.EnqueueSysEx(LASysEx.DisplayMessage("Queued"));
            Assert.StartsWith(LALcd.DefaultPowerUpMessage, s.DisplayText);
            TestUtil.Render(s, 0.01);
            Assert.StartsWith("Queued", s.DisplayText);
        }

        [Fact]
        public void StartupMessages_ReplayedOnReset()
        {
            var s = Create(x =>
            {
                x.StartupMessages.Add(LASysEx.TimbreMemory(0, SineTimbre("Startup")));
                x.StartupMessages.Add(LASysEx.DisplayMessage("Game ready"));
                x.StartupMessages.Add(LASysEx.AllParametersReset()); // must not recurse
                x.StartupMessages.Add(LASysEx.DisplayMessage("Game ready 2"));
            });
            Assert.StartsWith("Game ready 2", s.DisplayText);
            s.Reset();
            Assert.StartsWith("Game ready 2", s.DisplayText);
        }

        [Fact]
        public void UniversalResets_AreIgnoredLikeTheOriginalUnit()
        {
            var gmOn = new byte[] { 0xF0, 0x7E, 0x7F, 0x09, 0x01, 0xF7 };
            var s = Create();
            Send(s, LASysEx.TimbreMemory(0, SineTimbre("Kept")));
            Send(s, gmOn);
            ((StefanWebb.Cadence.Synthesis.ISynthesizer)s).ProcessSysEx(gmOn); // also through the interface
            Assert.Equal("Kept", LATimbre.ReadName(s.Memory.GetMemoryTimbre(0)));

            s.IgnoreUniversalSysEx = false;
            ((StefanWebb.Cadence.Synthesis.ISynthesizer)s).ProcessSysEx(gmOn);
            Assert.Equal(LAPresets.Names[0], LATimbre.ReadName(s.Memory.GetMemoryTimbre(0)));
        }

        private static string AfterPowerUp(LASynthesizer s)
        {
            TestUtil.Render(s, 2.0);
            return s.DisplayText;
        }
    }
}
