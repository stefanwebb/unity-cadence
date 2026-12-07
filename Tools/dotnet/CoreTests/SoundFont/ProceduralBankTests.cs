using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using GeneralMidi = StefanWebb.Cadence.Synths.SoundFont.GeneralMidi;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    public class ProceduralBankTests
    {
        private const int Rate = 44100;
        private readonly ITestOutputHelper _out;

        public ProceduralBankTests(ITestOutputHelper output) { _out = output; }

        /// <summary>Programs whose sound is inharmonic, unpitched or effect-like: excluded from the strict pitch check.</summary>
        internal static readonly HashSet<int> Unpitched = new HashSet<int>
        {
            14, 47, 55, 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127,
        };

        private static SoundFontSynthesizer CreateSynth(bool effects = false)
        {
            var s = new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared);
            if (!effects) { s.ReverbLevel = 0; s.ChorusLevel = 0; }
            s.Initialize(Rate);
            return s;
        }

        [Fact]
        public void Generation_IsDeterministic_Fast_AndSmall()
        {
            var sw = Stopwatch.StartNew();
            var a = ProceduralGeneralMidiBank.Create();
            var ms = sw.ElapsedMilliseconds;
            var bytes = SoundFontWriter.Write(a);
            var b = SoundFontWriter.Write(ProceduralGeneralMidiBank.Create());
            _out.WriteLine($"Generated in {ms} ms; {bytes.Length / 1024.0 / 1024.0:F2} MB; {a.Samples.Count} samples, {a.Instruments.Count} instruments, {a.Presets.Count} presets");
            Assert.Equal(bytes, b);
            Assert.True(bytes.Length < 8 * 1024 * 1024, $"bank is {bytes.Length} bytes");
#if !DEBUG
            Assert.True(ms < 3000, $"generation took {ms} ms");
#endif
            for (var p = 0; p < 128; p++) Assert.NotNull(a.FindPreset(0, p));
            Assert.NotNull(a.FindPreset(128, 0));

            // The written file parses back to the same structure.
            var reader = new SoundFontReader();
            var back = reader.Parse(bytes);
            Assert.Empty(reader.Warnings);
            Assert.Equal(a.Presets.Count, back.Presets.Count);
            Assert.Equal(a.SampleData.Length, back.SampleData.Length);
        }

        [Fact]
        public void EveryProgram_RendersCleanly_AtCorrectPitch()
        {
            var report = new StringBuilder();
            var failures = new List<string>();
            for (var program = 0; program < 128; program++)
            {
                foreach (var note in new[] { 36, 60, 84 })
                {
                    var s = CreateSynth();
                    s.ProcessMidiMessage(MidiMessage.ProgramChange(0, program));
                    s.ProcessMidiMessage(MidiMessage.NoteOn(0, note, 110));
                    var (l, r) = TestUtil.Render(s, 1.0);
                    s.ProcessMidiMessage(MidiMessage.NoteOff(0, note));
                    var (l2, _) = TestUtil.Render(s, 0.5);
                    var name = $"{program} {GeneralMidi.ProgramNames[program]} @{note}";
                    if (!TestUtil.AllFinite(l) || !TestUtil.AllFinite(r) || !TestUtil.AllFinite(l2)) failures.Add(name + ": non-finite");
                    var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
                    if (peak >= 1f) failures.Add($"{name}: peak {peak:F3}");
                    var rms = TestUtil.Rms(l, 0, l.Length);
                    if (rms < 1e-4) failures.Add($"{name}: silent (rms {rms:E2})");

                    var expected = MidiNote.ToFrequency(note);
                    double pitch = 0;
                    if (!Unpitched.Contains(program))
                    {
                        var start = 6615; // 150 ms in, past attack transients
                        var window = Math.Max(2048, (int)(Rate / expected * 6));
                        pitch = TestUtil.EstimatePitch(l, Rate, start, window, 25, 5000);
                        var err = Math.Abs(pitch / expected - 1);
                        if (err > 0.02)
                        {
                            // Inharmonic or layered sounds (bells, fifths, drones) can fool YIN; then require a
                            // prominent spectral peak at the expected fundamental instead.
                            var peakHz = SpectralPeakNear(l, Rate, start, expected, out var relDb);
                            if (Math.Abs(peakHz / expected - 1) > 0.02 || relDb < -24)
                                failures.Add($"{name}: pitch {pitch:F1} Hz (spectral {peakHz:F1} Hz at {relDb:F0} dB), expected {expected:F1}");
                            else pitch = peakHz;
                        }
                    }
                    report.AppendLine($"{name,-40} peak {peak:F3} rms {20 * Math.Log10(rms + 1e-12):F1} dB pitch {pitch:F1}/{expected:F1}");
                }
            }
            _out.WriteLine(report.ToString());
            File.WriteAllText(Path.Combine(TestUtil.OutDir, "sf2-gm-report.txt"), report.ToString());
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        /// <summary>Frequency of the strongest spectral peak within ±6 % of <paramref name="hz"/>, and its level relative to the strongest peak overall.</summary>
        internal static double SpectralPeakNear(float[] x, int rate, int start, double hz, out double relativeDb)
        {
            const int n = 32768;
            var re = new double[n];
            var im = new double[n];
            for (var i = 0; i < n && start + i < x.Length; i++)
                re[i] = x[start + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
            Fft(re, im);
            var mag = new double[n / 2];
            var max = 1e-20;
            for (var k = 1; k < n / 2; k++) { mag[k] = Math.Sqrt(re[k] * re[k] + im[k] * im[k]); max = Math.Max(max, mag[k]); }
            var binHz = rate / (double)n;
            int lo = Math.Max(2, (int)(hz * 0.94 / binHz)), hi = Math.Min(n / 2 - 2, (int)(hz * 1.06 / binHz) + 1);
            var best = lo;
            for (var k = lo; k <= hi; k++) if (mag[k] > mag[best]) best = k;
            double a = mag[best - 1], b = mag[best], c = mag[best + 1];
            var d = a - 2 * b + c;
            var shift = Math.Abs(d) > 1e-20 ? 0.5 * (a - c) / d : 0;
            relativeDb = 20 * Math.Log10(b / max);
            return (best + shift) * binHz;
        }

        private static void Fft(double[] re, double[] im)
        {
            var n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                var bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (var len = 2; len <= n; len <<= 1)
            {
                var ang = -2 * Math.PI / len;
                for (var i = 0; i < n; i += len)
                    for (var k = 0; k < len / 2; k++)
                    {
                        double wr = Math.Cos(ang * k), wi = Math.Sin(ang * k);
                        int p = i + k, q = i + k + len / 2;
                        var xr = re[q] * wr - im[q] * wi;
                        var xi = re[q] * wi + im[q] * wr;
                        re[q] = re[p] - xr; im[q] = im[p] - xi;
                        re[p] += xr; im[p] += xi;
                    }
            }
        }
    }
}
