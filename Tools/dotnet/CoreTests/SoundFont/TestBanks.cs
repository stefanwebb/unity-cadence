using System;
using StefanWebb.Cadence.Synths.SoundFont;

namespace StefanWebb.Cadence.Tests.SoundFont
{
    /// <summary>Tiny hand-built banks for exercising the parser, writer and synthesizer.</summary>
    public static class TestBanks
    {
        public const int Rate = 22050;

        /// <summary>One second of a 441 Hz sine (period exactly 50 samples), looped over whole periods.</summary>
        public static float[] Sine441(float amp = 0.8f, int length = Rate)
        {
            var d = new float[length];
            for (var i = 0; i < d.Length; i++) d[i] = amp * (float)Math.Sin(2 * Math.PI * i / 50.0);
            return d;
        }

        /// <summary>
        /// A bank with: preset 0:0 "Sine" (looped sine, root 69 corrected to 440 Hz), preset 0:1 "Octave Up"
        /// (same instrument, +12 semitone preset offset), preset 128:0 "Kit" with two exclusive-class zones
        /// (keys 42 and 46), and preset 0:2 "Split" exercising key-range intersection.
        /// </summary>
        public static SoundFontFile CreateSineBank(Action<InstrumentZone> configure = null)
        {
            var b = new SoundFontBuilder("Test Sine");
            var data = Sine441();
            var s = b.AddSample("Sine441", data, Rate, 69, -4, 1000, 1000 + 50 * 300);

            var inst = b.AddInstrument("Sine");
            var g = SoundFontBuilder.GlobalZone(inst);
            g.SetGenerator(GeneratorType.SampleModes, 1);
            g.SetGenerator(GeneratorType.ReleaseVolEnv, -3986); // 0.1 s
            var z = b.AddZone(inst, s);
            configure?.Invoke(z);

            b.AddPreset("Sine", 0, 0, inst);
            var up = b.AddPreset("Octave Up", 0, 1, inst);
            SoundFontBuilder.GlobalZone(up).SetGenerator(GeneratorType.CoarseTune, 12);

            // Percussion: two zones with the same exclusive class.
            var kitInst = b.AddInstrument("KitInst");
            var hClosed = b.AddZone(kitInst, s, 42, 42);
            hClosed.SetGenerator(GeneratorType.SampleModes, 1);
            hClosed.SetGenerator(GeneratorType.ExclusiveClass, 1);
            hClosed.SetGenerator(GeneratorType.ReleaseVolEnv, 2400); // 4 s: only a choke can end it quickly
            var hOpen = b.AddZone(kitInst, s, 46, 46);
            hOpen.SetGenerator(GeneratorType.SampleModes, 1);
            hOpen.SetGenerator(GeneratorType.ExclusiveClass, 1);
            hOpen.SetGenerator(GeneratorType.ReleaseVolEnv, 2400);
            hOpen.SetGenerator(GeneratorType.CoarseTune, 7);
            b.AddPreset("Kit", 128, 0, kitInst);

            // Split instrument: low zone plays at root, high zone transposed +5 semitones via fine/coarse.
            var split = b.AddInstrument("Split");
            var lo = b.AddZone(split, s, 0, 64);
            lo.SetGenerator(GeneratorType.SampleModes, 1);
            var hi = b.AddZone(split, s, 65, 127);
            hi.SetGenerator(GeneratorType.SampleModes, 1);
            hi.SetGenerator(GeneratorType.InitialAttenuation, 60);
            var sp = b.AddPreset("Split", 0, 2);
            var pz = new PresetZone { Instrument = split };
            pz.SetKeyRange(60, 72);
            sp.Zones.Add(pz);

            return b.Build();
        }
    }
}
