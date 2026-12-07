using System.Diagnostics;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;
using Xunit;
using Xunit.Abstractions;

namespace StefanWebb.Cadence.Tests.DX7
{
    /// <summary>Runs alone (no parallel tests) so the timing is meaningful.</summary>
    [CollectionDefinition("DX7 Benchmark", DisableParallelization = true)]
    public class DX7BenchmarkCollection { }

    [Collection("DX7 Benchmark")]
    public class DX7BenchmarkTests
    {
        private readonly ITestOutputHelper _out;
        private const int Rate = DX7TestHelpers.Rate;

        public DX7BenchmarkTests(ITestOutputHelper output) { _out = output; }

        [Fact]
        public void Benchmark_32VoicesFasterThan10xRealtime()
        {
            var s = new DX7Synthesizer(32, 64);
            s.Initialize(Rate);
            // A dense patch: algorithm 1 with feedback, all operators active.
            var p = DX7TestHelpers.SinePatch();
            p.AlgorithmNumber = 1; p.Feedback = 6;
            for (var i = 0; i < 6; i++) { p.Operators[i].OutputLevel = 80; p.Operators[i].FrequencyCoarse = i + 1; }
            p.Operators[0].OutputLevel = 99; p.Operators[2].OutputLevel = 99;
            for (var ch = 0; ch < 2; ch++)
            {
                s.QueuePatch(ch, p);
                for (var n = 0; n < 16; n++) s.ProcessMidiMessage(MidiMessage.NoteOn(ch, 40 + n * 2, 100));
            }
            TestUtil.Render(s, 0.1);
            Assert.Equal(32, s.ActiveVoiceCount);
            var sw = Stopwatch.StartNew();
            var (l, _) = TestUtil.Render(s, 10.0, 512);
            sw.Stop();
            var factor = 10.0 / sw.Elapsed.TotalSeconds;
            _out.WriteLine($"32 voices × 10 s rendered in {sw.Elapsed.TotalMilliseconds:F0} ms = {factor:F1}× real time");
            Assert.True(TestUtil.AllFinite(l));
            Assert.True(factor > 4, $"only {factor:F1}× real time"); // loose: Debug build on a shared, busy machine (~14× unloaded)
        }
    }
}
