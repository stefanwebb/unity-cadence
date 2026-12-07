using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;
using Xunit;

namespace StefanWebb.Cadence.Tests.DX7
{
    public class DX7SysExTests
    {
        private static DX7Bank RandomBank(int seed)
        {
            var rnd = new Random(seed);
            var bank = new DX7Bank("Random");
            for (var i = 0; i < 32; i++) bank.Voices[i].CopyFrom(DX7TestHelpers.RandomPatch(rnd));
            return bank;
        }

        [Fact]
        public void BulkDump_HasCorrectLayoutAndChecksum()
        {
            var dump = RandomBank(1).ToSysEx(3);
            Assert.Equal(4104, dump.Length);
            Assert.Equal(new byte[] { 0xF0, 0x43, 0x03, 0x09, 0x20, 0x00 }, dump[..6]);
            Assert.Equal(0xF7, dump[4103]);
            var sum = 0;
            for (var i = 6; i < 6 + 4096; i++) { sum += dump[i]; Assert.True(dump[i] < 128); }
            Assert.Equal(0, (sum + dump[4102]) & 0x7F);
        }

        [Fact]
        public void BulkDump_RoundTripIsBitExact()
        {
            for (var seed = 0; seed < 5; seed++)
            {
                var bank = RandomBank(seed);
                var dump = bank.ToSysEx();
                var decoded = DX7Bank.FromSysEx(dump);
                Assert.NotNull(decoded);
                Assert.True(decoded.ChecksumValid);
                for (var v = 0; v < 32; v++) Assert.True(bank.Voices[v].ContentEquals(decoded.Voices[v]), $"voice {v}");
                Assert.Equal(dump, decoded.ToSysEx());
            }
        }

        [Fact]
        public void BulkDump_RawBytesRoundTripBitExact()
        {
            // Pack arbitrary valid packed data (from the encoder) → decode → encode must match byte for byte.
            var dump = RandomBank(42).ToSysEx();
            var patches = new DX7Patch[32];
            for (var i = 0; i < 32; i++) patches[i] = new DX7Patch();
            Assert.True(DX7SysEx.TryParseBulkDump(dump, patches, out var ok));
            Assert.True(ok);
            var again = DX7SysEx.CreateBulkDump(patches);
            Assert.Equal(dump, again);
        }

        [Fact]
        public void BulkDump_ToleratesBadOrMissingChecksumAndHeaderlessData()
        {
            var bank = RandomBank(7);
            var dump = bank.ToSysEx();

            var bad = (byte[])dump.Clone();
            bad[4102] ^= 0x55;
            var b1 = DX7Bank.FromSysEx(bad);
            Assert.NotNull(b1);
            Assert.False(b1.ChecksumValid);
            Assert.True(b1.Voices[5].ContentEquals(bank.Voices[5]));

            // Missing checksum and F7
            var truncated = dump[..(6 + 4096)];
            var b2 = DX7Bank.LoadAll(truncated);
            Assert.Single(b2);
            Assert.True(b2[0].Voices[31].ContentEquals(bank.Voices[31]));

            // Raw VMEM without header
            var raw = dump[6..(6 + 4096)];
            var b3 = DX7Bank.LoadAll(raw);
            Assert.Single(b3);
            Assert.True(b3[0].Voices[0].ContentEquals(bank.Voices[0]));
        }

        [Fact]
        public void BulkDump_ClampsOutOfRangeValues()
        {
            var dump = RandomBank(3).ToSysEx();
            dump[6 + 0] = 127;        // OP6 rate 1 > 99
            dump[6 + 110] = 0x7F;     // algorithm with junk high bits
            dump[6 + 117] = 100;      // transpose > 48
            dump[6 + 12] = 0x7F;      // detune 15 > 14
            var bank = DX7Bank.FromSysEx(dump);
            Assert.Equal(99, bank.Voices[0].Operators[5].Rates[0]);
            Assert.Equal(31, bank.Voices[0].Algorithm);
            Assert.Equal(48, bank.Voices[0].Transpose);
            Assert.Equal(14, bank.Voices[0].Operators[5].Detune);
        }

