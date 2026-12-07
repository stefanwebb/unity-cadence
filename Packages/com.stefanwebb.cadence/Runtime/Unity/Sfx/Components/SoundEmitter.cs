// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>When a <see cref="SoundEmitter"/> plays automatically (flags; combine freely).</summary>
    [Flags]
    public enum SoundEmitterTrigger
    {
        /// <summary>Only when <see cref="SoundEmitter.Play"/> is called.</summary>
        None = 0,
        /// <summary>In OnEnable.</summary>
        Enable = 1 << 0,
        /// <summary>In Start.</summary>
        Start = 1 << 1,
        /// <summary>In OnDisable (as a non-following one-shot).</summary>
        Disable = 1 << 2,
        /// <summary>In OnDestroy (as a non-following one-shot; not during scene unload or quit).</summary>
        Destroy = 1 << 3,
        /// <summary>OnCollisionEnter (3D).</summary>
        CollisionEnter = 1 << 4,
        /// <summary>OnTriggerEnter (3D).</summary>
        TriggerEnter = 1 << 5,
        /// <summary>OnTriggerExit (3D).</summary>
        TriggerExit = 1 << 6,
        /// <summary>OnCollisionEnter2D.</summary>
        CollisionEnter2D = 1 << 7,
        /// <summary>OnTriggerEnter2D.</summary>
        TriggerEnter2D = 1 << 8,
        /// <summary>OnTriggerExit2D.</summary>
        TriggerExit2D = 1 << 9,
    }

    /// <summary>
    /// Plays a <see cref="SoundEvent"/> from a GameObject: automatically on enable, start, disable, destroy,
    /// collisions or triggers, or from code/UnityEvents via <see cref="Play"/>. Collision sounds can scale
    /// with impact speed.
    /// </summary>
    [AddComponentMenu("Cadence/Sound Emitter")]
    public sealed class SoundEmitter : MonoBehaviour
    {
        [Tooltip("The sound to play.")]
        [SerializeField] private SoundEvent soundEvent;

        [Tooltip("When to play automatically.")]
        [SerializeField] private SoundEmitterTrigger triggers = SoundEmitterTrigger.None;

        [Tooltip("Attach the sound to this transform while it plays (3D events).")]
        [SerializeField] private bool follow = true;

        [Tooltip("Play as a UI sound (2D, UI bus, ignores listener pause).")]
        [SerializeField] private bool playAsUI;

        [Tooltip("Volume multiplier.")]
        [SerializeField, Range(0f, 2f)] private float volume = 1f;

        [Tooltip("Pitch multiplier.")]
        [SerializeField, Range(0.1f, 3f)] private float pitch = 1f;

        [Tooltip("Stop sounds started by this emitter when it is disabled.")]
        [SerializeField] private bool stopOnDisable;

        [Tooltip("Fade-out used by Stop / Stop On Disable (negative = the event's fade-out).")]
        [SerializeField] private float stopFadeOut = -1f;

        [Header("Collisions & triggers")]
        [Tooltip("Only react to these layers.")]
        [SerializeField] private LayerMask layers = ~0;

        [Tooltip("Only react to colliders with this tag (empty = any).")]
        [SerializeField] private string requiredTag = "";

        [Tooltip("Ignore collisions slower than this (relative speed, m/s).")]
        [SerializeField, Min(0f)] private float minImpactSpeed = 0.5f;

        [Tooltip("Scale volume by impact speed: x = speed at silence, y = speed at full volume (0,0 = off).")]
        [SerializeField] private Vector2 impactSpeedRange = new Vector2(0f, 0f);

        private readonly List<SoundHandle> _handles = new List<SoundHandle>(4);

        /// <summary>The sound to play.</summary>
        public SoundEvent SoundEvent { get => soundEvent; set => soundEvent = value; }

        /// <summary>Automatic triggers.</summary>
        public SoundEmitterTrigger Triggers { get => triggers; set => triggers = value; }

        /// <summary>Volume multiplier.</summary>
        public float Volume { get => volume; set => volume = value; }

        /// <summary>Pitch multiplier.</summary>
        public float Pitch { get => pitch; set => pitch = value; }

        /// <summary>The most recent handle played by this emitter.</summary>
        public SoundHandle LastHandle { get; private set; }

        /// <summary>Handles of sounds started by this emitter that may still be playing.</summary>
        public IReadOnlyList<SoundHandle> Handles { get { Prune(); return _handles; } }

        /// <summary>Plays the sound (callable from UnityEvents).</summary>
        public void Play() => PlayScaled(1f, follow);

        /// <summary>Plays the sound at an explicit position (not following).</summary>
        public SoundHandle PlayAt(Vector3 position)
        {
            if (soundEvent == null || SoundManager.Instance == null) return SoundHandle.None;
            return Track(SoundManager.Instance.Play(soundEvent, position, volume, pitch));
        }

        /// <summary>Plays a different event from this emitter (callable from UnityEvents).</summary>
        public void PlayEvent(SoundEvent other)
        {
            var old = soundEvent;
            soundEvent = other;
            Play();
            soundEvent = old;
        }

        /// <summary>Stops every sound started by this emitter.</summary>
        public void Stop()
        {
            for (var i = 0; i < _handles.Count; i++) _handles[i].Stop(stopFadeOut);
            _handles.Clear();
        }

        private SoundHandle PlayScaled(float volumeScale, bool attach)
        {
            if (soundEvent == null || volumeScale <= 0f) return SoundHandle.None;
            var mgr = SoundManager.Instance;
            if (mgr == null) return SoundHandle.None;
            var v = volume * volumeScale;
            SoundHandle h;
            if (playAsUI) h = mgr.PlayUI(soundEvent, v, pitch);
            else if (attach) h = mgr.Play(soundEvent, transform, v, pitch);
            else h = mgr.Play(soundEvent, transform.position, v, pitch);
            return Track(h);
        }

        private SoundHandle Track(SoundHandle h)
        {
            if (h.Id == 0) return h;
            LastHandle = h;
            Prune();
            _handles.Add(h);
            return h;
        }

        private void Prune()
        {
            for (var i = _handles.Count - 1; i >= 0; i--) if (!_handles[i].IsValid) _handles.RemoveAt(i);
        }

        private bool Has(SoundEmitterTrigger t) => (triggers & t) != 0;

        private bool Accept(GameObject other)
        {
            if ((layers.value & (1 << other.layer)) == 0) return false;
            return string.IsNullOrEmpty(requiredTag) || other.CompareTag(requiredTag);
        }

        private float ImpactScale(float speed)
        {
            if (speed < minImpactSpeed) return 0f;
            if (impactSpeedRange.y <= impactSpeedRange.x) return 1f;
            return Mathf.Clamp01(Mathf.InverseLerp(impactSpeedRange.x, impactSpeedRange.y, speed));
        }

        private void OnEnable() { if (Has(SoundEmitterTrigger.Enable)) Play(); }
        private void Start() { if (Has(SoundEmitterTrigger.Start)) Play(); }

        private void OnDisable()
        {
            if (stopOnDisable) Stop();
            if (Has(SoundEmitterTrigger.Disable) && gameObject.scene.isLoaded && SoundManager.HasInstance) PlayScaled(1f, false);
        }

        private void OnDestroy()
        {
            if (Has(SoundEmitterTrigger.Destroy) && gameObject.scene.isLoaded && SoundManager.HasInstance) PlayScaled(1f, false);
        }

        private void OnCollisionEnter(Collision c)
        {
            if (Has(SoundEmitterTrigger.CollisionEnter) && Accept(c.gameObject)) PlayAtImpact(c.relativeVelocity.magnitude, c.contactCount > 0 ? c.GetContact(0).point : transform.position);
        }

        private void OnCollisionEnter2D(Collision2D c)
        {
            if (Has(SoundEmitterTrigger.CollisionEnter2D) && Accept(c.gameObject)) PlayAtImpact(c.relativeVelocity.magnitude, c.contactCount > 0 ? (Vector3)c.GetContact(0).point : transform.position);
        }

        private void OnTriggerEnter(Collider other) { if (Has(SoundEmitterTrigger.TriggerEnter) && Accept(other.gameObject)) Play(); }
        private void OnTriggerExit(Collider other) { if (Has(SoundEmitterTrigger.TriggerExit) && Accept(other.gameObject)) Play(); }
        private void OnTriggerEnter2D(Collider2D other) { if (Has(SoundEmitterTrigger.TriggerEnter2D) && Accept(other.gameObject)) Play(); }
        private void OnTriggerExit2D(Collider2D other) { if (Has(SoundEmitterTrigger.TriggerExit2D) && Accept(other.gameObject)) Play(); }

        private void PlayAtImpact(float speed, Vector3 point)
        {
            var scale = ImpactScale(speed);
            if (scale <= 0f || soundEvent == null || SoundManager.Instance == null) return;
            Track(SoundManager.Instance.Play(soundEvent, point, volume * scale, pitch));
        }
    }
}
