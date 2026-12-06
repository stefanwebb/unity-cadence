// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>Describes one partial parameter: its byte offset, range and how it is displayed.</summary>
    public readonly struct MT32ParameterInfo
    {
        /// <summary>Section of the partial, e.g. "WG", "TVF ENV".</summary>
        public readonly string Group;
        /// <summary>Parameter name as shown on an editor, e.g. "Cutoff".</summary>
        public readonly string Name;
        /// <summary>Byte offset within the 58 partial bytes.</summary>
        public readonly int Offset;
        /// <summary>Maximum raw value (minimum is 0).</summary>
        public readonly int Max;
        /// <summary>Added to the raw value for display (e.g. −50 for ±50 parameters).</summary>
        public readonly int DisplayOffset;

        /// <summary>Creates a descriptor.</summary>
        public MT32ParameterInfo(string group, string name, int offset, int max, int displayOffset = 0)
        {
            Group = group;
            Name = name;
            Offset = offset;
            Max = max;
            DisplayOffset = displayOffset;
        }
    }

    /// <summary>Metadata for building editors of MT-32 timbres.</summary>
    public static class MT32Parameters
    {
        /// <summary>All 58 partial parameters in layout order.</summary>
        public static readonly MT32ParameterInfo[] Partial =
        {
            new MT32ParameterInfo("WG", "Pitch Coarse", MT32PartialOffset.PitchCoarse, 96, -36),
            new MT32ParameterInfo("WG", "Pitch Fine", MT32PartialOffset.PitchFine, 100, -50),
            new MT32ParameterInfo("WG", "Pitch Key Follow", MT32PartialOffset.PitchKeyFollow, 16),
            new MT32ParameterInfo("WG", "Bender Switch", MT32PartialOffset.BenderSwitch, 1),
            new MT32ParameterInfo("WG", "Waveform (bit0 saw)", MT32PartialOffset.Waveform, 3),
            new MT32ParameterInfo("WG", "PCM Wave", MT32PartialOffset.PcmWave, 127),
            new MT32ParameterInfo("WG", "Pulse Width", MT32PartialOffset.PulseWidth, 100),
            new MT32ParameterInfo("WG", "PW Velocity Sens", MT32PartialOffset.PulseWidthVelocitySens, 14, -7),
            new MT32ParameterInfo("P-ENV", "Depth", MT32PartialOffset.PEnvDepth, 10),
            new MT32ParameterInfo("P-ENV", "Velocity Sens", MT32PartialOffset.PEnvVelocitySens, 3),
            new MT32ParameterInfo("P-ENV", "Time Key Follow", MT32PartialOffset.PEnvTimeKeyFollow, 4),
            new MT32ParameterInfo("P-ENV", "Time 1", MT32PartialOffset.PEnvTime1, 100),
            new MT32ParameterInfo("P-ENV", "Time 2", MT32PartialOffset.PEnvTime1 + 1, 100),
            new MT32ParameterInfo("P-ENV", "Time 3", MT32PartialOffset.PEnvTime1 + 2, 100),
            new MT32ParameterInfo("P-ENV", "Time 4", MT32PartialOffset.PEnvTime1 + 3, 100),
            new MT32ParameterInfo("P-ENV", "Level 0", MT32PartialOffset.PEnvLevel0, 100, -50),
            new MT32ParameterInfo("P-ENV", "Level 1", MT32PartialOffset.PEnvLevel0 + 1, 100, -50),
            new MT32ParameterInfo("P-ENV", "Level 2", MT32PartialOffset.PEnvLevel0 + 2, 100, -50),
            new MT32ParameterInfo("P-ENV", "Sustain Level", MT32PartialOffset.PEnvSustain, 100, -50),
            new MT32ParameterInfo("P-ENV", "End Level", MT32PartialOffset.PEnvEnd, 100, -50),
            new MT32ParameterInfo("P-LFO", "Rate", MT32PartialOffset.LfoRate, 100),
            new MT32ParameterInfo("P-LFO", "Depth", MT32PartialOffset.LfoDepth, 100),
            new MT32ParameterInfo("P-LFO", "Mod Sens", MT32PartialOffset.LfoModSens, 100),
            new MT32ParameterInfo("TVF", "Cutoff", MT32PartialOffset.TvfCutoff, 100),
            new MT32ParameterInfo("TVF", "Resonance", MT32PartialOffset.TvfResonance, 30),
            new MT32ParameterInfo("TVF", "Key Follow", MT32PartialOffset.TvfKeyFollow, 14),
            new MT32ParameterInfo("TVF", "Bias Point", MT32PartialOffset.TvfBiasPoint, 127),
            new MT32ParameterInfo("TVF", "Bias Level", MT32PartialOffset.TvfBiasLevel, 14, -7),
            new MT32ParameterInfo("TVF ENV", "Depth", MT32PartialOffset.TvfEnvDepth, 100),
            new MT32ParameterInfo("TVF ENV", "Velocity Sens", MT32PartialOffset.TvfEnvVelocitySens, 100),
            new MT32ParameterInfo("TVF ENV", "Depth Key Follow", MT32PartialOffset.TvfEnvDepthKeyFollow, 4),
            new MT32ParameterInfo("TVF ENV", "Time Key Follow", MT32PartialOffset.TvfEnvTimeKeyFollow, 4),
            new MT32ParameterInfo("TVF ENV", "Time 1", MT32PartialOffset.TvfEnvTime1, 100),
            new MT32ParameterInfo("TVF ENV", "Time 2", MT32PartialOffset.TvfEnvTime1 + 1, 100),
            new MT32ParameterInfo("TVF ENV", "Time 3", MT32PartialOffset.TvfEnvTime1 + 2, 100),
            new MT32ParameterInfo("TVF ENV", "Time 4", MT32PartialOffset.TvfEnvTime1 + 3, 100),
            new MT32ParameterInfo("TVF ENV", "Time 5", MT32PartialOffset.TvfEnvTime1 + 4, 100),
            new MT32ParameterInfo("TVF ENV", "Level 1", MT32PartialOffset.TvfEnvLevel1, 100),
            new MT32ParameterInfo("TVF ENV", "Level 2", MT32PartialOffset.TvfEnvLevel1 + 1, 100),
            new MT32ParameterInfo("TVF ENV", "Level 3", MT32PartialOffset.TvfEnvLevel1 + 2, 100),
            new MT32ParameterInfo("TVF ENV", "Sustain Level", MT32PartialOffset.TvfEnvSustain, 100),
            new MT32ParameterInfo("TVA", "Level", MT32PartialOffset.TvaLevel, 100),
            new MT32ParameterInfo("TVA", "Velocity Sens", MT32PartialOffset.TvaVelocitySens, 100, -50),
            new MT32ParameterInfo("TVA", "Bias Point 1", MT32PartialOffset.TvaBiasPoint1, 127),
            new MT32ParameterInfo("TVA", "Bias Level 1", MT32PartialOffset.TvaBiasLevel1, 12, -12),
            new MT32ParameterInfo("TVA", "Bias Point 2", MT32PartialOffset.TvaBiasPoint2, 127),
            new MT32ParameterInfo("TVA", "Bias Level 2", MT32PartialOffset.TvaBiasLevel2, 12, -12),
            new MT32ParameterInfo("TVA ENV", "Time Key Follow", MT32PartialOffset.TvaEnvTimeKeyFollow, 4),
            new MT32ParameterInfo("TVA ENV", "Time Velocity Follow", MT32PartialOffset.TvaEnvTimeVelocityFollow, 4),
            new MT32ParameterInfo("TVA ENV", "Time 1", MT32PartialOffset.TvaEnvTime1, 100),
            new MT32ParameterInfo("TVA ENV", "Time 2", MT32PartialOffset.TvaEnvTime1 + 1, 100),
            new MT32ParameterInfo("TVA ENV", "Time 3", MT32PartialOffset.TvaEnvTime1 + 2, 100),
            new MT32ParameterInfo("TVA ENV", "Time 4", MT32PartialOffset.TvaEnvTime1 + 3, 100),
            new MT32ParameterInfo("TVA ENV", "Time 5", MT32PartialOffset.TvaEnvTime1 + 4, 100),
            new MT32ParameterInfo("TVA ENV", "Level 1", MT32PartialOffset.TvaEnvLevel1, 100),
            new MT32ParameterInfo("TVA ENV", "Level 2", MT32PartialOffset.TvaEnvLevel1 + 1, 100),
            new MT32ParameterInfo("TVA ENV", "Level 3", MT32PartialOffset.TvaEnvLevel1 + 2, 100),
            new MT32ParameterInfo("TVA ENV", "Sustain Level", MT32PartialOffset.TvaEnvSustain, 100),
        };

        /// <summary>Display names of the pitch key follow values (index 0–16).</summary>
        public static readonly string[] PitchKeyFollowNames =
            { "-1", "-1/2", "-1/4", "0", "1/8", "1/4", "3/8", "1/2", "5/8", "3/4", "7/8", "1", "5/4", "3/2", "2", "s1", "s2" };

        /// <summary>Display names of the TVF key follow values (index 0–14).</summary>
        public static readonly string[] FilterKeyFollowNames =
            { "-1", "-1/2", "-1/4", "0", "1/8", "1/4", "3/8", "1/2", "5/8", "3/4", "7/8", "1", "5/4", "3/2", "2" };

        /// <summary>Formats a bias point byte, e.g. "&lt;C4" (below) or "&gt;A1" (above).</summary>
        public static string FormatBiasPoint(int value)
        {
            var key = 33 + (value & 63);
            return (value >= 64 ? ">" : "<") + Midi.MidiNote.ToName(key);
        }

        /// <summary>Formats a panpot 0–14 (0 = right) as "R7".."C".."L7".</summary>
        public static string FormatPan(int panpot)
        {
            if (panpot == 7) return "C";
            return panpot < 7 ? "R" + (7 - panpot) : "L" + (panpot - 7);
        }
    }
}
