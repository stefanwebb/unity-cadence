// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Music
{
    /// <summary>When a queued <see cref="MusicCommand"/> runs.</summary>
    public enum MusicCommandCondition
    {
        /// <summary>When a marker with the given label (or text) is reached.</summary>
        Marker,
        /// <summary>At the next decision point.</summary>
        DecisionPoint,
        /// <summary>At the next beat.</summary>
        NextBeat,
        /// <summary>At the next bar line.</summary>
        NextBar,
        /// <summary>When the current cue loops or ends.</summary>
        CueEnd,
        /// <summary>As soon as the command reaches the audio thread.</summary>
        Now,
    }

    /// <summary>
    /// An entry of the interactive music command queue: "when X happens in the music, do these actions",
    /// e.g. "when marker <c>end_A</c> plays, start cue Market" or "at the next bar, fade part 3 out". Commands
    /// run sample-accurately on the audio thread and are removed after running unless <see cref="Repeat"/>.
    /// </summary>
    public sealed class MusicCommand
    {
        /// <summary>Identifier (for cancelling and for notifications). May be null.</summary>
        public string Id;

        /// <summary>When the command runs.</summary>
        public MusicCommandCondition When = MusicCommandCondition.Marker;

        /// <summary>For <see cref="MusicCommandCondition.Marker"/>: the marker label or text (case-insensitive).
        /// For <see cref="MusicCommandCondition.DecisionPoint"/>: optional decision group.</summary>
        public string Marker;

        /// <summary>What to do.</summary>
        public MusicAction[] Actions = Array.Empty<MusicAction>();

        /// <summary>Keep the command queued after it ran.</summary>
        public bool Repeat;

        /// <summary>Creates an empty command.</summary>
        public MusicCommand() { }

        /// <summary>Creates a command.</summary>
        public MusicCommand(string id, MusicCommandCondition when, string marker, params MusicAction[] actions)
        {
            Id = id;
            When = when;
            Marker = marker;
            Actions = actions ?? Array.Empty<MusicAction>();
        }

        /// <summary>"When marker <paramref name="marker"/> plays, do <paramref name="actions"/>."</summary>
        public static MusicCommand OnMarker(string marker, params MusicAction[] actions) =>
            new MusicCommand(null, MusicCommandCondition.Marker, marker, actions);

        /// <summary>"At the next bar, do <paramref name="actions"/>."</summary>
        public static MusicCommand AtNextBar(params MusicAction[] actions) =>
            new MusicCommand(null, MusicCommandCondition.NextBar, null, actions);

        /// <summary>
        /// Creates a command whose actions are written in marker syntax (see <see cref="MarkerScript"/>;
        /// only action tokens are used, e.g. <c>"cue:Market volume:3=0/2"</c>). Errors are returned in
        /// <paramref name="errors"/> (null if none).
        /// </summary>
        public static MusicCommand Parse(string id, MusicCommandCondition when, string marker, string actionScript,
            Func<string, int> partResolver, out string errors)
        {
            var script = MarkerScript.Parse(actionScript, partResolver);
            errors = script.Errors.Count > 0 ? string.Join("; ", script.Errors) : null;
            if (script.HasHook) errors = (errors == null ? "" : errors + "; ") + "hooks are not used in commands";
            return new MusicCommand(id, when, marker, script.Actions);
        }

        internal bool Matches(MusicCommandCondition condition, string label, string text, string decisionGroup)
        {
            if (condition != When) return false;
            switch (condition)
            {
                case MusicCommandCondition.Marker:
                    return string.IsNullOrEmpty(Marker) ||
                           string.Equals(Marker, label, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(Marker, text, StringComparison.OrdinalIgnoreCase);
                case MusicCommandCondition.DecisionPoint:
                    return string.IsNullOrEmpty(Marker) || string.Equals(Marker, decisionGroup, StringComparison.OrdinalIgnoreCase);
                default:
                    return true;
            }
        }

        /// <inheritdoc/>
        public override string ToString() => $"{Id ?? "(command)"}: {When}{(string.IsNullOrEmpty(Marker) ? "" : " " + Marker)} → {string.Join(" ", Actions)}";
    }
}
