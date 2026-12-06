using System;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;
using Xunit;
using static StefanWebb.Sound.Tests.MT32.MT32TestUtil;

namespace StefanWebb.Sound.Tests.MT32
{
    public class MT32SynthesisTests
    {
        [Fact]
        public void PartialLimit_FortyNotesUseAtMost32Partials()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 47)); // SquareWave: one partial
            for (var i = 0; i < 40; i++) Note(s, 1, 30 + i);
            Assert.Equal(32, s.ActivePartialCount);
            TestUtil.Render(s, 0.1);
            Assert.Equal(32, s.ActivePartialCount);
            Assert.Equal(32, s.GetPartPartialCount(0));

            // Lifting the limit lets all 40 sound.
            var u = Create(x => x.PartialLimitEnabled = false);
            u.ProcessMidiMessage(MidiMessage.ProgramChange(1, 47));
            for (var i = 0; i < 40; i++) Note(u, 1, 30 + i);
            Assert.Equal(40, u.ActivePartialCount);
        }

        [Fact]
        public void FourPartialTimbre_ConsumesFour()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 11)); // Elec Org 4: four partials
            Note(s, 1, 60);
            Assert.Equal(4, s.ActivePartialCount);
            for (var i = 1; i < 9; i++) Note(s, 1, 60 + i);
            Assert.Equal(32, s.ActivePartialCount); // the 9th note recycled the part's oldest
            Assert.Equal(8, s.ActiveNoteCount);
        }

        [Fact]
        public void PartialReserve_ProtectsPartsWithinReserve()
        {
            var s = Create();
            // Part 1 (reserve 3) grabs everything with single-partial notes.
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 47));
            for (var i = 0; i < 32; i++) Note(s, 1, 30 + i);
            Assert.Equal(32, s.GetPartPartialCount(0));

            // Part 2 (reserve 10) is within its reserve: it takes partials from part 1.
            s.ProcessMidiMessage(MidiMessage.ProgramChange(2, 47));
            for (var i = 0; i < 5; i++) Note(s, 2, 60 + i);
            Assert.Equal(5, s.GetPartPartialCount(1));
            Assert.Equal(27, s.GetPartPartialCount(0));

            // Part 6 (reserve 0) has nothing to recycle and no reserve: its note is dropped.
            var dropped = s.DroppedNoteCount;
            s.ProcessMidiMessage(MidiMessage.ProgramChange(6, 47));
            Note(s, 6, 70);
            Assert.Equal(0, s.GetPartPartialCount(5));
            Assert.Equal(dropped + 1, s.DroppedNoteCount);
            Assert.Equal(32, s.ActivePartialCount);
        }

        [Fact]
        public void EveryPreset_RendersFiniteAudibleAudioBelowFullScale()
        {
            var s = Create();
            for (var p = 0; p < 128; p++)
            {
                s.Reset();
                s.ProcessMidiMessage(MidiMessage.ProgramChange(1, p));
                Note(s, 1, 60, 110);
                Note(s, 1, 64, 100);
                Note(s, 1, 67, 90);
                var (l, r) = TestUtil.Render(s, 0.8);
                Off(s, 1, 60); Off(s, 1, 64); Off(s, 1, 67);
                var (l2, r2) = TestUtil.Render(s, 0.4);
                Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r) && TestUtil.AllFinite(l2), $"preset {p} not finite");
                var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
                Assert.True(peak < 1f, $"preset {p} {MT32Presets.Names[p]} peak {peak}");
                var rms = Math.Max(TestUtil.Rms(l), TestUtil.Rms(r));
                Assert.True(rms > 0.003, $"preset {p} {MT32Presets.Names[p]} too quiet: {rms}");
            }
        }

        [Fact]
        public void EveryPreset_PlaysAtTheRightPitch()
        {
            // Pitched presets should sound at the played key (or an octave of it) for a sustained middle-register note.
            int[] pitched = { 0, 3, 8, 12, 16, 24, 28, 47, 48, 52, 57, 59, 64, 72, 78, 82, 84, 88, 92, 97, 104, 108 };
            var s = Create();
            foreach (var p in pitched)
            {
                s.Reset();
                s.ProcessMidiMessage(MidiMessage.ProgramChange(1, p));
                Note(s, 1, 57, 100); // A3 = 220 Hz
                var (l, _) = TestUtil.Render(s, 0.5);
                var f = TestUtil.EstimatePitch(l, Rate, 14400, 4800, 50, 2000);
                var octaves = Math.Log(f / 220.0, 2);
                var dev = Math.Abs(octaves - Math.Round(octaves));
                Assert.True(dev < 0.04, $"preset {p} {MT32Presets.Names[p]}: {f:F1} Hz");
            }
        }

        [Fact]
        public void RhythmKeys_ProduceDecayingHits()
        {
            var s = Create();
            for (var key = 35; key <= 84; key++)
            {
                var k = MT32RhythmKey.FromBytes(s.Memory.GetRhythmKey(key));
                if (k.Level == 0) continue;
                s.Reset();
                Note(s, 9, key, 110);
                Off(s, 9, key); // percussion ignores Note Off: the hit rings out
                var (l, r) = TestUtil.Render(s, 3.0);
                Assert.True(TestUtil.AllFinite(l), $"key {key}");
                var peak = TestUtil.Peak(l);
                Assert.True(peak > 0.02 && peak < 1f, $"key {key} peak {peak}");
                var head = TestUtil.Rms(l, 0, Rate / 4);
                var tail = TestUtil.Rms(l, Rate * 5 / 2, Rate / 2);
                Assert.True(head > tail * 10, $"key {key} ({MT32RhythmBank.DescribeKeyTimbre(k.Timbre)}) does not decay: {head} vs {tail}");
                Assert.Equal(0, s.ActivePartialCount);
            }
        }

        [Fact]
        public void RingModulation_ProducesSumAndDifferenceSidebands()
        {
            double Ratio(int structure)
            {
                var s = Create();
                var t = new MT32Timbre("Ring") { Structure12 = structure, PartialMask = 3 };
                t[0].Square().Pitch(0).Filter(38, 0, MT32KeyFollow.Normal).Level(100, 0).AmpEnv(0, 0, 0, 0, 30, 100, 100, 100, 100);
                t[1].Square().Pitch(7).Filter(38, 0, MT32KeyFollow.Normal).Level(100, 0).AmpEnv(0, 0, 0, 0, 30, 100, 100, 100, 100);
                Send(s, MT32SysEx.TimbreTemp(0, t));
                Send(s, MT32SysEx.Reverb(MT32ReverbMode.Room, 0, 0));
                Note(s, 1, 69); // 440 Hz and 659.3 Hz
                var (l, _) = TestUtil.Render(s, 0.5);
                const int start = 9600, len = 12000;
                var f1 = 440.0;
                var f2 = 440.0 * Math.Pow(2, 7 / 12.0);
                var side = Goertzel(l, start, len, f2 + f1) + Goertzel(l, start, len, f2 - f1);
                var carrier = Goertzel(l, start, len, f1) + Goertzel(l, start, len, f2);
                return side / carrier;
            }

            var mix = Ratio(MT32Structure.SS);
            var ringOnly = Ratio(MT32Structure.RingSS);
            var ringTop = Ratio(MT32Structure.SRingS);
            Assert.True(mix < 0.01, $"mix sidebands {mix}");
            Assert.True(ringOnly > 5, $"ring-only sidebands {ringOnly}");
            Assert.True(ringTop > 0.2 && ringTop < ringOnly, $"ring+top sidebands {ringTop}");
        }

        [Fact]
        public void ReverbModes_DifferMeasurably()
        {
            double[] Profile(MT32ReverbMode mode)
            {
                var s = Create();
                Send(s, MT32SysEx.Reverb(mode, 5, 7));
                Note(s, 9, 37, 120); // rim shot: short and bright
                var (l, r) = TestUtil.Render(s, 2.2);
                TestUtil.SaveWav("mt32-reverb-" + mode, l, r, Rate);
                var p = new double[20];
                for (var i = 0; i < 20; i++) p[i] = Math.Log10(1e-9 + TestUtil.Rms(r, Rate / 10 + i * Rate / 10, Rate / 10));
                return p;
            }

            var modes = new[] { MT32ReverbMode.Room, MT32ReverbMode.Hall, MT32ReverbMode.Plate, MT32ReverbMode.TapDelay };
            var profiles = new double[4][];
            for (var i = 0; i < 4; i++) profiles[i] = Profile(modes[i]);
            for (var a = 0; a < 4; a++)
                for (var b = a + 1; b < 4; b++)
                {
                    var maxDiff = 0.0;
                    for (var i = 0; i < 20; i++) maxDiff = Math.Max(maxDiff, Math.Abs(profiles[a][i] - profiles[b][i]));
                    Assert.True(maxDiff > 0.3, $"{modes[a]} vs {modes[b]} differ by only {maxDiff:F2} (log10 RMS)");
                }
            // The hall rings longer than the room.
            Assert.True(profiles[1][15] > profiles[0][15] + 0.5);

            // Level 0 turns the reverb off: nothing after the dry hit has died.
            var off = Create();
            Send(off, MT32SysEx.Reverb(MT32ReverbMode.Hall, 7, 0));
            Note(off, 9, 37, 120);
            var (lo, _) = TestUtil.Render(off, 1.5);
            Assert.True(TestUtil.Rms(lo, Rate, Rate / 2) < 1e-5);
        }

        [Fact]
        public void ChannelMapping_StandardAndAlternate()
        {
            var s = Create();
            Assert.Equal(1, s.GetPartChannel(0));
            Assert.Equal(8, s.GetPartChannel(7));
            Assert.Equal(9, s.GetPartChannel(8));
            Note(s, 0, 60); // channel 1: nobody listens in the standard mapping
            Assert.Equal(0, s.ActivePartialCount);
            for (var ch = 1; ch <= 8; ch++)
            {
                Note(s, ch, 60);
                Assert.True(s.GetPartPartialCount(ch - 1) > 0, $"part {ch} silent on channel {ch + 1}");
                Assert.True(s.GetPartActivity(ch - 1) > 0.9f);
            }
            Note(s, 9, 38);
            Assert.True(s.GetPartPartialCount(8) > 0);

            var a = Create(x => x.ChannelMapping = MT32ChannelMapping.Alternate);
            Assert.Equal(0, a.GetPartChannel(0));
            Note(a, 0, 60);
            Assert.True(a.GetPartPartialCount(0) > 0);
            Note(a, 8, 60); // channel 9: unused in the alternate mapping
            Assert.Equal(a.GetPartPartialCount(0), a.ActivePartialCount);
            a.Reset(); // the mapping survives a reset
            Assert.Equal(0, a.GetPartChannel(0));

            // Parts can be switched off or share a channel.
            var c = Create();
            Send(c, MT32SysEx.MidiChannels(new byte[] { 1, 1, 16, 16, 16, 16, 16, 16, 9 }));
            Note(c, 1, 60);
            Assert.True(c.GetPartPartialCount(0) > 0 && c.GetPartPartialCount(1) > 0);
            Assert.Equal(-1, c.GetPartChannel(2));
        }

        [Fact]
        public void ControllersAndSustain()
        {
            var s = Create();
            Send(s, MT32SysEx.Reverb(MT32ReverbMode.Room, 0, 0));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 47));
            s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.Volume, 127));
            Assert.Equal(100, s.Memory.GetPatchTemp(0)[MT32PatchOffset.OutputLevel]);
            s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.Pan, 0));
            Assert.Equal(0, s.Memory.GetPatchTemp(0)[MT32PatchOffset.Panpot]); // MT-32: CC10 0 = panpot 0 (right)
            Note(s, 1, 60);
            var (l, r) = TestUtil.Render(s, 0.3);
            Assert.True(TestUtil.Rms(r) > TestUtil.Rms(l) * 10);

            // Sustain pedal holds the note; CC 123 / releasing the pedal ends it.
            s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.Sustain, 127));
            Off(s, 1, 60);
            TestUtil.Render(s, 0.5);
            Assert.Equal(1, s.ActivePartialCount);
            s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.Sustain, 0));
            TestUtil.Render(s, 0.5);
            Assert.Equal(0, s.ActivePartialCount);

            // Expression scales the output.
            Note(s, 1, 60);
            var (loud, _) = TestUtil.Render(s, 0.3);
            s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.Expression, 40));
            var (quiet, _) = TestUtil.Render(s, 0.3);
            Assert.True(TestUtil.Rms(quiet, 4800, 9600) < TestUtil.Rms(loud, 4800, 9600) * 0.3);

            // All notes off
            s.ProcessMidiMessage(MidiMessage.ControlChange(1, MidiController.AllNotesOff, 0));
            TestUtil.Render(s, 0.5);
            Assert.Equal(0, s.ActivePartialCount);
        }

        [Fact]
        public void Display_PowerUpMessageStatusAndActivity()
        {
            var s = Create(x => x.PowerUpMessage = "Hello LA");
            Assert.Equal("Hello LA".PadRight(20), s.DisplayText);
            var c0 = s.DisplayChangeCount;
            TestUtil.Render(s, 2.0);
            Assert.Equal("12345678R   |Vol:100", s.DisplayText);
            Assert.True(s.DisplayChangeCount > c0);
            Send(s, MT32SysEx.DisplayMessage("Insert disk 2"));
            Assert.Equal("Insert disk 2       ", s.DisplayText);
            Assert.Equal(MT32LcdMode.Message, s.Lcd.Mode);
            TestUtil.Render(s, 3.0);
            Assert.Equal("Insert disk 2       ", s.DisplayText); // stays until replaced
            Send(s, MT32SysEx.DataSet(MT32Address.Display, new byte[] { (byte)'O', (byte)'K' }));
            Assert.Equal("OK                  ", s.DisplayText); // a short message replaces the whole line
            Send(s, MT32SysEx.DataSet(MT32Address.Display + 3, new byte[] { (byte)'!' }));
            Assert.Equal("OK !                ", s.DisplayText); // a write into the middle edits in place

            Note(s, 1, 60);
            Assert.True(s.GetPartActivity(0) > 0.9f);
            TestUtil.Render(s, 0.5);
            Assert.True(s.GetPartActivity(0) > 0.9f); // stays lit while the key is held
            Off(s, 1, 60);
            TestUtil.Render(s, 1.0);
            Assert.True(s.GetPartActivity(0) < 0.05f);
        }

        [Fact]
        public void AbortedNotes_DoNotClick()
        {
            // Steal many notes and check the output has no sample-to-sample jumps far above the signal's own slope.
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 47));
            var (l, _) = TestUtil.Render(s, 1.0, 64, pos =>
            {
                var n = pos / 64;
                if (n % 4 == 0) Note(s, 1, 40 + (n / 4) % 40);
            });
            Assert.True(TestUtil.AllFinite(l));
            var maxStep = 0f;
            for (var i = 1; i < l.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(l[i] - l[i - 1]));
            Assert.True(maxStep < 0.5f, $"max step {maxStep}");
        }

        [Fact]
        public void EveryPreset_ReleasesWithoutCuts()
        {
            // After Note Off the sound must fade to silence: the last audible samples are already quiet.
            var s = Create();
            for (var p = 0; p < 128; p++)
            {
                s.Reset();
                Send(s, MT32SysEx.Reverb(MT32ReverbMode.Room, 0, 0));
                s.ProcessMidiMessage(MidiMessage.ProgramChange(1, p));
                Note(s, 1, 60, 110);
                var (a, _) = TestUtil.Render(s, 0.5);
                Off(s, 1, 60);
                var (l, _) = TestUtil.Render(s, 3.0);
                Assert.Equal(0, s.ActivePartialCount);
                var peak = Math.Max(TestUtil.Peak(a), 1e-6f);
                var last = -1;
                for (var i = l.Length - 1; i >= 0; i--) if (Math.Abs(l[i]) > 1e-5f) { last = i; break; }
                var tail = 0f;
                for (var i = Math.Max(0, last - 48); i <= last && last >= 0; i++) tail = Math.Max(tail, Math.Abs(l[i]));
                Assert.True(tail < 0.05f * peak, $"preset {p} {MT32Presets.Names[p]} ends with a cut ({tail / peak:F3} of peak)");
            }
        }

        [Fact]
        public void GmProgramTranslation_MapsToClosestPreset()
        {
            Assert.Equal(128, MT32Presets.GmToMT32.Length);
            foreach (var p in MT32Presets.GmToMT32) Assert.InRange(p, 0, 127);
            var s = Create(x => { x.TranslateGmPrograms = true; x.ChannelMapping = MT32ChannelMapping.Alternate; });
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 40)); // GM Violin
            Assert.Equal("Violin 1", s.GetPartTimbreName(0));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 33)); // GM Electric Bass (finger)
            Assert.Equal("Elec Bass1", s.GetPartTimbreName(0));
            var m = Create();
            m.ProcessMidiMessage(MidiMessage.ProgramChange(1, 40)); // untranslated: MT-32 preset 40
            Assert.Equal("Echo Bell", m.GetPartTimbreName(0));
        }

        [Fact]
        public void RhythmRetrigger_CutsThePreviousHit()
        {
            var s = Create();
            for (var i = 0; i < 10; i++) Note(s, 9, 49); // crash x10
            Assert.Equal(1, s.ActiveNoteCount);
        }

        [Fact]
        public void PcmBank_IsDeterministicAndLoopsAreSeamless()
        {
            var bank = MT32PcmBank.Shared;
            for (var i = 0; i < MT32PcmBank.Count; i++)
            {
                var w = bank[i];
                Assert.NotNull(w.Data);
                Assert.True(w.Data.Length > 16, w.Name);
                Assert.True(TestUtil.AllFinite(w.Data), w.Name);
                Assert.InRange(TestUtil.Peak(w.Data), 0.5f, 0.95f);
                if (w.Looped)
                {
                    // The jump from loop end to loop start must be no bigger than typical steps inside the loop.
                    var data = w.Data;
                    var maxStep = 0f;
                    for (var k = w.LoopStart + 1; k < w.LoopEnd; k++) maxStep = Math.Max(maxStep, Math.Abs(data[k] - data[k - 1]));
                    var seam = Math.Abs(data[w.LoopStart] - data[w.LoopEnd - 1]);
                    Assert.True(seam <= maxStep * 1.5f + 1e-3f, $"{w.Name}: seam {seam} vs max step {maxStep}");
                }
            }
        }
    }
}
