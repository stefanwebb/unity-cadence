// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A lightweight, copyable reference to one playing sound, returned by the play methods. Each play gets
    /// a unique <see cref="Id"/>, so a handle becomes harmlessly invalid when its voice finishes or is reused:
    /// all methods then do nothing and queries return defaults. <c>default(SoundHandle)</c> is
    /// <see cref="None"/>.
    /// </summary>
    /// <example><code>
    /// var h = engineLoop.Play(transform);
    /// h.SetPitch(1f + speed * 0.01f);
    /// h.Stop(fadeOut: 0.5f);
    /// </code></example>
    public readonly struct SoundHandle : IEquatable<SoundHandle>
    {
        internal readonly int Index;

        /// <summary>Unique id of the play (0 = none).</summary>
        public readonly int Id;

        internal SoundHandle(int index, int id)
        {
            Index = index;
            Id = id;
        }

        /// <summary>The invalid handle.</summary>
        public static readonly SoundHandle None = default;

        /// <summary>True while the sound exists (delayed, playing, paused or fading out).</summary>
        public bool IsValid => Id != 0 && SoundManager.HasInstance && SoundManager.Instance.IsValid(this);

        /// <summary>True while the sound is delayed or playing and not fading out to stop.</summary>
        public bool IsPlaying => Id != 0 && SoundManager.HasInstance && SoundManager.Instance.IsPlaying(this);

        /// <summary>The event being played (null if invalid or a plain clip).</summary>
        public SoundEvent Event => IsValid ? SoundManager.Instance.GetEvent(this) : null;

        /// <summary>Playback position in seconds (0 if invalid).</summary>
        public float Time => IsValid ? SoundManager.Instance.GetTime(this) : 0f;

        /// <summary>Stops the sound, fading out over <paramref name="fadeOut"/> seconds (negative = the event's fade-out).</summary>
        public void Stop(float fadeOut = -1f) { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.Stop(this, fadeOut); }

        /// <summary>Sets a volume multiplier (on top of the event's randomized volume). Fades over <paramref name="fadeTime"/> seconds.</summary>
        public void SetVolume(float volume, float fadeTime = 0f) { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetVolume(this, volume, fadeTime); }

        /// <summary>Sets a pitch multiplier (on top of the event's randomized pitch).</summary>
        public void SetPitch(float pitch) { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetPitch(this, pitch); }

        /// <summary>Moves the sound (and stops following a transform).</summary>
        public void SetPosition(Vector3 position) { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetPosition(this, position); }

        /// <summary>Makes the sound follow <paramref name="target"/> (null = stay where it is).</summary>
        public void SetFollow(Transform target) { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetFollow(this, target); }

        /// <summary>Applies occlusion: an extra gain and a low-pass cutoff in Hz (≥ 22000 = off).</summary>
        public void SetOcclusion(float gain, float lowPassHz) { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetOcclusion(this, gain, lowPassHz); }

        /// <summary>Pauses the sound.</summary>
        public void Pause() { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetPaused(this, true); }

        /// <summary>Resumes a paused sound.</summary>
        public void Resume() { if (Id != 0 && SoundManager.HasInstance) SoundManager.Instance.SetPaused(this, false); }

        /// <inheritdoc/>
        public bool Equals(SoundHandle other) => Id == other.Id && Index == other.Index;
        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is SoundHandle h && Equals(h);
        /// <inheritdoc/>
        public override int GetHashCode() => Id;
        /// <summary>Equality.</summary>
        public static bool operator ==(SoundHandle a, SoundHandle b) => a.Equals(b);
        /// <summary>Inequality.</summary>
        public static bool operator !=(SoundHandle a, SoundHandle b) => !a.Equals(b);
        /// <inheritdoc/>
        public override string ToString() => Id == 0 ? "SoundHandle(None)" : $"SoundHandle({Id})";
    }
}
