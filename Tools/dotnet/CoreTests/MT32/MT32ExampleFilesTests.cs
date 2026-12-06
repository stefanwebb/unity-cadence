using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;
using Xunit;
using static StefanWebb.Sound.Tests.MT32.MT32TestUtil;

namespace StefanWebb.Sound.Tests.MT32
{
    /// <summary>
    /// Builds the example .syx files shipped in SoundBanks/MT32 (written to Tools/out; copy them over
    /// when the content changes) and checks the shipped copies are identical and valid.
    /// </summary>
    public class MT32ExampleFilesTests
    {
        private static string SoundBankDir => Path.GetFullPath(Path.Combine(TestUtil.OutDir, "../../Packages/com.stefanwebb.sound/SoundBanks/MT32"));

        /// <summary>A game-style MT-32 initialisation file: system setup, custom timbres, patches, rhythm keys, message.</summary>
        public static List<byte[]> BuildExampleSetup()
        {
            var list = new List<byte[]>
            {
                MT32SysEx.Reverb(MT32ReverbMode.Hall, 5, 4),
                MT32SysEx.PartialReserve(new byte[] { 6, 4, 4, 4, 4, 2, 2, 0, 6 }),
                MT32SysEx.MidiChannels(MT32ChannelMapping.Standard),
            };

            // I-1 "SpaceBass": resonant sawtooth bass with a downward pitch blip.
            var bass = new MT32Timbre("SpaceBass") { Structure12 = MT32Structure.SS, Structure34 = MT32Structure.SS, PartialMask = 3 };
            bass[0].Saw().Filter(24, 22, MT32KeyFollow.Normal).FilterEnv(55, 0, 52, 60, 65, 40, 100, 50, 30, 20, 50)
                .PitchEnv(3, 0, 40, 50, 50, 25, 0, 0, 0, 0).Level(95, 30).AmpEnv(0, 70, 75, 80, 38, 100, 85, 75, 70);
            bass[1].Square(30).Pitch(-12, 6).Filter(30, 0, MT32KeyFollow.Normal).Level(60, 30).AmpEnv(0, 70, 75, 80, 38, 100, 85, 75, 70);

            // I-2 "GlassPad": bell loop ring-modulated over a slow sawtooth pad.
            var pad = new MT32Timbre("GlassPad") { Structure12 = MT32Structure.PRingS, Structure34 = MT32Structure.SS, PartialMask = 7 };
            pad[0].Pcm(MT32Pcm.GlassLoop).Level(80, 20).AmpEnv(0, 75, 85, 90, 72, 100, 70, 50, 30);
            pad[1].Square().Pitch(12, 12).Filter(55).Level(65, 20).AmpEnv(0, 70, 80, 85, 70, 100, 60, 30, 0).Lfo(45, 10, 0);
            pad[2].Saw().Filter(40, 6).FilterEnv(25, 66, 70, 70, 70, 60, 100, 90, 80, 70).Level(70, 10)
                .AmpEnv(66, 66, 60, 60, 74, 85, 100, 95, 90).Lfo(52, 6, 40);

            // I-3 "Laser": a sound effect — square with a fast, deep downward pitch sweep.
            var laser = new MT32Timbre("Laser") { Structure12 = MT32Structure.SS, Structure34 = MT32Structure.SS, PartialMask = 1, NoSustain = true };
            laser[0].Square(40).Pitch(24, 0, MT32KeyFollow.Half).Filter(80, 10).Level(90, 20)
                .PitchEnv(10, 0, 62, 50, 50, 50, -50, -50, -50, -50).AmpEnv(0, 60, 60, 62, 40, 100, 80, 50, 0);

            // I-4 "Thunder": low-pitched noise with a long rumble.
            var thunder = new MT32Timbre("Thunder") { Structure12 = MT32Structure.PP, Structure34 = MT32Structure.PP, PartialMask = 3, NoSustain = true };
            thunder[0].Pcm(MT32Pcm.PinkNoise).Pitch(-30, 0, MT32KeyFollow.Fixed, false).Level(100, 10).AmpEnv(10, 70, 85, 90, 80, 100, 70, 40, 0);
            thunder[1].Pcm(MT32Pcm.Crash).Pitch(-24, 0, MT32KeyFollow.Fixed, false).Level(70, 10).AmpEnv(0, 85, 85, 85, 80, 100, 100, 100, 100);

            var timbres = new[] { bass, pad, laser, thunder };
            for (var i = 0; i < timbres.Length; i++)
            {
                list.Add(MT32SysEx.TimbreMemory(i, timbres[i]));
                // Programs 125–128 (patches 124–127) now play I-1..I-4.
                list.Add(MT32SysEx.PatchMemory(124 + i, new MT32Patch(MT32TimbreGroup.Memory, i) { BenderRange = 2 }));
            }
            // Sound effects on spare rhythm keys, as games did: key 86 = Laser, key 87 = Thunder.
            list.Add(MT32SysEx.RhythmKey(86, new MT32RhythmKey(2, 90, 7, true)));
            list.Add(MT32SysEx.RhythmKey(87, new MT32RhythmKey(3, 100, 7, true)));
            list.Add(MT32SysEx.DisplayMessage("Sonority example   "));
            return list;
        }

        public static Dictionary<string, byte[]> BuildAll() => new Dictionary<string, byte[]>
        {
            ["MT32 Example Setup.syx"] = MT32SysEx.Concat(BuildExampleSetup()),
            ["MT32 Display Hello.syx"] = MT32SysEx.DisplayMessage("Hello from Sonority!"),
            ["MT32 All Parameters Reset.syx"] = MT32SysEx.AllParametersReset(),
        };

        [Fact]
        public void ExampleFiles_AreBuiltAndShippedCopiesMatch()
        {
            foreach (var kv in BuildAll())
            {
                File.WriteAllBytes(Path.Combine(TestUtil.OutDir, kv.Key), kv.Value);
                foreach (var m in SysEx.Split(kv.Value)) Assert.True(MT32SysEx.IsValidMT32Message(m), kv.Key);
                var shipped = Path.Combine(SoundBankDir, kv.Key);
                if (File.Exists(shipped)) Assert.Equal(kv.Value, File.ReadAllBytes(shipped));
            }
        }

        [Fact]
        public void ExampleSetup_LoadsAndPlays()
        {
            var s = Create(x => { foreach (var m in BuildExampleSetup()) x.StartupMessages.Add(m); });
            Assert.Equal(0, s.ChecksumErrorCount);
            Assert.Equal(MT32ReverbMode.Hall, s.ReverbMode);
            Assert.StartsWith("Sonority example", s.DisplayText);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 124));
            Assert.Equal("SpaceBass", s.GetPartTimbreName(0));
            Note(s, 1, 40);
            Note(s, 9, 86);
            Note(s, 9, 87);
            var (l, r) = TestUtil.Render(s, 2.5);
            Assert.True(TestUtil.AllFinite(l) && TestUtil.Peak(l) < 1f && TestUtil.Rms(l) > 0.01);
            TestUtil.SaveWav("mt32-example-setup", l, r, Rate);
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
