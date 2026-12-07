// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Anything that can report the musical position of the music it plays (MIDI or audio). Main thread only.
    /// <see cref="MusicClock"/> turns a source into beat/bar events.
    /// </summary>
    public interface IMusicClockSource
    {
        /// <summary>The current musical position; false if nothing plays.</summary>
        bool TryGetMusicPosition(out MusicPosition position);

        /// <summary>
        /// The <c>AudioSettings.dspTime</c> at which the next boundary of <paramref name="timing"/> plays (for
        /// scheduling stingers with <c>AudioSource.PlayScheduled</c>), or −1 if nothing plays.
        /// </summary>
        double GetDspTimeOf(MusicTiming timing);

        /// <summary>A marker was reached in the music (MIDI markers; segment names for audio segments).</summary>
        event Action<string> MusicMarker;
    }

    /// <summary>
    /// The common game-facing API of the music players (<see cref="InteractiveMusicPlayer"/>,
    /// <see cref="LayeredMusicPlayer"/>, <see cref="StemMusicPlayer"/>), used by <see cref="MusicDirector"/>.
    /// Players implement what makes sense for them and ignore the rest (returning false):
    /// states and parameters drive layered and stem players; cues, hooks and commands drive the interactive
    /// player (which also treats a state name as a cue name and parameters as hooks).
    /// </summary>
    public interface IMusicPlayer : IMusicClockSource
    {
        /// <summary>Display name.</summary>
        string PlayerName { get; }

        /// <summary>True while music plays.</summary>
        bool IsPlaying { get; }

        /// <summary>Starts the music from its initial cue/segment/state.</summary>
        void Play();

        /// <summary>Stops the music, fading the output out over <paramref name="fadeSeconds"/> (0 = at once). Playing again during the fade cancels it.</summary>
        void Stop(float fadeSeconds);

        /// <summary>Sets the base music state. Returns false if unknown.</summary>
        bool SetState(string state);

        /// <summary>Activates or deactivates a stacked (overlay) state. Returns false if unknown.</summary>
        bool SetStateActive(string state, bool active);

        /// <summary>Sets a continuous game parameter.</summary>
        void SetParameter(string parameter, float value);

        /// <summary>A parameter's value (0 if unknown).</summary>
        float GetParameter(string parameter);

        /// <summary>Arms or disarms an interactive-music hook.</summary>
        void SetHook(string hook, int value);

        /// <summary>Requests a cue / segment / song through the player's transition rules. Returns false if unknown.</summary>
        bool RequestCue(string cue);

        /// <summary>Runs or queues a named command. Returns false if unknown.</summary>
        bool Trigger(string commandId);

        /// <summary>The current state's name (or null).</summary>
        string CurrentStateName { get; }

        /// <summary>The current cue / segment / song name (or null).</summary>
        string CurrentCueName { get; }

        /// <summary>Raised when the current state changes: (previous, current).</summary>
        event Action<string, string> StateChanged;

        /// <summary>Raised when the current cue / segment / song changes: (previous, current).</summary>
        event Action<string, string> CueChanged;

        /// <summary>Routes the player's output through a bus (null = none). Applied once: implementations must not stack it with another routing.</summary>
        void SetOutputBus(SoundBus bus);

        /// <summary>Fills <paramref name="info"/> with live state for the Music Debugger.</summary>
        void GetDebugInfo(MusicDebugInfo info);
    }

    /// <summary>A live snapshot of a music player for debugging tools (reused between frames).</summary>
    public sealed class MusicDebugInfo
    {
        /// <summary>A layer's live volume.</summary>
        public struct Layer
        {
            /// <summary>Name.</summary>
            public string Name;
            /// <summary>Current volume.</summary>
            public float Volume;
            /// <summary>Target volume.</summary>
            public float Target;
        }

        /// <summary>A parameter and its range.</summary>
        public struct Parameter
        {
            /// <summary>Name.</summary>
            public string Name;
            /// <summary>Value.</summary>
            public float Value;
            /// <summary>Minimum.</summary>
            public float Min;
            /// <summary>Maximum.</summary>
            public float Max;
        }

        /// <summary>A MIDI part (channel).</summary>
        public struct Part
        {
            /// <summary>Name, if the song names it.</summary>
            public string Name;
            /// <summary>Enabled.</summary>
            public bool Enabled;
            /// <summary>Volume multiplier.</summary>
            public float Volume;
            /// <summary>Transposition.</summary>
            public int Transpose;
            /// <summary>Program override (−1 = song).</summary>
            public int Program;
            /// <summary>Level meter 0–1.</summary>
            public float Level;
        }

        /// <summary>Player kind ("Interactive MIDI", "Layered MIDI", "Stems").</summary>
        public string Kind;
        /// <summary>Current cue / segment / song.</summary>
        public string Cue;
        /// <summary>Pending cue / segment, or null.</summary>
        public string PendingCue;
        /// <summary>Human-readable description of when the pending change happens.</summary>
        public string PendingWhen;
        /// <summary>Current state.</summary>
        public string State;
        /// <summary>Active states (top first).</summary>
        public readonly List<string> ActiveStates = new List<string>();
        /// <summary>All known states.</summary>
        public readonly List<string> States = new List<string>();
        /// <summary>All known cues / segments.</summary>
        public readonly List<string> Cues = new List<string>();
        /// <summary>Layers.</summary>
        public readonly List<Layer> Layers = new List<Layer>();
        /// <summary>Parameters.</summary>
        public readonly List<Parameter> Parameters = new List<Parameter>();
        /// <summary>Hooks: name → value.</summary>
        public readonly List<KeyValuePair<string, int>> Hooks = new List<KeyValuePair<string, int>>();
        /// <summary>Queued commands (text).</summary>
        public readonly List<string> Commands = new List<string>();
        /// <summary>Named commands that can be triggered.</summary>
        public readonly List<string> CommandIds = new List<string>();
        /// <summary>MIDI parts (16 entries for MIDI players, else empty).</summary>
        public readonly List<Part> Parts = new List<Part>();

        /// <summary>Clears everything.</summary>
        public void Clear()
        {
            Kind = Cue = PendingCue = PendingWhen = State = null;
            ActiveStates.Clear();
            States.Clear();
            Cues.Clear();
            Layers.Clear();
            Parameters.Clear();
            Hooks.Clear();
            Commands.Clear();
            CommandIds.Clear();
            Parts.Clear();
        }
    }

    /// <summary>Helpers shared by the music components.</summary>
    internal static class MusicUnityUtility
    {
        /// <summary>The source as an <see cref="IMusicClockSource"/> (a MidiPlayer is wrapped), or null.</summary>
        public static IMusicClockSource AsClockSource(UnityEngine.Object o)
        {
            switch (o)
            {
                case IMusicClockSource s: return s;
                case GameObject go:
                    foreach (var mb in go.GetComponents<MonoBehaviour>()) if (mb is IMusicClockSource s2) return s2;
                    var p = go.GetComponent<MidiPlayer>();
                    return p != null ? new MidiPlayerClockSource(p) : null;
                case MidiPlayer mp: return new MidiPlayerClockSource(mp);
                default: return null;
            }
        }

        /// <summary>Unity's DSP clock (seconds).</summary>
        public static double DspNow => AudioSettings.dspTime;
    }
}
