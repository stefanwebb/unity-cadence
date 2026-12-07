using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.Chip;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.Chip
{
    public class ChipSynthesizerTests
    {
        private readonly ITestOutputHelper _out;
        public ChipSynthesizerTests(ITestOutputHelper output) { _out = output; }

        // ---- Macros ----------------------------------------------------------------------------

        [Fact]
        public void Macro_LoopAndReleaseSemantics()
        {
            // Plain loop.
            Assert.Equal(new[] { 0, 4, 7, 0, 4, 7, 0 }, ChipMacro.Looped(0, 4, 7).Simulate(7));
            // No loop: hold the last value.
            Assert.Equal(new[] { 3, 2, 1, 1, 1 }, ChipMacro.Once(3, 2, 1).Simulate(5));
            // Speed 2: each step lasts two ticks.
            Assert.Equal(new[] { 1, 1, 2, 2, 3, 3, 3 }, new ChipMacro(new[] { 1, 2, 3 }, -1, -1, 2).Simulate(7));
            // Release point without loop: hold on it, continue on release.
            var env = new ChipMacro(new[] { 15, 12, 10, 6, 3, 0 }, -1, 2);
            Assert.Equal(new[] { 15, 12, 10, 10, 10, 6, 3, 0, 0 }, env.Simulate(9, 5));
            // Loop before release point: sustain loop [1..2] while held.
            var trem = new ChipMacro(new[] { 15, 10, 12, 5, 0 }, 1, 2);
            Assert.Equal(new[] { 15, 10, 12, 10, 12, 10, 5, 0, 0 }, trem.Simulate(9, 6));
            // Loop after release point: hold the release step while held, loop the tail afterwards.
            var tail = new ChipMacro(new[] { 9, 8, 4, 2 }, 2, 1);
            Assert.Equal(new[] { 9, 8, 8, 4, 2, 4, 2, 4 }, tail.Simulate(8, 3));
        }

        private static double[] TickPitches(ChipSynthesizer s, float[] l, int ticks)
        {
            var spt = s.SampleRate / 60.0;
            var p = new double[ticks];
            for (var t = 0; t < ticks; t++) p[t] = TestUtil.EstimatePitch(l, s.SampleRate, (int)(t * spt) + 60, 400, 200, 2000);
            return p;
        }

        [Fact]
        public void Arpeggio_PlaysStepsInOrder_OneStepPerTick()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            inst.ArpeggioMacro = ChipMacro.Looped(0, 4, 7);
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Clean);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l, r) = TestUtil.Render(s, 0.3);
            var pitches = TickPitches(s, l, 9);
            double[] expected = { 440, 554.37, 659.26 };
            for (var t = 0; t < pitches.Length; t++)
            {
                _out.WriteLine($"tick {t}: {pitches[t]:F1} Hz");
                Assert.InRange(pitches[t], expected[t % 3] * 0.985, expected[t % 3] * 1.015);
            }
            TestUtil.SaveWav("chip-arpeggio", l, r, s.SampleRate);
        }

        [Fact]
        public void Arpeggio_RespectsSpeedAndTickRate()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            inst.ArpeggioMacro = new ChipMacro(new[] { 0, 12 }, 0, -1, 2);
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Clean);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 127)); // 220 / 440
            var (l, _) = TestUtil.Render(s, 0.3);
            var pitches = TickPitches(s, l, 8);
            for (var t = 0; t < pitches.Length; t++)
            {
                var expected = (t / 2) % 2 == 0 ? 220.0 : 440.0;
                Assert.InRange(pitches[t], expected * 0.985, expected * 1.015);
            }

            // At a 50 Hz (PAL) tick rate a step lasts 960 samples instead of 800.
            var pal = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Clean);
            pal.MacroTickRate = 50f;
            pal.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 127));
            var (lp, _) = TestUtil.Render(pal, 0.2);
            Assert.InRange(TestUtil.EstimatePitch(lp, 48000, 1700, 400, 150, 2000), 216, 224); // still step 0 at 50 Hz
            Assert.InRange(TestUtil.EstimatePitch(lp, 48000, 2000, 500, 150, 2000), 434, 446);
        }

        [Fact]
        public void PitchMacro_Relative_Slides()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            inst.PitchMacro = ChipMacro.Looped(100); // +1 semitone per tick
            inst.PitchMacroRelative = true;
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Clean);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 127));
            var (l, _) = TestUtil.Render(s, 0.3);
            var p = TickPitches(s, l, 12);
            Assert.InRange(p[0], 228, 238);          // first tick already +100 cents
            Assert.InRange(p[11] / p[0], 1.86, 1.92); // 11 ticks later: 11 semitones up
        }

        [Fact]
        public void VolumeEnvelope_HoldsAtReleasePoint_ThenPlaysReleaseAndEnds()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            inst.VolumeMacro = new ChipMacro(new[] { 15, 10, 5, 2, 0 }, -1, 1);
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Authentic);
            var spt = 800;
            var events = new List<ChipTestUtil.Event>
            {
                new ChipTestUtil.Event(0, MidiMessage.NoteOn(0, 69, 127)),
                new ChipTestUtil.Event(10 * spt / 48000.0, MidiMessage.NoteOff(0, 69)),
            };
            var (l, _) = ChipTestUtil.RenderEvents(s, events, 0.5);
            double TickRms(int t) => AcRms(l, t * spt + 100, spt - 200);
            var r0 = TickRms(0);
            var held = TickRms(5);
            _out.WriteLine($"rms tick0 {r0:F4} held {held:F4} rel1 {TickRms(10):F4} rel2 {TickRms(11):F4} after {TickRms(14):F4}");
            Assert.InRange(held / r0, 10 / 15.0 * 0.9, 10 / 15.0 * 1.1);   // held at 10
            Assert.InRange(TickRms(9) / held, 0.95, 1.05);                  // still held right before release
            Assert.InRange(TickRms(10) / r0, 5 / 15.0 * 0.85, 5 / 15.0 * 1.15); // release section: 5
            Assert.InRange(TickRms(11) / r0, 2 / 15.0 * 0.8, 2 / 15.0 * 1.25);  // then 2
            Assert.True(TickRms(14) < r0 * 0.02);
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        private static double AcRms(float[] x, int start, int count)
        {
            double mean = 0;
            for (var i = start; i < start + count; i++) mean += x[i];
            mean /= count;
            double s = 0;
            for (var i = start; i < start + count; i++) s += (x[i] - mean) * (x[i] - mean);
            return Math.Sqrt(s / count);
        }

        [Fact]
        public void VolumeEnvelope_WithoutReleasePoint_FadesOverReleaseTicks()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            inst.ReleaseTicks = 5;
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Clean);
            var events = new List<ChipTestUtil.Event>
            {
                new ChipTestUtil.Event(0, MidiMessage.NoteOn(0, 69, 127)),
                new ChipTestUtil.Event(6 * 800 / 48000.0, MidiMessage.NoteOff(0, 69)),
            };
            var (l, _) = ChipTestUtil.RenderEvents(s, events, 0.4);
            double TickRms(int t) => TestUtil.Rms(l, t * 800 + 150, 500);
            var held = TickRms(4);
            Assert.True(TickRms(7) < held * 0.95 && TickRms(7) > held * 0.3);
            Assert.True(TickRms(9) < TickRms(7));
            Assert.True(TickRms(14) < held * 0.01);
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void Authentic_VolumeIs4BitQuantised()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Authentic);
            // velocity 100 → 15·100/127 = 11.8 → level 12
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 100));
            var (l, _) = TestUtil.Render(s, 0.2);
            var s2 = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Authentic);
            s2.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l2, _) = TestUtil.Render(s2, 0.2);
            var ratio = TestUtil.Rms(l, 2000, 4000) / TestUtil.Rms(l2, 2000, 4000);
            Assert.InRange(ratio, 12 / 15.0 - 0.01, 12 / 15.0 + 0.01);
        }

        [Fact]
        public void DutyMacro_ChangesDutyPerTick()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Pulse);
            inst.DutyMacro = ChipMacro.Once(0, 2);
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Authentic);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 57, 127));
            var (l, _) = TestUtil.Render(s, 0.2);
            double HighFraction(int start, int len)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (var i = start; i < start + len; i++) { min = Math.Min(min, l[i]); max = Math.Max(max, l[i]); }
                var c = 0;
                for (var i = start; i < start + len; i++) if (l[i] > (min + max) / 2) c++;
                return (double)c / len;
            }
            Assert.InRange(HighFraction(0, 654), 0.10, 0.15);     // tick 0: 12.5% (3 periods of 218 samples)
            Assert.InRange(HighFraction(2400, 4360), 0.47, 0.53); // later: 50%
        }

        // ---- Voices ----------------------------------------------------------------------------

        [Fact]
        public void VoiceLimits_AuthenticEnforcesPerTypeLimits_CleanIsUnlimited()
        {
            var set = new ChipInstrumentSet();
            set.Instruments.Add(ChipTestUtil.Plain(ChipWaveform.Pulse));
            set.Instruments.Add(ChipTestUtil.Plain(ChipWaveform.Triangle));
            set.Instruments.Add(ChipTestUtil.Plain(ChipWaveform.Noise));
            set.Instruments.Add(ChipTestUtil.Plain(ChipWaveform.Wavetable));
            var s = new ChipSynthesizer(set) { OutputMode = ChipOutputMode.Authentic, LimitVoices = true, UseGmProgramMap = false };
            s.Initialize(48000);
            for (var ch = 0; ch < 4; ch++) s.ProcessMidiMessage(MidiMessage.ProgramChange(ch, ch));
            for (var ch = 0; ch < 4; ch++)
                for (var n = 0; n < 4; n++) s.ProcessMidiMessage(MidiMessage.NoteOn(ch, 60 + n * 4, 100));
            TestUtil.Render(s, 0.1);
            Assert.Equal(2, s.ActiveVoicesOfType(ChipWaveform.Pulse));
            Assert.Equal(1, s.ActiveVoicesOfType(ChipWaveform.Triangle));
            Assert.Equal(1, s.ActiveVoicesOfType(ChipWaveform.Noise));
            Assert.Equal(1, s.ActiveVoicesOfType(ChipWaveform.Wavetable));
            Assert.Equal(5, s.ActiveVoiceCount);

            // The newest notes win (oldest are stolen): releasing the last pulse note leaves one sounding.
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, 72));
            TestUtil.Render(s, 0.3);
            Assert.Equal(1, s.ActiveVoicesOfType(ChipWaveform.Pulse));

            var clean = new ChipSynthesizer(set) { OutputMode = ChipOutputMode.Clean, LimitVoices = true, UseGmProgramMap = false };
            clean.Initialize(48000);
            for (var n = 0; n < 12; n++) clean.ProcessMidiMessage(MidiMessage.NoteOn(0, 48 + n, 100));
            TestUtil.Render(clean, 0.1);
            Assert.Equal(12, clean.ActiveVoicesOfType(ChipWaveform.Pulse));
        }

        [Fact]
        public void VoicePool_StealsOldestWhenFull()
        {
            var set = new ChipInstrumentSet();
            set.Instruments.Add(ChipTestUtil.Plain(ChipWaveform.Pulse));
            var s = new ChipSynthesizer(set, 4) { OutputMode = ChipOutputMode.Clean };
            s.Initialize(48000);
            for (var n = 0; n < 10; n++) s.ProcessMidiMessage(MidiMessage.NoteOn(0, 50 + n, 100));
            var (l, _) = TestUtil.Render(s, 0.1);
            Assert.Equal(4, s.ActiveVoiceCount);
            Assert.True(TestUtil.AllFinite(l));
        }

        // ---- Built-in bank ---------------------------------------------------------------------

        [Fact]
        public void BuiltInBank_HasExpectedShape()
        {
            var set = ChipBuiltInBank.Create();
            Assert.Equal(33, set.Instruments.Count);
            Assert.Equal(128, set.ProgramMap.Length);
            foreach (var idx in set.ProgramMap) Assert.InRange(idx, 0, set.Instruments.Count - 1);
            for (var key = 35; key <= 81; key++) Assert.NotNull(set.DrumKit.Find(key));
            foreach (var k in set.DrumKit.Keys)
            {
                Assert.InRange(k.Sound, 0, set.DrumKit.Sounds.Count - 1);
                Assert.True(k.Layer < set.DrumKit.Sounds.Count);
            }
            Assert.Equal("Square Lead", set.Instruments[ChipBuiltInBank.Index.SquareLead].Name);
            Assert.Equal("Metal Hiss", set.Instruments[ChipBuiltInBank.Index.MetalHiss].Name);
            // Clones are deep.
            var clone = set.Clone();
            clone.Instruments[0].VolumeMacro.Steps[0] = 1;
            Assert.Equal(15, set.Instruments[0].VolumeMacro.Steps[0]);
        }

        [Theory]
        [InlineData(ChipOutputMode.Authentic)]
        [InlineData(ChipOutputMode.Clean)]
        public void EveryInstrument_RendersFiniteAudibleAudio_PeakBelowOne(ChipOutputMode mode)
        {
            var set = ChipBuiltInBank.Create();
            for (var i = 0; i < set.Instruments.Count; i++)
            {
                var s = new ChipSynthesizer(ChipBuiltInBank.Create()) { OutputMode = mode, LimitVoices = false };
                s.Initialize(48000);
                s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.BankSelectMsb, 1));
                s.ProcessMidiMessage(MidiMessage.ProgramChange(0, i));
                var low = set.Instruments[i].Name.Contains("Bass") ? 36 : 60;
                var events = new List<ChipTestUtil.Event>();
                foreach (var n in new[] { low, low + 4, low + 7 })
                {
                    events.Add(new ChipTestUtil.Event(0.0, MidiMessage.NoteOn(0, n, 127)));
                    events.Add(new ChipTestUtil.Event(0.8, MidiMessage.NoteOff(0, n)));
                }
                var (l, r) = ChipTestUtil.RenderEvents(s, events, 1.5);
                var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
                var rms = TestUtil.Rms(l, 0, 48000 / 2);
                _out.WriteLine($"{i,2} {set.Instruments[i].Name,-14} peak {peak:F3} rms {rms:F3}");
                Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r), set.Instruments[i].Name);
                Assert.True(peak < 1f, $"{set.Instruments[i].Name} peak {peak}");
                Assert.True(rms > 0.01, $"{set.Instruments[i].Name} rms {rms}");
                // Every note ends eventually.
                TestUtil.Render(s, 3.0);
                Assert.Equal(0, s.ActiveVoiceCount);
            }
        }

        [Theory]
        [InlineData(ChipOutputMode.Authentic)]
        [InlineData(ChipOutputMode.Clean)]
        public void DrumKit_EveryGmKeyIsAudible_AndEnds(ChipOutputMode mode)
        {
            var s = new ChipSynthesizer { OutputMode = mode, LimitVoices = true };
            s.Initialize(48000);
            for (var key = 35; key <= 81; key++)
            {
                s.ProcessMidiMessage(MidiMessage.NoteOn(9, key, 120));
                var (l, r) = TestUtil.Render(s, 0.25);
                var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
                var rms = Math.Max(TestUtil.Rms(l, 0, 4800), TestUtil.Rms(r, 0, 4800));
                Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r));
                Assert.True(peak < 1f, $"key {key} peak {peak}");
                Assert.True(rms > 0.01, $"key {key} rms {rms}");
                s.ProcessMidiMessage(MidiMessage.NoteOff(9, key));
                TestUtil.Render(s, 4.0);
                Assert.Equal(0, s.ActiveVoiceCount);
            }
        }

        [Fact]
        public void DrumKit_ClosedHatChokesOpenHat()
        {
            var s = new ChipSynthesizer { OutputMode = ChipOutputMode.Clean };
            s.Initialize(48000);
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 46, 120));
            TestUtil.Render(s, 0.05);
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 42, 120));
            TestUtil.Render(s, 0.05);
            Assert.Equal(1, s.ActiveVoiceCount);
        }

        [Fact]
        public void GmFallback_EveryProgramPlaysAtTheRightPitch()
        {
            for (var p = 0; p < 128; p++)
            {
                var s = new ChipSynthesizer { OutputMode = ChipOutputMode.Clean };
                s.Initialize(48000);
                s.ProcessMidiMessage(MidiMessage.ProgramChange(0, p));
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 110));
                var (l, _) = TestUtil.Render(s, 0.5);
                Assert.True(TestUtil.AllFinite(l));
                Assert.True(TestUtil.Peak(l) < 1f);
                Assert.True(TestUtil.Rms(l, 0, 9600) > 0.005, $"program {p} silent");
            }
            // A pitched, non-arpeggiated program sounds at the played pitch: GM 80 (Square Lead) on A4.
            var lead = new ChipSynthesizer { OutputMode = ChipOutputMode.Clean };
            lead.Initialize(48000);
            lead.ProcessMidiMessage(MidiMessage.ProgramChange(0, 80));
            lead.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 110));
            var (ll, _) = TestUtil.Render(lead, 0.3);
            Assert.InRange(TestUtil.EstimatePitch(ll, 48000, 2400, 4800), 436, 444);
        }

        [Fact]
        public void PitchBend_AndModWheelVibrato()
        {
            var s = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse), ChipOutputMode.Clean);
            s.ProcessMidiMessage(MidiMessage.PitchBend(0, 16383)); // +2 semitones
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l, _) = TestUtil.Render(s, 0.3);
            Assert.InRange(TestUtil.EstimatePitch(l, 48000, 2400, 4800), 489, 499);

            var v = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse), ChipOutputMode.Clean);
            v.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.ModulationWheel, 127));
            v.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (lv, _) = TestUtil.Render(v, 1.0);
            double min = 1e9, max = 0;
            for (var t = 3; t < 50; t++)
            {
                var p = TestUtil.EstimatePitch(lv, 48000, t * 800, 600, 200, 2000);
                min = Math.Min(min, p); max = Math.Max(max, p);
            }
            Assert.True(max / min > 1.03, $"vibrato range {min}-{max}"); // ±50 cents ≈ 6% peak to peak
        }

        [Fact]
        public void PanAndVolumeControllers()
        {
            var s = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse), ChipOutputMode.Clean);
            s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Pan, 0));
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (l, r) = TestUtil.Render(s, 0.2);
            Assert.True(TestUtil.Rms(r, 2000, 4000) < TestUtil.Rms(l, 2000, 4000) * 0.01);

            var a = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse), ChipOutputMode.Clean);
            a.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Volume, 127));
            a.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (la, _) = TestUtil.Render(a, 0.2);
            var b = ChipTestUtil.SingleInstrument(ChipTestUtil.Plain(ChipWaveform.Pulse), ChipOutputMode.Clean);
            b.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Volume, 64));
            b.ProcessMidiMessage(MidiMessage.NoteOn(0, 69, 127));
            var (lb, _) = TestUtil.Render(b, 0.2);
            Assert.InRange(TestUtil.Rms(lb, 2000, 4000) / TestUtil.Rms(la, 2000, 4000), 0.2, 0.3); // (64/127)^2
        }

        [Fact]
        public void Render_DoesNotAllocate()
        {
            foreach (var mode in new[] { ChipOutputMode.Authentic, ChipOutputMode.Clean })
            {
                var s = new ChipSynthesizer { OutputMode = mode, LimitVoices = mode == ChipOutputMode.Authentic };
                s.Initialize(48000);
                var l = new float[512];
                var r = new float[512];
                s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
                s.Render(l, r);
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 200; i++)
                {
                    if (i % 10 == 0)
                    {
                        s.ProcessMidiMessage(MidiMessage.ProgramChange(0, i % 128));
                        s.ProcessMidiMessage(MidiMessage.NoteOn(0, 48 + i % 24, 100));
                        s.ProcessMidiMessage(MidiMessage.NoteOn(9, 35 + i % 47, 100));
                        s.ProcessMidiMessage(MidiMessage.PitchBend(0, 4000 + i * 10));
                    }
                    if (i % 10 == 5) s.ProcessMidiMessage(MidiMessage.NoteOff(0, 48 + (i - 5) % 24));
                    s.Render(l, r);
                }
                Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            }
        }

        [Fact]
        public void Clean_NoteBoundaries_AreClickFree()
        {
            var inst = ChipTestUtil.Plain(ChipWaveform.Triangle);
            inst.ReleaseTicks = 0; // hard cut: the clean mode must still ramp out
            var s = ChipTestUtil.SingleInstrument(inst, ChipOutputMode.Clean);
            var events = new List<ChipTestUtil.Event>
            {
                new ChipTestUtil.Event(0.05, MidiMessage.NoteOn(0, 45, 127)),
                new ChipTestUtil.Event(0.30, MidiMessage.NoteOff(0, 45)),
            };
            var (l, _) = ChipTestUtil.RenderEvents(s, events, 0.5);
            float steadyMax = 0f, overallMax = 0f, peak = 0f;
            for (var i = 1; i < l.Length; i++)
            {
                var d = Math.Abs(l[i] - l[i - 1]);
                overallMax = Math.Max(overallMax, d);
                if (i > 0.1 * 48000 && i < 0.28 * 48000) steadyMax = Math.Max(steadyMax, d);
                peak = Math.Max(peak, Math.Abs(l[i]));
            }
            Assert.True(peak > 0.05f);
            Assert.True(overallMax < steadyMax * 4f, $"click: max step {overallMax} vs steady {steadyMax}");
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void Reset_SilencesEverything()
        {
            var s = new ChipSynthesizer();
            s.Initialize(48000);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, 60, 100));
            s.ProcessMidiMessage(MidiMessage.NoteOn(9, 36, 100));
            TestUtil.Render(s, 0.05);
            Assert.True(s.ActiveVoiceCount > 0);
            s.Reset();
            Assert.Equal(0, s.ActiveVoiceCount);
        }
    }
}
