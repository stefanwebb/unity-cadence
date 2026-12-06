// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Events;
using UnityEngine;

namespace StefanWebb.Sound.Events
{
    /// <summary>
    /// Asks the sound system to play a <see cref="SoundEvent"/>. Raise it from anywhere with
    /// <c>EventBus.Raise(...)</c>; the <see cref="SoundEventBusListener"/> (installed automatically) plays it.
    /// Prefer the factory methods; when building it by hand, <see cref="Volume"/> and <see cref="Pitch"/> of 0
    /// mean 1.
    /// </summary>
    /// <example><code>
    /// EventBus.Raise(PlaySoundRequest.At(explosionSound, transform.position));
    /// EventBus.Raise(PlaySoundRequest.ForUI(clickSound));
    /// EventBus.Raise(PlaySoundRequest.Following(engineLoop, car.transform).WithId(42));
    /// EventBus.Raise(StopSoundRequest.ById(42, fadeOut: 1f));
    /// </code></example>
    public struct PlaySoundRequest : IEvent
    {
        /// <summary>The sound to play.</summary>
        public SoundEvent Sound;
        /// <summary>World position (used when <see cref="HasPosition"/> is true and <see cref="Follow"/> is null).</summary>
        public Vector3 Position;
        /// <summary>True to play at <see cref="Position"/>; false (and no Follow) plays non-positionally.</summary>
        public bool HasPosition;
        /// <summary>Transform to follow while playing (overrides Position).</summary>
        public Transform Follow;
        /// <summary>Play as a UI sound (2D, UI bus, ignores listener pause).</summary>
        public bool UI;
        /// <summary>Volume multiplier (0 = 1).</summary>
        public float Volume;
        /// <summary>Pitch multiplier (0 = 1).</summary>
        public float Pitch;
        /// <summary>Optional id (non-zero) to stop or control the sound later with <see cref="StopSoundRequest.ById"/>.</summary>
        public int Id;

        /// <summary>Play at a world position.</summary>
        public static PlaySoundRequest At(SoundEvent sound, Vector3 position, float volume = 1f, float pitch = 1f) =>
            new PlaySoundRequest { Sound = sound, Position = position, HasPosition = true, Volume = volume, Pitch = pitch };

        /// <summary>Play attached to a transform.</summary>
        public static PlaySoundRequest Following(SoundEvent sound, Transform follow, float volume = 1f, float pitch = 1f) =>
            new PlaySoundRequest { Sound = sound, Follow = follow, Volume = volume, Pitch = pitch };

        /// <summary>Play non-positionally (2D).</summary>
        public static PlaySoundRequest TwoD(SoundEvent sound, float volume = 1f, float pitch = 1f) =>
            new PlaySoundRequest { Sound = sound, Volume = volume, Pitch = pitch };

        /// <summary>Play as a UI sound.</summary>
        public static PlaySoundRequest ForUI(SoundEvent sound, float volume = 1f, float pitch = 1f) =>
            new PlaySoundRequest { Sound = sound, UI = true, Volume = volume, Pitch = pitch };

        /// <summary>Returns a copy with <see cref="Id"/> set.</summary>
        public PlaySoundRequest WithId(int id) { var c = this; c.Id = id; return c; }
    }

    /// <summary>
    /// Asks the sound system to stop sounds: by request id, by sound event, by bus, or everything.
    /// </summary>
    public struct StopSoundRequest : IEvent
    {
        /// <summary>Stop the sound started by a <see cref="PlaySoundRequest"/> with this id (0 = not used).</summary>
        public int Id;
        /// <summary>Stop every instance of this event (null = not used).</summary>
        public SoundEvent Sound;
        /// <summary>Stop everything on this bus and its children (null = not used).</summary>
        public SoundBus Bus;
        /// <summary>Stop every sound.</summary>
        public bool All;
        /// <summary>Fade-out in seconds; 0 = each event's own fade-out time.</summary>
        public float FadeOut;

        /// <summary>Stop the sound started with <see cref="PlaySoundRequest.Id"/> = <paramref name="id"/>.</summary>
        public static StopSoundRequest ById(int id, float fadeOut = 0f) => new StopSoundRequest { Id = id, FadeOut = fadeOut };
        /// <summary>Stop all instances of an event.</summary>
        public static StopSoundRequest AllOf(SoundEvent sound, float fadeOut = 0f) => new StopSoundRequest { Sound = sound, FadeOut = fadeOut };
        /// <summary>Stop everything on a bus.</summary>
        public static StopSoundRequest OnBus(SoundBus bus, float fadeOut = 0f) => new StopSoundRequest { Bus = bus, FadeOut = fadeOut };
        /// <summary>Stop every sound.</summary>
        public static StopSoundRequest Everything(float fadeOut = 0f) => new StopSoundRequest { All = true, FadeOut = fadeOut };
    }

