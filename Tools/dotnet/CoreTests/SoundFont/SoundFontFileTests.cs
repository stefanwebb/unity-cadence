using System;
using System.Linq;
using StefanWebb.Cadence.Synths.SoundFont;
using Xunit;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    public class SoundFontFileTests
    {
        private static SoundFontFile CreateRichBank()
        {
            var sf = TestBanks.CreateSineBank(z =>
            {
                z.SetGenerator(GeneratorType.InitialFilterFc, 9000);
                z.Modulators.Add(new Modulator(ModulatorSource.Midi(74, ModulatorCurve.Convex, true), GeneratorType.InitialFilterFc, 2400));
            });
            sf.Info.Comments = "Round trip test";
            sf.Info.Copyright = "MIT";
            sf.Info.CreationDate = "2026-12-06";
            sf.Presets[0].GlobalZone = new PresetZone();
            sf.Presets[0].GlobalZone.Modulators.Add(new Modulator(ModulatorSource.General(ModulatorController.ChannelPressure), GeneratorType.InitialFilterFc, 1200));
            return sf;
        }

        [Fact]
        public void WriteRead_RoundTripsExactly()
        {
            var sf = CreateRichBank();
            var bytes = SoundFontWriter.Write(sf);
            Assert.True(SoundFontReader.IsSoundFont(bytes));

            var reader = new SoundFontReader();
            var back = reader.Parse(bytes);
            Assert.Empty(reader.Warnings);
            Assert.Equal(sf.Info.Name, back.Info.Name);
            Assert.Equal("Round trip test", back.Info.Comments);
            Assert.Equal("MIT", back.Info.Copyright);
            Assert.Equal(sf.Presets.Count, back.Presets.Count);
            Assert.Equal(sf.Instruments.Count, back.Instruments.Count);
            Assert.Equal(sf.Samples.Count, back.Samples.Count);
            Assert.Equal(sf.SampleData.Length, back.SampleData.Length);
            for (var i = 0; i < sf.SampleData.Length; i++)
                Assert.True(Math.Abs(sf.SampleData[i] - back.SampleData[i]) <= 1.0f / 32768f, $"sample {i}");

            for (var p = 0; p < sf.Presets.Count; p++)
            {
                Assert.Equal(sf.Presets[p].Name, back.Presets[p].Name);
                Assert.Equal(sf.Presets[p].Bank, back.Presets[p].Bank);
                Assert.Equal(sf.Presets[p].Program, back.Presets[p].Program);
                Assert.Equal(sf.Presets[p].Zones.Count, back.Presets[p].Zones.Count);
                Assert.Equal(sf.Presets[p].GlobalZone != null, back.Presets[p].GlobalZone != null);
            }
            var z0 = back.Instruments[0].Zones[0];
            Assert.True(z0.TryGetGenerator(GeneratorType.InitialFilterFc, out var fc));
            Assert.Equal(9000, fc);
            Assert.Single(z0.Modulators);
            Assert.Equal(GeneratorType.InitialFilterFc, z0.Modulators[0].Destination);
            Assert.Same(back.Samples[0], z0.Sample);
            Assert.Equal(sf.Samples[0].LoopStart, back.Samples[0].LoopStart);
            Assert.Equal(sf.Samples[0].PitchCorrection, back.Samples[0].PitchCorrection);

            // Writing the parsed bank again yields identical bytes.
            Assert.Equal(bytes, SoundFontWriter.Write(back));
        }

        [Fact]
        public void TwentyFourBit_RoundTrips()
        {
            var sf = TestBanks.CreateSineBank();
            sf.Is24Bit = true;
            for (var i = 0; i < sf.SampleData.Length; i++) sf.SampleData[i] = (float)Math.Round(sf.SampleData[i] * 8388608.0) / 8388608f;
            for (var i = 0; i < 200; i++) sf.SampleData[i] = (i * 12345 % 8388607) / 8388608f * (i % 2 == 0 ? 1 : -1);
            var back = SoundFontReader.Read(SoundFontWriter.Write(sf));
            Assert.True(back.Is24Bit);
            Assert.True(back.Info.VersionMinor >= 4);
            for (var i = 0; i < sf.SampleData.Length; i++) Assert.Equal(sf.SampleData[i], back.SampleData[i]);
        }

        [Fact]
        public void Reader_RejectsMalformedData()
        {
            Assert.Throws<SoundFontException>(() => SoundFontReader.Read(new byte[] { 1, 2, 3 }));
            Assert.Throws<SoundFontException>(() => SoundFontReader.Read(System.Text.Encoding.ASCII.GetBytes("RIFF\x04\0\0\0WAVEfmt ")));

            var bytes = SoundFontWriter.Write(TestBanks.CreateSineBank());
            // Corrupt the phdr record size: find "phdr" and bump its size by one byte.
            var idx = IndexOf(bytes, "phdr");
            var bad = (byte[])bytes.Clone();
            bad[idx + 4]++;
            Assert.Throws<SoundFontException>(() => SoundFontReader.Read(bad));

            // Remove the pdta list entirely by renaming it.
            var noPdta = (byte[])bytes.Clone();
            var p = IndexOf(noPdta, "pdta");
            noPdta[p] = (byte)'x';
            Assert.Throws<SoundFontException>(() => SoundFontReader.Read(noPdta));

            // Truncated file: still a clear exception, never an IndexOutOfRange.
            for (var cut = 12; cut < bytes.Length; cut += bytes.Length / 37)
            {
                var t = new byte[cut];
                Array.Copy(bytes, t, cut);
                try { SoundFontReader.Read(t); }
                catch (SoundFontException) { }
            }
        }

        [Fact]
        public void Reader_RepairsOutOfRangeSampleBounds()
        {
            var sf = TestBanks.CreateSineBank();
            sf.Samples[0].End = sf.SampleData.Length + 1000;
            var reader = new SoundFontReader();
            var back = reader.Parse(SoundFontWriter.Write(sf));
            Assert.NotEmpty(reader.Warnings);
            Assert.Equal(back.SampleData.Length, back.Samples[0].End);
        }

        [Fact]
        public void Compile_PresetOffsetsAreAdditive_AndGlobalZonesApply()
        {
            var b = new SoundFontBuilder("Semantics");
            var s = b.AddSample("s", TestBanks.Sine441(), TestBanks.Rate, 60);
            var inst = b.AddInstrument("I");
            var ig = SoundFontBuilder.GlobalZone(inst);
            ig.SetGenerator(GeneratorType.InitialAttenuation, 100);
            ig.SetGenerator(GeneratorType.AttackVolEnv, -1200);
            ig.SetGenerator(GeneratorType.Pan, -200);
            var z1 = b.AddZone(inst, s, 0, 59);
            z1.SetGenerator(GeneratorType.AttackVolEnv, 0); // local overrides global
            var z2 = b.AddZone(inst, s, 60, 127, 0, 63);
            z2.SetGenerator(GeneratorType.ExclusiveClass, 3);

            var p = b.AddPreset("P", 0, 5);
            var pg = SoundFontBuilder.GlobalZone(p);
            pg.SetGenerator(GeneratorType.InitialAttenuation, 50);
            pg.SetGenerator(GeneratorType.Pan, 100);
            pg.SetGenerator(GeneratorType.ExclusiveClass, 9); // instrument-only: ignored at preset level
            var pz = new PresetZone { Instrument = inst };
            pz.SetKeyRange(40, 80);
            pz.SetVelocityRange(32, 127);
            pz.SetGenerator(GeneratorType.Pan, 50); // replaces the preset global value
            p.Zones.Add(pz);

            var sf = SoundFontReader.Read(SoundFontWriter.Write(b.Build()));
            var compiled = sf.GetCompiled().Find(0, 5);
            Assert.NotNull(compiled);
            Assert.Equal(2, compiled.Regions.Length);
            var r1 = compiled.Regions[0];
            var r2 = compiled.Regions[1];

            // Range intersection.
            Assert.Equal(40, r1.KeyLo); Assert.Equal(59, r1.KeyHi);
            Assert.Equal(32, r1.VelLo); Assert.Equal(127, r1.VelHi);
            Assert.Equal(60, r2.KeyLo); Assert.Equal(80, r2.KeyHi);
            Assert.Equal(32, r2.VelLo); Assert.Equal(63, r2.VelHi);

            // Instrument global → local override; preset offsets add.
            Assert.Equal(150, r1.Gens[(int)GeneratorType.InitialAttenuation]);
            Assert.Equal(0, r1.Gens[(int)GeneratorType.AttackVolEnv]);
            Assert.Equal(-1200, r2.Gens[(int)GeneratorType.AttackVolEnv]);
            Assert.Equal(-150, r1.Gens[(int)GeneratorType.Pan]);
            Assert.Equal(0, r1.ExclusiveClass);
            Assert.Equal(3, r2.ExclusiveClass);

            // Default modulators are present (velocity→attenuation at least).
            Assert.Contains(r1.Modulators, m => m.Destination == (int)GeneratorType.InitialAttenuation && m.SrcKind == ModSourceKind.Velocity);
            Assert.Contains(r1.Modulators, m => m.Destination == (int)GeneratorType.FineTune && m.SrcKind == ModSourceKind.PitchWheel);
        }

        [Fact]
        public void Compile_LocalModulatorReplacesIdenticalDefault()
        {
            var sf = TestBanks.CreateSineBank(z =>
                z.Modulators.Add(new Modulator(ModulatorSource.Midi(1), GeneratorType.VibLfoToPitch, 0))); // disables CC1 vibrato
            var r = sf.GetCompiled().Find(0, 0).Regions[0];
            Assert.DoesNotContain(r.Modulators, m => m.SrcKind == ModSourceKind.Controller && m.SrcIndex == 1);
            Assert.Contains(r.Modulators, m => m.SrcKind == ModSourceKind.ChannelPressure);
        }

        [Fact]
        public void GeneralMidiNames_AreComplete()
        {
            Assert.Equal(128, GeneralMidi.ProgramNames.Length);
            Assert.Equal(16, GeneralMidi.FamilyNames.Length);
            Assert.Equal("Acoustic Bass Drum", GeneralMidi.GetPercussionName(35));
            Assert.Equal("Closed Hi-Hat", GeneralMidi.GetPercussionName(42));
            Assert.Equal("Open Triangle", GeneralMidi.GetPercussionName(81));
            Assert.Equal("Open Surdo", GeneralMidi.GetPercussionName(87));
            Assert.Null(GeneralMidi.GetPercussionName(88));
            Assert.Equal("Gunshot", GeneralMidi.GetProgramName(127));
            Assert.Equal("Sound Effects", GeneralMidi.GetFamilyName(127));
        }

        private static int IndexOf(byte[] data, string id)
        {
            for (var i = 0; i + 4 <= data.Length; i++)
                if (data[i] == id[0] && data[i + 1] == id[1] && data[i + 2] == id[2] && data[i + 3] == id[3]) return i;
            throw new InvalidOperationException(id + " not found");
        }
    }
}
