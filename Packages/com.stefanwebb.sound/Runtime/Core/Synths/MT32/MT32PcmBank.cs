// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>One PCM wave of the procedural bank: mono float samples at <see cref="MT32PcmBank.SampleRate"/>.</summary>
    public sealed class MT32PcmSample
    {
        /// <summary>Display name, e.g. "Piano Atk".</summary>
        public readonly string Name;
        /// <summary>The samples, peak-normalised to about 0.9.</summary>
        public readonly float[] Data;
        /// <summary>True for looped waves; false for one-shot (attack) waves that end.</summary>
        public readonly bool Looped;
        /// <summary>Loop start (inclusive), in samples.</summary>
        public readonly int LoopStart;
        /// <summary>Loop end (exclusive), in samples.</summary>
        public readonly int LoopEnd;
        /// <summary>
        /// The MIDI note the wave sounds at when played at its original rate. Unpitched waves
        /// (drums, noise) use 60, so a partial with coarse pitch 36 and key follow 0 plays them unchanged.
        /// </summary>
        public readonly double RootNote;

        /// <summary>Creates a sample.</summary>
        public MT32PcmSample(string name, float[] data, double rootNote, bool looped = false, int loopStart = 0, int loopEnd = -1)
        {
            Name = name;
            Data = data;
            RootNote = rootNote;
            Looped = looped;
            LoopStart = looped ? Math.Max(0, loopStart) : 0;
            LoopEnd = looped ? (loopEnd < 0 ? data.Length : Math.Min(loopEnd, data.Length)) : data.Length;
        }

        /// <summary>Duration in seconds at the bank's sample rate.</summary>
        public double Seconds => Data.Length / (double)MT32PcmBank.SampleRate;
    }

    /// <summary>Well-known wave numbers of the procedural PCM bank (0–127).</summary>
    public static class MT32Pcm
    {
#pragma warning disable CS1591 // names are self-describing
        // Percussion one-shots 0–31
        public const int Kick1 = 0, Kick2 = 1, Snare1 = 2, Snare2 = 3, RimShot = 4, HandClap = 5, Tom = 6, ElecTom = 7;
        public const int HiHatClosed = 8, HiHatOpen = 9, HiHatPedal = 10, Crash = 11, Ride = 12, RideBell = 13, Cowbell = 14, CongaSlap = 15;
        public const int CongaOpen = 16, Bongo = 17, Timbale = 18, Agogo = 19, Cabasa = 20, Maracas = 21, Claves = 22, Quijada = 23;
        public const int Tambourine = 24, Castanets = 25, Triangle = 26, Timpani = 27, Taiko = 28, OrchHit = 29, Splash = 30, WoodBlock = 31;
        // Tonal attacks 32–63
        public const int PianoAttack = 32, EPianoTine = 33, FluteChiff = 34, BowScrape = 35, BrassBlat = 36, GuitarPluck = 37, BassSlap = 38, BassFinger = 39;
        public const int BellStrike = 40, MalletWood = 41, Vibraphone = 42, Marimba = 43, Xylophone = 44, Glockenspiel = 45, TubularBell = 46, HarpPluck = 47;
        public const int KotoPluck = 48, SitarPluck = 49, HarpsiPluck = 50, ClavPluck = 51, Pizzicato = 52, SteelDrum = 53, NoiseBurst = 54, BreathNoise = 55;
        public const int Click = 56, Thump = 57, BirdChirp = 58, Kalimba = 59, OrganClick = 60, ReedAttack = 61, Celesta = 62, Whistle = 63;
        // Loops 64–127
        public const int ChoirAah = 64, ChoirOoh = 65, Strings = 66, FluteLoop = 67, ReedLoop = 68, BrassLoop = 69, OrganLoop = 70, PipeOrganLoop = 71;
        public const int AccordionLoop = 72, VibesLoop = 73, EPianoLoop = 74, BellLoop = 75, GlassLoop = 76, WhiteNoise = 77, PinkNoise = 78, BreathLoop = 79;
        public const int SpecSine = 80, SpecTriangle = 81, SpecOdd = 82, SpecHollow = 83, SpecBright = 84, SpecNasal = 85, SpecVox = 86, SpecBassy = 87;
        public const int SpecBell = 88, SpecPulse25 = 89, SpecPulse12 = 90, SpecSawSoft = 91, SpecOrgan2 = 92, SpecOrgan3 = 93, SpecClarinet = 94, SpecOboe = 95;
        public const int PianoLoop = 96, StringsBright = 97, SitarDrone = 98, HarmonicaLoop = 99, SaxLoop = 100, ShakuhachiLoop = 101, ShoLoop = 102, BottleLoop = 103;
        /// <summary>First of the generated "Spectrum 17–40" single-cycle loops (104–127).</summary>
        public const int SpecRandomFirst = 104;
#pragma warning restore CS1591
    }

    /// <summary>
    /// The procedural PCM bank: 128 original waves synthesised in code (no ROM data) — drum and
    /// percussion one-shots, tonal attack transients that give LA synthesis its character, and
    /// seamless loops (ensembles, organs, noise, single-cycle spectra). Generated deterministically
    /// once per process on first use and shared by every synthesizer instance.
    /// </summary>
    public sealed partial class MT32PcmBank
    {
        /// <summary>Sample rate of all waves (Hz).</summary>
        public const int SampleRate = 32000;
        /// <summary>Number of waves.</summary>
        public const int Count = 128;

        private static readonly object SharedLock = new object();
        private static MT32PcmBank _shared;

        private readonly MT32PcmSample[] _samples = new MT32PcmSample[Count];

        /// <summary>The shared bank, generated on first access (takes ~0.1–0.3 s). Thread-safe.</summary>
        public static MT32PcmBank Shared
        {
            get
            {
                if (_shared != null) return _shared;
                lock (SharedLock)
                {
                    if (_shared == null) _shared = new MT32PcmBank();
                    return _shared;
                }
            }
        }

        /// <summary>Wave <paramref name="index"/> (wrapped into 0–127).</summary>
        public MT32PcmSample this[int index] => _samples[index & (Count - 1)];

        /// <summary>Total number of float samples held by the bank.</summary>
        public long TotalSamples
        {
            get { long n = 0; foreach (var s in _samples) n += s.Data.Length; return n; }
        }

        private MT32PcmBank()
        {
            GeneratePercussion();
            GenerateAttacks();
            GenerateLoops();
            for (var i = 0; i < Count; i++)
                if (_samples[i] == null) _samples[i] = new MT32PcmSample("Silence", new float[64], 60);
        }

        private void Set(int index, string name, float[] data, double rootNote, bool normalise = true)
        {
            if (normalise) Normalise(data, 0.9f);
            // One-shots end with a raised-cosine fade over their last quarter (at most 0.3 s), so a wave
            // that is still ringing when its data runs out never ends in a cut.
            FadeTailCosine(data, Math.Min(0.3, data.Length * 0.25 / SampleRate));
            _samples[index] = new MT32PcmSample(name, data, rootNote);
        }

        private void SetLoop(int index, string name, float[] data, double rootNote)
        {
            Normalise(data, 0.9f);
            _samples[index] = new MT32PcmSample(name, data, rootNote, true, 0, data.Length);
        }

        // ---- Generation helpers ------------------------------------------------------------------

        private const double TwoPi = 2.0 * Math.PI;

        /// <summary>Deterministic xorshift noise.</summary>
        private struct Rng
        {
            private uint _s;
            public Rng(uint seed) { _s = seed == 0 ? 0x9E3779B9u : seed; }
            public float Next()
            {
                _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
                return (_s & 0xFFFFFF) / 8388607.5f - 1f;
            }
        }

        private static float[] Buf(double seconds) => new float[Math.Max(16, (int)(seconds * SampleRate))];

        private static double NoteHz(double note) => 440.0 * Math.Pow(2.0, (note - 69.0) / 12.0);

        private static double HzNote(double hz) => 69.0 + 12.0 * Math.Log(hz / 440.0, 2.0);

        /// <summary>Adds an exponentially decaying sine (time constant <paramref name="tau"/> s; ≤0 = no decay) starting at <paramref name="start"/> s.</summary>
        private static void AddSine(float[] b, double hz, double amp, double tau, double start = 0, double phase = 0)
        {
            if (hz <= 0 || hz >= SampleRate * 0.5) return;
            var w = TwoPi * hz / SampleRate;
            var d = tau > 0 ? Math.Exp(-1.0 / (tau * SampleRate)) : 1.0;
            double cw = Math.Cos(w) * d, sw = Math.Sin(w) * d;
            double re = Math.Cos(phase) * amp, im = Math.Sin(phase) * amp;
            for (var i = (int)(start * SampleRate); i < b.Length; i++)
            {
                b[i] += (float)im;
                var nr = re * cw - im * sw;
                im = re * sw + im * cw;
                re = nr;
                if (tau > 0 && Math.Abs(im) + Math.Abs(re) < 1e-7) break;
            }
        }

        /// <summary>Adds a sine whose frequency glides exponentially from f0 to f1 with time constant <paramref name="glideTau"/>.</summary>
        private static void AddSweep(float[] b, double f0, double f1, double glideTau, double amp, double tau, double attack = 0.001)
        {
            double phase = 0;
            for (var i = 0; i < b.Length; i++)
            {
                var t = i / (double)SampleRate;
                var f = f1 + (f0 - f1) * Math.Exp(-t / glideTau);
                phase += TwoPi * f / SampleRate;
                var env = Math.Exp(-t / tau) * Math.Min(1.0, t / attack);
                b[i] += (float)(Math.Sin(phase) * env * amp);
            }
        }

        /// <summary>Adds filtered noise with an exponential decay. Filters are applied when frequencies are > 0.</summary>
        private static void AddNoise(float[] b, uint seed, double amp, double tau, double highPass = 0, double lowPass = 0,
            double attack = 0.0005, double start = 0, double bandPass = 0, double q = 1.0)
        {
            var rng = new Rng(seed);
            var hp = new Dsp.Biquad(); var hp2 = new Dsp.Biquad();
            var lp = new Dsp.Biquad(); var lp2 = new Dsp.Biquad();
            var bp = new Dsp.Biquad();
            if (highPass > 0) { hp.Set(Dsp.BiquadType.HighPass, SampleRate, (float)highPass, 0.707f); hp2 = hp; }
            if (lowPass > 0) { lp.Set(Dsp.BiquadType.LowPass, SampleRate, (float)lowPass, 0.707f); lp2 = lp; }
            if (bandPass > 0) bp.Set(Dsp.BiquadType.BandPass, SampleRate, (float)bandPass, (float)q);
            var s0 = (int)(start * SampleRate);
            for (var i = s0; i < b.Length; i++)
            {
                var t = (i - s0) / (double)SampleRate;
                float x = rng.Next();
                if (highPass > 0) x = hp2.Process(hp.Process(x));
                if (lowPass > 0) x = lp2.Process(lp.Process(x));
                if (bandPass > 0) x = bp.Process(x);
                var env = (tau > 0 ? Math.Exp(-t / tau) : 1.0) * Math.Min(1.0, t / attack);
                b[i] += (float)(x * env * amp);
            }
        }

        /// <summary>Adds a sum of square waves (the classic metallic cymbal source) through a high-pass, decaying.</summary>
        private static void AddMetal(float[] b, double[] freqs, double amp, double tau, double highPass, double attack = 0.0005)
        {
            var hp = new Dsp.Biquad(); hp.Set(Dsp.BiquadType.HighPass, SampleRate, (float)highPass, 0.8f);
            var hp2 = hp;
            var phases = new double[freqs.Length];
            for (var i = 0; i < b.Length; i++)
            {
                var t = i / (double)SampleRate;
                double s = 0;
                for (var k = 0; k < freqs.Length; k++)
                {
                    phases[k] += freqs[k] / SampleRate;
                    if (phases[k] >= 1) phases[k] -= 1;
                    s += phases[k] < 0.5 ? 1 : -1;
                }
                var x = hp2.Process(hp.Process((float)(s / freqs.Length)));
                var env = Math.Exp(-t / tau) * Math.Min(1.0, t / attack);
                b[i] += (float)(x * env * amp);
            }
        }

        /// <summary>Karplus–Strong plucked string.</summary>
        private static float[] Pluck(double hz, double seconds, double t60, double brightness, double pickPos, uint seed)
        {
            var b = Buf(seconds);
            var damping = 0.5 - 0.45 * brightness; // averaging weight: 0.5 darkest, ~0.05 brightest
            var delay = SampleRate / hz - damping;
            var size = (int)delay + 4;
            var line = new float[size];
            var g = Math.Pow(10.0, -3.0 / (t60 * hz));
            var rng = new Rng(seed);
            var excLen = (int)Math.Ceiling(delay);
            var exc = new float[excLen];
            float lp = 0;
            var excLp = 0.2 + 0.8 * brightness;
            for (var i = 0; i < excLen; i++) { lp += (float)((rng.Next() - lp) * excLp); exc[i] = lp; }
            if (pickPos > 0)
            {
                var pd = Math.Max(1, (int)(pickPos * excLen));
                for (var i = excLen - 1; i >= pd; i--) exc[i] -= exc[i - pd];
            }
            var w = 0;
            float prev = 0;
            for (var n = 0; n < b.Length; n++)
            {
                var rp = w - delay;
                while (rp < 0) rp += size;
                var i0 = (int)rp;
                var fr = (float)(rp - i0);
                var d = line[i0 % size] * (1 - fr) + line[(i0 + 1) % size] * fr;
                var y = (float)(g * ((1 - damping) * d + damping * prev));
                prev = d;
                if (n < excLen) y += exc[n];
                line[w] = y;
                if (++w >= size) w = 0;
                b[n] = y;
            }
            return b;
        }

        private static void Normalise(float[] b, float peak)
        {
            var m = 0f;
            foreach (var v in b) m = Math.Max(m, Math.Abs(v));
            if (m < 1e-9f) return;
            var g = peak / m;
            for (var i = 0; i < b.Length; i++) b[i] *= g;
        }

        private static void FadeTailCosine(float[] b, double seconds)
        {
            var n = Math.Min(b.Length, (int)(seconds * SampleRate));
            for (var i = 0; i < n; i++)
                b[b.Length - 1 - i] *= (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / n));
        }

        private static void Envelope(float[] b, double attack, double tau, double hold = 0)
        {
            for (var i = 0; i < b.Length; i++)
            {
                var t = i / (double)SampleRate;
                var env = Math.Min(1.0, t / Math.Max(1e-4, attack));
                if (t > attack + hold) env *= Math.Exp(-(t - attack - hold) / tau);
                b[i] *= (float)env;
            }
        }

        private static void Scale(float[] b, float g) { for (var i = 0; i < b.Length; i++) b[i] *= g; }

        private static void Mix(float[] dst, float[] src, float g)
        {
            var n = Math.Min(dst.Length, src.Length);
            for (var i = 0; i < n; i++) dst[i] += src[i] * g;
        }
    }
}
