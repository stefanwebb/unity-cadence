// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StefanWebb.Sound
{
    /// <summary>
    /// An ambience region: looping beds (wind, room tone, forest) that fade in while the AudioListener is
    /// inside the zone and fade out when it leaves, plus random one-shots (birds, drips, distant thunder)
    /// spawned around the listener at random intervals and distances.
    /// <para>
    /// The zone's volume is a smooth weight: 1 inside, falling to 0 over <c>Blend Distance</c> outside, then
    /// smoothed by the fade times, so neighbouring zones crossfade naturally. Nested zones: give the inner
    /// zone a higher priority and tick <c>Exclusive</c> to fade out lower-priority zones while inside it.
    /// The shape can be the zone's own convex colliders (no Rigidbody or physics messages needed; mark them
    /// as triggers), a sphere or a box.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonority/Ambient Zone")]
    public sealed class AmbientZone : MonoBehaviour
    {
        /// <summary>How the zone volume is defined.</summary>
        public enum ZoneShape
        {
            /// <summary>Convex colliders on this GameObject and its children.</summary>
            Colliders,
            /// <summary>A sphere of <c>radius</c> around the transform.</summary>
            Sphere,
            /// <summary>An oriented box of <c>boxSize</c> around the transform.</summary>
            Box,
            /// <summary>Everywhere (always active).</summary>
            Global,
        }

        /// <summary>A looping ambience layer.</summary>
        [Serializable]
        public sealed class Bed
        {
            /// <summary>The looping sound (its event should have Loop enabled).</summary>
            [Tooltip("A looping sound event.")]
            public SoundEvent sound;
            /// <summary>Layer volume.</summary>
            [Range(0f, 1f)] public float volume = 1f;
        }

        /// <summary>A randomly scattered one-shot.</summary>
        [Serializable]
        public sealed class OneShot
        {
            /// <summary>The sound (3D events are placed around the listener).</summary>
            [Tooltip("Sound to scatter around the listener (use a 3D event).")]
            public SoundEvent sound;
            /// <summary>Seconds between plays (random range).</summary>
            [MinMaxRange(0.1f, 120f, "s")] public Vector2 interval = new Vector2(3f, 10f);
            /// <summary>Horizontal distance from the listener (random range).</summary>
            [MinMaxRange(0f, 200f, "m")] public Vector2 distance = new Vector2(5f, 25f);
            /// <summary>Height relative to the listener (random range).</summary>
            [MinMaxRange(-50f, 100f, "m")] public Vector2 height = new Vector2(0f, 6f);
            [NonSerialized] internal float Timer = -1f;
        }

        [Tooltip("Looping beds.")]
        [SerializeField] private List<Bed> beds = new List<Bed>();

        [Tooltip("Random one-shots around the listener.")]
        [SerializeField] private List<OneShot> oneShots = new List<OneShot>();

        [Header("Shape")]
        [SerializeField] private ZoneShape shape = ZoneShape.Colliders;
        [SerializeField, Min(0f)] private float radius = 10f;
        [SerializeField] private Vector3 boxSize = new Vector3(20f, 10f, 20f);
        [Tooltip("Distance outside the shape over which the zone fades to silence.")]
        [SerializeField, Min(0f)] private float blendDistance = 4f;

        [Header("Behaviour")]
        [Tooltip("Seconds to fade in when entering.")]
        [SerializeField, Min(0f)] private float fadeInTime = 1.5f;
        [Tooltip("Seconds to fade out when leaving.")]
        [SerializeField, Min(0f)] private float fadeOutTime = 2.5f;
        [Tooltip("Zones with higher priority and Exclusive set fade out lower-priority zones while the listener is inside them.")]
        [SerializeField] private int priority;
        [SerializeField] private bool exclusive;
        [Tooltip("One-shots spawn only while the zone weight is at least this.")]
        [SerializeField, Range(0f, 1f)] private float oneShotMinWeight = 0.5f;

        private static readonly List<AmbientZone> s_zones = new List<AmbientZone>();
        private readonly List<Collider> _colliders = new List<Collider>();
        private SoundHandle[] _bedHandles = Array.Empty<SoundHandle>();
        private float _weight, _rawTarget;
        private bool _warnedMesh;

        /// <summary>Current smoothed zone weight 0..1.</summary>
        public float Weight => _weight;

        /// <summary>Weight from position alone (before suppression and smoothing).</summary>
        public float RawWeight => _rawTarget;

        /// <summary>The zone's priority.</summary>
        public int Priority => priority;

        /// <summary>The looping beds.</summary>
        public List<Bed> Beds => beds;

        /// <summary>The random one-shots.</summary>
        public List<OneShot> OneShots => oneShots;

        private void OnEnable()
        {
            s_zones.Add(this);
            RefreshColliders();
        }

        private void OnDisable()
        {
            s_zones.Remove(this);
            for (var i = 0; i < _bedHandles.Length; i++) _bedHandles[i].Stop(Mathf.Max(0.1f, fadeOutTime * 0.5f));
            _weight = 0f;
        }

        /// <summary>Re-reads the colliders that define the zone (call after adding colliders at runtime).</summary>
        public void RefreshColliders()
        {
            _colliders.Clear();
            GetComponentsInChildren(false, _colliders);
        }

        /// <summary>Raw zone weight for a world position: 1 inside, fading to 0 over the blend distance.</summary>
        public float EvaluateWeight(Vector3 p)
        {
            float d;
            switch (shape)
            {
                case ZoneShape.Global: return 1f;
                case ZoneShape.Sphere:
                    d = Mathf.Max(0f, Vector3.Distance(p, transform.position) - radius);
                    break;
                case ZoneShape.Box:
                {
                    var local = transform.InverseTransformPoint(p);
                    var s = transform.lossyScale;
                    var half = boxSize * 0.5f;
                    var q = new Vector3(Mathf.Max(0f, Mathf.Abs(local.x) - half.x) * s.x,
                        Mathf.Max(0f, Mathf.Abs(local.y) - half.y) * s.y,
                        Mathf.Max(0f, Mathf.Abs(local.z) - half.z) * s.z);
                    d = q.magnitude;
                    break;
                }
                default:
                    d = float.PositiveInfinity;
                    for (var i = 0; i < _colliders.Count; i++)
                    {
                        var c = _colliders[i];
                        if (c == null || !c.enabled) continue;
                        if (c is MeshCollider mc && !mc.convex)
                        {
                            if (!_warnedMesh) { _warnedMesh = true; Debug.LogWarning("[Sonority] AmbientZone ignores non-convex MeshColliders.", this); }
                            continue;
                        }
                        var cp = c.ClosestPoint(p);
                        var dist = (cp - p).magnitude;
                        if (dist < d) d = dist;
                        if (d <= 0f) break;
                    }
                    break;
            }
            if (d <= 0f) return 1f;
            return blendDistance <= 0f ? 0f : Mathf.Clamp01(1f - d / blendDistance);
        }

        private void Update()
        {
            var listener = SoundListenerTracker.Transform;
            var mgr = SoundManager.Instance;
            if (mgr == null) return;
            var dt = Time.unscaledDeltaTime;

            _rawTarget = listener != null ? EvaluateWeight(listener.position) : 0f;
            var target = _rawTarget;
            for (var i = 0; i < s_zones.Count; i++)
            {
                var z = s_zones[i];
                if (z == this || !z.exclusive || z.priority <= priority) continue;
                target *= 1f - z._rawTarget;
            }

            var rate = target > _weight ? (fadeInTime > 0f ? dt / fadeInTime : 1f) : (fadeOutTime > 0f ? dt / fadeOutTime : 1f);
            _weight = Mathf.MoveTowards(_weight, target, rate);

            UpdateBeds(mgr, listener);
            if (listener != null && _weight >= oneShotMinWeight && _weight > 0f) UpdateOneShots(mgr, listener, dt);
        }

        private void UpdateBeds(SoundManager mgr, Transform listener)
        {
            if (_bedHandles.Length != beds.Count) Array.Resize(ref _bedHandles, beds.Count);
            for (var i = 0; i < beds.Count; i++)
            {
                var bed = beds[i];
                if (bed == null || bed.sound == null) continue;
                var h = _bedHandles[i];
                var audible = _weight > 0.001f;
                if (audible)
                {
                    if (!h.IsValid || !h.IsPlaying)
                    {
                        // Base volume 1; the zone weight is applied as the handle's volume multiplier below
                        // (in the same frame, before the audio thread hears anything).
                        h = listener != null && bed.sound.Is3D ? mgr.Play(bed.sound, listener) : mgr.Play(bed.sound);
                        _bedHandles[i] = h;
                    }
                    h.SetVolume(_weight * bed.volume);
                }
                else if (h.IsValid)
                {
                    h.Stop(0.1f);
                    _bedHandles[i] = SoundHandle.None;
                }
            }
        }

        private void UpdateOneShots(SoundManager mgr, Transform listener, float dt)
        {
            for (var i = 0; i < oneShots.Count; i++)
            {
                var o = oneShots[i];
                if (o == null || o.sound == null) continue;
                if (o.Timer < 0f) o.Timer = UnityEngine.Random.Range(o.interval.x, o.interval.y) * UnityEngine.Random.Range(0.2f, 1f);
                o.Timer -= dt;
                if (o.Timer > 0f) continue;
                o.Timer = UnityEngine.Random.Range(Mathf.Min(o.interval.x, o.interval.y), Mathf.Max(o.interval.x, o.interval.y));
                var dir = UnityEngine.Random.insideUnitCircle;
                if (dir.sqrMagnitude < 1e-4f) dir = Vector2.right;
                dir.Normalize();
                var dist = UnityEngine.Random.Range(o.distance.x, o.distance.y);
                var pos = listener.position + new Vector3(dir.x * dist, UnityEngine.Random.Range(o.height.x, o.height.y), dir.y * dist);
                mgr.Play(o.sound, pos, _weight);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 0.5f, 0.8f);
            var m = Gizmos.matrix;
            switch (shape)
            {
                case ZoneShape.Sphere:
                    Gizmos.DrawWireSphere(transform.position, radius);
                    Gizmos.color = new Color(0.3f, 0.8f, 0.5f, 0.25f);
                    Gizmos.DrawWireSphere(transform.position, radius + blendDistance);
                    break;
                case ZoneShape.Box:
                    Gizmos.matrix = transform.localToWorldMatrix;
                    Gizmos.DrawWireCube(Vector3.zero, boxSize);
                    Gizmos.matrix = m;
                    break;
            }
        }
    }
}
