// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Events;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>Where a sound triggered by a game event plays.</summary>
    public enum SoundPositionMode
    {
        /// <summary>At the event's position (<see cref="IPositionalEvent"/> or a <c>Vector3 Position</c> member); else at this transform; else 2D.</summary>
        EventPosition,
        /// <summary>At this component's transform position (one-shot, not following).</summary>
        AtThisTransform,
        /// <summary>Attached to this component's transform.</summary>
        FollowThisTransform,
        /// <summary>Non-positional (2D).</summary>
        NonPositional,
        /// <summary>As a UI sound (2D, UI bus, ignores listener pause).</summary>
        UI,
    }

    /// <summary>
    /// Typed, allocation-free "play a sound when game event <typeparamref name="TEvent"/> is raised". Subclass it
    /// for your event (Unity can't add generic components directly), add the subclass to a GameObject and assign
    /// a <see cref="SoundEvent"/>. Subscribes in OnEnable, unsubscribes in OnDisable. Override
    /// <see cref="ShouldPlay"/>, <see cref="GetSoundEvent"/>, <see cref="GetPosition"/> or <see cref="OnSoundPlayed"/>
    /// to customise.
    /// </summary>
    /// <example><code>
    /// public struct CoinCollected : IEvent { public Vector3 Position; public int Value; }
    ///
    /// public sealed class CoinCollectedSound : SoundOnEvent&lt;CoinCollected&gt;
    /// {
    ///     protected override bool ShouldPlay(ref CoinCollected e) => e.Value > 0;
    /// }
    /// </code></example>
    public abstract class SoundOnEvent<TEvent> : MonoBehaviour where TEvent : struct, IEvent
    {
        /// <summary>The sound to play.</summary>
        [Tooltip("The sound to play when the event is raised.")]
        [SerializeField] protected SoundEvent sound;

        /// <summary>Where the sound plays.</summary>
        [Tooltip("Where the sound plays.")]
        [SerializeField] protected SoundPositionMode positionMode = SoundPositionMode.EventPosition;

        /// <summary>Volume multiplier.</summary>
        [SerializeField, Range(0f, 2f)] protected float volume = 1f;

        /// <summary>Pitch multiplier.</summary>
        [SerializeField, Range(0.1f, 3f)] protected float pitch = 1f;

        private EventBus.EventHandler<TEvent> _handler;
        private IDisposable _subscription;

        /// <summary>The sound to play.</summary>
        public SoundEvent Sound { get => sound; set => sound = value; }

        /// <summary>Where the sound plays.</summary>
        public SoundPositionMode PositionMode { get => positionMode; set => positionMode = value; }

        /// <summary>The handle of the most recently played sound.</summary>
        public SoundHandle LastHandle { get; private set; }

        /// <summary>Subscribes to <typeparamref name="TEvent"/>. Call the base when overriding.</summary>
        protected virtual void OnEnable()
        {
            if (_handler == null) _handler = HandleEvent;
            _subscription = EventBus.SubscribeTo(_handler);
        }

        /// <summary>Unsubscribes. Call the base when overriding.</summary>
        protected virtual void OnDisable()
        {
            _subscription?.Dispose();
            _subscription = null;
        }

        private void HandleEvent(ref TEvent e)
        {
            if (!ShouldPlay(ref e)) return;
            var evt = GetSoundEvent(ref e);
            if (evt == null) return;
            var h = PlaySound(evt, ref e);
            LastHandle = h;
            OnSoundPlayed(h, ref e);
        }

        /// <summary>Return false to skip this event. Default: always play.</summary>
        protected virtual bool ShouldPlay(ref TEvent e) => true;

        /// <summary>The sound for this event. Default: <see cref="sound"/>.</summary>
        protected virtual SoundEvent GetSoundEvent(ref TEvent e) => sound;

        /// <summary>
        /// Position used in <see cref="SoundPositionMode.EventPosition"/> mode: the event's position if it has one,
        /// otherwise this transform's position.
        /// </summary>
        protected virtual Vector3 GetPosition(ref TEvent e) =>
            EventPosition<TEvent>.TryGet(ref e, out var p) ? p : transform.position;

        /// <summary>Volume multiplier for this event. Default: <see cref="volume"/>.</summary>
        protected virtual float GetVolume(ref TEvent e) => volume;

        /// <summary>Plays the sound according to <see cref="positionMode"/>. Override for full control.</summary>
        protected virtual SoundHandle PlaySound(SoundEvent evt, ref TEvent e)
        {
            var mgr = SoundManager.Instance;
            if (mgr == null) return SoundHandle.None;
            var v = GetVolume(ref e);
            switch (positionMode)
            {
                case SoundPositionMode.AtThisTransform: return mgr.Play(evt, transform.position, v, pitch);
                case SoundPositionMode.FollowThisTransform: return mgr.Play(evt, transform, v, pitch);
                case SoundPositionMode.NonPositional: return mgr.Play(evt, v, pitch);
                case SoundPositionMode.UI: return mgr.PlayUI(evt, v, pitch);
                default: return mgr.Play(evt, GetPosition(ref e), v, pitch);
            }
        }

        /// <summary>Called after a sound was started (the handle may be invalid if it was culled).</summary>
        protected virtual void OnSoundPlayed(SoundHandle handle, ref TEvent e) { }
    }
}
