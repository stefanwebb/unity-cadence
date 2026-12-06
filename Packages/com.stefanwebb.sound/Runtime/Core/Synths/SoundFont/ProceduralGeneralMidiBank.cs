// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Threading;
using static StefanWebb.Sound.Synths.SoundFont.SampleSynthesis;

namespace StefanWebb.Sound.Synths.SoundFont
{
    /// <summary>
    /// Generates "Sonority GM", a complete General MIDI SoundFont, entirely in code from original synthesized
    /// samples (no recorded or third-party audio): all 128 GM programs on bank 0 plus GS-style drum kits on
    /// bank 128 (Standard, Room, Power, Electronic, Analog, Jazz, Brush, Orchestra) covering keys 27–87.
    /// <para>
    /// Sound design: additive pianos with inharmonic partials and per-partial decay, FM-style electric pianos,
    /// drawbar/pipe/reed organs and orchestral sustains built from exactly periodic spectra (seamless loops by
    /// construction), Karplus-Strong guitars, basses, harps and ethnic plucks, formant-shaped bowed strings,
    /// choirs, brass and reeds, detuned "supersaw" ensembles and pads, inharmonic mallets and bells, and noise
    /// designs for percussion and sound effects. Instruments are multi-sampled about every octave at
    /// 22.05 kHz (32 kHz for cymbals and other bright percussion), 16-bit, and voiced with SF2 envelopes,
    /// filters, LFOs and modulators.
    /// </para>
    /// <para>Generation is deterministic (same bytes on every run and platform) and takes about a second.</para>
    /// </summary>
    public static partial class ProceduralGeneralMidiBank
    {
        /// <summary>The bank name written to INAM.</summary>
        public const string BankName = "Sonority GM";

        /// <summary>Sample rate of most samples.</summary>
        public const int SampleRate = 22050;

        /// <summary>Sample rate of bright percussion (cymbals, hi-hats, shakers, triangles).</summary>
        public const int HighSampleRate = 32000;

        private static SoundFontFile _shared;
        private static readonly object SharedLock = new object();

        /// <summary>
        /// The bank, generated on first access and cached for the lifetime of the process. Thread-safe.
        /// Shared by every synthesizer: never modify it.
        /// </summary>
        public static SoundFontFile Shared
        {
            get
            {
                var s = Volatile.Read(ref _shared);
                if (s != null) return s;
                lock (SharedLock)
                {
                    if (_shared == null) _shared = Create();
                    return _shared;
                }
            }
        }

        /// <summary>True once <see cref="Shared"/> has been generated.</summary>
        public static bool IsSharedCreated => Volatile.Read(ref _shared) != null;

        /// <summary>Generates a new copy of the bank (sample data quantized to 16 bits, as it would be in the file).</summary>
        public static SoundFontFile Create()
        {
            var ctx = new Context();
            BuildMelodic(ctx);
            BuildDrumKits(ctx);
            var sf = ctx.Builder.Build();
            // Quantize to 16-bit so in-memory playback is bit-identical to the written .sf2.
            var d = sf.SampleData;
            for (var i = 0; i < d.Length; i++)
            {
                var v = Math.Round(d[i] * 32768.0);
                if (v > 32767) v = 32767; else if (v < -32768) v = -32768;
                d[i] = (float)(v / 32768.0);
            }
            return sf;
        }

        /// <summary>Generates the bank and serializes it as .sf2 bytes.</summary>
        public static byte[] CreateSf2Bytes() => SoundFontWriter.Write(Create());

        // ---- generation context --------------------------------------------------------------------------

        /// <summary>A generated sample before it is added to the bank.</summary>
        private sealed class Gen
        {
            public float[] Data;
            public int Rate = SampleRate;
            public int Root = 60;
            public int Correction;
            public int LoopStart = -1, LoopEnd = -1;
            public SampleHeader Header;
            public bool Looped => LoopStart >= 0;
        }

        /// <summary>A multi-sampled sound design: one generated sample per root note.</summary>
        private sealed class SampleSet
        {
            public string Name;
            public readonly List<Gen> Samples = new List<Gen>();
        }