    /// <summary>Sets (or fades) a bus's live volume, e.g. from an options menu. Identify the bus by reference or name.</summary>
    public struct SetBusVolumeRequest : IEvent
    {
        /// <summary>The bus (or use <see cref="BusName"/>).</summary>
        public SoundBus Bus;
        /// <summary>Name of a loaded bus asset, used when <see cref="Bus"/> is null.</summary>
        public string BusName;
        /// <summary>Linear volume 0..1.</summary>
        public float Volume;
        /// <summary>Fade time in seconds (0 = immediate).</summary>
        public float FadeTime;

        /// <summary>Creates a request.</summary>
        public static SetBusVolumeRequest For(SoundBus bus, float volume, float fadeTime = 0f) =>
            new SetBusVolumeRequest { Bus = bus, Volume = volume, FadeTime = fadeTime };

        /// <summary>Creates a request for a bus by asset name.</summary>
        public static SetBusVolumeRequest For(string busName, float volume, float fadeTime = 0f) =>
            new SetBusVolumeRequest { BusName = busName, Volume = volume, FadeTime = fadeTime };
    }

    /// <summary>Mutes or unmutes a bus. Identify the bus by reference or name.</summary>
    public struct MuteBusRequest : IEvent
    {
        /// <summary>The bus (or use <see cref="BusName"/>).</summary>
        public SoundBus Bus;
        /// <summary>Name of a loaded bus asset, used when <see cref="Bus"/> is null.</summary>
        public string BusName;
        /// <summary>True to mute, false to unmute.</summary>
        public bool Mute;
    }

    /// <summary>
    /// Ducks a bus temporarily (e.g. during a cutscene line or a big explosion), or ends an indefinite duck.
    /// </summary>
    /// <example><code>
    /// EventBus.Raise(DuckBusRequest.For(musicBus, -12f, hold: 3f));
    /// EventBus.Raise(DuckBusRequest.For(musicBus, -12f, hold: float.PositiveInfinity)); // until released
    /// EventBus.Raise(DuckBusRequest.ReleaseFor(musicBus));
    /// </code></example>
    public struct DuckBusRequest : IEvent
    {
        /// <summary>The bus (or use <see cref="BusName"/>).</summary>
        public SoundBus Bus;
        /// <summary>Name of a loaded bus asset, used when <see cref="Bus"/> is null.</summary>
        public string BusName;
        /// <summary>Attenuation in dB (negative).</summary>
        public float AmountDb;
        /// <summary>Seconds to reach the full duck.</summary>
        public float Attack;
        /// <summary>Seconds to stay ducked (float.PositiveInfinity = until a request with <see cref="Release"/>).</summary>
        public float Hold;
        /// <summary>Seconds to recover.</summary>
        public float ReleaseTime;
        /// <summary>If true, ends an active duck instead of starting one.</summary>
        public bool Release;

        /// <summary>Creates a duck request.</summary>
        public static DuckBusRequest For(SoundBus bus, float amountDb, float hold = 1f, float attack = 0.1f, float releaseTime = 0.5f) =>
            new DuckBusRequest { Bus = bus, AmountDb = amountDb, Hold = hold, Attack = attack, ReleaseTime = releaseTime };

        /// <summary>Creates a request that ends a duck.</summary>
        public static DuckBusRequest ReleaseFor(SoundBus bus) => new DuckBusRequest { Bus = bus, Release = true };
    }

    /// <summary>
    /// Notification: a sound started playing. Raised only when the SoundManager's
    /// <c>Raise Sound Notifications</c> option is on.
    /// </summary>
    public struct SoundStarted : IEvent
    {
        /// <summary>Handle of the sound.</summary>
        public SoundHandle Handle;
        /// <summary>The event (null for plain clips).</summary>
        public SoundEvent Sound;
        /// <summary>Where it started.</summary>
        public Vector3 Position;
    }

    /// <summary>
    /// Notification: a sound finished, was stopped or was stolen. Raised only when the SoundManager's
    /// <c>Raise Sound Notifications</c> option is on.
    /// </summary>
    public struct SoundFinished : IEvent
    {
        /// <summary>Handle of the sound (no longer valid).</summary>
        public SoundHandle Handle;
        /// <summary>The event (null for plain clips).</summary>
        public SoundEvent Sound;
    }
}
