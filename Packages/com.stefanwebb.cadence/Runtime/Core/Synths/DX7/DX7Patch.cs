// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Text;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>Keyboard level scaling curve shapes, in DX7 SysEx order.</summary>
    public enum DX7ScalingCurve
    {
        /// <summary>Level falls linearly (in dB) away from the break point.</summary>
        NegativeLinear = 0,
        /// <summary>Level falls exponentially away from the break point.</summary>
        NegativeExponential = 1,
        /// <summary>Level rises exponentially away from the break point.</summary>
        PositiveExponential = 2,
        /// <summary>Level rises linearly away from the break point.</summary>
        PositiveLinear = 3,
    }

    /// <summary>LFO waveforms, in DX7 SysEx order.</summary>
    public enum DX7LfoWave
    {
        /// <summary>Triangle.</summary>
        Triangle = 0,
        /// <summary>Sawtooth falling.</summary>
        SawDown = 1,
        /// <summary>Sawtooth rising.</summary>
        SawUp = 2,
        /// <summary>Square.</summary>
        Square = 3,
        /// <summary>Sine.</summary>
        Sine = 4,
        /// <summary>Random sample and hold.</summary>
        SampleAndHold = 5,
    }

    /// <summary>
    /// One of the six operators of a <see cref="DX7Patch"/>. Every field holds the raw DX7 value
    /// with the same range as in the single-voice (VCED) SysEx format.
    /// </summary>
    public sealed class DX7Operator
    {
        /// <summary>Envelope rates 1–4, each 0–99.</summary>
        public int[] Rates = { 99, 99, 99, 99 };
        /// <summary>Envelope levels 1–4, each 0–99.</summary>
        public int[] Levels = { 99, 99, 99, 0 };
        /// <summary>Keyboard level scaling break point 0–99 (0 = A-1, 39 = C3 = MIDI note 60).</summary>
        public int BreakPoint = 39;
        /// <summary>Level scaling depth below the break point, 0–99.</summary>
        public int LeftDepth;
        /// <summary>Level scaling depth above the break point, 0–99.</summary>
        public int RightDepth;
        /// <summary>Level scaling curve below the break point.</summary>
        public DX7ScalingCurve LeftCurve = DX7ScalingCurve.NegativeLinear;
        /// <summary>Level scaling curve above the break point.</summary>
        public DX7ScalingCurve RightCurve = DX7ScalingCurve.NegativeLinear;
        /// <summary>Keyboard rate scaling 0–7 (envelopes speed up for higher keys).</summary>
        public int RateScaling;
        /// <summary>Amplitude modulation sensitivity 0–3.</summary>
        public int AmpModSensitivity;
        /// <summary>Key velocity sensitivity 0–7.</summary>
        public int VelocitySensitivity;
        /// <summary>Output level 0–99 (99 = full, about 0.75 dB per step).</summary>
        public int OutputLevel;
        /// <summary>Oscillator mode: false = ratio (tracks the key), true = fixed frequency.</summary>
        public bool FixedFrequency;
        /// <summary>Frequency coarse 0–31 (ratio: 0 = 0.5, n = n; fixed: 0–3 = 1, 10, 100, 1000 Hz).</summary>
        public int FrequencyCoarse = 1;
        /// <summary>Frequency fine 0–99 (ratio: +1% per step; fixed: ×10^(fine/100)).</summary>
        public int FrequencyFine;
        /// <summary>Detune 0–14, 7 = centre.</summary>
        public int Detune = 7;

        /// <summary>Copies every value from <paramref name="other"/> without allocating.</summary>
        public void CopyFrom(DX7Operator other)
        {
            for (var i = 0; i < 4; i++) { Rates[i] = other.Rates[i]; Levels[i] = other.Levels[i]; }
            BreakPoint = other.BreakPoint;
            LeftDepth = other.LeftDepth;
            RightDepth = other.RightDepth;
            LeftCurve = other.LeftCurve;
            RightCurve = other.RightCurve;
            RateScaling = other.RateScaling;
            AmpModSensitivity = other.AmpModSensitivity;
            VelocitySensitivity = other.VelocitySensitivity;
            OutputLevel = other.OutputLevel;
            FixedFrequency = other.FixedFrequency;
            FrequencyCoarse = other.FrequencyCoarse;
            FrequencyFine = other.FrequencyFine;
            Detune = other.Detune;
        }

        /// <summary>The frequency ratio in ratio mode (coarse 0 = 0.5, fine adds 1% of the coarse value per step).</summary>
        public double Ratio
        {
            get
            {
                var c = FrequencyCoarse == 0 ? 0.5 : FrequencyCoarse;
                return c * (1.0 + FrequencyFine / 100.0);
            }
        }

        /// <summary>The frequency in Hz in fixed mode: 10^(coarse mod 4) × 10^(fine/100).</summary>
        public double FixedHz => Math.Pow(10.0, (FrequencyCoarse & 3) + FrequencyFine / 100.0);

        /// <summary>A short human readable frequency description, e.g. "×1.41" or "440.0 Hz".</summary>
        public string FrequencyLabel =>
            FixedFrequency ? (FixedHz >= 1000 ? (FixedHz / 1000).ToString("0.000") + " kHz" : FixedHz.ToString("0.00") + " Hz")
                           : "×" + Ratio.ToString("0.00");
    }

    /// <summary>
    /// A complete DX7 voice (patch): six operators plus the global voice parameters. Every field
    /// holds the raw DX7 value with the same range as in the single-voice (VCED) SysEx format, so
    /// a patch round-trips bit-exactly through <see cref="DX7SysEx"/>.
    /// <para>Operators are indexed 0–5 for OP1–OP6 (note: SysEx data stores OP6 first).</para>
    /// <para>Not thread-safe: edit a patch on one thread, then hand it to the synth with
    /// <see cref="DX7Synthesizer.QueuePatch"/> or <see cref="DX7Synthesizer.QueueParameter"/>.</para>
    /// </summary>
    public sealed class DX7Patch
    {
        /// <summary>Number of operators.</summary>
        public const int OperatorCount = 6;

        /// <summary>The operators, index 0 = OP1 … 5 = OP6.</summary>
        public readonly DX7Operator[] Operators = new DX7Operator[OperatorCount];
        /// <summary>Pitch envelope rates 1–4, each 0–99.</summary>
        public int[] PitchRates = { 99, 99, 99, 99 };
        /// <summary>Pitch envelope levels 1–4, each 0–99 (50 = no pitch change).</summary>
        public int[] PitchLevels = { 50, 50, 50, 50 };
        /// <summary>Algorithm 0–31 as stored in SysEx (use <see cref="AlgorithmNumber"/> for 1–32).</summary>
        public int Algorithm;
        /// <summary>Operator feedback 0–7.</summary>
        public int Feedback;
        /// <summary>Oscillator key sync: true restarts every operator's phase on Note On.</summary>
        public bool OscillatorSync = true;
        /// <summary>LFO speed 0–99.</summary>
        public int LfoSpeed = 35;
        /// <summary>LFO delay 0–99.</summary>
        public int LfoDelay;
        /// <summary>LFO pitch modulation depth 0–99.</summary>
        public int LfoPitchModDepth;
        /// <summary>LFO amplitude modulation depth 0–99.</summary>
        public int LfoAmpModDepth;
        /// <summary>LFO key sync: true restarts the LFO on Note On.</summary>
        public bool LfoSync = true;
        /// <summary>LFO waveform.</summary>
        public DX7LfoWave LfoWave = DX7LfoWave.Triangle;
        /// <summary>Pitch modulation sensitivity 0–7.</summary>
        public int PitchModSensitivity = 3;
        /// <summary>Transpose 0–48, 24 = none (C3).</summary>
        public int Transpose = 24;

        /// <summary>The raw 10 name bytes as stored in SysEx (ASCII, space padded). Use <see cref="Name"/> for a string.</summary>
        public readonly byte[] NameBytes = new byte[10];

        /// <summary>Creates an "INIT VOICE": algorithm 1, only OP1 audible at output level 99.</summary>
        public DX7Patch()
        {
            for (var i = 0; i < OperatorCount; i++) Operators[i] = new DX7Operator();
            Operators[0].OutputLevel = 99;
            Name = "INIT VOICE";
        }

        /// <summary>Algorithm 1–32 (the number printed on the DX7's panel).</summary>
        public int AlgorithmNumber
        {
            get => Algorithm + 1;
            set => Algorithm = Math.Max(0, Math.Min(31, value - 1));
        }

        /// <summary>
        /// The voice name, up to 10 printable ASCII characters (trailing spaces trimmed on read,
        /// padded on write; other characters are replaced by spaces). Allocates; not for the audio thread.
        /// </summary>
        public string Name
        {
            get
            {
                var c = new char[10];
                for (var i = 0; i < 10; i++)
                {
                    var b = NameBytes[i];
                    c[i] = b >= 32 && b <= 126 ? (char)b : ' ';
                }
                return new string(c).TrimEnd();
            }
            set
            {
                var s = SanitizeName(value);
                for (var i = 0; i < 10; i++) NameBytes[i] = (byte)(i < s.Length ? s[i] : ' ');
            }
        }

        /// <summary>Returns a deep copy.</summary>
        public DX7Patch Clone()
        {
            var p = new DX7Patch();
            p.CopyFrom(this);
            return p;
        }

        /// <summary>Copies every value from <paramref name="other"/>. Does not allocate.</summary>
        public void CopyFrom(DX7Patch other)
        {
            for (var i = 0; i < OperatorCount; i++) Operators[i].CopyFrom(other.Operators[i]);
            for (var i = 0; i < 4; i++) { PitchRates[i] = other.PitchRates[i]; PitchLevels[i] = other.PitchLevels[i]; }
            Algorithm = other.Algorithm;
            Feedback = other.Feedback;
            OscillatorSync = other.OscillatorSync;
            LfoSpeed = other.LfoSpeed;
            LfoDelay = other.LfoDelay;
            LfoPitchModDepth = other.LfoPitchModDepth;
            LfoAmpModDepth = other.LfoAmpModDepth;
            LfoSync = other.LfoSync;
            LfoWave = other.LfoWave;
            PitchModSensitivity = other.PitchModSensitivity;
            Transpose = other.Transpose;
            for (var i = 0; i < 10; i++) NameBytes[i] = other.NameBytes[i];
        }

        /// <summary>Clamps every value into its legal range (tolerates garbage from real-world dumps).</summary>
        public void Clamp()
        {
            for (var i = 0; i < DX7Parameters.VoiceParameterCount; i++) SetParameter(i, GetParameter(i));
        }

        // ---- Generic parameter access by VCED parameter number ------------------------------

        /// <summary>
        /// Reads a voice parameter by its DX7 VCED parameter number 0–154 (see <see cref="DX7Parameters"/>).
        /// Name characters (145–154) return the ASCII code.
        /// </summary>
        public int GetParameter(int number)
        {
            if (number < 0) return 0;
            if (number < 126)
            {
                var op = Operators[5 - number / 21];
                var p = number % 21;
                switch (p)
                {
                    case 0: case 1: case 2: case 3: return op.Rates[p];
                    case 4: case 5: case 6: case 7: return op.Levels[p - 4];
                    case 8: return op.BreakPoint;
                    case 9: return op.LeftDepth;
                    case 10: return op.RightDepth;
                    case 11: return (int)op.LeftCurve;
                    case 12: return (int)op.RightCurve;
                    case 13: return op.RateScaling;
                    case 14: return op.AmpModSensitivity;
                    case 15: return op.VelocitySensitivity;
                    case 16: return op.OutputLevel;
                    case 17: return op.FixedFrequency ? 1 : 0;
                    case 18: return op.FrequencyCoarse;
                    case 19: return op.FrequencyFine;
                    default: return op.Detune;
                }
            }
            switch (number)
            {
                case 126: case 127: case 128: case 129: return PitchRates[number - 126];
                case 130: case 131: case 132: case 133: return PitchLevels[number - 130];
                case 134: return Algorithm;
                case 135: return Feedback;
                case 136: return OscillatorSync ? 1 : 0;
                case 137: return LfoSpeed;
                case 138: return LfoDelay;
                case 139: return LfoPitchModDepth;
                case 140: return LfoAmpModDepth;
                case 141: return LfoSync ? 1 : 0;
                case 142: return (int)LfoWave;
                case 143: return PitchModSensitivity;
                case 144: return Transpose;
            }
            if (number < 155) return NameBytes[number - 145];
            return 0;
        }

        /// <summary>
        /// Writes a voice parameter by its DX7 VCED parameter number 0–154, clamping the value into
        /// range. Returns false for an unknown parameter number. Does not allocate.
        /// </summary>
        public bool SetParameter(int number, int value)
        {
            if (number < 0 || number >= DX7Parameters.VoiceParameterCount) return false;
            var v = Math.Max(0, Math.Min(DX7Parameters.MaxValue(number), value));
            if (number < 126)
            {
                var op = Operators[5 - number / 21];
                var p = number % 21;
                switch (p)
                {
                    case 0: case 1: case 2: case 3: op.Rates[p] = v; break;
                    case 4: case 5: case 6: case 7: op.Levels[p - 4] = v; break;
                    case 8: op.BreakPoint = v; break;
                    case 9: op.LeftDepth = v; break;
                    case 10: op.RightDepth = v; break;
                    case 11: op.LeftCurve = (DX7ScalingCurve)v; break;
                    case 12: op.RightCurve = (DX7ScalingCurve)v; break;
                    case 13: op.RateScaling = v; break;
                    case 14: op.AmpModSensitivity = v; break;
                    case 15: op.VelocitySensitivity = v; break;
                    case 16: op.OutputLevel = v; break;
                    case 17: op.FixedFrequency = v != 0; break;
                    case 18: op.FrequencyCoarse = v; break;
                    case 19: op.FrequencyFine = v; break;
                    default: op.Detune = v; break;
                }
                return true;
            }
            switch (number)
            {
                case 126: case 127: case 128: case 129: PitchRates[number - 126] = v; return true;
                case 130: case 131: case 132: case 133: PitchLevels[number - 130] = v; return true;
                case 134: Algorithm = v; return true;
                case 135: Feedback = v; return true;
                case 136: OscillatorSync = v != 0; return true;
                case 137: LfoSpeed = v; return true;
                case 138: LfoDelay = v; return true;
                case 139: LfoPitchModDepth = v; return true;
                case 140: LfoAmpModDepth = v; return true;
                case 141: LfoSync = v != 0; return true;
                case 142: LfoWave = (DX7LfoWave)v; return true;
                case 143: PitchModSensitivity = v; return true;
                case 144: Transpose = v; return true;
            }
            NameBytes[number - 145] = (byte)v;
            return true;
        }

        /// <summary>Replaces anything outside printable ASCII with spaces, truncates to 10 characters and trims trailing spaces.</summary>
        public static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            var sb = new StringBuilder(10);
            for (var i = 0; i < name.Length && sb.Length < 10; i++)
            {
                var c = name[i];
                sb.Append(c >= 32 && c <= 126 ? c : ' ');
            }
            return sb.ToString().TrimEnd();
        }

        /// <inheritdoc />
        public override string ToString() => $"{Name} (alg {AlgorithmNumber}, fb {Feedback})";

        /// <summary>True if every parameter equals <paramref name="other"/>'s.</summary>
        public bool ContentEquals(DX7Patch other)
        {
            if (other == null) return false;
            for (var i = 0; i < DX7Parameters.VoiceParameterCount; i++)
                if (GetParameter(i) != other.GetParameter(i)) return false;
            return true;
        }
    }
}