        private sealed class Context
        {
            public readonly SoundFontBuilder Builder;
            private readonly Dictionary<string, SampleSet> _sets = new Dictionary<string, SampleSet>();

            public Context()
            {
                Builder = new SoundFontBuilder(BankName);
                var i = Builder.Info;
                i.Engineers = "Stefan Webb / Sonority procedural generator";
                i.Copyright = "MIT License. All samples are synthesized procedurally; no recorded audio.";
                i.Software = "Sonority Sound System";
                i.Comments = "General MIDI bank generated in code: 128 programs on bank 0, GS-style drum kits on bank 128.";
                i.Product = "Sonority";
            }

            /// <summary>Returns a cached sample set, generating it on first use.</summary>
            public SampleSet Set(string name, int[] roots, Func<int, Rng, Gen> generate)
            {
                if (_sets.TryGetValue(name, out var s)) return s;
                s = new SampleSet { Name = name };
                foreach (var root in roots)
                {
                    var rng = new Rng(Hash(name) ^ (ulong)(root * 7919));
                    var g = generate(root, rng);
                    var sampleName = Truncate(name, 15) + " " + MidiNoteName(root);
                    g.Header = Builder.AddSample(sampleName, g.Data, g.Rate, g.Root, g.Correction, g.LoopStart, g.LoopEnd);
                    s.Samples.Add(g);
                }
                _sets[name] = s;
                return s;
            }

            /// <summary>A single unpitched/one-shot sample (root 60).</summary>
            public Gen Single(string name, Func<Rng, Gen> generate)
            {
                var set = Set(name, new[] { 60 }, (root, rng) => generate(rng));
                return set.Samples[0];
            }
        }

        private static string Truncate(string s, int n) => s.Length <= n ? s : s.Substring(0, n);

        private static string MidiNoteName(int note)
        {
            string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
            return names[note % 12] + (note / 12 - 1);
        }

        /// <summary>FNV-1a hash (stable across runs, unlike string.GetHashCode).</summary>
        private static ulong Hash(string s)
        {
            var h = 14695981039346656037UL;
            foreach (var c in s) { h ^= c; h *= 1099511628211UL; }
            return h;
        }

        private static int[] Roots(params int[] r) => r;

        // ---- voicing ----------------------------------------------------------------------------------------

        /// <summary>One layer of a program: a sample set plus SF2 voicing (times in seconds, levels in dB).</summary>
        private sealed class Layer
        {
            public SampleSet Set;
            public Gen Sample; // alternative to Set: a single sample over the key range
            public double Attack = 0.002, Hold, Decay = -1, SustainDb, Release = 0.25, KeyToDecay, KeyToHold;
            public double FilterHz, FilterQ, KeyTrack;
            public double ModDelay, ModAttack, ModHold, ModDecay = -1, ModSustain = 1, ModRelease = -1, ModToFilter, ModToPitch;
            public double VibDelay, VibHz = 5.5, VibCents;
            public double LfoDelay, LfoHz = 5, LfoToPitch, LfoToFilter, LfoToVolumeDb;
            public int Coarse, Fine;
            public double Pan, VolumeDb, Reverb = 0.12, Chorus;
            public int KeyLo, KeyHi = 127, VelLo, VelHi = 127;
            public int SampleModes = -1, ExclusiveClass, ScaleTuning = 100, RootOverride = -1;
        }

        private static short Tc(double seconds) => seconds <= 0.001 ? (short)-12000 : (short)Math.Round(Math.Max(-12000, Math.Min(8000, 1200 * Math.Log(seconds, 2))));
        private static short AbsCents(double hz) => (short)Math.Round(Math.Max(1500, Math.Min(13500, 1200 * Math.Log(hz / 8.17579891564, 2))));
        private static short LfoFreq(double hz) => (short)Math.Round(Math.Max(-16000, Math.Min(4500, 1200 * Math.Log(hz / 8.17579891564, 2))));

        /// <summary>Attenuation in the file so that EMU-compatible players (×0.4) sound <paramref name="db"/> quieter.</summary>
        private static short AttenuationCb(double db) => (short)Math.Round(Math.Min(1440, Math.Max(0, -db) * 10 / 0.4));

