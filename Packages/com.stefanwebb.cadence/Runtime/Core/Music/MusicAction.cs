// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Music
{
    /// <summary>What a <see cref="MusicAction"/> does.</summary>
    public enum MusicActionType : byte
    {
        /// <summary>Nothing.</summary>
        None,
        /// <summary>Jump to a marker label in the current cue (sample-accurate when run from a marker).</summary>
        Jump,
        /// <summary>Switch to a cue right now, without consulting the transition table.</summary>
        PlayCue,
        /// <summary>Request a cue through the transition table (timing, bridge, entry point).</summary>
        RequestCue,
        /// <summary>Enable parts (channels): their notes play again from the next note.</summary>
        EnableParts,
        /// <summary>Disable parts: sounding notes are released and new notes are suppressed.</summary>
        DisableParts,
        /// <summary>Fade parts' volume multiplier to <see cref="MusicAction.Amount"/>.</summary>
        PartVolume,
        /// <summary>Transpose parts by <see cref="MusicAction.Value"/> semitones (relative to the written notes).</summary>
        PartTranspose,
        /// <summary>Change parts' instrument to GM program <see cref="MusicAction.Value"/> (−1 = back to the song's own).</summary>
        PartProgram,
        /// <summary>Transpose the whole song (drums excluded) by <see cref="MusicAction.Value"/> semitones.</summary>
        Transpose,
        /// <summary>Set a hook to <see cref="MusicAction.Value"/>.</summary>
        SetHook,
        /// <summary>Report <see cref="MusicAction.Target"/> to the game as a notification.</summary>
        Notify,
        /// <summary>Stop the music.</summary>
        Stop,
        /// <summary>Set the tempo multiplier to <see cref="MusicAction.Amount"/>.</summary>
        TempoScale,
    }

    /// <summary>
    /// One thing the interactive music engine can do: the "then" part of a hook or queued command. Plain
    /// value type; create with the factory methods. Marker scripts (see <see cref="MarkerScript"/>) compile
    /// to arrays of these.
    /// </summary>
    [Serializable]
    public struct MusicAction
    {
        /// <summary>Bit mask meaning "all 16 parts".</summary>
        public const int AllParts = 0xFFFF;

        /// <summary>What to do.</summary>
        public MusicActionType Type;

        /// <summary>Channel bit mask the action applies to (bit 0 = channel 0).</summary>
        public int Parts;

        /// <summary>Integer argument: semitones, program number or hook value.</summary>
        public int Value;

        /// <summary>Float argument: volume (0–1) or tempo multiplier.</summary>
        public float Amount;

        /// <summary>Fade length for <see cref="MusicActionType.PartVolume"/>.</summary>
        public double Duration;

        /// <summary>Unit of <see cref="Duration"/>.</summary>
        public MusicTimeUnit DurationUnit;

        /// <summary>Marker label, cue name, hook name or notification text.</summary>
        public string Target;

        /// <summary>Resolved hook index or cue id (−1 = unresolved). Filled in by the engine.</summary>
        public int TargetIndex;

        /// <summary>Resolved jump destination in ticks (−1 = look up <see cref="Target"/> at run time).</summary>
        public long TargetTick;

        private static MusicAction Make(MusicActionType type, int parts = 0, int value = 0, float amount = 0f, string target = null) =>
            new MusicAction { Type = type, Parts = parts, Value = value, Amount = amount, Target = target, TargetIndex = -1, TargetTick = -1 };

        /// <summary>Jump to the marker labelled <paramref name="markerLabel"/> in the current cue.</summary>
        public static MusicAction Jump(string markerLabel) => Make(MusicActionType.Jump, target: markerLabel);

        /// <summary>Switch to cue <paramref name="cueName"/> right now.</summary>
        public static MusicAction PlayCue(string cueName) => Make(MusicActionType.PlayCue, target: cueName);

        /// <summary>Request cue <paramref name="cueName"/> through the transition table.</summary>
        public static MusicAction RequestCue(string cueName) => Make(MusicActionType.RequestCue, target: cueName);

        /// <summary>Enable the parts in <paramref name="channelMask"/>.</summary>
        public static MusicAction EnableParts(int channelMask) => Make(MusicActionType.EnableParts, channelMask);

        /// <summary>Disable the parts in <paramref name="channelMask"/>.</summary>
        public static MusicAction DisableParts(int channelMask) => Make(MusicActionType.DisableParts, channelMask);

        /// <summary>Fade the parts in <paramref name="channelMask"/> to <paramref name="volume"/> over a duration.</summary>
        public static MusicAction PartVolume(int channelMask, float volume, double duration = 0, MusicTimeUnit unit = MusicTimeUnit.Seconds)
        {
            var a = Make(MusicActionType.PartVolume, channelMask, amount: volume);
            a.Duration = duration;
            a.DurationUnit = unit;
            return a;
        }

        /// <summary>Transpose the parts in <paramref name="channelMask"/> by <paramref name="semitones"/>.</summary>
        public static MusicAction PartTranspose(int channelMask, int semitones) => Make(MusicActionType.PartTranspose, channelMask, semitones);

        /// <summary>Set the parts' program (−1 = the song's own).</summary>
        public static MusicAction PartProgram(int channelMask, int program) => Make(MusicActionType.PartProgram, channelMask, program);

        /// <summary>Transpose the whole song.</summary>
        public static MusicAction Transpose(int semitones) => Make(MusicActionType.Transpose, value: semitones);

        /// <summary>Set hook <paramref name="hook"/> to <paramref name="value"/>.</summary>
        public static MusicAction SetHook(string hook, int value) => Make(MusicActionType.SetHook, value: value, target: hook);

        /// <summary>Send <paramref name="text"/> to the game.</summary>
        public static MusicAction Notify(string text) => Make(MusicActionType.Notify, target: text);

        /// <summary>Stop the music.</summary>
        public static MusicAction Stop() => Make(MusicActionType.Stop);

        /// <summary>Set the tempo multiplier.</summary>
        public static MusicAction TempoScale(float scale) => Make(MusicActionType.TempoScale, amount: scale);

        /// <summary>Bit mask for a single zero-based channel.</summary>
        public static int Part(int channel) => 1 << (channel & 15);

        /// <inheritdoc/>
        public override string ToString()
        {
            switch (Type)
            {
                case MusicActionType.Jump: return "jump:" + Target;
                case MusicActionType.PlayCue: return "cue:" + Target;
                case MusicActionType.RequestCue: return "goto:" + Target;
                case MusicActionType.EnableParts: return "enable:" + MaskToString(Parts);
                case MusicActionType.DisableParts: return "disable:" + MaskToString(Parts);
                case MusicActionType.PartVolume: return $"volume:{MaskToString(Parts)}={Amount:0.###}/{Duration:0.###}{UnitSuffix(DurationUnit)}";
                case MusicActionType.PartTranspose: return $"transpose:{MaskToString(Parts)}={Value:+0;-0;0}";
                case MusicActionType.PartProgram: return $"program:{MaskToString(Parts)}={Value}";
                case MusicActionType.Transpose: return $"transpose:song={Value:+0;-0;0}";
                case MusicActionType.SetHook: return $"sethook:{Target}={Value}";
                case MusicActionType.Notify: return "notify:" + Target;
                case MusicActionType.Stop: return "stop";
                case MusicActionType.TempoScale: return $"tempo:{Amount:0.###}";
                default: return "none";
            }
        }

        private static string UnitSuffix(MusicTimeUnit u) => u == MusicTimeUnit.Seconds ? "s" : u == MusicTimeUnit.Bars ? "bar" : "";

        /// <summary>Formats a channel mask as "all" or a comma-separated list of zero-based channels.</summary>
        public static string MaskToString(int mask)
        {
            if ((mask & AllParts) == AllParts) return "all";
            var sb = new System.Text.StringBuilder();
            for (var c = 0; c < 16; c++)
            {
                if ((mask & (1 << c)) == 0) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
