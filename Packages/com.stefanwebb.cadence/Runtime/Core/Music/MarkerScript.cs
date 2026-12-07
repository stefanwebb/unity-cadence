// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace StefanWebb.Cadence.Music
{
    /// <summary>
    /// A parsed marker of an interactive cue: the iMUSE-style instructions written into a MIDI Marker (or Cue
    /// Point) meta event, or added to the cue from an asset.
    /// <para><b>Syntax.</b> Whitespace-separated tokens; keys are case-insensitive:</para>
    /// <list type="table">
    /// <item><term><c>NAME</c> or <c>label:NAME</c></term><description>The marker's label (the first bare word). Jump targets and command conditions refer to labels.</description></item>
    /// <item><term><c>decision</c> / <c>decision:GROUP</c></term><description>A decision point: transitions with timing NextDecisionPoint happen here (optionally only those asking for GROUP). <c>dp</c> is short for <c>decision</c>.</description></item>
    /// <item><term><c>hook:ID</c></term><description>Condition: the actions only run if hook ID is armed (non-zero).</description></item>
    /// <item><term><c>hook:ID=N</c></term><description>Condition: hook ID equals N.</description></item>
    /// <item><term><c>keep</c></term><description>Leave the hook armed after it fired (default: the hook is reset to 0 = consumed).</description></item>
    /// <item><term><c>jump:LABEL</c></term><description>Jump to the marker labelled LABEL (sample-accurate).</description></item>
    /// <item><term><c>cue:NAME</c></term><description>Switch to cue NAME right here.</description></item>
    /// <item><term><c>goto:NAME</c></term><description>Request cue NAME through the transition table (its timing and bridge apply).</description></item>
    /// <item><term><c>enable:PARTS</c> / <c>disable:PARTS</c></term><description>Turn parts on or off.</description></item>
    /// <item><term><c>volume:PARTS=V[/D]</c></term><description>Fade parts to V (0–1 or 0%–100%) over D (beats; suffix <c>s</c> = seconds, <c>bar</c> = bars). Example: <c>volume:strings=0.8/2bar</c>.</description></item>
    /// <item><term><c>transpose:PARTS=±N</c></term><description>Transpose parts by N semitones. <c>transpose:song=N</c> transposes the whole song.</description></item>
    /// <item><term><c>program:PARTS=N</c></term><description>Change parts to GM program N (0–127); <c>-1</c> restores the song's program.</description></item>
    /// <item><term><c>sethook:ID=N</c></term><description>Set another hook.</description></item>
    /// <item><term><c>tempo:X</c></term><description>Set the tempo multiplier.</description></item>
    /// <item><term><c>notify:TEXT</c></term><description>Send TEXT to the game.</description></item>
    /// <item><term><c>stop</c></term><description>Stop the music.</description></item>
    /// </list>
    /// <para>PARTS: <c>all</c>, zero-based channel numbers (<c>3</c>, <c>3,4</c>, <c>0-5</c>), or part names defined by the
    /// cue's owner (e.g. <c>strings</c>). For <c>transpose</c>, <c>all</c> excludes the drum channel 9.
    /// Without a <c>hook:</c> token the actions run every time the marker is reached. <c>loopStart</c>/<c>loopEnd</c>
    /// markers are handled by the sequencer and ignored here.</para>
    /// <example>
    /// <code>
    /// "A decision"                          // label A, a decision point
    /// "B1 hook:combat jump:battle_intro"    // when hook "combat" is armed, jump to the label "battle_intro"
    /// "verse2 hook:sailor=1 keep enable:5"  // while hook sailor == 1, part 5 plays from here on
    /// "end decision:exit goto:Market"       // ask for the Market cue (transition table applies)
    /// </code>
    /// </example>
    /// </summary>
    public sealed class MarkerScript
    {
        /// <summary>Hook value meaning "any non-zero value".</summary>
        public const int AnyValue = int.MinValue;

        private static readonly char[] Whitespace = { ' ', '\t', '\r', '\n' };

        /// <summary>The original marker text.</summary>
        public string Text { get; private set; }

        /// <summary>The label (first bare word or <c>label:</c>), or null.</summary>
        public string Label { get; private set; }

        /// <summary>True if this marker is a decision point.</summary>
        public bool IsDecisionPoint { get; private set; }

        /// <summary>The decision point's group (from <c>decision:GROUP</c>), or null.</summary>
        public string DecisionGroup { get; private set; }

        /// <summary>The hook condition's id, or null if the actions are unconditional.</summary>
        public string HookName { get; private set; }

        /// <summary>The value the hook must have, or <see cref="AnyValue"/>.</summary>
        public int HookValue { get; private set; } = AnyValue;

        /// <summary>Resolved hook index in a <see cref="MusicHookTable"/> (−1 if none / unresolved).</summary>
        public int HookIndex { get; internal set; } = -1;

        /// <summary>True if the hook stays armed after firing.</summary>
        public bool KeepHook { get; private set; }

        /// <summary>True if this is a <c>loopStart</c>/<c>loopEnd</c> marker.</summary>
        public bool IsLoopMarker { get; private set; }

        /// <summary>The actions, in order.</summary>
        public MusicAction[] Actions { get; internal set; } = Array.Empty<MusicAction>();

        /// <summary>Problems found while parsing (unknown tokens, bad values). Empty when valid.</summary>
        public IReadOnlyList<string> Errors => _errors;

        /// <summary>True if the marker has a hook condition.</summary>
        public bool HasHook => HookName != null;

        /// <summary>True if the marker does anything beyond being a label.</summary>
        public bool IsInteractive => IsDecisionPoint || HasHook || Actions.Length > 0;

        private readonly List<string> _errors = new List<string>();

        /// <summary>
        /// Parses marker text. <paramref name="partResolver"/> maps part names to channel masks (return −1 if
        /// unknown); numbers and "all" always work. Never throws; problems are listed in <see cref="Errors"/>.
        /// </summary>
        public static MarkerScript Parse(string text, Func<string, int> partResolver = null)
        {
            var s = new MarkerScript { Text = text ?? string.Empty };
            if (string.IsNullOrWhiteSpace(text)) return s;
            var norm = Midi.MidiSequence.NormalizeLoopName(text.Trim());
            if (norm == "loopstart" || norm == "loopend")
            {
                s.IsLoopMarker = true;
                s.Label = text.Trim();
                return s;
            }

            var actions = new List<MusicAction>();
            foreach (var token in text.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = token.IndexOf(':');
                var key = (colon < 0 ? token : token.Substring(0, colon)).ToLowerInvariant();
                var value = colon < 0 ? null : token.Substring(colon + 1);
                switch (key)
                {
                    case "label":
                        if (string.IsNullOrEmpty(value)) s.Error(token, "missing label"); else s.Label = value;
                        break;
                    case "decision":
                    case "dp":
                        s.IsDecisionPoint = true;
                        if (!string.IsNullOrEmpty(value)) s.DecisionGroup = value;
                        break;
                    case "hook":
                        s.ParseHook(token, value);
                        break;
                    case "keep":
                        s.KeepHook = true;
                        break;
                    case "jump":
                        if (string.IsNullOrEmpty(value)) s.Error(token, "missing marker label"); else actions.Add(MusicAction.Jump(value));
                        break;
                    case "cue":
                        if (string.IsNullOrEmpty(value)) s.Error(token, "missing cue name"); else actions.Add(MusicAction.PlayCue(value));
                        break;
                    case "goto":
                        if (string.IsNullOrEmpty(value)) s.Error(token, "missing cue name"); else actions.Add(MusicAction.RequestCue(value));
                        break;
                    case "enable":
                    case "disable":
                    {
                        var mask = ParseParts(value, partResolver, false);
                        if (mask <= 0) s.Error(token, "unknown parts");
                        else actions.Add(key == "enable" ? MusicAction.EnableParts(mask) : MusicAction.DisableParts(mask));
                        break;
                    }
                    case "volume":
                        s.ParseVolume(token, value, partResolver, actions);
                        break;
                    case "transpose":
                        s.ParseTranspose(token, value, partResolver, actions);
                        break;
                    case "program":
                    {
                        if (!SplitAssignment(value, out var parts, out var arg) || !int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out var prg) || prg < -1 || prg > 127)
                        {
                            s.Error(token, "expected program:PARTS=N (N = 0-127 or -1)");
                            break;
                        }
                        var mask = ParseParts(parts, partResolver, false);
                        if (mask <= 0) s.Error(token, "unknown parts"); else actions.Add(MusicAction.PartProgram(mask, prg));
                        break;
                    }
                    case "sethook":
                    {
                        if (!SplitAssignment(value, out var hook, out var arg) || !int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hv))
                        {
                            s.Error(token, "expected sethook:ID=N");
                            break;
                        }
                        actions.Add(MusicAction.SetHook(hook, hv));
                        break;
                    }
                    case "tempo":
                    {
                        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) || t <= 0f)
                        {
                            s.Error(token, "expected tempo:X with X > 0");
                            break;
                        }
                        actions.Add(MusicAction.TempoScale(t));
                        break;
                    }
                    case "notify":
                        actions.Add(MusicAction.Notify(string.IsNullOrEmpty(value) ? s.Label ?? "notify" : value));
                        break;
                    case "stop":
                        actions.Add(MusicAction.Stop());
                        break;
                    default:
                        if (colon >= 0) s.Error(token, "unknown keyword '" + key + "'");
                        else if (s.Label == null) s.Label = token;
                        else s.Error(token, "extra word (labels are one word; use '_' instead of spaces)");
                        break;
                }
            }
            s.Actions = actions.ToArray();
            if (s.KeepHook && !s.HasHook) s.Error("keep", "'keep' without a hook");
            return s;
        }

        /// <summary>
        /// Parses a parts list: "all", zero-based channels ("3", "3,4", "0-5") and names known to
        /// <paramref name="resolver"/>. Returns the channel mask, or −1 if any item is unknown.
        /// With <paramref name="excludeDrums"/>, "all" leaves out channel 9.
        /// </summary>
        public static int ParseParts(string parts, Func<string, int> resolver, bool excludeDrums)
        {
            if (string.IsNullOrEmpty(parts)) return -1;
            var mask = 0;
            foreach (var raw in parts.Split(','))
            {
                var p = raw.Trim();
                if (p.Length == 0) continue;
                if (string.Equals(p, "all", StringComparison.OrdinalIgnoreCase))
                {
                    mask |= excludeDrums ? MusicAction.AllParts & ~(1 << 9) : MusicAction.AllParts;
                    continue;
                }
                var dash = p.IndexOf('-', 1);
                if (dash > 0 && int.TryParse(p.Substring(0, dash), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a)
                             && int.TryParse(p.Substring(dash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
                {
                    if (a < 0 || b > 15 || a > b) return -1;
                    for (var c = a; c <= b; c++) mask |= 1 << c;
                    continue;
                }
                if (int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ch))
                {
                    if (ch < 0 || ch > 15) return -1;
                    mask |= 1 << ch;
                    continue;
                }
                var m = resolver != null ? resolver(p) : -1;
                if (m <= 0) return -1;
                mask |= m;
            }
            return mask == 0 ? -1 : mask;
        }

        private void ParseHook(string token, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                Error(token, "missing hook id");
                return;
            }
            var eq = value.IndexOf('=');
            if (eq < 0)
            {
                HookName = value;
                HookValue = AnyValue;
                return;
            }
            HookName = value.Substring(0, eq);
            if (HookName.Length == 0) Error(token, "missing hook id");
            if (!int.TryParse(value.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            {
                Error(token, "hook value must be an integer");
                return;
            }
            HookValue = v;
        }

        private void ParseVolume(string token, string value, Func<string, int> resolver, List<MusicAction> actions)
        {
            if (!SplitAssignment(value, out var parts, out var arg))
            {
                Error(token, "expected volume:PARTS=V[/duration]");
                return;
            }
            var mask = ParseParts(parts, resolver, false);
            if (mask <= 0)
            {
                Error(token, "unknown parts");
                return;
            }
            double duration = 0;
            var unit = MusicTimeUnit.Beats;
            var slash = arg.IndexOf('/');
            if (slash >= 0)
            {
                var d = arg.Substring(slash + 1).Trim().ToLowerInvariant();
                arg = arg.Substring(0, slash);
                if (d.EndsWith("bars")) { unit = MusicTimeUnit.Bars; d = d.Substring(0, d.Length - 4); }
                else if (d.EndsWith("bar")) { unit = MusicTimeUnit.Bars; d = d.Substring(0, d.Length - 3); }
                else if (d.EndsWith("s")) { unit = MusicTimeUnit.Seconds; d = d.Substring(0, d.Length - 1); }
                else if (d.EndsWith("b")) d = d.Substring(0, d.Length - 1);
                if (!double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out duration) || duration < 0)
                {
                    Error(token, "bad fade duration");
                    return;
                }
            }
            var percent = arg.EndsWith("%");
            if (percent) arg = arg.Substring(0, arg.Length - 1);
            if (!float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var vol))
            {
                Error(token, "bad volume");
                return;
            }
            if (percent) vol /= 100f;
            if (vol < 0f || vol > 1f)
            {
                Error(token, "volume must be 0-1 (or 0%-100%)");
                return;
            }
            actions.Add(MusicAction.PartVolume(mask, vol, duration, unit));
        }

        private void ParseTranspose(string token, string value, Func<string, int> resolver, List<MusicAction> actions)
        {
            if (!SplitAssignment(value, out var parts, out var arg) || !int.TryParse(arg.TrimStart('+'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var semis)
                || semis < -48 || semis > 48)
            {
                Error(token, "expected transpose:PARTS=±N (N up to 48)");
                return;
            }
            if (string.Equals(parts, "song", StringComparison.OrdinalIgnoreCase))
            {
                actions.Add(MusicAction.Transpose(semis));
                return;
            }
            var mask = ParseParts(parts, resolver, true);
            if (mask <= 0) Error(token, "unknown parts");
            else actions.Add(MusicAction.PartTranspose(mask, semis));
        }

        private static bool SplitAssignment(string value, out string left, out string right)
        {
            left = right = null;
            if (string.IsNullOrEmpty(value)) return false;
            var eq = value.IndexOf('=');
            if (eq <= 0 || eq == value.Length - 1) return false;
            left = value.Substring(0, eq);
            right = value.Substring(eq + 1);
            return true;
        }

        private void Error(string token, string message) => _errors.Add($"'{token}': {message}");

        /// <inheritdoc/>
        public override string ToString() => Text;
    }
}
