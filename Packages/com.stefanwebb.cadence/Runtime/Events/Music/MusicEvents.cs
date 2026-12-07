// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Events;
using StefanWebb.Cadence.Music;

namespace StefanWebb.Cadence.Events
{
    /// <summary>How a <see cref="SetMusicStateRequest"/> applies its state.</summary>
    public enum MusicStateMode
    {
        /// <summary>Make it the base state.</summary>
        SetBase,
        /// <summary>Activate it as a stacked overlay (priorities decide what is heard).</summary>
        Activate,
        /// <summary>Deactivate the overlay.</summary>
        Deactivate,
    }

    // ============================================================================================
    // Requests: raise these from game code; a MusicEventBridge forwards them to its MusicDirector.
    // ============================================================================================

    /// <summary>Asks the music to change state (e.g. Explore, Battle).</summary>
    public struct SetMusicStateRequest : IEvent
    {
        /// <summary>State name.</summary>
        public string State;
        /// <summary>Base state (default), or activate/deactivate as an overlay.</summary>
        public MusicStateMode Mode;
    }

    /// <summary>Sets a continuous music parameter (e.g. "danger" 0–1).</summary>
    public struct SetMusicParameterRequest : IEvent
    {
        /// <summary>Parameter name.</summary>
        public string Parameter;
        /// <summary>Value.</summary>
        public float Value;
    }

    /// <summary>Arms (non-zero) or disarms (0) an interactive-music hook.</summary>
    public struct SetMusicHookRequest : IEvent
    {
        /// <summary>Hook name.</summary>
        public string Hook;
        /// <summary>Value.</summary>
        public int Value;
    }

    /// <summary>Requests a cue / segment / song (through the active player's transition rules).</summary>
    public struct PlayCueRequest : IEvent
    {
        /// <summary>Cue, segment or song name.</summary>
        public string Cue;
    }

    /// <summary>Plays a stinger aligned to the music.</summary>
    public struct PlayStingerRequest : IEvent
    {
        /// <summary>The stinger asset (or null to use <see cref="StingerName"/>).</summary>
        public MusicStinger Stinger;
        /// <summary>Name of a stinger in the director's library.</summary>
        public string StingerName;
    }

    /// <summary>Triggers a named interactive-music command.</summary>
    public struct TriggerMusicCommandRequest : IEvent
    {
        /// <summary>Command id.</summary>
        public string CommandId;
    }

    /// <summary>Starts or stops the music.</summary>
    public struct PlayMusicRequest : IEvent
    {
        /// <summary>True to stop.</summary>
        public bool Stop;
        /// <summary>Fade-out for stopping (seconds).</summary>
        public float FadeSeconds;
        /// <summary>Optional: switch to the director's player with this name first.</summary>
        public string Player;
    }

    // ============================================================================================
    // Notifications raised by a MusicEventBridge (main thread).
    // ============================================================================================

    /// <summary>The music state changed.</summary>
    public struct MusicStateChanged : IEvent
    {
        /// <summary>Previous state (may be null).</summary>
        public string Previous;
        /// <summary>New state (may be null).</summary>
        public string Current;
    }

    /// <summary>The playing cue / segment / song changed.</summary>
    public struct MusicCueChanged : IEvent
    {
        /// <summary>Previous cue (may be null).</summary>
        public string Previous;
        /// <summary>New cue (may be null).</summary>
        public string Current;
    }

    /// <summary>A beat of the music started.</summary>
    public struct MusicBeat : IEvent
    {
        /// <summary>Zero-based bar.</summary>
        public int Bar;
        /// <summary>Zero-based beat within the bar.</summary>
        public int Beat;
        /// <summary>Tempo.</summary>
        public float Bpm;
        /// <summary>The full position.</summary>
        public MusicPosition Position;
    }

    /// <summary>A bar of the music started.</summary>
    public struct MusicBar : IEvent
    {
        /// <summary>Zero-based bar.</summary>
        public int Bar;
        /// <summary>The full position.</summary>
        public MusicPosition Position;
    }

    /// <summary>A marker was reached (MIDI marker text, or a segment name for stems).</summary>
    public struct MusicMarker : IEvent
    {
        /// <summary>Marker text.</summary>
        public string Name;
    }

    /// <summary>A stinger was scheduled.</summary>
    public struct MusicStingerPlayed : IEvent
    {
        /// <summary>The stinger.</summary>
        public MusicStinger Stinger;
        /// <summary>DSP time it starts.</summary>
        public double DspTime;
    }
}
