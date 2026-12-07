using System;
using System.IO;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.DX7
{
    public class DX7BuiltInBankTests
    {
        private readonly ITestOutputHelper _out;
        private const int Rate = DX7TestHelpers.Rate;

        public DX7BuiltInBankTests(ITestOutputHelper output) { _out = output; }

        private static string PackageRoot =>
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../Packages/com.stefanwebb.cadence"));

        [Fact]
        public void BuiltInBanks_AreValidBulkDumpsMatchingTheSyxFiles()
        {
            for (var b = 0; b < DX7BuiltInBanks.Count; b++)
            {
                var bytes = DX7BuiltInBanks.GetSysEx(b);
                Assert.Equal(4104, bytes.Length);
                var bank = DX7Bank.FromSysEx(bytes);
                Assert.NotNull(bank);
                Assert.True(bank.ChecksumValid);
                var file = Path.Combine(PackageRoot, "SoundBanks/DX7", DX7BuiltInBanks.Names[b] + ".syx");
                Assert.True(File.Exists(file), file);
                Assert.Equal(bytes, File.ReadAllBytes(file));
                // Names are unique and non-empty
                var names = new System.Collections.Generic.HashSet<string>();
                foreach (var v in bank.Voices) { Assert.False(string.IsNullOrWhiteSpace(v.Name)); Assert.True(names.Add(v.Name), v.Name); }
            }
        }

        [Fact]
        public void BuiltInBanks_MatchTheDesignSource()
        {
            var defs = new[] { CadenceBankDesign.Bank1(), CadenceBankDesign.Bank2() };
            for (var b = 0; b < 2; b++)
            {
                var bank = DX7BuiltInBanks.Create(b);
                for (var i = 0; i < 32; i++)
                {
                    var design = defs[b][i].P;
                    var built = bank.Voices[i];
                    Assert.Equal(design.Name, built.Name);
                    Assert.Equal(design.Algorithm, built.Algorithm);
                    // Only carrier output levels may differ (levelling).
                    for (var o = 0; o < 6; o++)
                    {
                        Assert.Equal(design.Operators[o].FrequencyCoarse, built.Operators[o].FrequencyCoarse);
                        Assert.Equal(design.Operators[o].Rates, built.Operators[o].Rates);
                        if (!DX7Algorithms.IsCarrier(design.Algorithm, o))
                            Assert.Equal(design.Operators[o].OutputLevel, built.Operators[o].OutputLevel);
                    }
                }
            }
        }

        [Fact]
        public void EveryBuiltInPatch_RendersFiniteNonSilentAudioWithoutClipping()
        {
            for (var b = 0; b < DX7BuiltInBanks.Count; b++)
            {
                var bank = DX7BuiltInBanks.Create(b);
                for (var v = 0; v < 32; v++)
                {
                    foreach (var note in new[] { 36, 60, 84 })
                    {
                        var s = DX7TestHelpers.CreateSynth(bank.Voices[v]);
                        var x = DX7TestHelpers.PlayNote(s, note, 127, 0.6, 0.6);
                        var name = $"{DX7BuiltInBanks.Names[b]} #{v + 1} {bank.Voices[v].Name} note {note}";
                        Assert.True(TestUtil.AllFinite(x), name + " NaN/Inf");
                        var peak = TestUtil.Peak(x);
                        Assert.True(peak < 1f, $"{name} peak {peak}");
                        var rms = TestUtil.Rms(x, 0, Rate / 2);
                        Assert.True(rms > 1e-3, $"{name} is silent (rms {rms})");
                    }
                }
            }
        }

        [Fact]
        public void GmMap_PointsAtTheIntendedPatches()
        {
            string Name(int program)
            {
                DX7GmMap.GetMelodic(program, out var bank, out var voice);
                return DX7BuiltInBanks.Create(bank).Voices[voice].Name;
            }
            Assert.Equal("FM PIANO", Name(0));
            Assert.Equal("TINE EP", Name(4));
            Assert.Equal("PIPE ORGAN", Name(19));
            Assert.Equal("NYLON GTR", Name(24));
            Assert.Equal("ELEC BASS", Name(33));
            Assert.Equal("STRINGS", Name(48));
            Assert.Equal("SOLO BRASS", Name(56));
            Assert.Equal("SAX", Name(65));
            Assert.Equal("FLUTE", Name(73));
            Assert.Equal("SQUARE LD", Name(80));
            Assert.Equal("SITAR", Name(104));
            Assert.Equal("EXPLOSION", Name(127));

            string Drum(int key)
            {
                Assert.True(DX7GmMap.TryGetDrum(key, out var bank, out var voice, out _));
                return DX7BuiltInBanks.Create(bank).Voices[voice].Name;
            }
            Assert.Equal("KICK", Drum(36));
            Assert.Equal("SNARE", Drum(38));
            Assert.Equal("CLOSED HAT", Drum(42));
            Assert.Equal("OPEN HAT", Drum(46));
            Assert.Equal("CRASH", Drum(49));
            Assert.Equal("RIDE", Drum(51));
            Assert.Equal("TOM", Drum(45));
            Assert.Equal("COWBELL", Drum(56));
            Assert.False(DX7GmMap.TryGetDrum(20, out _, out _, out _));
        }

        [Fact]
        public void GmDrums_PlayOnChannel10AndEndByThemselves()
        {
            var s = new DX7Synthesizer { GeneralMidiMapping = true };
            s.Initialize(Rate);
            var (x, _) = TestUtil.Render(s, 4.0, 512, pos =>
            {
                var beat = pos / 512;
                if (beat % 12 == 0)
                {
                    var key = new[] { 36, 42, 38, 42, 36, 46, 38, 49, 45, 47, 50, 51 }[(beat / 12) % 12];
                    s.ProcessMidiMessage(MidiMessage.NoteOn(9, key, 110));
                    s.ProcessMidiMessage(MidiMessage.NoteOff(9, key)); // drums ignore note off
                }
            });
            Assert.True(TestUtil.AllFinite(x));
            Assert.True(TestUtil.Peak(x) < 1f);
            Assert.True(TestUtil.Rms(x) > 0.005);
            TestUtil.SaveWav("dx7-gm-drums", x, x, Rate);
            TestUtil.Render(s, 8.0);
            Assert.Equal(0, s.ActiveVoiceCount);
        }

        [Fact]
        public void GmEnsembleDemo_MixesWithoutClipping()
        {
            // A small GM arrangement: piano, bass, strings, brass stabs, lead and drums (8 bars at 120 bpm).
            var s = new DX7Synthesizer { GeneralMidiMapping = true };
            s.Initialize(Rate);
            void Pc(int ch, int prog) => s.ProcessMidiMessage(MidiMessage.ProgramChange(ch, prog));
            Pc(0, 4); Pc(1, 33); Pc(2, 48); Pc(3, 61); Pc(4, 80);
            int[][] chords = { new[] { 60, 64, 67 }, new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 55, 59, 62 } };
            int[] bass = { 36, 33, 29, 31 };
            int[] melody = { 72, 74, 76, 79, 77, 76, 74, 72 };
            var beat = Rate / 2;
            var events = new System.Collections.Generic.SortedDictionary<int, System.Collections.Generic.List<MidiMessage>>();
            void At(int frame, MidiMessage m)
            {
                if (!events.TryGetValue(frame, out var l)) events[frame] = l = new System.Collections.Generic.List<MidiMessage>();
                l.Add(m);
            }
            for (var bar = 0; bar < 8; bar++)
            {
                var c = chords[bar % 4];
                var t0 = bar * 4 * beat;
                foreach (var n in c) { At(t0, MidiMessage.NoteOn(0, n, 90)); At(t0 + 4 * beat - 100, MidiMessage.NoteOff(0, n)); }
                foreach (var n in c) { At(t0, MidiMessage.NoteOn(2, n - 12, 70)); At(t0 + 4 * beat - 100, MidiMessage.NoteOff(2, n - 12)); }
                for (var q = 0; q < 4; q++)
                {
                    At(t0 + q * beat, MidiMessage.NoteOn(1, bass[bar % 4], 100));
                    At(t0 + q * beat + beat / 2, MidiMessage.NoteOff(1, bass[bar % 4]));
                    At(t0 + q * beat, MidiMessage.NoteOn(9, q % 2 == 0 ? 36 : 38, 110));
                    At(t0 + q * beat + beat / 2, MidiMessage.NoteOn(9, 42, 80));
                }
                if (bar % 2 == 1) foreach (var n in c) { At(t0 + 3 * beat, MidiMessage.NoteOn(3, n, 100)); At(t0 + 3 * beat + beat / 2, MidiMessage.NoteOff(3, n)); }
                if (bar >= 4)
                {
                    var m = melody[(bar - 4) * 2 % 8];
                    At(t0, MidiMessage.NoteOn(4, m, 100)); At(t0 + 2 * beat, MidiMessage.NoteOff(4, m));
                    var m2 = melody[((bar - 4) * 2 + 1) % 8];
                    At(t0 + 2 * beat, MidiMessage.NoteOn(4, m2, 100)); At(t0 + 4 * beat - 50, MidiMessage.NoteOff(4, m2));
                }
            }
            var total = 8 * 4 * beat + 2 * Rate;
            var l = new float[total];
            var r = new float[total];
            var pos = 0;
            foreach (var kv in events)
            {
                if (kv.Key > pos) { s.Render(l.AsSpan(pos, kv.Key - pos), r.AsSpan(pos, kv.Key - pos)); pos = kv.Key; }
                foreach (var m in kv.Value) s.ProcessMidiMessage(m);
            }
            s.Render(l.AsSpan(pos), r.AsSpan(pos));
            Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r));
            var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
            var rms = TestUtil.Rms(l);
            _out.WriteLine($"GM ensemble: peak {peak:F3}, rms {rms:F3}");
            Assert.True(peak < 1f, $"peak {peak}");
            Assert.True(rms > 0.02);
            TestUtil.SaveWav("dx7-gm-ensemble", l, r, Rate);
        }

        [Fact]
        public void RenderDemoOfAllPatches()
        {
            // A short phrase per patch: a chord for sustained sounds, a little melody for the rest.
            for (var b = 0; b < DX7BuiltInBanks.Count; b++)
            {
                var bank = DX7BuiltInBanks.Create(b);
                var s = new DX7Synthesizer();
                s.Initialize(Rate);
                s.SetBanks(new[] { bank });
                var l = new System.Collections.Generic.List<float>();
                var r = new System.Collections.Generic.List<float>();
                for (var v = 0; v < 32; v++)
                {
                    s.ProcessMidiMessage(MidiMessage.ProgramChange(0, v));
                    var perc = CadenceBankDesign.Percussive.Contains(bank.Voices[v].Name);
                    int[] notes = perc ? new[] { 48, 55, 60, 67 } : new[] { 48, 52, 55, 60, 64, 67, 72 };
                    var step = perc ? 0.35 : 0.18;
                    var (ol, or) = TestUtil.Render(s, notes.Length * step + 1.6, 480, pos =>
                    {
                        var t = pos / (double)Rate;
                        var idx = (int)(t / step);
                        if (Math.Abs(t - idx * step) < 0.5 * 480.0 / Rate && idx < notes.Length)
                            s.ProcessMidiMessage(MidiMessage.NoteOn(0, notes[idx], 100));
                        if (Math.Abs(t - (notes.Length * step + 0.6)) < 0.5 * 480.0 / Rate)
                            foreach (var n in notes) s.ProcessMidiMessage(MidiMessage.NoteOff(0, n));
                    });
                    l.AddRange(ol);
                    r.AddRange(or);
                    s.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.AllSoundOff, 0));
                }
                var la = l.ToArray();
                var ra = r.ToArray();
                Assert.True(TestUtil.AllFinite(la));
                Assert.True(TestUtil.Peak(la) < 1f, $"demo peak {TestUtil.Peak(la)}");
                var path = TestUtil.SaveWav("dx7-demo-" + DX7BuiltInBanks.Names[b].Replace(' ', '-').ToLowerInvariant(), la, ra, Rate);
                _out.WriteLine(path);
            }
        }
    }
}
