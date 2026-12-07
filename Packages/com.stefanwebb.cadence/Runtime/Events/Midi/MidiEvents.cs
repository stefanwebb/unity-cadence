// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Events;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Events
{
    // ============================================================================================
    // Notifications raised by MidiPlayerEventBridge (main thread, from MidiPlayer.Update).
    // PlayerId is the bridge's id (its GameObject name unless set). Bars and beats are zero-based.
    // ============================================================================================

    /// <summary>A MIDI player started playing (from stopped or finished).</summary>
    public struct MidiSongStarted : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>The sequence that started.</summary>
        public MidiSequence Sequence;
    }

    /// <summary>A Marker meta event was reached.</summary>
    public struct MidiMarkerReached : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>Marker name.</summary>
        public string Name;
        /// <summary>Song position in ticks.</summary>
        public long Tick;
        /// <summary>Zero-based bar.</summary>
        public int Bar;
        /// <summary>Zero-based beat in the bar.</summary>
        public int Beat;
    }

    /// <summary>A Cue Point meta event was reached.</summary>
    public struct MidiCuePointReached : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>Cue text.</summary>
        public string Text;
        /// <summary>Song position in ticks.</summary>
        public long Tick;
    }

    /// <summary>A Lyric meta event was reached (karaoke).</summary>
    public struct MidiLyricReached : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>Lyric text (often one syllable).</summary>
        public string Text;
        /// <summary>Song position in ticks.</summary>
        public long Tick;
    }

    /// <summary>A beat started.</summary>
    public struct MidiBeat : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>Zero-based bar.</summary>
        public int Bar;
        /// <summary>Zero-based beat in the bar.</summary>
        public int Beat;
        /// <summary>Song position in ticks.</summary>
        public long Tick;
    }

    /// <summary>A bar started.</summary>
    public struct MidiBarStarted : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>Zero-based bar.</summary>
        public int Bar;
    }

    /// <summary>A song looped.</summary>
    public struct MidiSongLooped : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>Loops completed so far.</summary>
        public int LoopCount;
    }

    /// <summary>The playing sequence was swapped (a queued song change happened).</summary>
    public struct MidiSongChanged : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>The new sequence.</summary>
        public MidiSequence Sequence;
    }

    /// <summary>A non-looping song reached its end.</summary>
    public struct MidiSongFinished : IEvent
    {
        /// <summary>The player.</summary>
        public MidiPlayer Player;
        /// <summary>The bridge's player id.</summary>
        public string PlayerId;
        /// <summary>The sequence that finished.</summary>
        public MidiSequence Sequence;
    }

    // ============================================================================================
    // Requests a game can raise; handled by every MidiPlayerEventBridge whose id matches.
    // A null or empty PlayerId addresses all bridges.
    // ============================================================================================

    /// <summary>Asks a player to play (or to switch to) a song.</summary>
    public struct PlayMidiRequest : IEvent
    {
        /// <summary>Target bridge id; null/empty = all players.</summary>
        public string PlayerId;
        /// <summary>Song to play; null = the player's current song.</summary>
        public MidiFileAsset Song;
        /// <summary>
        /// <see cref="TransitionTiming.Immediate"/> (default) restarts with the song; other values switch
        /// seamlessly at that musical moment if something is already playing.
        /// </summary>
        public TransitionTiming Timing;
        /// <summary>
        /// With <see cref="TransitionTiming.AtTick"/>: the position, in ticks of the song <i>currently playing</i>,
        /// at which to switch (must be ≥ 0; a negative value is rejected with a warning). Ignored for other timings.
        /// </summary>
        public long Tick;
    }

    /// <summary>Asks a player to stop.</summary>
    public struct StopMidiRequest : IEvent
    {
        /// <summary>Target bridge id; null/empty = all players.</summary>
        public string PlayerId;
        /// <summary>Cut release tails too.</summary>
        public bool Immediate;
    }

    /// <summary>Asks a player to pause or resume.</summary>
    public struct PauseMidiRequest : IEvent
    {
        /// <summary>Target bridge id; null/empty = all players.</summary>
        public string PlayerId;
        /// <summary>True to pause, false to resume.</summary>
        public bool Paused;
    }

    /// <summary>Asks a player to fade a channel's volume multiplier (e.g. to bring in a music layer).</summary>
    public struct FadeMidiChannelRequest : IEvent
    {
        /// <summary>Target bridge id; null/empty = all players.</summary>
        public string PlayerId;
        /// <summary>Zero-based channel.</summary>
        public int Channel;
        /// <summary>Target multiplier 0–1.</summary>
        public float TargetVolume;
        /// <summary>Fade time in seconds (0 = immediate).</summary>
        public float Seconds;
    }

    /// <summary>Asks a player to mute or unmute a channel.</summary>
    public struct MuteMidiChannelRequest : IEvent
    {
        /// <summary>Target bridge id; null/empty = all players.</summary>
        public string PlayerId;
        /// <summary>Zero-based channel.</summary>
        public int Channel;
        /// <summary>True to mute.</summary>
        public bool Muted;
    }

    /// <summary>Asks a player to jump to a marker, now or at a musical moment.</summary>
    public struct JumpMidiRequest : IEvent
    {
        /// <summary>Target bridge id; null/empty = all players.</summary>
        public string PlayerId;
        /// <summary>Destination marker name (case-insensitive).</summary>
        public string Marker;
        /// <summary>When to jump (Immediate, NextBeat, NextBar, NextMarker, AtTick...).</summary>
        public TransitionTiming Timing;
        /// <summary>
        /// With <see cref="TransitionTiming.AtTick"/>: the song position in ticks at which to jump (must be ≥ 0; a
        /// negative value is rejected with a warning). Ignored for other timings.
        /// </summary>
        public long Tick;
    }
}
