// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>Lifecycle state of a pooled voice.</summary>
    public enum SoundVoiceState
    {
        /// <summary>Not in use.</summary>
        Free,
        /// <summary>Allocated, waiting for its start delay.</summary>
        Delayed,
        /// <summary>Playing.</summary>
        Playing,
        /// <summary>Paused by <see cref="SoundHandle.Pause"/> or <see cref="SoundManager.PauseAll"/>.</summary>
        Paused,
        /// <summary>Fading out before it is released.</summary>
        Stopping,
    }

    /// <summary>A snapshot of one active voice, for debugging tools such as the Voice Monitor.</summary>
    public struct SoundVoiceInfo
    {
        /// <summary>Handle of the play.</summary>
        public SoundHandle Handle;
        /// <summary>Event being played (null for plain clips).</summary>
        public SoundEvent Event;
        /// <summary>Clip being played.</summary>
        public AudioClip Clip;
        /// <summary>Bus the voice plays on (may be null).</summary>
        public SoundBus Bus;
        /// <summary>Voice state.</summary>
        public SoundVoiceState State;
        /// <summary>Priority used for stealing.</summary>
        public int Priority;
        /// <summary>Current AudioSource volume (after fades, buses, occlusion; before distance attenuation).</summary>
        public float Volume;
        /// <summary>Current pitch.</summary>
        public float Pitch;
        /// <summary>Playback position in seconds.</summary>
        public float Time;
        /// <summary>Clip length in seconds.</summary>
        public float Length;
        /// <summary>Seconds since the voice was allocated.</summary>
        public float Age;
        /// <summary>True if positioned in 3D.</summary>
        public bool Is3D;
        /// <summary>True if looping.</summary>
        public bool Loop;
        /// <summary>World position.</summary>
        public Vector3 Position;
        /// <summary>The pooled AudioSource (read-only use, e.g. GetOutputData for meters).</summary>
        public AudioSource Source;
    }
}