        [Fact]
        public void LoadAll_FindsMultipleBanksAndSingleVoices()
        {
            var a = RandomBank(10).ToSysEx();
            var b = RandomBank(11).ToSysEx();
            var single = DX7SysEx.CreateSingleVoiceDump(DX7TestHelpers.RandomPatch(new Random(5)));
            var file = new byte[a.Length + b.Length + single.Length];
            a.CopyTo(file, 0);
            b.CopyTo(file, a.Length);
            single.CopyTo(file, a.Length + b.Length);
            var banks = DX7Bank.LoadAll(file, "Test");
            Assert.Equal(3, banks.Count);
            Assert.Equal("Test", banks[0].Name);
        }

        [Fact]
        public void SingleVoice_RoundTripAndChecksum()
        {
            var rnd = new Random(99);
            for (var n = 0; n < 20; n++)
            {
                var p = DX7TestHelpers.RandomPatch(rnd);
                var msg = DX7SysEx.CreateSingleVoiceDump(p, 2);
                Assert.Equal(163, msg.Length);
                Assert.Equal(new byte[] { 0xF0, 0x43, 0x02, 0x00, 0x01, 0x1B }, msg[..6]);
                var q = new DX7Patch();
                Assert.True(DX7SysEx.TryParseSingleVoiceDump(msg, q, out var ok));
                Assert.True(ok);
                Assert.True(p.ContentEquals(q));
                Assert.Equal(msg, DX7SysEx.CreateSingleVoiceDump(q, 2));
            }
        }

        [Fact]
        public void PackedAndUnpacked_Agree()
        {
            var rnd = new Random(1234);
            var packed = new byte[128];
            var unpacked = new byte[155];
            for (var n = 0; n < 50; n++)
            {
                var p = DX7TestHelpers.RandomPatch(rnd);
                DX7SysEx.Pack(p, packed);
                var q = new DX7Patch();
                DX7SysEx.Unpack(packed, q);
                DX7SysEx.ToUnpacked(q, unpacked);
                var r = new DX7Patch();
                DX7SysEx.FromUnpacked(unpacked, r);
                Assert.True(p.ContentEquals(r));
            }
        }

        [Fact]
        public void OperatorOrder_MatchesSysExLayout()
        {
            var p = new DX7Patch();
            p.Operators[5].OutputLevel = 11; // OP6 is first in the data
            p.Operators[0].OutputLevel = 77; // OP1 is last
            var u = new byte[155];
            DX7SysEx.ToUnpacked(p, u);
            Assert.Equal(11, u[16]);
            Assert.Equal(77, u[105 + 16]);
            var k = new byte[128];
            DX7SysEx.Pack(p, k);
            Assert.Equal(11, k[14]);
            Assert.Equal(77, k[5 * 17 + 14]);
        }

        [Fact]
        public void ParameterChange_RoundTrip()
        {
            var msg = DX7SysEx.CreateVoiceParameterChange(4, 134, 21);
            Assert.Equal(new byte[] { 0xF0, 0x43, 0x14, 0x01, 0x06, 21, 0xF7 }, msg);
            Assert.True(DX7SysEx.TryParseParameterChange(msg, out var dev, out var group, out var param, out var value));
            Assert.Equal(4, dev); Assert.Equal(0, group); Assert.Equal(134, param); Assert.Equal(21, value);

            var f = DX7SysEx.CreateFunctionParameterChange(0, 65, 7);
            Assert.True(DX7SysEx.TryParseParameterChange(f, out _, out group, out param, out value));
            Assert.Equal(2, group); Assert.Equal(65, param); Assert.Equal(7, value);
        }

