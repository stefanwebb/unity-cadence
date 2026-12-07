// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>Per-operator parameter offsets within a 21-parameter operator block of the VCED format.</summary>
    public enum DX7OperatorParam
    {
        /// <summary>EG rate 1 (0–99).</summary>
        Rate1 = 0,
        /// <summary>EG rate 2 (0–99).</summary>
        Rate2 = 1,
        /// <summary>EG rate 3 (0–99).</summary>
        Rate3 = 2,
        /// <summary>EG rate 4 (0–99).</summary>
        Rate4 = 3,
        /// <summary>EG level 1 (0–99).</summary>
        Level1 = 4,
        /// <summary>EG level 2 (0–99).</summary>
        Level2 = 5,
        /// <summary>EG level 3 (0–99).</summary>
        Level3 = 6,
        /// <summary>EG level 4 (0–99).</summary>
        Level4 = 7,
        /// <summary>Level scaling break point (0–99, 39 = C3).</summary>
        BreakPoint = 8,
        /// <summary>Level scaling left depth (0–99).</summary>
        LeftDepth = 9,
        /// <summary>Level scaling right depth (0–99).</summary>
        RightDepth = 10,
        /// <summary>Level scaling left curve (0–3).</summary>
        LeftCurve = 11,
        /// <summary>Level scaling right curve (0–3).</summary>
        RightCurve = 12,
        /// <summary>Keyboard rate scaling (0–7).</summary>
        RateScaling = 13,
        /// <summary>Amplitude modulation sensitivity (0–3).</summary>
        AmpModSensitivity = 14,
        /// <summary>Key velocity sensitivity (0–7).</summary>
        VelocitySensitivity = 15,
        /// <summary>Output level (0–99).</summary>
        OutputLevel = 16,
        /// <summary>Oscillator mode (0 = ratio, 1 = fixed).</summary>
        OscillatorMode = 17,
        /// <summary>Frequency coarse (0–31).</summary>
        FrequencyCoarse = 18,
        /// <summary>Frequency fine (0–99).</summary>
        FrequencyFine = 19,
        /// <summary>Detune (0–14, 7 = centre).</summary>
        Detune = 20,
    }

    /// <summary>
    /// DX7 parameter numbering and ranges. Voice parameters use the VCED numbering (0–155) of the
    /// single-voice dump and of voice parameter-change messages (group 0); function parameters
    /// use 64–77 of group 2.
    /// </summary>
    public static class DX7Parameters
    {
        /// <summary>Number of voice parameters stored in a single-voice dump (0–154).</summary>
        public const int VoiceParameterCount = 155;

        /// <summary>Voice parameter 155: operator on/off bit mask (bit 5 = OP1 … bit 0 = OP6). Parameter change only.</summary>
        public const int OperatorEnable = 155;

        /// <summary>First parameter number of the global (non-operator) voice parameters.</summary>
        public const int PitchRate1 = 126;
        /// <summary>Pitch EG level 1.</summary>
        public const int PitchLevel1 = 130;
        /// <summary>Algorithm (0–31).</summary>
        public const int Algorithm = 134;
        /// <summary>Feedback (0–7).</summary>
        public const int Feedback = 135;
        /// <summary>Oscillator key sync (0–1).</summary>
        public const int OscillatorSync = 136;
        /// <summary>LFO speed (0–99).</summary>
        public const int LfoSpeed = 137;
        /// <summary>LFO delay (0–99).</summary>
        public const int LfoDelay = 138;
        /// <summary>LFO pitch modulation depth (0–99).</summary>
        public const int LfoPitchModDepth = 139;
        /// <summary>LFO amplitude modulation depth (0–99).</summary>
        public const int LfoAmpModDepth = 140;
        /// <summary>LFO key sync (0–1).</summary>
        public const int LfoSync = 141;
        /// <summary>LFO waveform (0–5).</summary>
        public const int LfoWave = 142;
        /// <summary>Pitch modulation sensitivity (0–7).</summary>
        public const int PitchModSensitivity = 143;
        /// <summary>Transpose (0–48, 24 = C3).</summary>
        public const int Transpose = 144;
        /// <summary>First name character (145–154).</summary>
        public const int Name = 145;

        /// <summary>Function parameter: mono (1) / poly (0) mode.</summary>
        public const int FunctionMonoMode = 64;
        /// <summary>Function parameter: pitch bend range 0–12 semitones.</summary>
        public const int FunctionPitchBendRange = 65;
        /// <summary>Function parameter: pitch bend step 0–12.</summary>
        public const int FunctionPitchBendStep = 66;
        /// <summary>Function parameter: portamento mode (0 = retain/fingered, 1 = follow/full time).</summary>
        public const int FunctionPortamentoMode = 67;
        /// <summary>Function parameter: portamento glissando 0–1.</summary>
        public const int FunctionPortamentoGliss = 68;
        /// <summary>Function parameter: portamento time 0–99 (0 = off).</summary>
        public const int FunctionPortamentoTime = 69;
        /// <summary>Function parameter: mod wheel range 0–99.</summary>
        public const int FunctionModWheelRange = 70;
        /// <summary>Function parameter: mod wheel assign (bit 0 pitch, bit 1 amp, bit 2 EG bias).</summary>
        public const int FunctionModWheelAssign = 71;
        /// <summary>Function parameter: foot controller range 0–99.</summary>
        public const int FunctionFootRange = 72;
        /// <summary>Function parameter: foot controller assign.</summary>
        public const int FunctionFootAssign = 73;
        /// <summary>Function parameter: breath controller range 0–99.</summary>
        public const int FunctionBreathRange = 74;
        /// <summary>Function parameter: breath controller assign.</summary>
        public const int FunctionBreathAssign = 75;
        /// <summary>Function parameter: aftertouch range 0–99.</summary>
        public const int FunctionAftertouchRange = 76;
        /// <summary>Function parameter: aftertouch assign.</summary>
        public const int FunctionAftertouchAssign = 77;

        private static readonly string[] OperatorParamNames =
        {
            "EG Rate 1", "EG Rate 2", "EG Rate 3", "EG Rate 4",
            "EG Level 1", "EG Level 2", "EG Level 3", "EG Level 4",
            "Break Point", "Left Depth", "Right Depth", "Left Curve", "Right Curve",
            "Rate Scaling", "Amp Mod Sens", "Velocity Sens", "Output Level",
            "Osc Mode", "Freq Coarse", "Freq Fine", "Detune",
        };

        private static readonly int[] OperatorParamMax =
        {
            99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 3, 3, 7, 3, 7, 99, 1, 31, 99, 14,
        };

        private static readonly string[] GlobalParamNames =
        {
            "Pitch EG Rate 1", "Pitch EG Rate 2", "Pitch EG Rate 3", "Pitch EG Rate 4",
            "Pitch EG Level 1", "Pitch EG Level 2", "Pitch EG Level 3", "Pitch EG Level 4",
            "Algorithm", "Feedback", "Osc Key Sync", "LFO Speed", "LFO Delay", "LFO Pitch Mod Depth",
            "LFO Amp Mod Depth", "LFO Key Sync", "LFO Wave", "Pitch Mod Sens", "Transpose",
        };

        private static readonly int[] GlobalParamMax =
        {
            99, 99, 99, 99, 99, 99, 99, 99, 31, 7, 1, 99, 99, 99, 99, 1, 5, 7, 48,
        };

        /// <summary>The VCED parameter number of an operator parameter. <paramref name="op"/> is 0 (OP1) … 5 (OP6).</summary>
        public static int OperatorParameter(int op, DX7OperatorParam param) => (5 - op) * 21 + (int)param;

        /// <summary>Largest legal value of a voice parameter (0–155).</summary>
        public static int MaxValue(int number)
        {
            if (number < 0) return 0;
            if (number < 126) return OperatorParamMax[number % 21];
            if (number < 145) return GlobalParamMax[number - 126];
            if (number < 155) return 127;
            if (number == OperatorEnable) return 63;
            return 0;
        }

        /// <summary>Human-readable name of a voice parameter, e.g. "OP3 Output Level".</summary>
        public static string GetName(int number)
        {
            if (number < 0) return "?";
            if (number < 126) return "OP" + (6 - number / 21) + " " + OperatorParamNames[number % 21];
            if (number < 145) return GlobalParamNames[number - 126];
            if (number < 155) return "Name " + (number - 144);
            if (number == OperatorEnable) return "Operator On/Off";
            return "?";
        }

        /// <summary>Name of an operator parameter without the operator prefix.</summary>
        public static string GetName(DX7OperatorParam param) => OperatorParamNames[(int)param];

        /// <summary>Name of a level scaling curve, e.g. "-LIN".</summary>
        public static string CurveName(DX7ScalingCurve curve)
        {
            switch (curve)
            {
                case DX7ScalingCurve.NegativeLinear: return "-LIN";
                case DX7ScalingCurve.NegativeExponential: return "-EXP";
                case DX7ScalingCurve.PositiveExponential: return "+EXP";
                default: return "+LIN";
            }
        }

        /// <summary>Name of a break point value, e.g. 39 → "C3" (DX7 octave numbering, MIDI note = value + 21).</summary>
        public static string BreakPointName(int value)
        {
            var note = value + 21;
            string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
            return names[note % 12] + (note / 12 - 2);
        }

        /// <summary>Name of an LFO waveform.</summary>
        public static string LfoWaveName(DX7LfoWave wave)
        {
            switch (wave)
            {
                case DX7LfoWave.Triangle: return "Triangle";
                case DX7LfoWave.SawDown: return "Saw Down";
                case DX7LfoWave.SawUp: return "Saw Up";
                case DX7LfoWave.Square: return "Square";
                case DX7LfoWave.Sine: return "Sine";
                default: return "Sample & Hold";
            }
        }
    }
}
