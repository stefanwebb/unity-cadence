using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.DX7
{
    /// <summary>
    /// Analyses and levels the designed banks. With the environment variable DX7_WRITE_BANKS=1 it
    /// also regenerates <c>DX7BuiltInBanks.Data.cs</c> and the .syx files in SoundBanks/DX7.
    /// </summary>
    public class DX7BankGenerator
    {
        private readonly ITestOutputHelper _out;
        private const int Rate = 48000;

        /// <summary>Target K-weighted momentary loudness (dB) for every patch at velocity 100.</summary>
        public const double TargetLoudness = -25.0;

        public DX7BankGenerator(ITestOutputHelper output) { _out = output; }

        public struct Metrics
        {
            public double Loudness, Peak, Centroid, Centroid2, Pitch, EndRms;
            public bool Finite;
        }

        private static string PackageRoot =>
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../Packages/com.stefanwebb.cadence"));

        /// <summary>Renders a patch at one note and measures it.</summary>
        public static Metrics Measure(DX7Patch patch, int note, bool percussive, out float[] audio)
        {
            var s = new DX7Synthesizer();
            s.Initialize(Rate);
            s.QueuePatch(0, patch);
            s.ProcessMidiMessage(MidiMessage.NoteOn(0, note, 100));
            var hold = percussive ? 0.25 : 1.5;
            var (a, _) = TestUtil.Render(s, hold);
            s.ProcessMidiMessage(MidiMessage.NoteOff(0, note));
            var (b, _) = TestUtil.Render(s, 2.5);
            audio = new float[a.Length + b.Length];
            Array.Copy(a, audio, a.Length);
            Array.Copy(b, 0, audio, a.Length, b.Length);

            var m = new Metrics { Finite = TestUtil.AllFinite(audio), Peak = TestUtil.Peak(audio) };
            // K-weighting (approximate BS.1770 pre-filter) then max RMS over 100 ms windows.
            var hs = new Biquad();
            hs.Set(BiquadType.HighShelf, Rate, 1681f, 0.707f, 4f);
            var hp = new Biquad();
            hp.Set(BiquadType.HighPass, Rate, 38f, 0.5f);
            var k = new float[audio.Length];
            for (var i = 0; i < k.Length; i++) k[i] = hp.Process(hs.Process(audio[i]));
            var win = percussive ? Rate / 20 : Rate / 10;
            double best = 0;
            for (var i = 0; i + win <= k.Length; i += win / 4) best = Math.Max(best, TestUtil.Rms(k, i, win));
            m.Loudness = 20 * Math.Log10(Math.Max(1e-9, best));
            m.EndRms = TestUtil.Rms(audio, audio.Length - 4800, 4800);
            // Brightness: spectral centroid relative to the key's fundamental, early (attack) and late (body).
            var f0 = MidiNote.ToFrequency(note);
            m.Centroid = DX7TestHelpers.Centroid(audio, Rate / 40) / f0;
            m.Centroid2 = DX7TestHelpers.Centroid(audio, (int)(Rate * (percussive ? 0.2 : 1.0))) / f0;
            m.Pitch = TestUtil.EstimatePitch(audio, Rate, Rate / 10, 4096, 25, 3000);
            return m;
        }

        private static double MeanLoudness(DX7Patch p, bool perc)
        {
            double sum = 0;
            foreach (var note in new[] { 48, 60, 72 }) sum += Measure(p, note, perc, out _).Loudness;
            return sum / 3;
        }

        /// <summary>Shifts every carrier's output level so the patch hits <see cref="TargetLoudness"/>.</summary>
        public static void Level(DX7Patch p, bool perc)
        {
            for (var iter = 0; iter < 4; iter++)
            {
                var delta = TargetLoudness - MeanLoudness(p, perc);
                var steps = (int)Math.Round(delta / 0.75);
                if (steps == 0) return;
                var maxCarrier = 0;
                for (var o = 0; o < 6; o++)
                    if (DX7Algorithms.IsCarrier(p.Algorithm, o)) maxCarrier = Math.Max(maxCarrier, p.Operators[o].OutputLevel);
                if (steps > 0) steps = Math.Min(steps, 99 - maxCarrier);
                if (steps == 0) return;
                for (var o = 0; o < 6; o++)
                {
                    if (!DX7Algorithms.IsCarrier(p.Algorithm, o)) continue;
                    var op = p.Operators[o];
                    if (op.OutputLevel == 0) continue;
                    op.OutputLevel = Math.Max(1, Math.Min(99, op.OutputLevel + steps));
                }
            }
        }

        public static List<DX7Patch> BuildLevelled(List<CadenceBankDesign.PD> defs)
        {
            var list = new List<DX7Patch>();
            foreach (var d in defs)
            {
                var p = d.P.Clone();
                Level(p, CadenceBankDesign.Percussive.Contains(p.Name));
                list.Add(p);
            }
            return list;
        }

        [Fact]
        public void DesignedBanks_AreValidAndLevelled()
        {
            var write = Environment.GetEnvironmentVariable("DX7_WRITE_BANKS") == "1";
            var defs = new[] { CadenceBankDesign.Bank1(), CadenceBankDesign.Bank2() };
            var banks = new List<DX7Patch>[2];
            for (var b = 0; b < 2; b++)
            {
                Assert.Equal(32, defs[b].Count);
                banks[b] = write ? BuildLevelled(defs[b]) : null;
                if (Environment.GetEnvironmentVariable("DX7_DESIGN_RAW") == "1")
                {
                    banks[b] = new List<DX7Patch>();
                    foreach (var d in defs[b]) banks[b].Add(d.P);
                }
                if (banks[b] == null)
                {
                    // Without regeneration, report on the embedded banks.
                    var bank = DX7BuiltInBanks.Create(b);
                    banks[b] = new List<DX7Patch>(bank.Voices);
                }
                _out.WriteLine($"== {DX7BuiltInBanks.Names[b]} ==");
                for (var i = 0; i < 32; i++)
                {
                    var p = banks[b][i];
                    var perc = CadenceBankDesign.Percussive.Contains(p.Name);
                    var sb = new StringBuilder();
                    sb.Append($"{i + 1,2} {p.Name,-10} alg{p.AlgorithmNumber,2} ");
                    foreach (var note in new[] { 36, 60, 84 })
                    {
                        var m = Measure(p, note, perc, out _);
                        sb.Append($"| n{note} L{m.Loudness,6:F1} pk{m.Peak:F2} c{m.Centroid,5:F1}/{m.Centroid2,4:F1} f0 {m.Pitch,7:F1} end{m.EndRms:E0} ");
                        Assert.True(m.Finite, $"{p.Name} produced NaN/Inf");
                        Assert.True(m.Peak < 1.0, $"{p.Name} clips at note {note}");
                    }
                    _out.WriteLine(sb.ToString());
                }
            }

            if (!write) return;
            var syxDir = Path.Combine(PackageRoot, "SoundBanks/DX7");
            Directory.CreateDirectory(syxDir);
            var code = new StringBuilder();
            code.AppendLine("// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.");
            code.AppendLine("// <auto-generated> by Tools/dotnet/CoreTests/DX7/DX7BankGenerator.cs (DX7_WRITE_BANKS=1); do not edit by hand. </auto-generated>");
            code.AppendLine();
            code.AppendLine("namespace StefanWebb.Cadence.Synths.DX7");
            code.AppendLine("{");
            code.AppendLine("    public static partial class DX7BuiltInBanks");
            code.AppendLine("    {");
            var fields = new[] { "CadenceFm1", "CadenceFm2" };
            for (var b = 0; b < 2; b++)
            {
                var bytes = DX7SysEx.CreateBulkDump(banks[b]);
                File.WriteAllBytes(Path.Combine(syxDir, DX7BuiltInBanks.Names[b] + ".syx"), bytes);
                code.AppendLine($"        private static readonly byte[] {fields[b]} =");
                code.AppendLine("        {");
                for (var i = 0; i < bytes.Length; i += 24)
                {
                    code.Append("            ");
                    for (var j = i; j < Math.Min(bytes.Length, i + 24); j++) code.Append("0x").Append(bytes[j].ToString("X2")).Append(", ");
                    code.Length -= 1;
                    code.AppendLine();
                }
                code.AppendLine("        };");
                if (b == 0) code.AppendLine();
            }
            code.AppendLine("    }");
            code.AppendLine("}");
            File.WriteAllText(Path.Combine(PackageRoot, "Runtime/Core/Synths/DX7/DX7BuiltInBanks.Data.cs"), code.ToString().Replace("\r\n", "\n"));
            _out.WriteLine("Wrote banks.");
        }
    }
}
