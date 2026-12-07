using System;
using System.IO;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.OPL;
using Xunit;

namespace StefanWebb.Cadence.Tests.OPL
{
    public class OPLBankFileTests
    {
        private static string BankDir =>
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../Packages/com.stefanwebb.cadence/SoundBanks/OPL"));

        private static OPLInstrument Sample2Op() => OPLInstrument.TwoOp("Test Patch",
            OPLOperatorParams.Make(14, 3, 5, 7, 2, 33, 1, false, 2, true, false, true),
            OPLOperatorParams.Make(12, 4, 6, 8, 1, 4, 3, true, 1, false, true, false), 5, 0);

        [Fact]
        public void OperatorRegisters_RoundTrip()
        {
            var rnd = new Random(1);
            for (var i = 0; i < 500; i++)
            {
                byte r20 = (byte)rnd.Next(256), r40 = (byte)rnd.Next(256), r60 = (byte)rnd.Next(256), r80 = (byte)rnd.Next(256), rE0 = (byte)rnd.Next(8);
                var p = OPLOperatorParams.FromRegisters(r20, r40, r60, r80, rE0);
                Assert.Equal(r20, p.Reg20); Assert.Equal(r40, p.Reg40); Assert.Equal(r60, p.Reg60); Assert.Equal(r80, p.Reg80); Assert.Equal(rE0, p.RegE0);
            }
        }

        [Fact]
        public void Sbi_RoundTrip()
        {
            var inst = Sample2Op();
            var bytes = OPLBankFile.WriteSbi(inst);
            Assert.Equal(52, bytes.Length);
            Assert.Equal((byte)'S', bytes[0]); Assert.Equal(0x1A, bytes[3]);
            Assert.Equal(inst.Operators[0].Reg20, bytes[36]);
            Assert.Equal(inst.Operators[1].Reg20, bytes[37]);
            Assert.Equal(inst.RegC0First, bytes[46]);
            var back = OPLBankFile.ReadSbi(bytes);
            Assert.True(inst.SoundEquals(back));
            Assert.Equal("Test Patch", back.Name);
            Assert.Equal(OPLBankFormat.Sbi, OPLBankFile.Detect(bytes));
            var bank = OPLBankFile.Load(bytes, "x.sbi");
            Assert.True(inst.SoundEquals(bank.GetMelodic(0)));
        }

        [Fact]
        public void Ibk_RoundTrip()
        {
            var bank = new OPLBank();
            for (var i = 0; i < 128; i++)
            {
                var b = OPLBuiltInBank.Instance.Melodic[i];
                bank.Melodic[i] = OPLInstrument.TwoOp($"P{i}", b.Operators[0], b.Operators[1], b.Feedback1, b.Connection1, (i % 5) - 2);
            }
            var bytes = OPLBankFile.WriteIbk(bank);
            Assert.Equal(3204, bytes.Length);
            var back = OPLBankFile.ReadIbk(bytes);
            for (var i = 0; i < 128; i++)
            {
                Assert.True(bank.Melodic[i].SoundEquals(back.Melodic[i]), $"program {i}");
                Assert.Equal($"P{i}", back.Melodic[i].Name);
            }
            Assert.Equal(OPLBankFormat.Ibk, OPLBankFile.Detect(bytes));
        }

        [Fact]
        public void Op2_RoundTrip_OfBuiltInBank()
        {
            var bank = OPLBuiltInBank.Create();
            var bytes = OPLBankFile.WriteOp2(bank);
            Assert.Equal(11908, bytes.Length); // the size of a GENMIDI lump
            var back = OPLBankFile.ReadOp2(bytes);
            for (var i = 0; i < 128; i++)
            {
                var a = bank.Melodic[i];
                var b = back.Melodic[i];
                Assert.Equal(a.Name, b.Name);
                if (a.Kind == OPLInstrumentKind.FourOp) { Assert.Equal(OPLInstrumentKind.DoubleVoice, b.Kind); continue; }
                Assert.True(a.SoundEquals(b), $"program {i} {a.Name}");
            }
            for (var k = 35; k <= 81; k++)
            {
                Assert.True(bank.Percussion[k].SoundEquals(back.Percussion[k]), $"drum {k}");
                Assert.True(back.Percussion[k].FixedPitch);
            }
            Assert.Null(back.GetPercussion(34));
            Assert.Equal(bytes, OPLBankFile.WriteOp2(back)); // stable on a second pass
        }

        [Fact]
        public void Op2_DoubleVoiceFieldsSurvive()
        {
            var bank = new OPLBank();
            var a = Sample2Op();
            bank.Melodic[5] = OPLInstrument.DoubleVoice("Dbl", a.Operators[0], a.Operators[1], 3, 1, a.Operators[1], a.Operators[0], 6, 0, 0.25f, -12, 7);
            var back = OPLBankFile.ReadOp2(OPLBankFile.WriteOp2(bank));
            var b = back.Melodic[5];
            Assert.True(bank.Melodic[5].SoundEquals(b));
            Assert.Equal(-12, b.NoteOffset1);
            Assert.Equal(7, b.NoteOffset2);
            Assert.Equal(0.25f, b.SecondVoiceDetune, 3);
        }

