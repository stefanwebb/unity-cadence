using System;
using System.Text;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.OPL;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.OPL
{
    public class OPLSynthesizerTests
    {
        private readonly ITestOutputHelper _out;
        public OPLSynthesizerTests(ITestOutputHelper output) { _out = output; }

        private static OPLSynthesizer Make(OPLRenderMode mode = OPLRenderMode.Authentic, OPLChipMode chip = OPLChipMode.OPL3,
            OPLChannelBudget budget = OPLChannelBudget.Authentic, int custom = 18, int rate = 48000)
        {
            var s = new OPLSynthesizer(new OPLSynthesizerSettings { RenderMode = mode, ChipMode = chip, Budget = budget, CustomChannels = custom });
            s.Initialize(rate);
            return s;
        }

        [Theory]
        [InlineData(OPLRenderMode.Authentic, 69, 440.0)]
        [InlineData(OPLRenderMode.Clean, 69, 440.0)]
        [InlineData(OPLRenderMode.Authentic, 45, 110.0)]
        [InlineData(OPLRenderMode.Clean, 81, 880.0)]
        [InlineData(OPLRenderMode.Authentic, 93, 1760.0)]
        public void Notes_PlayAtCorrectPitch(OPLRenderMode mode, int note, double hz)
        {
            var s = Make(mode);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 73)); // flute: nearly sinusoidal
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, note, 100));
            var (l, _) = TestUtil.Render(s, 0.6);
            var est = TestUtil.EstimatePitch(l, 48000, 14400, 9600, 50, 3000);
            Assert.InRange(est, hz * 0.993, hz * 1.007);
        }

        [Fact]
        public void PitchBend_ShiftsPitch()
        {
            var s = Make(OPLRenderMode.Clean);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 73));
            s.ProcessMidiMessage(MidiMessage.PitchBend(0, 16383)); // +2 semitones
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (l, _) = TestUtil.Render(s, 0.6);
            var est = TestUtil.EstimatePitch(l, 48000, 14400, 9600, 50, 3000);
            Assert.InRange(est, 493.9 * 0.995, 493.9 * 1.005);
        }

        [Theory]
        [InlineData(OPLChipMode.OPL2, 9)]
        [InlineData(OPLChipMode.OPL3, 18)]
        public void VoiceBudget_IsRespected(OPLChipMode chip, int budget)
        {
            var s = Make(chip: chip);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 0));
            for (var i = 0; i < 30; i++)
            {
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 40 + i, 100));
                TestUtil.Render(s, 0.01);
                Assert.True(s.ChannelsInUse <= budget, $"{s.ChannelsInUse} channels in use, budget {budget}");
            }
            Assert.Equal(budget, s.ChannelsInUse);
            Assert.Equal(budget, s.ChannelBudget);
        }

        [Fact]
        public void DoubleVoice_UsesTwoChannels_AndCustomBudgetHolds()
        {
            var s = Make(budget: OPLChannelBudget.Custom, custom: 5);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 48)); // string ensemble: double voice
            for (var i = 0; i < 6; i++) { s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60 + i, 100)); TestUtil.Render(s, 0.01); }
            Assert.True(s.ChannelsInUse <= 5);
            Assert.Equal(4, s.ActiveVoiceCount); // 2 notes × 2 voices = 4 channels; a 3rd note would need 6
        }

        [Fact]
        public void UnlimitedBudget_PlaysManyNotes()
        {
            var s = Make(budget: OPLChannelBudget.Unlimited);
            for (var i = 0; i < 40; i++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 30 + i, 100));
            TestUtil.Render(s, 0.05);
            Assert.Equal(40, s.ActiveVoiceCount);
        }

        [Fact]
        public void Stealing_PrefersReleasedVoices()
        {
            var s = Make(chip: OPLChipMode.OPL2);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 48 + 41)); // a slow-release pad
            for (var i = 0; i < 4; i++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60 + i, 100));
            TestUtil.Render(s, 0.1);
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 60)); // released, still ringing (2 channels)
            TestUtil.Render(s, 0.05);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 70, 100)); // needs room: 4 held×2 = 8 + 2 > 9
            TestUtil.Render(s, 0.01);
            Assert.True(s.ChannelsInUse <= 9);
            Assert.Equal(4, s.ActiveVoiceCount / 2);
        }

        [Theory]
        [InlineData(OPLRenderMode.Clean)]
        [InlineData(OPLRenderMode.Authentic)]
        public void Stealing_DoesNotClick(OPLRenderMode mode)
        {
            var s = Make(mode, OPLChipMode.OPL2);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 73)); // flute: steady, nearly sinusoidal
            for (var i = 0; i < 9; i++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 36 + i, 110)); // low notes: small slopes
            var (steady, _) = TestUtil.Render(s, 0.3);
            float MaxJump(float[] x, int from) { var m = 0f; for (var i = from + 1; i < x.Length; i++) m = Math.Max(m, Math.Abs(x[i] - x[i - 1])); return m; }
            var normal = MaxJump(steady, 4800);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 46, 110)); // forces a steal
            var (after, _) = TestUtil.Render(s, 0.05);
            var joined = new float[steady.Length + after.Length];
            steady.CopyTo(joined, 0); after.CopyTo(joined, steady.Length);
            var jump = MaxJump(joined, steady.Length - 2);
            Assert.True(jump < normal * 1.5f, $"steal jump {jump} vs steady {normal}");
            Assert.Equal(9, s.ActiveVoiceCount);
        }

        [Fact]
        public void Velocity_ScalesLevel()
        {
            double Level(int vel)
            {
                var s = Make(OPLRenderMode.Clean);
                s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 16));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, vel));
                var (l, _) = TestUtil.Render(s, 0.3);
                return TestUtil.Rms(l, 4800, 9600);
            }
            var loud = Level(127); var mid = Level(64); var soft = Level(20);
            Assert.True(loud > mid * 1.5 && mid > soft * 1.5, $"{loud} {mid} {soft}");
        }

        [Fact]
        public void Volume_Expression_AndPan()
        {
            var s = Make(OPLRenderMode.Clean);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 16));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            var (l1, r1) = TestUtil.Render(s, 0.2);
            var full = TestUtil.Rms(l1, 4800);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Expression, 64));
            var (l2, _) = TestUtil.Render(s, 0.2);
            Assert.InRange(TestUtil.Rms(l2, 4800) / full, 0.2, 0.3); // (64/127)^2
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Pan, 0));
            var (l3, r3) = TestUtil.Render(s, 0.2);
            Assert.True(TestUtil.Rms(r3, 4800) < 1e-4 && TestUtil.Rms(l3, 4800) > 0.01);
        }

        [Fact]
        public void ModWheel_AddsVibrato()
        {
            double PitchSpread(int wheel)
            {
                var s = Make(OPLRenderMode.Clean);
                s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 73));
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.ModulationWheel, wheel));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
                var (l, _) = TestUtil.Render(s, 1.0);
                double min = 1e9, max = 0;
                for (var t = 9600; t + 2400 < 48000; t += 1200)
                {
                    var p = TestUtil.EstimatePitch(l, 48000, t, 1200, 200, 1000);
                    min = Math.Min(min, p); max = Math.Max(max, p);
                }
                return 1200 * Math.Log(max / min, 2);
            }
            var none = PitchSpread(0); var full = PitchSpread(127);
            Assert.True(none < 35, $"no wheel: {none} cents");
            Assert.True(full > 50, $"full wheel: {full} cents");
        }

        [Fact]
        public void Opl2Mode_PlaysFourOpPatchesAsFallback()
        {
            var s = Make(chip: OPLChipMode.OPL2);
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 4)); // EP1 is a 4-op patch
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            var (l, _) = TestUtil.Render(s, 0.3);
            Assert.True(TestUtil.Rms(l, 2400) > 0.01);
            Assert.Equal(2, s.ActiveVoiceCount);
        }

        [Fact]
        public void PercussiveNotes_EndOnTheirOwn_AndVoicesFree()
        {
            var s = Make();
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 42, 100)); // closed hi-hat
            TestUtil.Render(s, 1.0);
            Assert.Equal(0, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 60));
            TestUtil.Render(s, 4.0);
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void AllSoundOff_SilencesImmediately()
        {
            var s = Make();
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            TestUtil.Render(s, 0.1);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.AllSoundOff, 0));
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Theory]
        [InlineData(OPLRenderMode.Authentic)]
        [InlineData(OPLRenderMode.Clean)]
        public void EighteenVoices_RenderMuchFasterThanRealTime(OPLRenderMode mode)
        {
            var s = Make(mode);
            for (var i = 0; i < 9; i++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 48 + i * 3, 100));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(1, 88)); // 4-op pad
            for (var i = 0; i < 4; i++) s.ProcessMidiMessage(MidiMessage.NoteOn(1, 60 + i * 4, 100));
            TestUtil.Render(s, 0.2);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            TestUtil.Render(s, 5.0);
            sw.Stop();
            var speed = 5.0 / sw.Elapsed.TotalSeconds;
            _out.WriteLine($"{mode}: {speed:F0}x real time");
            Assert.True(speed > 3, $"only {speed:F1}x real time"); // loose: debug build on a shared machine
        }

        [Theory]
        [InlineData(OPLRenderMode.Authentic, OPLChipMode.OPL3)]
        [InlineData(OPLRenderMode.Clean, OPLChipMode.OPL2)]
        public void RenderAndMidi_DoNotAllocate(OPLRenderMode mode, OPLChipMode chip)
        {
            var s = Make(mode, chip);
            var l = new float[512]; var r = new float[512];
            void Work()
            {
                for (var i = 0; i < 40; i++)
                {
                    s.ProcessMidiMessage(MidiMessage.ProgramChange(i % 3, (i * 7) % 128));
                    s.ProcessMidiMessage(MidiMessage.NoteOn(i % 3, 40 + i, 100));
                    s.ProcessMidiMessage(MidiMessage.NoteOn(9, 35 + i % 40, 100));
                    s.ProcessMidiMessage(MidiMessage.PitchBend(i % 3, 8192 + i * 50));
                    s.ProcessMidiMessage(MidiMessage.ControlChange(i % 3, MidiController.ModulationWheel, i * 3));
                    s.Render(l, r);
                    if (i % 4 == 0) s.ProcessMidiMessage(MidiMessage.NoteOff(i % 3, 40 + i));
                }
            }
            Work(); // warm up (JIT, static tables)
            var before = GC.GetAllocatedBytesForCurrentThread();
            Work();
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void BuiltInBank_IsComplete()
        {
            var b = OPLBuiltInBank.Create();
            b.Count(out var mel, out var perc);
            Assert.Equal(128, mel);
            Assert.Equal(47, perc);
            for (var k = 35; k <= 81; k++) Assert.NotNull(b.GetPercussion(k));
            for (var i = 0; i < 128; i++) Assert.False(string.IsNullOrEmpty(b.Melodic[i].Name));
        }

        [Theory]
        [InlineData(OPLRenderMode.Authentic, OPLChipMode.OPL3)]
        [InlineData(OPLRenderMode.Clean, OPLChipMode.OPL3)]
        [InlineData(OPLRenderMode.Authentic, OPLChipMode.OPL2)]
        public void EveryGmPatch_RendersFiniteAudio_WithPeakBelowOne(OPLRenderMode mode, OPLChipMode chip)
        {
            var report = new StringBuilder();
            var bank = OPLBuiltInBank.Instance;
            for (var p = 0; p < 128; p++)
            {
                var s = Make(mode, chip);
                s.ProcessMidiMessage(MidiMessage.ProgramChange(0, p));
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Volume, 127));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 127));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 64, 127));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 67, 127));
                var (l, r) = TestUtil.Render(s, 1.0);
                Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r), $"program {p} not finite");
                var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
                Assert.True(peak < 1f, $"program {p} ({bank.Melodic[p].Name}) peak {peak}");
                var rms = TestUtil.Rms(l, 0, 24000);
                Assert.True(rms > 0.003, $"program {p} ({bank.Melodic[p].Name}) is nearly silent: {rms}");
                report.AppendLine($"{p,3} {bank.Melodic[p].Name,-28} rms {20 * Math.Log10(rms),6:F1} dB  peak {peak:F3}");
            }
            for (var k = 35; k <= 81; k++)
            {
                var s = Make(mode, chip);
                s.ProcessMidiMessage(MidiMessage.ControlChange(9, MidiController.Volume, 127));
                s.ProcessMidiMessage(MidiMessage.NoteOn(9, k, 127));
                var (l, r) = TestUtil.Render(s, 0.5);
                var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
                Assert.True(TestUtil.AllFinite(l) && peak < 1f, $"drum {k} peak {peak}");
                var rms = TestUtil.Rms(l, 0, 4800);
                Assert.True(rms > 0.003, $"drum {k} ({bank.Percussion[k].Name}) is nearly silent: {rms}");
                report.AppendLine($"D{k,2} {bank.Percussion[k].Name,-28} rms {20 * Math.Log10(rms),6:F1} dB  peak {peak:F3}");
            }
            _out.WriteLine(report.ToString());
        }
    }
}