        private static void ApplyLayer(InstrumentZone z, Layer l, Gen g)
        {
            var modes = l.SampleModes >= 0 ? l.SampleModes : g.Looped ? 1 : 0;
            if (modes != 0) z.SetGenerator(GeneratorType.SampleModes, modes);
            if (l.Attack > 0.001) z.SetGenerator(GeneratorType.AttackVolEnv, Tc(l.Attack));
            if (l.Hold > 0.001) z.SetGenerator(GeneratorType.HoldVolEnv, Tc(l.Hold));
            if (l.Decay > 0)
            {
                z.SetGenerator(GeneratorType.DecayVolEnv, Tc(l.Decay));
                z.SetGenerator(GeneratorType.SustainVolEnv, (short)Math.Round(Math.Min(1440, -l.SustainDb * 10)));
            }
            if (l.KeyToDecay != 0) z.SetGenerator(GeneratorType.KeynumToVolEnvDecay, (short)Math.Round(l.KeyToDecay));
            if (l.KeyToHold != 0) z.SetGenerator(GeneratorType.KeynumToVolEnvHold, (short)Math.Round(l.KeyToHold));
            z.SetGenerator(GeneratorType.ReleaseVolEnv, Tc(l.Release));

            if (l.FilterHz > 0)
            {
                var fc = AbsCents(l.FilterHz) - l.KeyTrack * 6000;
                z.SetGenerator(GeneratorType.InitialFilterFc, (short)Math.Round(Math.Max(1500, fc)));
                if (l.KeyTrack > 0)
                    z.Modulators.Add(new Modulator(ModulatorSource.General(ModulatorController.NoteOnKey), GeneratorType.InitialFilterFc,
                        (short)Math.Round(l.KeyTrack * 12800)));
            }
            if (l.FilterQ > 0) z.SetGenerator(GeneratorType.InitialFilterQ, (short)Math.Round(l.FilterQ * 10));

            if (l.ModToFilter != 0 || l.ModToPitch != 0)
            {
                if (l.ModDelay > 0.001) z.SetGenerator(GeneratorType.DelayModEnv, Tc(l.ModDelay));
                if (l.ModAttack > 0.001) z.SetGenerator(GeneratorType.AttackModEnv, Tc(l.ModAttack));
                if (l.ModHold > 0.001) z.SetGenerator(GeneratorType.HoldModEnv, Tc(l.ModHold));
                if (l.ModDecay > 0) z.SetGenerator(GeneratorType.DecayModEnv, Tc(l.ModDecay));
                if (l.ModSustain < 1) z.SetGenerator(GeneratorType.SustainModEnv, (short)Math.Round((1 - l.ModSustain) * 1000));
                if (l.ModRelease > 0) z.SetGenerator(GeneratorType.ReleaseModEnv, Tc(l.ModRelease));
                else z.SetGenerator(GeneratorType.ReleaseModEnv, Tc(l.Release));
                if (l.ModToFilter != 0) z.SetGenerator(GeneratorType.ModEnvToFilterFc, (short)Math.Round(l.ModToFilter));
                if (l.ModToPitch != 0) z.SetGenerator(GeneratorType.ModEnvToPitch, (short)Math.Round(l.ModToPitch));
            }
            if (l.VibCents != 0)
            {
                if (l.VibDelay > 0.001) z.SetGenerator(GeneratorType.DelayVibLfo, Tc(l.VibDelay));
                z.SetGenerator(GeneratorType.FreqVibLfo, LfoFreq(l.VibHz));
                z.SetGenerator(GeneratorType.VibLfoToPitch, (short)Math.Round(l.VibCents));
            }
            if (l.LfoToPitch != 0 || l.LfoToFilter != 0 || l.LfoToVolumeDb != 0)
            {
                if (l.LfoDelay > 0.001) z.SetGenerator(GeneratorType.DelayModLfo, Tc(l.LfoDelay));
                z.SetGenerator(GeneratorType.FreqModLfo, LfoFreq(l.LfoHz));
                if (l.LfoToPitch != 0) z.SetGenerator(GeneratorType.ModLfoToPitch, (short)Math.Round(l.LfoToPitch));
                if (l.LfoToFilter != 0) z.SetGenerator(GeneratorType.ModLfoToFilterFc, (short)Math.Round(l.LfoToFilter));
                if (l.LfoToVolumeDb != 0) z.SetGenerator(GeneratorType.ModLfoToVolume, (short)Math.Round(l.LfoToVolumeDb * 10));
            }
            if (l.Coarse != 0) z.SetGenerator(GeneratorType.CoarseTune, l.Coarse);
            if (l.Fine != 0) z.SetGenerator(GeneratorType.FineTune, l.Fine);
            if (l.Pan != 0) z.SetGenerator(GeneratorType.Pan, (short)Math.Round(Math.Max(-1, Math.Min(1, l.Pan)) * 500));
            if (l.VolumeDb < 0) z.SetGenerator(GeneratorType.InitialAttenuation, AttenuationCb(l.VolumeDb));
            if (l.Reverb > 0) z.SetGenerator(GeneratorType.ReverbEffectsSend, (short)Math.Round(Math.Min(1, l.Reverb) * 1000));
            if (l.Chorus > 0) z.SetGenerator(GeneratorType.ChorusEffectsSend, (short)Math.Round(Math.Min(1, l.Chorus) * 1000));
            if (l.ExclusiveClass != 0) z.SetGenerator(GeneratorType.ExclusiveClass, l.ExclusiveClass);
            if (l.ScaleTuning != 100) z.SetGenerator(GeneratorType.ScaleTuning, l.ScaleTuning);
            if (l.RootOverride >= 0) z.SetGenerator(GeneratorType.OverridingRootKey, l.RootOverride);
        }