        [Fact]
        public void Wopl_RoundTrip_OfBuiltInBank_IncludingFourOp()
        {
            var bank = OPLBuiltInBank.Create();
            bank.Melodic[7].VelocityOffset = -9;
            var bytes = OPLBankFile.WriteWopl(bank);
            Assert.Equal(19 + 68 + 256 * 66, bytes.Length);
            Assert.Equal(OPLBankFormat.Wopl, OPLBankFile.Detect(bytes));
            var back = OPLBankFile.ReadWopl(bytes);
            Assert.Equal(bank.Name, back.Name);
            Assert.True(back.DeepTremolo && back.DeepVibrato);
            for (var i = 0; i < 128; i++)
            {
                Assert.True(bank.Melodic[i].SoundEquals(back.Melodic[i]), $"program {i} {bank.Melodic[i].Name}");
                Assert.Equal(bank.Melodic[i].Name, back.Melodic[i].Name);
            }
            Assert.Equal(-9, back.Melodic[7].VelocityOffset);
            Assert.Equal(OPLInstrumentKind.FourOp, back.Melodic[4].Kind);
            for (var k = 0; k < 128; k++)
            {
                Assert.Equal(bank.GetPercussion(k) == null, back.GetPercussion(k) == null);
                if (bank.GetPercussion(k) != null) Assert.True(bank.Percussion[k].SoundEquals(back.Percussion[k]), $"drum {k}");
            }
            Assert.Equal(bytes, OPLBankFile.WriteWopl(back));
        }

        [Fact]
        public void Wopl_ReadsVersion1Layout()
        {
            // Hand-built v1 file: one melodic bank, no percussion, no bank metadata, 62-byte instruments.
            var d = new byte[19 + 128 * 62];
            var magic = System.Text.Encoding.ASCII.GetBytes("WOPL3-BANK\0");
            Array.Copy(magic, d, 11);
            d[11] = 1; d[14] = 1; d[17] = 2;
            var o = 19 + 3 * 62; // program 3
            System.Text.Encoding.ASCII.GetBytes("Hello").CopyTo(d, o);
            d[o + 33] = 0xF4; d[o + 32] = 0xFF; // note offset -12
            d[o + 40] = (5 << 1) | 1;
            d[o + 42] = 0x21; // carrier 1 reg 20 (EGT + MULT 1)
            d[o + 47] = 0x02; // modulator 1 reg 20 (MULT 2)
            var bank = OPLBankFile.ReadWopl(d);
            var p = bank.Melodic[3];
            Assert.Equal("Hello", p.Name);
            Assert.Equal(-12, p.NoteOffset1);
            Assert.Equal(5, p.Feedback1);
            Assert.Equal(1, p.Connection1);
            Assert.Equal(1, p.Operators[1].Multiplier);
            Assert.True(p.Operators[1].Sustaining);
            Assert.Equal(2, p.Operators[0].Multiplier);
            Assert.False(bank.DeepTremolo);
            Assert.True(bank.DeepVibrato);
        }

        [Fact]
        public void Load_RejectsGarbage()
        {
            Assert.Throws<InvalidDataException>(() => OPLBankFile.Load(new byte[] { 1, 2, 3, 4, 5 }));
            Assert.Throws<InvalidDataException>(() => OPLBankFile.Load(new byte[] { (byte)'#', (byte)'O', (byte)'P', (byte)'L', (byte)'_', (byte)'I', (byte)'I', (byte)'#', 0 }));
        }

        [Fact]
        public void LoadedBank_PlaysThroughSynth()
        {
            var bank = OPLBankFile.Load(OPLBankFile.WriteOp2(OPLBuiltInBank.Create()), "test.op2");
            var s = new OPLSynthesizer(null, bank);
            s.Initialize(44100);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 36, 100));
            var (l, _) = TestUtil.Render(s, 0.3);
            Assert.True(TestUtil.Rms(l) > 0.01);
        }

        /// <summary>
        /// The bank files shipped in SoundBanks/OPL must match the built-in bank. Regenerate with
        /// CADENCE_WRITE_BANKS=1 dotnet test Tools/dotnet/CoreTests --filter ShippedBankFiles.
        /// </summary>
        [Fact]
        public void ShippedBankFiles_MatchBuiltInBank()
        {
            var bank = OPLBuiltInBank.Create();
            var files = new[] { ("CadenceFM-AdLib-GM.op2", OPLBankFile.WriteOp2(bank)), ("CadenceFM-AdLib-GM.wopl", OPLBankFile.WriteWopl(bank)) };
            var write = Environment.GetEnvironmentVariable("CADENCE_WRITE_BANKS") == "1";
            foreach (var (name, bytes) in files)
            {
                var path = Path.Combine(BankDir, name);
                if (write) { Directory.CreateDirectory(BankDir); File.WriteAllBytes(path, bytes); continue; }
                Assert.True(File.Exists(path), $"{path} missing; regenerate with CADENCE_WRITE_BANKS=1");
                Assert.True(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes), $"{name} is stale; regenerate with CADENCE_WRITE_BANKS=1");
                var loaded = OPLBankFile.Load(File.ReadAllBytes(path), name);
                loaded.Count(out var mel, out var perc);
                Assert.Equal(128, mel);
                Assert.Equal(47, perc);
            }
        }
    }
}
