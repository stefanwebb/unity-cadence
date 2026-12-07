using System;
using System.IO;
using StefanWebb.Cadence.Midi;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class MidiFuzzTests
    {
        [Fact]
        public void CorruptedFiles_NeverCrashTheReaderOrSequencer()
        {
            var good = OfflineRenderTests.LanternRoad().ToBytes();
            var rng = new Random(42);
            var parsed = 0;
            var buf = new float[512];
            for (var iter = 0; iter < 1500; iter++)
            {
                var data = (byte[])good.Clone();
                switch (iter % 4)
                {
                    case 0: // random byte flips
                        for (var k = 0; k < 1 + rng.Next(20); k++) data[rng.Next(data.Length)] = (byte)rng.Next(256);
                        break;
                    case 1: // truncation
                        Array.Resize(ref data, 14 + rng.Next(data.Length - 14));
                        break;
                    case 2: // corrupt a chunk length
                        var pos = 18 + rng.Next(4);
                        data[pos] = (byte)rng.Next(256);
                        break;
                    case 3: // random junk inserted
                        var junk = new byte[rng.Next(1, 64)];
                        rng.NextBytes(junk);
                        var at = rng.Next(data.Length);
                        var n = new byte[data.Length + junk.Length];
                        Array.Copy(data, n, at);
                        Array.Copy(junk, 0, n, at, junk.Length);
                        Array.Copy(data, at, n, at + junk.Length, data.Length - at);
                        data = n;
                        break;
                }

                MidiFile f;
                try { f = MidiFile.Read(data); }
                catch (InvalidDataException) { continue; }
                parsed++;
                var seq = f.ToSequence();
                var engine = new MidiPlaybackEngine(new RecordingSynth(), 48000);
                engine.Load(seq);
                engine.SetLoop(true);
                engine.Play();
                for (var b = 0; b < 20; b++) engine.Render(buf, buf);
                f.ToBytes(); // and it can be written back
            }
            Assert.True(parsed > 1000);
        }
    }
}