        /// <summary>Adds an instrument built from the layers and a preset for it.</summary>
        private static void Program(Context c, int bank, int program, string name, params Layer[] layers)
        {
            var inst = c.Builder.AddInstrument(Truncate(name, 19));
            foreach (var l in layers)
            {
                if (l.Sample != null)
                {
                    var z = c.Builder.AddZone(inst, l.Sample.Header, l.KeyLo, l.KeyHi, l.VelLo, l.VelHi);
                    ApplyLayer(z, l, l.Sample);
                    continue;
                }
                var samples = l.Set.Samples;
                for (var i = 0; i < samples.Count; i++)
                {
                    var lo = i == 0 ? 0 : (samples[i - 1].Root + samples[i].Root) / 2 + 1;
                    var hi = i == samples.Count - 1 ? 127 : (samples[i].Root + samples[i + 1].Root) / 2;
                    lo = Math.Max(lo, l.KeyLo);
                    hi = Math.Min(hi, l.KeyHi);
                    if (lo > hi) continue;
                    var z = c.Builder.AddZone(inst, samples[i].Header, lo, hi, l.VelLo, l.VelHi);
                    ApplyLayer(z, l, samples[i]);
                }
            }
            c.Builder.AddPreset(Truncate(name, 19), bank, program, inst);
        }

        // ---- sample construction helpers -------------------------------------------------------------------

        /// <summary>
        /// A sustained sample from a periodic spectrum: an attack segment (faded in, with optional transients)
        /// followed by exactly one loop period. The loop is seamless by construction.
        /// </summary>
        private static Gen Periodic(int note, Rng rng, Func<Spectrum, double, double> fill, double attackSeconds = 0.03,
            int minLoop = 4096, int granularity = 1, Action<float[], int, double> transient = null, int rate = SampleRate,
            double fadeIn = 0.01, double targetRms = 0.26)
        {
            var f0 = NoteHz(note);
            var l = ChooseLoopLength(f0, rate, granularity, minLoop);
            var s = new Spectrum(l, rate);
            var fq = fill(s, f0);
            var period = s.Synthesize();
            var a = Math.Max(16, (int)(attackSeconds * rate));
            var data = Tile(period, a + l + 8);
            var fadeSamples = Math.Min(a, (int)(fadeIn * rate));
            for (var i = 0; i < fadeSamples; i++) data[i] *= (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / fadeSamples));
            transient?.Invoke(data, a, fq);
            NormalizeLoop(data, a, l, targetRms);
            RootAndCorrection(fq, out var root, out var corr);
            return new Gen { Data = data, Rate = rate, Root = root, Correction = corr, LoopStart = a, LoopEnd = a + l };
        }

