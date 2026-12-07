// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Muffles sounds that are blocked from the AudioListener by geometry. Casts one or more rays between
    /// the listener and this object (a few times per second); the fraction of blocked rays becomes an
    /// occlusion amount that is smoothed and applied as a volume reduction and a low-pass filter.
    /// <para>
    /// Applies to: an AudioSource on this GameObject (adds an AudioLowPassFilter), sounds started by
    /// <see cref="SoundEmitter"/>s on this GameObject, and any handles passed to <see cref="Track"/>. Exclude the
    /// listener's/character's colliders with the layer mask or keep them as triggers.
    /// </para>
    /// <para>
    /// <b>The local AudioSource's volume:</b> with a <see cref="SoundBusRouting"/> on the GameObject, the routing
    /// owns the volume and multiplies in <see cref="CurrentGain"/>; this component then only drives the low-pass
    /// filter. Otherwise the volume is set to <see cref="SourceBaseVolume"/> × <see cref="CurrentGain"/>. The base
    /// volume is captured when the component is enabled, and if other code changes the AudioSource's volume while
    /// occlusion is applied, the new value is taken as the new base (so it is not overwritten); or set
    /// <see cref="SourceBaseVolume"/> directly. The base volume is restored when the component is disabled.
    /// </para>
    /// </summary>
    [AddComponentMenu("Cadence/Audio Occlusion")]
    public sealed class AudioOcclusion : MonoBehaviour
    {
        [Tooltip("Layers that block sound.")]
        [SerializeField] private LayerMask occluders = 1;

        [Tooltip("Volume change when fully occluded (dB).")]
        [SerializeField, Range(-60f, 0f)] private float occludedVolumeDb = -9f;

        [Tooltip("Low-pass cutoff when fully occluded (Hz).")]
        [SerializeField, Range(100f, 22000f)] private float occludedCutoff = 1000f;

        [Tooltip("Seconds to smooth changes.")]
        [SerializeField, Min(0f)] private float smoothing = 0.2f;

        [Tooltip("Seconds between raycast updates.")]
        [SerializeField, Min(0f)] private float updateInterval = 0.05f;

        [Tooltip("Number of rays: 1 = centre only, 3 or 5 = also offset sideways/up for partial occlusion.")]
        [SerializeField, Range(1, 5)] private int rayCount = 3;

        [Tooltip("Sideways offset of the extra rays (approximate source size, m).")]
        [SerializeField, Min(0f)] private float sourceRadius = 0.6f;

        [Tooltip("No raycasts beyond this distance from the listener (the last value is kept).")]
        [SerializeField, Min(0f)] private float maxDistance = 120f;

        [Tooltip("Apply to an AudioSource on this GameObject.")]
        [SerializeField] private bool applyToLocalAudioSource = true;

        [Tooltip("Apply to sounds started by SoundEmitters on this GameObject.")]
        [SerializeField] private bool applyToEmitters = true;

        private const float OpenCutoff = 22000f;
        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private readonly List<SoundHandle> _tracked = new List<SoundHandle>(4);
        private SoundEmitter[] _emitters = new SoundEmitter[0];
        private AudioSource _source;
        private AudioLowPassFilter _lowPass;
        private SoundBusRouting _routing;
        private float _sourceBaseVolume = 1f;
        private float _lastWrittenVolume = -1f;
        private float _target, _current, _timer;

        /// <summary>Smoothed occlusion 0 (clear) .. 1 (fully blocked).</summary>
        public float Occlusion => _current;

        /// <summary>Current gain from occlusion (linear).</summary>
        public float CurrentGain => SoundMath.DbToLinear(occludedVolumeDb * _current);

        /// <summary>Current low-pass cutoff (Hz).</summary>
        public float CurrentCutoff => OpenCutoff * Mathf.Pow(occludedCutoff / OpenCutoff, _current);

        /// <summary>
        /// The local AudioSource's un-occluded volume (used when no <see cref="SoundBusRouting"/> controls it):
        /// the volume applied is this × <see cref="CurrentGain"/>.
        /// </summary>
        public float SourceBaseVolume
        {
            get => _sourceBaseVolume;
            set => _sourceBaseVolume = Mathf.Max(0f, value);
        }

        /// <summary>Also apply occlusion to <paramref name="handle"/> while it plays.</summary>
        public void Track(SoundHandle handle) { if (handle.Id != 0) _tracked.Add(handle); }

        /// <summary>Stop applying occlusion to <paramref name="handle"/>.</summary>
        public void Untrack(SoundHandle handle) => _tracked.Remove(handle);

        private void OnEnable()
        {
            _emitters = GetComponents<SoundEmitter>();
            _routing = GetComponent<SoundBusRouting>();
            _source = applyToLocalAudioSource ? GetComponent<AudioSource>() : null;
            if (_source != null)
            {
                _sourceBaseVolume = _source.volume;
                _lastWrittenVolume = -1f;
                _lowPass = GetComponent<AudioLowPassFilter>();
                if (_lowPass == null) _lowPass = gameObject.AddComponent<AudioLowPassFilter>();
                _lowPass.cutoffFrequency = OpenCutoff;
            }
            _timer = 0f;
        }

        private void OnDisable()
        {
            _current = _target = 0f;
            Apply();
            _lastWrittenVolume = -1f;
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            _timer -= dt;
            if (_timer <= 0f)
            {
                _timer = updateInterval;
                var listener = SoundListenerTracker.Transform;
                if (listener != null) Measure(listener);
            }
            _current = smoothing <= 0f ? _target : Mathf.Lerp(_current, _target, 1f - Mathf.Exp(-dt / smoothing));
            if (Mathf.Abs(_current - _target) < 0.001f) _current = _target;
            Apply();
        }

        private void Measure(Transform listener)
        {
            var from = listener.position;
            var to = transform.position;
            var toListener = from - to;
            var dist = toListener.magnitude;
            if (dist > maxDistance || dist < 0.01f) { if (dist < 0.01f) _target = 0f; return; }

            var right = Vector3.Cross(toListener / dist, Vector3.up);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();
            var up = Vector3.Cross(right, toListener / dist);

            var blocked = 0;
            var n = Mathf.Clamp(rayCount, 1, 5);
            for (var i = 0; i < n; i++)
            {
                var offset = i == 0 ? Vector3.zero : i == 1 ? right * sourceRadius : i == 2 ? -right * sourceRadius : i == 3 ? up * sourceRadius : -up * sourceRadius;
                if (IsBlocked(from, to + offset, listener)) blocked++;
            }
            _target = blocked / (float)n;
        }

        private bool IsBlocked(Vector3 from, Vector3 to, Transform listener)
        {
            var dir = to - from;
            var len = dir.magnitude;
            if (len < 0.01f) return false;
            var count = Physics.RaycastNonAlloc(from, dir / len, _hits, len, occluders, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var t = _hits[i].transform;
                if (t == null) continue;
                if (t == transform || t.IsChildOf(transform) || t == listener || listener.IsChildOf(t) || t.IsChildOf(listener)) continue;
                return true;
            }
            return false;
        }

        private void Apply()
        {
            var gain = CurrentGain;
            var cutoff = CurrentCutoff;

            if (_source != null)
            {
                if (_routing == null || !_routing.isActiveAndEnabled)
                {
                    // Someone else changed the volume since our last write: adopt it as the new base instead of overwriting it.
                    if (_lastWrittenVolume >= 0f && !Mathf.Approximately(_source.volume, _lastWrittenVolume)) _sourceBaseVolume = _source.volume;
                    _lastWrittenVolume = _sourceBaseVolume * gain;
                    _source.volume = _lastWrittenVolume;
                }
                else _lastWrittenVolume = -1f;
                if (_lowPass != null)
                {
                    var on = cutoff < 21900f;
                    if (_lowPass.enabled != on) _lowPass.enabled = on;
                    if (on) _lowPass.cutoffFrequency = cutoff;
                }
            }

            if (applyToEmitters)
                for (var e = 0; e < _emitters.Length; e++)
                {
                    if (_emitters[e] == null) continue;
                    var handles = _emitters[e].Handles;
                    for (var i = 0; i < handles.Count; i++) handles[i].SetOcclusion(gain, cutoff);
                }

            for (var i = _tracked.Count - 1; i >= 0; i--)
            {
                if (!_tracked[i].IsValid) { _tracked.RemoveAt(i); continue; }
                _tracked[i].SetOcclusion(gain, cutoff);
            }
        }
    }
}
