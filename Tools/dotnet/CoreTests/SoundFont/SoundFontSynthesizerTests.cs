using System;
using System.Diagnostics;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    public class SoundFontSynthesizerTests
    {
        private const int Rate = 48000;
        private readonly ITestOutputHelper _out;

        public SoundFontSynthesizerTests(ITestOutputHelper output) { _out = output; }

        private static SoundFontSynthesizer Create(SoundFontFile sf = null, int polyphony = 128)
        {
            var s = new SoundFontSynthesizer(sf ?? TestBanks.CreateSineBank(), polyphony) { ReverbLevel = 0f, ChorusLevel = 0f };
            s.Initialize(Rate);
            return s;
        }

        /// <summary>RMS in consecutive windows of <paramref name="window"/> samples.</summary>
        internal static double[] Envelope(float[] x, int window)
        {
            var n = x.Length / window;
            var e = new double[n];
            for (var i = 0; i < n; i++) e[i] = TestUtil.Rms(x, i * window, window);
            return e;
        }

        [Fact]
        public void PlaysAtCorrectPitch_WithSampleRateConversionAndPitchCorrection()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (l, r) = TestUtil.Render(s, 1.0);
            Assert.True(TestUtil.AllFinite(l));
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 20000, 4800), 438, 442);
            TestUtil.SaveWav("sf2-sine-a440", l, r, Rate);
        }

        [Theory]
        [InlineData(SampleInterpolation.None)]
        [InlineData(SampleInterpolation.Linear)]
        [InlineData(SampleInterpolation.Hermite)]
        public void AllInterpolationModes_ProduceTheRightPitch(SampleInterpolation mode)
        {
            var s = Create();
            s.Interpolation = mode;
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100)); // 220 Hz
            var (l, _) = TestUtil.Render(s, 0.6);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 9600, 4800), 218, 222);
        }

        [Fact]
        public void PresetLevelCoarseTune_IsAddedToInstrument()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 1)); // Octave Up: preset global coarse +12
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (l, _) = TestUtil.Render(s, 0.5);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 9600, 4800), 873, 887);
        }

        [Fact]
        public void KeyRanges_IntersectBetweenPresetAndInstrument()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 2)); // Split: preset 60–72 over zones 0–64 / 65–127
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 50, 100)); // outside preset range
            Assert.Equal(0, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 62, 100));
            Assert.Equal(1, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 70, 100));
            Assert.Equal(2, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 80, 100));
            Assert.Equal(2, s.ActiveVoiceCount);
        }

        [Fact]
        public void PitchBend_UsesRpnRange()
        {
            var s = Create();
            // RPN 0 = 12 semitones.
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.RpnMsb, 0));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.RpnLsb, 0));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.DataEntryMsb, 12));
            s.ProcessMidiMessage(MidiMessage.PitchBend(0, 16383));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100));
            var (l, _) = TestUtil.Render(s, 0.5);
            Assert.InRange(TestUtil.EstimatePitch(l, Rate, 9600, 4800), 433, 447); // ~ +12 semitones (bend max = 8191/8192)
        }

        [Fact]
        public void Velocity_FollowsTheGmConcaveCurve()
        {
            double Level(int vel)
            {
                var s = Create();
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, vel));
                var (l, _) = TestUtil.Render(s, 0.5);
                return TestUtil.Rms(l, 12000, 9600);
            }
            var db = 20 * Math.Log10(Level(64) / Level(127));
            // 40·log10(64/127) = −11.9 dB, plus a little from the default velocity→cutoff modulator.
            Assert.InRange(db, -13.5, -10.5);
        }

        [Fact]
        public void ChannelVolume_And_Expression_Attenuate()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (a, _) = TestUtil.Render(s, 0.3);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Volume, 64));
            var (b, _) = TestUtil.Render(s, 0.3);
            var db = 20 * Math.Log10(TestUtil.Rms(b, 4800, 4800) / TestUtil.Rms(a, 4800, 4800));
            Assert.InRange(db, 40 * Math.Log10(64 / 100.0) - 0.7, 40 * Math.Log10(64 / 100.0) + 0.7);
        }

        [Fact]
        public void Pan_MovesSignalBetweenChannels()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Pan, 0));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (l, r) = TestUtil.Render(s, 0.3);
            Assert.True(TestUtil.Rms(l, 4800, 4800) > 20 * TestUtil.Rms(r, 4800, 4800));
        }

        [Fact]
        public void Release_EndsVoices()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 64, 100));
            TestUtil.Render(s, 0.3);
            Assert.Equal(2, s.ActiveVoiceCount);
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 60));
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 64));
            var (l, _) = TestUtil.Render(s, 0.2); // release is 0.1 s for the full 96 dB
            Assert.Equal(0, s.ActiveVoiceCount);
            Assert.True(TestUtil.Rms(l, l.Length - 960, 960) < 1e-6);
        }

        [Fact]
        public void ExclusiveClass_ChokesOtherNotesOfTheClass()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 46, 100)); // "open hat"
            TestUtil.Render(s, 0.2);
            s.ProcessMidiMessage(MidiMessage.NoteOff(9, 46));
            TestUtil.Render(s, 0.05);
            Assert.Equal(1, s.ActiveVoiceCount); // 4 s release still ringing
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 42, 100)); // "closed hat" chokes it
            TestUtil.Render(s, 0.05);
            Assert.Equal(1, s.ActiveVoiceCount);
        }

        [Fact]
        public void PercussionChannel_UsesBank128()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 42, 100));
            Assert.Equal(1, s.ActiveVoiceCount);
            Assert.Equal("Kit", s.GetChannelPresetName(9));
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 60, 100)); // not mapped in the kit
            Assert.Equal(1, s.ActiveVoiceCount);
        }

        [Fact]
        public void MissingPreset_FallsBackToBankZero()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.BankSelectMsb, 8));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 1));
            Assert.Equal("Octave Up", s.GetChannelPresetName(0));
            s.ProcessMidiMessage(MidiMessage.ProgramChange(0, 99));
            Assert.Equal("Sine", s.GetChannelPresetName(0));
        }

        [Fact]
        public void Envelope_FollowsSpecTimings()
        {
            // Attack 0.2 s (linear), hold 0.1 s, decay 1 s for 96 dB to a 24 dB sustain → reached after 0.25 s.
            var sf = TestBanks.CreateSineBank(z =>
            {
                z.SetGenerator(GeneratorType.AttackVolEnv, (short)Math.Round(1200 * Math.Log(0.2, 2)));
                z.SetGenerator(GeneratorType.HoldVolEnv, (short)Math.Round(1200 * Math.Log(0.1, 2)));
                z.SetGenerator(GeneratorType.DecayVolEnv, 0);
                z.SetGenerator(GeneratorType.SustainVolEnv, 240);
                z.SetGenerator(GeneratorType.ReleaseVolEnv, 0); // 1 s for 96 dB
            });
            var s = Create(sf);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l, _) = TestUtil.Render(s, 1.0, 480, pos => { if (pos == 48000 * 8 / 10) s.ProcessMidiMessage(MidiMessage.NoteOff(0, 69)); });
            var w = 480; // 10 ms windows
            var env = Envelope(l, w);
            var peak = 0.0; foreach (var e in env) peak = Math.Max(peak, e);
            double Db(int windowIndex) => 20 * Math.Log10(Math.Max(1e-12, env[windowIndex]) / peak);

            // Attack is linear in amplitude: half amplitude at ~0.1 s.
            Assert.InRange(env[10] / peak, 0.42, 0.58);
            Assert.InRange(Db(25), -0.5, 0.0);           // in hold (0.2–0.3 s)
            Assert.InRange(Db(42), -15.5, -9.5);         // 0.12 s into decay: ~ -11.5 dB
            Assert.InRange(Db(70), -25, -23);            // sustain at -24 dB
            // Release: 96 dB per second from -24 dB, so 0.1 s later about -33.6 dB.
            Assert.InRange(Db(90), -37, -31);
        }

        [Fact]
        public void SustainedLoop_HasNoDiscontinuities()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l, _) = TestUtil.Render(s, 2.0);
            var peak = TestUtil.Peak(l);
            var maxStep = 0f;
            for (var i = 4800; i < l.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(l[i] - l[i - 1]));
            // A 440 Hz sine of amplitude A changes by at most 2π·440/48000·A ≈ 0.058·A per sample.
            Assert.True(maxStep < 0.065f * peak, $"max step {maxStep} vs peak {peak}");
        }

        [Fact]
        public void VoiceStealing_RespectsPolyphony()
        {
            var s = Create(null, 4);
            for (var n = 0; n < 8; n++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60 + n, 100));
            TestUtil.Render(s, 0.05);
            Assert.InRange(s.ActiveVoiceCount, 1, 4);
            // The newest note is among the sounding ones.
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 67));
            TestUtil.Render(s, 0.3);
            Assert.InRange(s.ActiveVoiceCount, 1, 3);
        }

        [Fact]
        public void AllSoundOff_And_Reset_SilenceEverything()
        {
            var s = Create();
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOn(1, 60, 100));
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.AllSoundOff, 0));
            Assert.Equal(1, s.ActiveVoiceCount);
            s.Reset();
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void CustomModulators_WithAmountSource_AreApplied()
        {
            // attenuation += 400 cB × (CC16 / 128) × (CC17 / 128): both at 127 → ≈ 39.4 dB quieter.
            var sf = TestBanks.CreateSineBank(z => z.Modulators.Add(
                new Modulator(ModulatorSource.Midi(16), GeneratorType.InitialAttenuation, 400, ModulatorSource.Midi(17))));
            double Level(int cc16, int cc17)
            {
                var s = Create(sf);
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, 16, cc16));
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, 17, cc17));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
                var (l, _) = TestUtil.Render(s, 0.3);
                return TestUtil.Rms(l, 4800, 4800);
            }
            var full = Level(0, 127);
            Assert.InRange(20 * Math.Log10(Level(127, 0) / full), -0.2, 0.2);    // amount source at 0 → no effect
            Assert.InRange(20 * Math.Log10(Level(127, 127) / full), -40.5, -38); // 400·(127/128)² cB
            Assert.InRange(20 * Math.Log10(Level(64, 127) / full), -21, -19);    // 400·0.5·0.99 cB
        }

        [Fact]
        public void SwitchAndConcaveCurves_AndBipolarSources_Work()
        {
            // Switch: CC18 ≥ 64 adds 12 semitones (via fine tune 1200 cents).
            var sf = TestBanks.CreateSineBank(z => z.Modulators.Add(
                new Modulator(ModulatorSource.Midi(18, ModulatorCurve.Switch), GeneratorType.FineTune, 1200)));
            double Pitch(int cc18)
            {
                var s = Create(sf);
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, 18, cc18));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100));
                var (l, _) = TestUtil.Render(s, 0.4);
                return TestUtil.EstimatePitch(l, Rate, 9600, 4800);
            }
            Assert.InRange(Pitch(63), 218, 222);
            Assert.InRange(Pitch(64), 436, 444);

            // Pitch changes while a note sounds are applied at control rate.
            var s2 = Create(sf);
            s2.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 100));
            TestUtil.Render(s2, 0.2);
            s2.ProcessMidiMessage(MidiMessage.ControlChange(0, 18, 127));
            var (l2, _) = TestUtil.Render(s2, 0.4);
            Assert.InRange(TestUtil.EstimatePitch(l2, Rate, 9600, 4800), 436, 444);
        }

        [Fact]
        public void ReverbTail_RingsAfterVoicesEnd_ThenGoesIdle()
        {
            var s = new SoundFontSynthesizer(TestBanks.CreateSineBank()) { ReverbLevel = 1f, ChorusLevel = 0f, ReverbRoomSize = 0.5f };
            s.Initialize(Rate);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.ReverbSend, 127));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 120));
            TestUtil.Render(s, 0.3);
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 69));
            TestUtil.Render(s, 0.2);
            Assert.Equal(0, s.ActiveVoiceCount);
            var (tail, _) = TestUtil.Render(s, 0.5);
            Assert.True(TestUtil.Rms(tail, 0, 4800) > 1e-4, "reverb tail should continue after the voice ends");
            var (later, _) = TestUtil.Render(s, 6.0);
            Assert.True(TestUtil.Rms(later, later.Length - 4800, 4800) < 1e-6, "reverb should have decayed and gone idle");
            Assert.True(TestUtil.AllFinite(tail) && TestUtil.AllFinite(later));
        }

        [Fact]
        public void Render_DoesNotAllocate()
        {
            var s = Create();
            s.ReverbLevel = 0.5f;
            s.ChorusLevel = 0.5f;
            var l = new float[512];
            var r = new float[512];
            for (var i = 0; i < 4; i++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60 + i, 100));
            s.Render(l, r);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var block = 0; block < 200; block++)
            {
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 40 + block % 40, 100));
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.ModulationWheel, block % 128));
                s.ProcessMidiMessage(MidiMessage.PitchBend(0, block * 80));
                s.Render(l, r);
                s.ProcessMidiMessage(MidiMessage.NoteOff(0, 40 + block % 40));
            }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