        /// <summary>A decaying sample from additive partials (relative to the quantized fundamental), frozen and looped after <paramref name="freezeSeconds"/>.</summary>
        private static Gen Additive(int note, Rng rng, Func<double, List<Partial>> partials, double freezeSeconds, int minLoop = 4096,
            Action<float[], double> transient = null, int rate = SampleRate, double peak = 0.9)
        {
            var f0 = NoteHz(note);
            var l = ChooseLoopLength(f0, rate, 1, minLoop);
            var bin = rate / (double)l;
            var fq = Math.Max(1, Math.Round(f0 / bin)) * bin;
            var a = (int)(freezeSeconds * rate);
            var data = RenderPartials(partials(fq), rate, a, l);
            transient?.Invoke(data, fq);
            Normalize(data, (float)peak);
            RootAndCorrection(fq, out var root, out var corr);
            return new Gen { Data = data, Rate = rate, Root = root, Correction = corr, LoopStart = a, LoopEnd = a + l };
        }

        /// <summary>
        /// A Karplus-Strong pluck: <paramref name="excite"/> fills the delay line, the string rings with a 60 dB
        /// decay time of <paramref name="t60"/> seconds, <paramref name="post"/> applies body/pickup filtering,
        /// and the tail from <paramref name="loopAt"/> seconds is flattened into a seamless loop.
        /// </summary>
        private static Gen Pluck(int note, Rng rng, Func<int, Rng, double[]> excite, double t60, double loopAt = 0.3,
            double buzz = 0, Action<float[]> post = null, bool loop = true, double length = 1.2, int rate = SampleRate, double stretch = 0.5)
        {
            var f0 = NoteHz(note);
            var p = Math.Max(2, (int)Math.Round(rate / f0 - 0.5));
            var actual = rate / (p + 0.5);
            var loss = Math.Pow(10, -3.0 / (t60 * actual));
            // With the two-point loss filter the true period is p + 0.5, so two periods span exactly 2p + 1 samples.
            var periodPair = 2 * p + 1;
            var a = Math.Max((int)(loopAt * rate), 3 * periodPair);
            var total = loop ? a + 64 : (int)(length * rate);
            var ex = excite(p, rng);
            var data = KarplusStrong(ex, p, total, loss, buzz, stretch);
            // Remove DC and apply body filtering.
            var hp = Filter.HighPass(rate, 25);
            hp.Apply(data);
            post?.Invoke(data);
            var loopLen = 0;
            if (loop) data = MakeCycleLoop(data, a, periodPair, 256, out loopLen);
            else FadeOut(data, Math.Min(data.Length / 4, rate / 20));
            Normalize(data, 0.9f);
            RootAndCorrection(actual, out var root, out var corr);
            return loop
                ? new Gen { Data = data, Rate = rate, Root = root, Correction = corr, LoopStart = a, LoopEnd = a + loopLen }
                : new Gen { Data = data, Rate = rate, Root = root, Correction = corr };
        }

        /// <summary>A one-shot (unlooped) sample; root 60 unless given.</summary>
        private static Gen OneShot(float[] data, int rate = SampleRate, int root = 60, int correction = 0, float peak = 0.9f)
        {
            Normalize(data, peak);
            return new Gen { Data = data, Rate = rate, Root = root, Correction = correction };
        }

        /// <summary>Scales a looped sample so the loop's RMS hits a target, without letting the peak exceed 0.95.</summary>
        private static void NormalizeLoop(float[] data, int start, int length, double targetRms)
        {
            var rms = RmsOf(data, start, length);
            if (rms < 1e-9) return;
            var g = targetRms / rms;
            var peak = Peak(data) * g;
            if (peak > 0.95) g *= 0.95 / peak;
            for (var i = 0; i < data.Length; i++) data[i] *= (float)g;
        }
    }
}
