// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Sound.Synths.LA
{
    /// <summary>Describes one partial parameter: its byte offset, range and how it is displayed.</summary>
    public readonly struct LAParameterInfo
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
        public LAParameterInfo(string group, string name, int offset, int max, int displayOffset = 0)
        {
            Group = group;
            Name = name;
            Offset = offset;
            Max = max;
            DisplayOffset = displayOffset;
        }
    }

    /// <summary>Metadata for building editors of MT-32 timbres.</summary>
    public static class LAParameters
    {
        /// <summary>All 58 partial parameters in layout order.</summary>
        public static readonly LAParameterInfo[] Partial =
        {
            new LAParameterInfo("WG", "Pitch Coarse", LAPartialOffset.PitchCoarse, 96, -36),
            new LAParameterInfo("WG", "Pitch Fine", LAPartialOffset.PitchFine, 100, -50),
            new LAParameterInfo("WG", "Pitch Key Follow", LAPartialOffset.PitchKeyFollow, 16),
            new LAParameterInfo("WG", "Bender Switch", LAPartialOffset.BenderSwitch, 1),
            new LAParameterInfo("WG", "Waveform (bit0 saw)", LAPartialOffset.Waveform, 3),
            new LAParameterInfo("WG", "PCM Wave", LAPartialOffset.PcmWave, 127),
            new LAParameterInfo("WG", "Pulse Width", LAPartialOffset.PulseWidth, 100),
            new LAParameterInfo("WG", "PW Velocity Sens", LAPartialOffset.PulseWidthVelocitySens, 14, -7),
            new LAParameterInfo("P-ENV", "Depth", LAPartialOffset.PEnvDepth, 10),
            new LAParameterInfo("P-ENV", "Velocity Sens", LAPartialOffset.PEnvVelocitySens, 3),
            new LAParameterInfo("P-ENV", "Time Key Follow", LAPartialOffset.PEnvTimeKeyFollow, 4),
            new LAParameterInfo("P-ENV", "Time 1", LAPartialOffset.PEnvTime1, 100),
            new LAParameterInfo("P-ENV", "Time 2", LAPartialOffset.PEnvTime1 + 1, 100),
            new LAParameterInfo("P-ENV", "Time 3", LAPartialOffset.PEnvTime1 + 2, 100),
            new LAParameterInfo("P-ENV", "Time 4", LAPartialOffset.PEnvTime1 + 3, 100),
            new LAParameterInfo("P-ENV", "Level 0", LAPartialOffset.PEnvLevel0, 100, -50),
            new LAParameterInfo("P-ENV", "Level 1", LAPartialOffset.PEnvLevel0 + 1, 100, -50),
            new LAParameterInfo("P-ENV", "Level 2", LAPartialOffset.PEnvLevel0 + 2, 100, -50),
            new LAParameterInfo("P-ENV", "Sustain Level", LAPartialOffset.PEnvSustain, 100, -50),
            new LAParameterInfo("P-ENV", "End Level", LAPartialOffset.PEnvEnd, 100, -50),
            new LAParameterInfo("P-LFO", "Rate", LAPartialOffset.LfoRate, 100),
            new LAParameterInfo("P-LFO", "Depth", LAPartialOffset.LfoDepth, 100),
            new LAParameterInfo("P-LFO", "Mod Sens", LAPartialOffset.LfoModSens, 100),
            new LAParameterInfo("TVF", "Cutoff", LAPartialOffset.TvfCutoff, 100),
            new LAParameterInfo("TVF", "Resonance", LAPartialOffset.TvfResonance, 30),
            new LAParameterInfo("TVF", "Key Follow", LAPartialOffset.TvfKeyFollow, 14),
            new LAParameterInfo("TVF", "Bias Point", LAPartialOffset.TvfBiasPoint, 127),
            new LAParameterInfo("TVF", "Bias Level", LAPartialOffset.TvfBiasLevel, 14, -7),
            new LAParameterInfo("TVF ENV", "Depth", LAPartialOffset.TvfEnvDepth, 100),
            new LAParameterInfo("TVF ENV", "Velocity Sens", LAPartialOffset.TvfEnvVelocitySens, 100),
            new LAParameterInfo("TVF ENV", "Depth Key Follow", LAPartialOffset.TvfEnvDepthKeyFollow, 4),
            new LAParameterInfo("TVF ENV", "Time Key Follow", LAPartialOffset.TvfEnvTimeKeyFollow, 4),
            new LAParameterInfo("TVF ENV", "Time 1", LAPartialOffset.TvfEnvTime1, 100),
            new LAParameterInfo("TVF ENV", "Time 2", LAPartialOffset.TvfEnvTime1 + 1, 100),
            new LAParameterInfo("TVF ENV", "Time 3", LAPartialOffset.TvfEnvTime1 + 2, 100),
            new LAParameterInfo("TVF ENV", "Time 4", LAPartialOffset.TvfEnvTime1 + 3, 100),
            new LAParameterInfo("TVF ENV", "Time 5", LAPartialOffset.TvfEnvTime1 + 4, 100),
            new LAParameterInfo("TVF ENV", "Level 1", LAPartialOffset.TvfEnvLevel1, 100),
            new LAParameterInfo("TVF ENV", "Level 2", LAPartialOffset.TvfEnvLevel1 + 1, 100),
            new LAParameterInfo("TVF ENV", "Level 3", LAPartialOffset.TvfEnvLevel1 + 2, 100),
            new LAParameterInfo("TVF ENV", "Sustain Level", LAPartialOffset.TvfEnvSustain, 100),
            new LAParameterInfo("TVA", "Level", LAPartialOffset.TvaLevel, 100),
            new LAParameterInfo("TVA", "Velocity Sens", LAPartialOffset.TvaVelocitySens, 100, -50),
            new LAParameterInfo("TVA", "Bias Point 1", LAPartialOffset.TvaBiasPoint1, 127),
            new LAParameterInfo("TVA", "Bias Level 1", LAPartialOffset.TvaBiasLevel1, 12, -12),
            new LAParameterInfo("TVA", "Bias Point 2", LAPartialOffset.TvaBiasPoint2, 127),
            new LAParameterInfo("TVA", "Bias Level 2", LAPartialOffset.TvaBiasLevel2, 12, -12),
            new LAParameterInfo("TVA ENV", "Time Key Follow", LAPartialOffset.TvaEnvTimeKeyFollow, 4),
            new LAParameterInfo("TVA ENV", "Time Velocity Follow", LAPartialOffset.TvaEnvTimeVelocityFollow, 4),
            new LAParameterInfo("TVA ENV", "Time 1", LAPartialOffset.TvaEnvTime1, 100),
            new LAParameterInfo("TVA ENV", "Time 2", LAPartialOffset.TvaEnvTime1 + 1, 100),
            new LAParameterInfo("TVA ENV", "Time 3", LAPartialOffset.TvaEnvTime1 + 2, 100),
            new LAParameterInfo("TVA ENV", "Time 4", LAPartialOffset.TvaEnvTime1 + 3, 100),
            new LAParameterInfo("TVA ENV", "Time 5", LAPartialOffset.TvaEnvTime1 + 4, 100),
            new LAParameterInfo("TVA ENV", "Level 1", LAPartialOffset.TvaEnvLevel1, 100),
            new LAParameterInfo("TVA ENV", "Level 2", LAPartialOffset.TvaEnvLevel1 + 1, 100),
            new LAParameterInfo("TVA ENV", "Level 3", LAPartialOffset.TvaEnvLevel1 + 2, 100),
            new LAParameterInfo("TVA ENV", "Sustain Level", LAPartialOffset.TvaEnvSustain, 100),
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