        [Fact]
        public void Synth_AppliesParameterChangeAndVoiceDumpSysEx()
        {
            var s = DX7TestHelpers.CreateSynth();
            var before = s.GetChannelPatch(1).Algorithm;
            var target = before == 17 ? 18 : 17;
            s.ProcessSysEx(DX7SysEx.CreateVoiceParameterChange(2, DX7Parameters.Algorithm, target));
            Assert.Equal(target, s.GetChannelPatch(2).Algorithm);
            Assert.Equal(before, s.GetChannelPatch(1).Algorithm);

            var p = DX7TestHelpers.SinePatch();
            p.Name = "VOICEDUMP";
            s.ProcessSysEx(DX7SysEx.CreateSingleVoiceDump(p, 5));
            Assert.Equal("VOICEDUMP", s.GetChannelPatch(5).Name);

            s.ProcessSysEx(DX7SysEx.CreateFunctionParameterChange(3, DX7Parameters.FunctionPitchBendRange, 12));
            Assert.Equal(12f, s.Channels[3].PitchBendRange);
        }

        [Fact]
        public void Synth_BulkDumpReplacesFirstBank()
        {
            var s = DX7TestHelpers.CreateSynth();
            var bank = RandomBank(77);
            bank.Voices[3].Name = "BULKTEST";
            s.ProcessSysEx(bank.ToSysEx());
            Assert.Equal("BULKTEST", s.Banks[0].Voices[3].Name);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 3));
            Assert.Equal("BULKTEST", s.GetChannelPatch(0).Name);
            // The built-in data itself is untouched.
            Assert.NotEqual("BULKTEST", DX7BuiltInBanks.Create(0).Voices[3].Name);
        }

        [Fact]
        public void Synth_GmMapping_BulkDumpIsHeard_AndDrumKitStays()
        {
            var s = DX7TestHelpers.CreateSynth();
            s.GeneralMidiMapping = true;
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 3));
            s.GetChannelProgram(0, out _, out _, out var builtIn);
            Assert.True(builtIn); // GM-mapped built-in patch
            Assert.False(s.UserBanksLoaded);

            var bank = RandomBank(78);
            bank.Voices[3].Name = "DUMPED";
            s.ProcessSysEx(bank.ToSysEx());
            Assert.True(s.UserBanksLoaded);
            // The channel that was on a GM-mapped patch now plays the received voice for its program number.
            Assert.Equal("DUMPED", s.GetChannelPatch(0).Name);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 3));
            Assert.Equal("DUMPED", s.GetChannelPatch(1).Name);
        }

        [Fact]
        public void Synth_GmMapping_UserBanksFromSetBanksAreUsed()
        {
            var s = new DX7Synthesizer { GeneralMidiMapping = true };
            var bank = RandomBank(79);
            bank.Voices[5].Name = "USERBANK";
            s.SetBanks(new[] { bank });
            s.Initialize(48000);
            Assert.True(s.UserBanksLoaded);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(2, 5));
            Assert.Equal("USERBANK", s.GetChannelPatch(2).Name);
            s.GetChannelProgram(2, out _, out _, out var builtIn);
            Assert.False(builtIn);

            // Without user banks GM mapping still picks built-in patches.
            var gm = new DX7Synthesizer { GeneralMidiMapping = true };
            gm.Initialize(48000);
            gm.ProcessMidiMessage(MidiMessage.ProgramChange(2, 5));
            gm.GetChannelProgram(2, out _, out _, out builtIn);
            Assert.True(builtIn);
        }

        [Fact]
        public void PatchName_IsPaddedAndSanitized()
        {
            var p = new DX7Patch { Name = "Hiéthere-too-long" };
            Assert.Equal("Hi there-t", p.Name);
            var q = new DX7Patch { Name = "E.PIANO" };
            Assert.Equal((byte)' ', q.NameBytes[9]);
            Assert.Equal("E.PIANO", q.Name);
        }
    }
}
