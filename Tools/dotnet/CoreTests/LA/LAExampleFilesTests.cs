using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.LA;
using Xunit;
using static StefanWebb.Cadence.Tests.LA.LATestUtil;

namespace StefanWebb.Cadence.Tests.LA
{
    /// <summary>
    /// Builds the example .syx files shipped in SoundBanks/LA (written to Tools/out; copy them over
    /// when the content changes) and checks the shipped copies are identical and valid.
    /// </summary>
    public class LAExampleFilesTests
    {
        private static string SoundBankDir => Path.GetFullPath(Path.Combine(TestUtil.OutDir, "../../Packages/com.stefanwebb.cadence/SoundBanks/LA"));

        /// <summary>A game-style MT-32 initialisation file: system setup, custom timbres, patches, rhythm keys, message.</summary>
        public static List<byte[]> BuildExampleSetup()
        {
            var list = new List<byte[]>
            {
                LASysEx.Reverb(LAReverbMode.Hall, 5, 4),
                LASysEx.PartialReserve(new byte[] { 6, 4, 4, 4, 4, 2, 2, 0, 6 }),
                LASysEx.MidiChannels(LAChannelMapping.Standard),
            };

            // I-1 "SpaceBass": resonant sawtooth bass with a downward pitch blip.
            var bass = new LATimbre("SpaceBass") { Structure12 = LAStructure.SS, Structure34 = LAStructure.SS, PartialMask = 3 };
            bass[0].Saw().Filter(24, 22, LAKeyFollow.Normal).FilterEnv(55, 0, 52, 60, 65, 40, 100, 50, 30, 20, 50)
                .PitchEnv(3, 0, 40, 50, 50, 25, 0, 0, 0, 0).Level(95, 30).AmpEnv(0, 70, 75, 80, 38, 100, 85, 75, 70);
            bass[1].Square(30).Pitch(-12, 6).Filter(30, 0, LAKeyFollow.Normal).Level(60, 30).AmpEnv(0, 70, 75, 80, 38, 100, 85, 75, 70);

            // I-2 "GlassPad": bell loop ring-modulated over a slow sawtooth pad.
            var pad = new LATimbre("GlassPad") { Structure12 = LAStructure.PRingS, Structure34 = LAStructure.SS, PartialMask = 7 };
            pad[0].Pcm(LAPcm.GlassLoop).Level(80, 20).AmpEnv(0, 75, 85, 90, 72, 100, 70, 50, 30);
            pad[1].Square().Pitch(12, 12).Filter(55).Level(65, 20).AmpEnv(0, 70, 80, 85, 70, 100, 60, 30, 0).Lfo(45, 10, 0);
            pad[2].Saw().Filter(40, 6).FilterEnv(25, 66, 70, 70, 70, 60, 100, 90, 80, 70).Level(70, 10)
                .AmpEnv(66, 66, 60, 60, 74, 85, 100, 95, 90).Lfo(52, 6, 40);

            // I-3 "Laser": a sound effect — square with a fast, deep downward pitch sweep.
            var laser = new LATimbre("Laser") { Structure12 = LAStructure.SS, Structure34 = LAStructure.SS, PartialMask = 1, NoSustain = true };
            laser[0].Square(40).Pitch(24, 0, LAKeyFollow.Half).Filter(80, 10).Level(90, 20)
                .PitchEnv(10, 0, 62, 50, 50, 50, -50, -50, -50, -50).AmpEnv(0, 60, 60, 62, 40, 100, 80, 50, 0);

            // I-4 "Thunder": low-pitched noise with a long rumble.
            var thunder = new LATimbre("Thunder") { Structure12 = LAStructure.PP, Structure34 = LAStructure.PP, PartialMask = 3, NoSustain = true };
            thunder[0].Pcm(LAPcm.PinkNoise).Pitch(-30, 0, LAKeyFollow.Fixed, false).Level(100, 10).AmpEnv(10, 70, 85, 90, 80, 100, 70, 40, 0);
            thunder[1].Pcm(LAPcm.Crash).Pitch(-24, 0, LAKeyFollow.Fixed, false).Level(70, 10).AmpEnv(0, 85, 85, 85, 80, 100, 100, 100, 100);

            var timbres = new[] { bass, pad, laser, thunder };
            for (var i = 0; i < timbres.Length; i++)
            {
                list.Add(LASysEx.TimbreMemory(i, timbres[i]));
                // Programs 125–128 (patches 124–127) now play I-1..I-4.
                list.Add(LASysEx.PatchMemory(124 + i, new LAPatch(LATimbreGroup.Memory, i) { BenderRange = 2 }));
            }
            // Sound effects on spare rhythm keys, as games did: key 86 = Laser, key 87 = Thunder.
            list.Add(LASysEx.RhythmKey(86, new LARhythmKey(2, 90, 7, true)));
            list.Add(LASysEx.RhythmKey(87, new LARhythmKey(3, 100, 7, true)));
            list.Add(LASysEx.DisplayMessage("Cadence example   "));
            return list;
        }

        public static Dictionary<string, byte[]> BuildAll() => new Dictionary<string, byte[]>
        {
            ["LA Example Setup.syx"] = LASysEx.Concat(BuildExampleSetup()),
            ["LA Display Hello.syx"] = LASysEx.DisplayMessage("Hello from Cadence!"),
            ["LA All Parameters Reset.syx"] = LASysEx.AllParametersReset(),
        };

        [Fact]
        public void ExampleFiles_AreBuiltAndShippedCopiesMatch()
        {
            foreach (var kv in BuildAll())
            {
                File.WriteAllBytes(Path.Combine(TestUtil.OutDir, kv.Key), kv.Value);
                foreach (var m in SysEx.Split(kv.Value)) Assert.True(LASysEx.IsValidLAMessage(m), kv.Key);
                var shipped = Path.Combine(SoundBankDir, kv.Key);
                if (File.Exists(shipped)) Assert.Equal(kv.Value, File.ReadAllBytes(shipped));
            }
        }

        [Fact]
        public void ExampleSetup_LoadsAndPlays()
        {
            var s = Create(x => { foreach (var m in BuildExampleSetup()) x.StartupMessages.Add(m); });
            Assert.Equal(0, s.ChecksumErrorCount);
            Assert.Equal(LAReverbMode.Hall, s.ReverbMode);
            Assert.StartsWith("Cadence example", s.DisplayText);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 124));
            Assert.Equal("SpaceBass", s.GetPartTimbreName(0));
            Note(s, 1, 40);
            Note(s, 9, 86);
            Note(s, 9, 87);
            var (l, r) = TestUtil.Render(s, 2.5);
            Assert.True(TestUtil.AllFinite(l) && TestUtil.Peak(l) < 1f && TestUtil.Rms(l) > 0.01);
            TestUtil.SaveWav("la-example-setup", l, r, Rate);
            foreach (var p in new[] { 125, 126, 127 })
            {
                s.Reset();
                s.ProcessMidiMessage(MidiMessage.ProgramChange(1, p));
                Note(s, 1, 60);
                var (pl, _) = TestUtil.Render(s, 1.0);
                Assert.True(TestUtil.Rms(pl) > 0.003, $"program {p}");
            }
        }
    }
}
