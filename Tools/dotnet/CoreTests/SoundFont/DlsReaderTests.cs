using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using Xunit;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    public class DlsReaderTests
    {
        // ---- a tiny RIFF/DLS writer for tests --------------------------------------------------------------

        private static byte[] Chunk(string id, byte[] payload)
        {
            using (var ms = new MemoryStream())
            {
                var w = new BinaryWriter(ms);
                w.Write(Encoding.ASCII.GetBytes(id));
                w.Write(payload.Length);
                w.Write(payload);
                if ((payload.Length & 1) != 0) w.Write((byte)0);
                return ms.ToArray();
            }
        }

        private static byte[] List(string type, params byte[][] children)
        {
            using (var ms = new MemoryStream())
            {
                ms.Write(Encoding.ASCII.GetBytes(type), 0, 4);
                foreach (var c in children) ms.Write(c, 0, c.Length);
                return Chunk("LIST", ms.ToArray());
            }
        }

        private static byte[] Bytes(Action<BinaryWriter> write)
        {
            using (var ms = new MemoryStream())
            {
                var w = new BinaryWriter(ms);
                write(w);
                w.Flush();
                return ms.ToArray();
            }
        }

        private static byte[] Art1(params (ushort src, ushort ctrl, ushort dst, ushort tr, int scale)[] conns) =>
            Chunk("art1", Bytes(w =>
            {
                w.Write(8);
                w.Write(conns.Length);
                foreach (var c in conns) { w.Write(c.src); w.Write(c.ctrl); w.Write(c.dst); w.Write(c.tr); w.Write(c.scale); }
            }));

        private static int Tc(double seconds) => (int)Math.Round(1200 * Math.Log(seconds, 2) * 65536);

        private static byte[] Region(int keyLo, int keyHi, int keyGroup, int unity, int fine, bool loop, int tableIndex) =>
            List("rgn ",
                Chunk("rgnh", Bytes(w => { w.Write((ushort)keyLo); w.Write((ushort)keyHi); w.Write((ushort)0); w.Write((ushort)127); w.Write((ushort)0); w.Write((ushort)keyGroup); })),
                Chunk("wsmp", Bytes(w =>
                {
                    w.Write(20); w.Write((ushort)unity); w.Write((short)fine); w.Write(0); w.Write(0); w.Write(loop ? 1 : 0);
                    if (loop) { w.Write(16); w.Write(0); w.Write(1000); w.Write(50 * 300); }
                })),
                Chunk("wlnk", Bytes(w => { w.Write((ushort)0); w.Write((ushort)0); w.Write(1); w.Write(tableIndex); })));

        internal static byte[] CreateTestDls()
        {
            var sine = TestBanks.Sine441(0.8f);
            var pcm = Bytes(w => { foreach (var s in sine) w.Write((short)Math.Round(s * 32767)); });
            var wave = List("wave",
                Chunk("fmt ", Bytes(w => { w.Write((ushort)1); w.Write((ushort)1); w.Write(TestBanks.Rate); w.Write(TestBanks.Rate * 2); w.Write((ushort)2); w.Write((ushort)16); })),
                Chunk("data", pcm));
            var wvpl = List("wvpl", wave);
            var ptbl = Chunk("ptbl", Bytes(w => { w.Write(8); w.Write(1); w.Write(0); }));

            var melodic = List("ins ",
                Chunk("insh", Bytes(w => { w.Write(1); w.Write(0x0100); w.Write(5); })), // bank MSB 1, program 5
                List("lrgn", Region(0, 127, 0, 69, -4, true, 0)),
                List("lart", Art1(
                    (0, 0, 0x0206, 0, Tc(0.01)),       // EG1 attack 10 ms
                    (0, 0, 0x0209, 0, Tc(0.1)),        // EG1 release 100 ms
                    (0, 0, 0x020A, 0, 500 << 16),      // EG1 sustain 50 %
                    (0, 0, 0x0207, 0, Tc(1.0)),        // EG1 decay 1 s
                    (1, 0x81, 3, 0, 50 << 16),         // LFO × mod wheel → pitch 50 cents
                    (0, 0, 0x0104, 0, -600 << 16),     // LFO frequency
                    (0, 0, 0x0004, 0, 250 << 16))),    // pan right 25 %
                List("INFO", Chunk("INAM", Encoding.ASCII.GetBytes("Test Sine\0"))));
            var drums = List("ins ",
                Chunk("insh", Bytes(w => { w.Write(2); w.Write(unchecked((int)0x80000000)); w.Write(0); })),
                List("lrgn", Region(42, 42, 1, 42, 0, true, 0), Region(46, 46, 1, 46, 0, true, 0)),
                List("INFO", Chunk("INAM", Encoding.ASCII.GetBytes("Test Kit\0"))));
            var lins = List("lins", melodic, drums);
            var info = List("INFO", Chunk("INAM", Encoding.ASCII.GetBytes("DLS Test\0")));
            using (var ms = new MemoryStream())
            {
                ms.Write(Encoding.ASCII.GetBytes("DLS "), 0, 4);
                foreach (var c in new[] { Chunk("colh", BitConverter.GetBytes(2)), lins, ptbl, wvpl, info }) ms.Write(c, 0, c.Length);
                var body = ms.ToArray();
                return Chunk("RIFF", body);
            }
        }

        [Fact]
        public void Parse_MapsInstrumentsRegionsWavesAndArticulation()
        {
            var reader = new DlsReader();
            var bytes = CreateTestDls();
            Assert.True(DlsReader.IsDls(bytes));
            var sf = reader.Parse(bytes);
            Assert.Empty(reader.Warnings);
            Assert.Equal("DLS Test", sf.Info.Name);
            Assert.Equal(2, sf.Presets.Count);
            var p = sf.FindPreset(1, 5);
            Assert.NotNull(p);
            Assert.Equal("Test Sine", p.Name);
            Assert.NotNull(sf.FindPreset(128, 0));
            Assert.Single(sf.Samples);
            Assert.Equal(TestBanks.Rate, sf.Samples[0].SampleRate);
            var inst = p.Zones[0].Instrument;
            // The wave has no wsmp of its own, so the region's wsmp becomes zone generators.
            var zone = inst.Zones[0];
            Assert.True(zone.TryGetGenerator(GeneratorType.OverridingRootKey, out var root));
            Assert.Equal(69, root);
            Assert.True(zone.TryGetGenerator(GeneratorType.FineTune, out var fine));
            Assert.Equal(-4, fine);
            Assert.True(zone.TryGetGenerator(GeneratorType.SampleModes, out var modes));
            Assert.Equal(1, modes);
            Assert.True(zone.TryGetGenerator(GeneratorType.StartloopAddrsOffset, out var ls));
            Assert.Equal(sf.Samples[0].Start + 1000, sf.Samples[0].LoopStart + ls);

            Assert.NotNull(inst.GlobalZone);
            Assert.True(inst.GlobalZone.TryGetGenerator(GeneratorType.AttackVolEnv, out var attack));
            Assert.InRange(attack, -7975, -7965); // 1200·log2(0.01) = −7973
            Assert.True(inst.GlobalZone.TryGetGenerator(GeneratorType.SustainVolEnv, out var sustain));
            Assert.InRange(sustain, 58, 62); // 50 % → 60 cB
            Assert.True(inst.GlobalZone.TryGetGenerator(GeneratorType.Pan, out var pan));
            Assert.Equal(250, pan);
            Assert.Contains(inst.GlobalZone.Modulators, m => m.Destination == GeneratorType.ModLfoToPitch && ModulatorSource.Index(m.Source) == 1);

            var kit = sf.FindPreset(128, 0).Zones[0].Instrument;
            Assert.Equal(2, kit.Zones.Count);
            Assert.True(kit.Zones[0].TryGetGenerator(GeneratorType.ExclusiveClass, out var excl));
            Assert.Equal(1, excl);
        }

        [Fact]
        public void ConvertedBank_PlaysAtCorrectPitch_AndRoundTripsAsSf2()
        {
            var sf = DlsReader.Read(CreateTestDls());
            var sf2 = SoundFontReader.Read(SoundFontWriter.Write(sf));
            var s = new SoundFontSynthesizer(sf2) { ReverbLevel = 0, ChorusLevel = 0 };
            s.Initialize(48000);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.BankSelectMsb, 1));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 5));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 110));
            var (l, r) = TestUtil.Render(s, 0.8);
            Assert.InRange(TestUtil.EstimatePitch(l, 48000, 24000, 4800), 437, 443);
            Assert.True(TestUtil.Rms(r, 24000, 4800) > TestUtil.Rms(l, 24000, 4800)); // panned right
        }

        [Fact]
        public void Parse_RejectsMalformedData()
        {
            Assert.Throws<SoundFontException>(() => DlsReader.Read(new byte[] { 1, 2, 3, 4 }));
            var bytes = CreateTestDls();
            for (var cut = 12; cut < bytes.Length; cut += 97)
            {
                var t = new byte[cut];
                Array.Copy(bytes, t, cut);
                try { DlsReader.Read(t); }
                catch (SoundFontException) { }
            }
        }
    }
}
