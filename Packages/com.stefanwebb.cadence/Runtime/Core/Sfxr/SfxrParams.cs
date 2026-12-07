// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Globalization;

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>Oscillator waveform of a procedural sound effect.</summary>
    public enum SfxrWaveType
    {
        /// <summary>Pulse wave with variable duty cycle (<see cref="SfxrParams.squareDuty"/>).</summary>
        Square = 0,
        /// <summary>Rising sawtooth.</summary>
        Sawtooth = 1,
        /// <summary>Pure sine.</summary>
        Sine = 2,
        /// <summary>White noise, re-sampled at the oscillator frequency (lower pitch = rougher).</summary>
        Noise = 3,
        /// <summary>Triangle wave (soft, flute-like, chip-style bass).</summary>
        Triangle = 4,
        /// <summary>Pink (−3 dB/octave) noise; good for wind, surf, rumbles and soft impacts.</summary>
        PinkNoise = 5,
    }

    /// <summary>Identifies one continuous parameter of <see cref="SfxrParams"/> (see the indexer).</summary>
    public enum SfxrParamId
    {
        /// <summary>Envelope attack time.</summary>
        AttackTime,
        /// <summary>Envelope sustain time.</summary>
        SustainTime,
        /// <summary>Extra level at the start of the sustain that fades to 1 ("pop").</summary>
        SustainPunch,
        /// <summary>Envelope decay (release) time.</summary>
        DecayTime,
        /// <summary>Start frequency.</summary>
        StartFrequency,
        /// <summary>Frequency below which the sound stops (for downward slides).</summary>
        MinFrequency,
        /// <summary>Frequency slide (bipolar).</summary>
        Slide,
        /// <summary>Change of the slide over time (bipolar).</summary>
        DeltaSlide,
        /// <summary>Vibrato depth.</summary>
        VibratoDepth,
        /// <summary>Vibrato rate.</summary>
        VibratoSpeed,
        /// <summary>Arpeggio pitch jump (bipolar: up or down).</summary>
        ArpeggioMod,
        /// <summary>How soon the arpeggio jump happens.</summary>
        ArpeggioSpeed,
        /// <summary>Square duty cycle (0 = 50 %, 1 = thin pulse).</summary>
        SquareDuty,
        /// <summary>Duty cycle sweep (bipolar).</summary>
        DutySweep,
        /// <summary>Retrigger rate of pitch/duty/arpeggio (0 = off).</summary>
        RepeatSpeed,
        /// <summary>Phaser (flanger) delay offset (bipolar).</summary>
        PhaserOffset,
        /// <summary>Phaser delay sweep (bipolar).</summary>
        PhaserSweep,
        /// <summary>Low-pass cutoff (1 = off).</summary>
        LowPassCutoff,
        /// <summary>Low-pass cutoff sweep (bipolar).</summary>
        LowPassSweep,
        /// <summary>Low-pass resonance.</summary>
        LowPassResonance,
        /// <summary>High-pass cutoff (0 = off).</summary>
        HighPassCutoff,
        /// <summary>High-pass cutoff sweep (bipolar).</summary>
        HighPassSweep,
        /// <summary>Output volume.</summary>
        Volume,
    }

    /// <summary>Display metadata for one <see cref="SfxrParamId"/>, used by editors.</summary>
    public readonly struct SfxrParamInfo
    {
        /// <summary>The parameter.</summary>
        public readonly SfxrParamId Id;
        /// <summary>Short UI label.</summary>
        public readonly string Label;
        /// <summary>Group heading (Envelope, Frequency, ...).</summary>
        public readonly string Group;
        /// <summary>True if the range is −1..1, false for 0..1.</summary>
        public readonly bool Bipolar;
        /// <summary>One-line tooltip.</summary>
        public readonly string Tooltip;

        /// <summary>Creates parameter metadata.</summary>
        public SfxrParamInfo(SfxrParamId id, string label, string group, bool bipolar, string tooltip)
        {
            Id = id; Label = label; Group = group; Bipolar = bipolar; Tooltip = tooltip;
        }

        /// <summary>Lower bound of the normalized range.</summary>
        public float Min => Bipolar ? -1f : 0f;
        /// <summary>Upper bound of the normalized range.</summary>
        public float Max => 1f;
    }

    /// <summary>
    /// All settings of a procedural, sfxr-style sound effect. Continuous parameters are normalized
    /// (0..1, or −1..1 for bipolar ones) so they can be randomized, mutated and edited with sliders;
    /// <see cref="SfxrGenerator"/> maps them to physical units (the <c>…Seconds</c>/<c>…Hz</c> helpers
    /// show the mapping). Rendering is sample-rate independent and deterministic for a given
    /// <see cref="seed"/>. Serializable by Unity; also round-trips through <see cref="ToCompactString"/>.
    /// </summary>
    [Serializable]
    public sealed class SfxrParams
    {
        /// <summary>Current version of the compact string format.</summary>
        public const int FormatVersion = 1;
        private const string Prefix = "sfxr1:";

        /// <summary>Oscillator waveform.</summary>
        public SfxrWaveType waveType = SfxrWaveType.Square;

        /// <summary>Attack time, 0..1 (mapped to 0..2.25 s, quadratic).</summary>
        public float attackTime;
        /// <summary>Sustain time, 0..1 (mapped to 0..2.25 s, quadratic).</summary>
        public float sustainTime = 0.3f;
        /// <summary>Sustain punch, 0..1: level starts at 1 + 2·punch and falls to 1 over the sustain.</summary>
        public float sustainPunch;
        /// <summary>Decay time, 0..1 (mapped to 0..2.25 s, quadratic).</summary>
        public float decayTime = 0.4f;

        /// <summary>Start frequency, 0..1 (mapped to ~4..3524 Hz, quadratic).</summary>
        public float startFrequency = 0.3f;
        /// <summary>Cut-off frequency, 0..1: the sound ends when a downward slide passes it.</summary>
        public float minFrequency;
        /// <summary>Slide, −1..1: pitch change rate (cubic; ±1 ≈ ±600 octaves/s, ±0.2 ≈ ±5 octaves/s).</summary>
        public float slide;
        /// <summary>Delta slide, −1..1: acceleration of the slide (cubic; ±1 ≈ ±2500 octaves/s²).</summary>
        public float deltaSlide;

        /// <summary>Vibrato depth, 0..1 (up to ±50 % frequency deviation).</summary>
        public float vibratoDepth;
        /// <summary>Vibrato speed, 0..1 (mapped to 0..70 Hz, quadratic).</summary>
        public float vibratoSpeed;

        /// <summary>Arpeggio change, −1..1: positive jumps up (to 10×), negative jumps down (to 1/11).</summary>
        public float arpeggioMod;
        /// <summary>Arpeggio speed, 0..1: higher jumps sooner (1 ≈ immediately, 0 ≈ after 0.45 s).</summary>
        public float arpeggioSpeed;

        /// <summary>Square duty, 0..1: 0 = 50 % square, 1 = very thin pulse.</summary>
        public float squareDuty;
        /// <summary>Duty sweep, −1..1 (positive thins the pulse over time).</summary>
        public float dutySweep;

        /// <summary>Repeat speed, 0..1: retriggers pitch, slide, duty and arpeggio periodically. 0 = off.</summary>
        public float repeatSpeed;

        /// <summary>Phaser offset, −1..1: initial flanger delay (up to 23 ms).</summary>
        public float phaserOffset;
        /// <summary>Phaser sweep, −1..1: change of the flanger delay over time.</summary>
        public float phaserSweep;

        /// <summary>Low-pass cutoff, 0..1 (mapped to 20..22 020 Hz, cubic). 1 with no sweep = bypass.</summary>
        public float lowPassCutoff = 1f;
        /// <summary>Low-pass sweep, −1..1 (±6 octaves per second).</summary>
        public float lowPassSweep;
        /// <summary>Low-pass resonance, 0..1 (Q 0.5..10).</summary>
        public float lowPassResonance;
        /// <summary>High-pass cutoff, 0..1 (mapped to 0..6000 Hz, quadratic). 0 with no sweep = bypass.</summary>
        public float highPassCutoff;
        /// <summary>High-pass sweep, −1..1 (±6 octaves per second).</summary>
        public float highPassSweep;

        /// <summary>Output volume, 0..1 (linear gain).</summary>
        public float volume = 0.5f;

        /// <summary>Seed for the noise generator; the same seed always renders the same samples.</summary>
        public int seed;

        private static readonly SfxrParamInfo[] Infos =
        {
            new SfxrParamInfo(SfxrParamId.AttackTime, "Attack", "Envelope", false, "Time to fade in."),
            new SfxrParamInfo(SfxrParamId.SustainTime, "Sustain", "Envelope", false, "Time at full level."),
            new SfxrParamInfo(SfxrParamId.SustainPunch, "Punch", "Envelope", false, "Extra level at the start of the sustain."),
            new SfxrParamInfo(SfxrParamId.DecayTime, "Decay", "Envelope", false, "Time to fade out."),
            new SfxrParamInfo(SfxrParamId.StartFrequency, "Start Frequency", "Frequency", false, "Base pitch."),
            new SfxrParamInfo(SfxrParamId.MinFrequency, "Min Frequency", "Frequency", false, "The sound stops when a downward slide falls below this."),
            new SfxrParamInfo(SfxrParamId.Slide, "Slide", "Frequency", true, "Pitch glide up (+) or down (−)."),
            new SfxrParamInfo(SfxrParamId.DeltaSlide, "Delta Slide", "Frequency", true, "Acceleration of the slide."),
            new SfxrParamInfo(SfxrParamId.VibratoDepth, "Vibrato Depth", "Vibrato", false, "Amount of pitch wobble."),
            new SfxrParamInfo(SfxrParamId.VibratoSpeed, "Vibrato Speed", "Vibrato", false, "Rate of pitch wobble."),
            new SfxrParamInfo(SfxrParamId.ArpeggioMod, "Change Amount", "Arpeggio", true, "Pitch jump up (+) or down (−)."),
            new SfxrParamInfo(SfxrParamId.ArpeggioSpeed, "Change Speed", "Arpeggio", false, "How soon the jump happens."),
            new SfxrParamInfo(SfxrParamId.SquareDuty, "Square Duty", "Duty", false, "Pulse width (square wave only)."),
            new SfxrParamInfo(SfxrParamId.DutySweep, "Duty Sweep", "Duty", true, "Pulse width change over time."),
            new SfxrParamInfo(SfxrParamId.RepeatSpeed, "Repeat Speed", "Repeat", false, "Retrigger pitch/arpeggio/duty periodically (0 = off)."),
            new SfxrParamInfo(SfxrParamId.PhaserOffset, "Phaser Offset", "Phaser", true, "Flanger delay."),
            new SfxrParamInfo(SfxrParamId.PhaserSweep, "Phaser Sweep", "Phaser", true, "Flanger delay change over time."),
            new SfxrParamInfo(SfxrParamId.LowPassCutoff, "LP Cutoff", "Filter", false, "Low-pass cutoff (1 = off)."),
            new SfxrParamInfo(SfxrParamId.LowPassSweep, "LP Sweep", "Filter", true, "Low-pass cutoff change over time."),
            new SfxrParamInfo(SfxrParamId.LowPassResonance, "LP Resonance", "Filter", false, "Low-pass resonance peak."),
            new SfxrParamInfo(SfxrParamId.HighPassCutoff, "HP Cutoff", "Filter", false, "High-pass cutoff (0 = off)."),
            new SfxrParamInfo(SfxrParamId.HighPassSweep, "HP Sweep", "Filter", true, "High-pass cutoff change over time."),
            new SfxrParamInfo(SfxrParamId.Volume, "Volume", "Output", false, "Output gain."),
        };

        /// <summary>Number of continuous parameters (values of <see cref="SfxrParamId"/>).</summary>
        public const int ParamCount = 23;

        /// <summary>Metadata for a parameter.</summary>
        public static SfxrParamInfo GetInfo(SfxrParamId id) => Infos[(int)id];

        /// <summary>Default value of a parameter (as in a freshly constructed instance).</summary>
        public static float GetDefault(SfxrParamId id)
        {
            switch (id)
            {
                case SfxrParamId.SustainTime: return 0.3f;
                case SfxrParamId.DecayTime: return 0.4f;
                case SfxrParamId.StartFrequency: return 0.3f;
                case SfxrParamId.LowPassCutoff: return 1f;
                case SfxrParamId.Volume: return 0.5f;
                default: return 0f;
            }
        }

        /// <summary>Gets or sets a continuous parameter by id (setting clamps to its range).</summary>
        public float this[SfxrParamId id]
        {
            get
            {
                switch (id)
                {
                    case SfxrParamId.AttackTime: return attackTime;
                    case SfxrParamId.SustainTime: return sustainTime;
                    case SfxrParamId.SustainPunch: return sustainPunch;
                    case SfxrParamId.DecayTime: return decayTime;
                    case SfxrParamId.StartFrequency: return startFrequency;
                    case SfxrParamId.MinFrequency: return minFrequency;
                    case SfxrParamId.Slide: return slide;
                    case SfxrParamId.DeltaSlide: return deltaSlide;
                    case SfxrParamId.VibratoDepth: return vibratoDepth;
                    case SfxrParamId.VibratoSpeed: return vibratoSpeed;
                    case SfxrParamId.ArpeggioMod: return arpeggioMod;
                    case SfxrParamId.ArpeggioSpeed: return arpeggioSpeed;
                    case SfxrParamId.SquareDuty: return squareDuty;
                    case SfxrParamId.DutySweep: return dutySweep;
                    case SfxrParamId.RepeatSpeed: return repeatSpeed;
                    case SfxrParamId.PhaserOffset: return phaserOffset;
                    case SfxrParamId.PhaserSweep: return phaserSweep;
                    case SfxrParamId.LowPassCutoff: return lowPassCutoff;
                    case SfxrParamId.LowPassSweep: return lowPassSweep;
                    case SfxrParamId.LowPassResonance: return lowPassResonance;
                    case SfxrParamId.HighPassCutoff: return highPassCutoff;
                    case SfxrParamId.HighPassSweep: return highPassSweep;
                    case SfxrParamId.Volume: return volume;
                    default: throw new ArgumentOutOfRangeException(nameof(id));
                }
            }
            set
            {
                var info = Infos[(int)id];
                if (float.IsNaN(value)) value = GetDefault(id);
                value = value < info.Min ? info.Min : value > info.Max ? info.Max : value;
                switch (id)
                {
                    case SfxrParamId.AttackTime: attackTime = value; break;
                    case SfxrParamId.SustainTime: sustainTime = value; break;
                    case SfxrParamId.SustainPunch: sustainPunch = value; break;
                    case SfxrParamId.DecayTime: decayTime = value; break;
                    case SfxrParamId.StartFrequency: startFrequency = value; break;
                    case SfxrParamId.MinFrequency: minFrequency = value; break;
                    case SfxrParamId.Slide: slide = value; break;
                    case SfxrParamId.DeltaSlide: deltaSlide = value; break;
                    case SfxrParamId.VibratoDepth: vibratoDepth = value; break;
                    case SfxrParamId.VibratoSpeed: vibratoSpeed = value; break;
                    case SfxrParamId.ArpeggioMod: arpeggioMod = value; break;
                    case SfxrParamId.ArpeggioSpeed: arpeggioSpeed = value; break;
                    case SfxrParamId.SquareDuty: squareDuty = value; break;
                    case SfxrParamId.DutySweep: dutySweep = value; break;
                    case SfxrParamId.RepeatSpeed: repeatSpeed = value; break;
                    case SfxrParamId.PhaserOffset: phaserOffset = value; break;
                    case SfxrParamId.PhaserSweep: phaserSweep = value; break;
                    case SfxrParamId.LowPassCutoff: lowPassCutoff = value; break;
                    case SfxrParamId.LowPassSweep: lowPassSweep = value; break;
                    case SfxrParamId.LowPassResonance: lowPassResonance = value; break;
                    case SfxrParamId.HighPassCutoff: highPassCutoff = value; break;
                    case SfxrParamId.HighPassSweep: highPassSweep = value; break;
                    case SfxrParamId.Volume: volume = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(id));
                }
            }
        }

        // ---- Physical-unit mapping (shared by the generator and editors) --------------------

        /// <summary>Envelope stage length in seconds for a normalized time (0..1 → 0..2.25 s).</summary>
        public static float EnvelopeSeconds(float x) => x * x * 2.25f;
        /// <summary>Frequency in Hz for a normalized frequency (0..1 → ~4..3524 Hz).</summary>
        public static float FrequencyHz(float x) => 4f + 3520f * x * x;
        /// <summary>Inverse of <see cref="FrequencyHz"/>: normalized value for a frequency in Hz.</summary>
        public static float NormalizedFrequency(float hz) => (float)Math.Sqrt(Math.Max(0f, hz - 4f) / 3520f);
        /// <summary>Slide rate in octaves per second for a normalized slide.</summary>
        public static float SlideOctavesPerSecond(float x) => x * x * x * 600f;
        /// <summary>Slide acceleration in octaves per second² for a normalized delta slide.</summary>
        public static float DeltaSlideOctavesPerSecond2(float x) => x * x * x * 2500f;
        /// <summary>Vibrato rate in Hz.</summary>
        public static float VibratoHz(float x) => x * x * 70f;
        /// <summary>Arpeggio frequency multiplier for a normalized change amount.</summary>
        public static float ArpeggioMultiplier(float x) => x >= 0f ? 1f / (1f - x * x * 0.9f) : 1f / (1f + x * x * 10f);
        /// <summary>Time in seconds until the arpeggio jump / between repeats for a normalized speed.</summary>
        public static float ChangeSeconds(float speed) => (1f - speed) * (1f - speed) * 0.45f + 0.0008f;
        /// <summary>Duty cycle fraction (0.5 = square) for a normalized duty.</summary>
        public static float DutyFraction(float x) => Math.Max(0.01f, Math.Min(0.5f, 0.5f - x * 0.5f));
        /// <summary>Phaser delay in seconds for a normalized offset (sign is kept).</summary>
        public static float PhaserSeconds(float x) => Math.Sign(x) * x * x * 0.023f;
        /// <summary>Low-pass cutoff in Hz for a normalized cutoff.</summary>
        public static float LowPassHz(float x) => 20f + 22000f * x * x * x;
        /// <summary>Low-pass Q for a normalized resonance.</summary>
        public static float LowPassQ(float x) => 0.5f + x * x * 9.5f;
        /// <summary>High-pass cutoff in Hz for a normalized cutoff.</summary>
        public static float HighPassHz(float x) => x * x * 6000f;

        /// <summary>Total length of the sound in seconds (attack + sustain + decay).</summary>
        public float DurationSeconds => EnvelopeSeconds(attackTime) + EnvelopeSeconds(sustainTime) + EnvelopeSeconds(decayTime);

        /// <summary>Formats a parameter's value in physical units for display, e.g. "440 Hz" or "0.25 s".</summary>
        public static string FormatValue(SfxrParamId id, float x)
        {
            var c = CultureInfo.InvariantCulture;
            switch (id)
            {
                case SfxrParamId.AttackTime:
                case SfxrParamId.SustainTime:
                case SfxrParamId.DecayTime:
                    return EnvelopeSeconds(x).ToString("0.000", c) + " s";
                case SfxrParamId.SustainPunch: return "+" + (x * 200f).ToString("0", c) + " %";
                case SfxrParamId.StartFrequency: return FrequencyHz(x).ToString("0", c) + " Hz";
                case SfxrParamId.MinFrequency: return x <= 0f ? "off" : FrequencyHz(x).ToString("0", c) + " Hz";
                case SfxrParamId.Slide: return SlideOctavesPerSecond(x).ToString("0.##", c) + " oct/s";
                case SfxrParamId.DeltaSlide: return DeltaSlideOctavesPerSecond2(x).ToString("0.##", c) + " oct/s²";
                case SfxrParamId.VibratoDepth: return "±" + (x * 50f).ToString("0", c) + " %";
                case SfxrParamId.VibratoSpeed: return VibratoHz(x).ToString("0.0", c) + " Hz";
                case SfxrParamId.ArpeggioMod: return x == 0f ? "off" : "×" + ArpeggioMultiplier(x).ToString("0.###", c);
                case SfxrParamId.ArpeggioSpeed: return ChangeSeconds(x).ToString("0.000", c) + " s";
                case SfxrParamId.SquareDuty: return (DutyFraction(x) * 100f).ToString("0", c) + " %";
                case SfxrParamId.DutySweep: return (-x * 220f).ToString("0", c) + " %/s";
                case SfxrParamId.RepeatSpeed: return x <= 0f ? "off" : ChangeSeconds(x).ToString("0.000", c) + " s";
                case SfxrParamId.PhaserOffset: return (PhaserSeconds(x) * 1000f).ToString("0.0", c) + " ms";
                case SfxrParamId.PhaserSweep: return (Math.Sign(x) * x * x * 1000f).ToString("0", c) + " ms/s";
                case SfxrParamId.LowPassCutoff: return x >= 1f ? "off" : LowPassHz(x).ToString("0", c) + " Hz";
                case SfxrParamId.LowPassResonance: return "Q " + LowPassQ(x).ToString("0.0", c);
                case SfxrParamId.LowPassSweep:
                case SfxrParamId.HighPassSweep:
                    return (x * 6f).ToString("0.##", c) + " oct/s";
                case SfxrParamId.HighPassCutoff: return x <= 0f ? "off" : HighPassHz(x).ToString("0", c) + " Hz";
                case SfxrParamId.Volume: return (x * 100f).ToString("0", c) + " %";
                default: return x.ToString("0.000", c);
            }
        }

        // ---- Copying / comparison ------------------------------------------------------------

        /// <summary>Returns a deep copy.</summary>
        public SfxrParams Clone()
        {
            var p = new SfxrParams();
            p.CopyFrom(this);
            return p;
        }

        /// <summary>Copies every setting from <paramref name="other"/>.</summary>
        public void CopyFrom(SfxrParams other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            waveType = other.waveType;
            seed = other.seed;
            for (var i = 0; i < ParamCount; i++) this[(SfxrParamId)i] = other[(SfxrParamId)i];
        }

        /// <summary>Resets every setting to its default.</summary>
        public void Reset()
        {
            waveType = SfxrWaveType.Square;
            seed = 0;
            for (var i = 0; i < ParamCount; i++) this[(SfxrParamId)i] = GetDefault((SfxrParamId)i);
        }

        /// <summary>Clamps every parameter into its valid range (useful after hand-editing serialized data).</summary>
        public void Validate()
        {
            if ((int)waveType < 0 || (int)waveType > 5) waveType = SfxrWaveType.Square;
            for (var i = 0; i < ParamCount; i++) this[(SfxrParamId)i] = this[(SfxrParamId)i];
        }

        /// <summary>True if every setting equals <paramref name="other"/>'s.</summary>
        public bool ContentEquals(SfxrParams other)
        {
            if (other == null) return false;
            if (waveType != other.waveType || seed != other.seed) return false;
            for (var i = 0; i < ParamCount; i++)
                if (this[(SfxrParamId)i] != other[(SfxrParamId)i]) return false;
            return true;
        }

        /// <summary>A hash of every setting; changes whenever the rendered sound would change.</summary>
        public int GetContentHash()
        {
            unchecked
            {
                var h = (int)2166136261;
                h = (h ^ (int)waveType) * 16777619;
                h = (h ^ seed) * 16777619;
                for (var i = 0; i < ParamCount; i++)
                    h = (h ^ BitConverter.SingleToInt32Bits(this[(SfxrParamId)i])) * 16777619;
                return h;
            }
        }

        // ---- Randomize / mutate --------------------------------------------------------------

        /// <summary>
        /// Replaces every setting with a random but usually-musical combination. Deterministic for a seed.
        /// </summary>
        public void Randomize(int randomSeed)
        {
            var r = new SfxrRandom(randomSeed);
            Reset();
            var w = r.NextInt(100);
            waveType = w < 30 ? SfxrWaveType.Square : w < 52 ? SfxrWaveType.Sawtooth : w < 67 ? SfxrWaveType.Sine
                : w < 82 ? SfxrWaveType.Noise : w < 94 ? SfxrWaveType.Triangle : SfxrWaveType.PinkNoise;

            startFrequency = r.Chance(0.5f) ? Cube(r.NextSigned()) * 0.5f + 0.5f : r.Range(0.05f, 0.95f);
            minFrequency = 0f;
            slide = Cube(r.NextSigned());
            if (startFrequency > 0.7f && slide > 0.2f) slide = -slide;
            if (startFrequency < 0.2f && slide < -0.05f) slide = -slide;
            deltaSlide = r.Chance(0.4f) ? Cube(r.NextSigned()) : 0f;
            squareDuty = r.NextFloat();
            dutySweep = Cube(r.NextSigned()) * 0.6f;
            if (r.Chance(0.35f)) { vibratoDepth = Cube(r.NextSigned()) * 0.6f; vibratoDepth = Math.Abs(vibratoDepth); vibratoSpeed = r.NextSigned(); vibratoSpeed = Math.Abs(vibratoSpeed); }
            attackTime = Cube(r.NextSigned()) * 0.8f; attackTime = Math.Abs(attackTime);
            sustainTime = Sqr(r.NextSigned()) * 0.6f + 0.02f;
            decayTime = r.Range(0.05f, 0.7f);
            sustainPunch = Sqr(r.NextFloat()) * 0.7f;
            if (attackTime + sustainTime + decayTime < 0.2f) { sustainTime += 0.2f + r.NextFloat() * 0.3f; decayTime += 0.2f + r.NextFloat() * 0.3f; }
            if (r.Chance(0.5f)) { lowPassResonance = r.NextFloat() * 0.8f; lowPassCutoff = 1f - Cube(r.NextFloat()); lowPassSweep = Cube(r.NextSigned()); }
            if (lowPassCutoff < 0.1f && lowPassSweep < -0.05f) lowPassSweep = -lowPassSweep;
            if (r.Chance(0.3f)) { highPassCutoff = Cube(r.NextFloat()) * 0.6f; highPassSweep = Cube(r.NextSigned()); }
            if (r.Chance(0.3f)) { phaserOffset = Cube(r.NextSigned()); phaserSweep = Cube(r.NextSigned()); }
            if (r.Chance(0.25f)) repeatSpeed = r.NextFloat();
            if (r.Chance(0.4f)) { arpeggioSpeed = r.NextFloat(); arpeggioMod = r.NextSigned(); }
            volume = 0.5f;
            seed = r.NextSeed();
            Validate();
        }

        /// <summary>
        /// Nudges about half of the parameters by up to ±<paramref name="amount"/> (normalized units),
        /// keeping waveform and volume. Deterministic for a seed.
        /// </summary>
        public void Mutate(int randomSeed, float amount = 0.05f)
        {
            var r = new SfxrRandom(randomSeed);
            for (var i = 0; i < ParamCount; i++)
            {
                var id = (SfxrParamId)i;
                if (id == SfxrParamId.Volume) continue;
                if (!r.Chance(0.5f)) continue;
                var v = this[id];
                // Leave "off" switches off so mutation doesn't suddenly enable whole sections.
                if (v == GetDefault(id) && (id == SfxrParamId.RepeatSpeed || id == SfxrParamId.ArpeggioMod ||
                    id == SfxrParamId.PhaserOffset || id == SfxrParamId.VibratoDepth || id == SfxrParamId.MinFrequency))
                    continue;
                this[id] = v + r.NextSigned() * amount;
            }
            seed = r.NextSeed();
        }

        private static float Cube(float x) => x * x * x;
        private static float Sqr(float x) => x * x;

        // ---- Compact string serialization ----------------------------------------------------

        /// <summary>
        /// Serializes to a short, URL-safe string such as <c>sfxr1:AQA...</c>. Only parameters that differ
        /// from their defaults are stored, as exact 32-bit floats, so the round trip is lossless.
        /// </summary>
        public string ToCompactString()
        {
            uint mask = 0;
            var count = 0;
            for (var i = 0; i < ParamCount; i++)
                if (this[(SfxrParamId)i] != GetDefault((SfxrParamId)i)) { mask |= 1u << i; count++; }

            var bytes = new byte[1 + 1 + 4 + count * 4 + 4];
            var o = 0;
            bytes[o++] = FormatVersion;
            bytes[o++] = (byte)waveType;
            WriteUInt(bytes, ref o, mask);
            for (var i = 0; i < ParamCount; i++)
                if ((mask & (1u << i)) != 0)
                    WriteUInt(bytes, ref o, (uint)BitConverter.SingleToInt32Bits(this[(SfxrParamId)i]));
            WriteUInt(bytes, ref o, (uint)seed);
            return Prefix + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>Parses a string produced by <see cref="ToCompactString"/>.</summary>
        /// <exception cref="FormatException">The string is not a valid sfxr compact string.</exception>
        public static SfxrParams FromCompactString(string text)
        {
            if (!TryParse(text, out var p)) throw new FormatException("Not a valid sfxr parameter string.");
            return p;
        }

        /// <summary>Tries to parse a string produced by <see cref="ToCompactString"/>.</summary>
        public static bool TryParse(string text, out SfxrParams result)
        {
            result = null;
            if (string.IsNullOrEmpty(text)) return false;
            text = text.Trim();
            if (!text.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            var b64 = text.Substring(Prefix.Length).Replace('-', '+').Replace('_', '/');
            while (b64.Length % 4 != 0) b64 += "=";
            byte[] bytes;
            try { bytes = Convert.FromBase64String(b64); }
            catch (FormatException) { return false; }
            if (bytes.Length < 10 || bytes[0] != FormatVersion || bytes[1] > 5) return false;

            var p = new SfxrParams { waveType = (SfxrWaveType)bytes[1] };
            var o = 2;
            var mask = ReadUInt(bytes, ref o);
            var count = 0;
            for (var i = 0; i < 32; i++) if ((mask & (1u << i)) != 0) count++;
            if ((mask >> ParamCount) != 0 || bytes.Length != 2 + 4 + count * 4 + 4) return false;
            for (var i = 0; i < ParamCount; i++)
                if ((mask & (1u << i)) != 0)
                    p[(SfxrParamId)i] = BitConverter.Int32BitsToSingle((int)ReadUInt(bytes, ref o));
            p.seed = (int)ReadUInt(bytes, ref o);
            result = p;
            return true;
        }

        /// <summary>Same as <see cref="ToCompactString"/>.</summary>
        public override string ToString() => ToCompactString();

        private static void WriteUInt(byte[] b, ref int o, uint v)
        {
            b[o++] = (byte)v; b[o++] = (byte)(v >> 8); b[o++] = (byte)(v >> 16); b[o++] = (byte)(v >> 24);
        }

        private static uint ReadUInt(byte[] b, ref int o)
        {
            var v = (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
            o += 4;
            return v;
        }
    }
}
