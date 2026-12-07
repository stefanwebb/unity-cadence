// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Plays surface-dependent footsteps (and landings) for a character. Steps are triggered by distance
    /// travelled, by animation events (<c>Footstep</c> / <c>OnFootstep</c>, <c>OnLand</c>), or both. The surface
    /// is found with a downward raycast and looked up in a <see cref="SurfaceSoundMap"/> by physics material,
    /// tag or terrain layer. Volume can scale with movement speed.
    /// </summary>
    [AddComponentMenu("Cadence/Footstep Player")]
    public sealed class FootstepPlayer : MonoBehaviour
    {
        /// <summary>What triggers steps.</summary>
        public enum TriggerMode
        {
            /// <summary>Every <c>Stride Length</c> metres travelled while grounded.</summary>
            Distance,
            /// <summary>Only from animation events.</summary>
            AnimationEvents,
            /// <summary>Both.</summary>
            Both,
        }

        [Tooltip("Surface → sound mapping.")]
        [SerializeField] private SurfaceSoundMap surfaces;

        [Tooltip("Footstep when there is no map or nothing matches.")]
        [SerializeField] private SoundEvent fallbackFootstep;

        [Tooltip("What triggers steps.")]
        [SerializeField] private TriggerMode mode = TriggerMode.Distance;

        [Tooltip("Metres between steps (Distance mode).")]
        [SerializeField, Min(0.05f)] private float strideLength = 1.4f;

        [Tooltip("No distance-based steps below this speed (m/s).")]
        [SerializeField, Min(0f)] private float minSpeed = 0.4f;

        [Tooltip("Measure distance in the horizontal plane only.")]
        [SerializeField] private bool horizontalOnly = true;

        [Header("Ground detection")]
        [Tooltip("Ray origin (default: this transform raised by Ray Start Height).")]
        [SerializeField] private Transform footOrigin;
        [SerializeField, Min(0f)] private float rayStartHeight = 0.3f;
        [SerializeField, Min(0.01f)] private float rayLength = 0.6f;
        [Tooltip("Layers that count as ground (exclude the character's own layer).")]
        [SerializeField] private LayerMask groundLayers = ~0;

        [Header("Volume")]
        [Tooltip("Speed (m/s) mapped to the volume range: x = slow, y = fast.")]
        [SerializeField] private Vector2 speedRange = new Vector2(1f, 6f);
        [MinMaxRange(0f, 1f)]
        [SerializeField] private Vector2 volumeRange = new Vector2(0.6f, 1f);

        [Header("Animation events")]
        [Tooltip("Ignore animation events from clips blended in below this weight (avoids double steps in blend trees).")]
        [SerializeField, Range(0f, 1f)] private float minAnimationWeight = 0.5f;

        [Header("Landing")]
        [SerializeField] private bool playLandings = true;
        [Tooltip("Minimum time in the air before a landing sound plays.")]
        [SerializeField, Min(0f)] private float minAirTime = 0.3f;

        private Vector3 _lastPosition;
        private float _distance, _speed, _airTime;
        private bool _grounded, _wasGrounded;
        private CharacterController _controller;

        /// <summary>The surface map.</summary>
        public SurfaceSoundMap Surfaces { get => surfaces; set => surfaces = value; }

        /// <summary>The trigger mode.</summary>
        public TriggerMode Mode { get => mode; set => mode = value; }

        /// <summary>Metres between distance-based steps.</summary>
        public float StrideLength { get => strideLength; set => strideLength = Mathf.Max(0.05f, value); }

        /// <summary>Whether the character was grounded on the last check.</summary>
        public bool IsGrounded => _grounded;

        /// <summary>Current measured speed (m/s).</summary>
        public float Speed => _speed;

        private void OnEnable()
        {
            _controller = GetComponent<CharacterController>();
            _lastPosition = transform.position;
            _distance = 0f;
            _wasGrounded = true;
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            var pos = transform.position;
            var delta = pos - _lastPosition;
            _lastPosition = pos;
            if (horizontalOnly) delta.y = 0f;
            var moved = delta.magnitude;
            _speed = dt > 0f ? moved / dt : 0f;

            _grounded = _controller != null ? _controller.isGrounded || ProbeGround(out _) : ProbeGround(out _);
            if (!_grounded) _airTime += dt;
            else
            {
                if (!_wasGrounded && playLandings && _airTime >= minAirTime) PlaySurfaceSound(SurfaceSoundType.Landing, 1f);
                _airTime = 0f;
            }
            _wasGrounded = _grounded;

            if (mode == TriggerMode.AnimationEvents || !_grounded || _speed < minSpeed) return;
            _distance += moved;
            if (_distance >= strideLength)
            {
                _distance %= strideLength;
                PlayFootstep();
            }
        }

        private bool ProbeGround(out RaycastHit hit)
        {
            var origin = footOrigin != null ? footOrigin.position : transform.position + Vector3.up * rayStartHeight;
            var length = footOrigin != null ? rayLength : rayLength + rayStartHeight;
            return Physics.Raycast(origin, Vector3.down, out hit, length, groundLayers, QueryTriggerInteraction.Ignore);
        }

        private float SpeedVolume()
        {
            if (speedRange.y <= speedRange.x) return volumeRange.y;
            return Mathf.Lerp(volumeRange.x, volumeRange.y, Mathf.InverseLerp(speedRange.x, speedRange.y, _speed));
        }

        /// <summary>Plays one footstep for the surface below (call from code or UnityEvents).</summary>
        public void PlayFootstep() => PlaySurfaceSound(SurfaceSoundType.Footstep, SpeedVolume());

        /// <summary>Plays a landing sound for the surface below.</summary>
        public void PlayLanding() => PlaySurfaceSound(SurfaceSoundType.Landing, 1f);

        /// <summary>Animation event receiver: "Footstep".</summary>
        public void Footstep(AnimationEvent e) => OnFootstep(e);

        /// <summary>Animation event receiver: "OnFootstep" (Starter Assets naming).</summary>
        public void OnFootstep(AnimationEvent e)
        {
            if (mode == TriggerMode.Distance) return;
            if (e != null && e.animatorClipInfo.clip != null && e.animatorClipInfo.weight < minAnimationWeight) return;
            PlayFootstep();
        }

        /// <summary>Animation event receiver: "OnLand" (Starter Assets naming).</summary>
        public void OnLand(AnimationEvent e)
        {
            if (e != null && e.animatorClipInfo.clip != null && e.animatorClipInfo.weight < minAnimationWeight) return;
            PlayLanding();
        }

        private void PlaySurfaceSound(SurfaceSoundType type, float volume)
        {
            var mgr = SoundManager.Instance;
            if (mgr == null) return;
            SoundEvent evt = null;
            Vector3 point;
            if (ProbeGround(out var hit))
            {
                point = hit.point;
                if (surfaces != null) evt = surfaces.Resolve(hit.collider, hit.point, type);
            }
            else
            {
                point = transform.position;
                if (surfaces != null) evt = type == SurfaceSoundType.Landing && surfaces.DefaultLanding != null ? surfaces.DefaultLanding : surfaces.DefaultFootstep;
            }
            if (evt == null) evt = fallbackFootstep;
            if (evt != null) mgr.Play(evt, point, volume);
        }
    }
}
