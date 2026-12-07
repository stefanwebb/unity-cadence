// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using UnityEngine;
using UnityEngine.Audio;

namespace StefanWebb.Cadence
{
    /// <summary>Whether a sound event is positioned in the world.</summary>
    public enum SoundSpatialMode
    {
        /// <summary>Non-positional (UI, music stingers, voice-over).</summary>
        TwoD,
        /// <summary>Positioned in the world, attenuated and panned relative to the AudioListener.</summary>
        ThreeD,
    }

    /// <summary>
    /// A data-driven sound: a set of clips (or procedural <see cref="SfxrClipAsset"/>s) with selection rules,
    /// randomized volume/pitch, voice limits, cooldown, 3D settings and routing. Play it with
    /// <see cref="Play(Vector3)"/>, <see cref="SoundManager"/>, a <see cref="SoundEmitter"/>, or declaratively
    /// from game events (the Zero-Alloc Events integration).
    /// </summary>
    /// <example><code>
    /// [SerializeField] SoundEvent explosion;
    /// void Explode() => explosion.Play(transform.position);
    /// </code></example>
    [CreateAssetMenu(menuName = "Cadence/Sound Event", fileName = "New Sound Event", order = 1100)]
    public sealed class SoundEvent : ScriptableObject
    {
        // ---- Clips ----
        /// <summary>The candidate sounds.</summary>
        [Tooltip("The candidate sounds; one is chosen per play.")]
        public List<SoundEventEntry> entries = new List<SoundEventEntry>();

        /// <summary>How an entry is chosen each time the event plays.</summary>
        [Tooltip("How an entry is chosen each time the event plays.")]
        public SoundPlaybackMode playbackMode = SoundPlaybackMode.RandomNoRepeat;

        // ---- Volume & pitch ----
        /// <summary>Random volume range (linear, min..max).</summary>
        [Tooltip("Random volume range (linear).")]
        [MinMaxRange(0f, 1f)] public Vector2 volume = new Vector2(1f, 1f);

        /// <summary>Random pitch ratio range (1 = original).</summary>
        [Tooltip("Random pitch ratio range (1 = original).")]
        [MinMaxRange(0.1f, 3f)] public Vector2 pitch = new Vector2(1f, 1f);

        /// <summary>Random pitch offset range in semitones, applied on top of <see cref="pitch"/>.</summary>
        [Tooltip("Random pitch offset in semitones, applied on top of Pitch.")]
        [MinMaxRange(-24f, 24f, "st")] public Vector2 semitones = Vector2.zero;

        /// <summary>Random start delay range in seconds.</summary>
        [Tooltip("Random start delay in seconds.")]
        [MinMaxRange(0f, 5f, "s")] public Vector2 delay = Vector2.zero;

        /// <summary>Loop the clip until stopped.</summary>
        [Tooltip("Loop until stopped.")]
        public bool loop;

        /// <summary>Fade-in time in seconds.</summary>
        [Tooltip("Fade-in time in seconds.")]
        [Min(0f)] public float fadeIn;

        /// <summary>Default fade-out time in seconds when stopped.</summary>
        [Tooltip("Default fade-out time in seconds when stopped.")]
        [Min(0f)] public float fadeOut = 0.05f;

        // ---- Limits ----
        /// <summary>Importance 0..100 (higher wins when voices run out).</summary>
        [Tooltip("Importance (higher wins when voices run out).")]
        [Range(0, 100)] public int priority = 50;

        /// <summary>Maximum simultaneous instances of this event (0 = unlimited).</summary>
        [Tooltip("Maximum simultaneous instances (0 = unlimited).")]
        [Min(0)] public int maxInstances;

        /// <summary>What happens when <see cref="maxInstances"/> is reached.</summary>
        [Tooltip("What happens when Max Instances is reached: stop an existing instance, or (None) don't play.")]
        public VoiceStealPolicy stealPolicy = VoiceStealPolicy.Oldest;

        /// <summary>Minimum seconds between two plays (0 = none).</summary>
        [Tooltip("Minimum seconds between two plays (0 = none).")]
        [Min(0f)] public float cooldown;

        // ---- Spatial ----
        /// <summary>2D or 3D.</summary>
        [Tooltip("2D (non-positional) or 3D (positioned in the world).")]
        public SoundSpatialMode spatialMode = SoundSpatialMode.ThreeD;

        /// <summary>3D blend when <see cref="spatialMode"/> is 3D (1 = fully 3D).</summary>
        [Tooltip("How 3D the sound is (1 = fully 3D).")]
        [Range(0f, 1f)] public float spatialBlend = 1f;

        /// <summary>Distance within which the sound is at full volume.</summary>
        [Tooltip("Distance within which the sound is at full volume.")]
        [Min(0.01f)] public float minDistance = 1f;

        /// <summary>Distance beyond which the sound stops attenuating (or is silent with linear rolloff).</summary>
        [Tooltip("Distance where attenuation stops (or reaches silence with linear rolloff).")]
        [Min(0.02f)] public float maxDistance = 50f;

        /// <summary>Distance attenuation curve.</summary>
        [Tooltip("Distance attenuation curve.")]
        public AudioRolloffMode rolloff = AudioRolloffMode.Logarithmic;

        /// <summary>Custom rolloff (x = distance / max distance, y = volume) when <see cref="rolloff"/> is Custom.</summary>
        [Tooltip("Custom rolloff curve (x = distance / max distance).")]
        public AnimationCurve customRolloff = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        /// <summary>Doppler scale.</summary>
        [Tooltip("Doppler scale (0 = off).")]
        [Range(0f, 5f)] public float dopplerLevel = 1f;

        /// <summary>Spread angle of a 3D sound in speaker space (degrees).</summary>
        [Tooltip("Spread angle in degrees.")]
        [Range(0f, 360f)] public float spread;

        /// <summary>Stereo pan for 2D playback.</summary>
        [Tooltip("Stereo pan for 2D playback.")]
        [Range(-1f, 1f)] public float stereoPan;

        /// <summary>Amount sent to reverb zones.</summary>
        [Tooltip("Amount sent to reverb zones.")]
        [Range(0f, 1.1f)] public float reverbZoneMix = 1f;

        // ---- Routing ----
        /// <summary>Output bus (null = the SoundManager's default bus).</summary>
        [Tooltip("Output bus (empty = the SoundManager's default bus).")]
        public SoundBus bus;

        /// <summary>Optional AudioMixerGroup (overrides the bus's group).</summary>
        [Tooltip("Optional AudioMixerGroup (overrides the bus's mixer group).")]
        public AudioMixerGroup mixerGroup;

        /// <summary>Keep playing while AudioListener.pause is set (e.g. pause-menu sounds).</summary>
        [Tooltip("Keep playing while AudioListener.pause is true (pause-menu sounds).")]
        public bool ignoreListenerPause;

        // ---- Runtime state ----
        private static readonly List<SoundEvent> s_loaded = new List<SoundEvent>();
        private static int s_nextRuntimeId = 1;

        [NonSerialized] private ClipSelector _selector;
        [NonSerialized] private float[] _weights = Array.Empty<float>();
        [NonSerialized] private float _lastPlayTime = float.NegativeInfinity;
        [NonSerialized] private int _activeInstances;
        [NonSerialized] private int _runtimeId;
        [NonSerialized] private bool _warnedEmpty;

        /// <summary>True for 3D events.</summary>
        public bool Is3D => spatialMode == SoundSpatialMode.ThreeD && spatialBlend > 0f;

        /// <summary>Instances currently playing (runtime).</summary>
        public int ActiveInstances => _activeInstances;

        /// <summary>A small integer unique to this event for the session (used for instance-limit grouping).</summary>
        public int RuntimeId => _runtimeId != 0 ? _runtimeId : (_runtimeId = s_nextRuntimeId++);

        /// <summary>Unscaled time of the last successful play (runtime).</summary>
        public float LastPlayTime => _lastPlayTime;

        /// <summary>True while the cooldown blocks a new play at unscaled time <paramref name="now"/>.</summary>
        public bool IsCoolingDown(float now) => cooldown > 0f && now - _lastPlayTime < cooldown;

        /// <summary>
        /// Picks the next entry according to <see cref="playbackMode"/>; returns false if no entry has a
        /// source and positive weight.
        /// </summary>
        public bool TrySelect(out SoundEventEntry entry, out AudioClip clip)
        {
            entry = null;
            clip = null;
            var n = entries != null ? entries.Count : 0;
            if (n == 0) return WarnEmpty();
            if (_weights.Length != n) _weights = new float[n];
            for (var i = 0; i < n; i++)
            {
                var e = entries[i];
                _weights[i] = e != null && e.HasSource ? e.weight : 0f;
            }
            if (_selector == null) _selector = new ClipSelector(Environment.TickCount ^ RuntimeId * 7919);
            _selector.Mode = playbackMode;
            var index = _selector.Next(_weights);
            if (index < 0) return WarnEmpty();
            entry = entries[index];
            clip = entry.Resolve();
            return clip != null || WarnEmpty();
        }

        private bool WarnEmpty()
        {
            if (!_warnedEmpty && Application.isPlaying)
            {
                _warnedEmpty = true;
                Debug.LogWarning($"[Cadence] Sound event '{name}' has no playable clips.", this);
            }
            return false;
        }

        /// <summary>A random volume from <see cref="volume"/>.</summary>
        public float SampleVolume() => UnityEngine.Random.Range(Mathf.Min(volume.x, volume.y), Mathf.Max(volume.x, volume.y));

        /// <summary>A random pitch ratio from <see cref="pitch"/> and <see cref="semitones"/>.</summary>
        public float SamplePitch()
        {
            var ratio = UnityEngine.Random.Range(Mathf.Min(pitch.x, pitch.y), Mathf.Max(pitch.x, pitch.y));
            var st = UnityEngine.Random.Range(Mathf.Min(semitones.x, semitones.y), Mathf.Max(semitones.x, semitones.y));
            return st == 0f ? ratio : ratio * SoundMath.SemitonesToRatio(st);
        }

        /// <summary>A random delay from <see cref="delay"/>.</summary>
        public float SampleDelay() => delay.y <= 0f ? 0f : UnityEngine.Random.Range(Mathf.Min(delay.x, delay.y), Mathf.Max(delay.x, delay.y));

        /// <summary>Generates sfxr clips and loads clip data for every entry so the first play doesn't hitch.</summary>
        public void Preload()
        {
            if (entries == null) return;
            foreach (var e in entries)
            {
                var c = e?.Resolve();
                if (c != null && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
            }
        }

        // ---- Convenience playback (requires Play mode) ----

        /// <summary>Plays non-positionally (2D) through the <see cref="SoundManager"/>.</summary>
        public SoundHandle Play() => SoundManager.Instance != null ? SoundManager.Instance.Play(this) : SoundHandle.None;

        /// <summary>Plays at a world position.</summary>
        public SoundHandle Play(Vector3 position) => SoundManager.Instance != null ? SoundManager.Instance.Play(this, position) : SoundHandle.None;

        /// <summary>Plays attached to a transform (follows it while playing).</summary>
        public SoundHandle Play(Transform follow) => SoundManager.Instance != null ? SoundManager.Instance.Play(this, follow) : SoundHandle.None;

        /// <summary>Plays as a 2D UI sound (UI bus by default, ignores listener pause).</summary>
        public SoundHandle PlayUI() => SoundManager.Instance != null ? SoundManager.Instance.PlayUI(this) : SoundHandle.None;

        /// <summary>Stops every playing instance of this event.</summary>
        public void StopAll(float fadeOut = -1f)
        {
            if (SoundManager.HasInstance) SoundManager.Instance.StopAll(this, fadeOut);
        }

        internal void OnInstanceStarted(float now)
        {
            _activeInstances++;
            _lastPlayTime = now;
        }

        internal void OnInstanceEnded()
        {
            if (_activeInstances > 0) _activeInstances--;
        }

        private void ResetRuntime()
        {
            _lastPlayTime = float.NegativeInfinity;
            _activeInstances = 0;
            _warnedEmpty = false;
            _selector?.Reset();
        }

        private void OnEnable()
        {
            if (!s_loaded.Contains(this)) s_loaded.Add(this);
            ResetRuntime();
        }

        private void OnDisable() => s_loaded.Remove(this);

        private void OnValidate()
        {
            if (maxDistance < minDistance + 0.01f) maxDistance = minDistance + 0.01f;
            _warnedEmpty = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAllRuntimeState()
        {
            for (var i = s_loaded.Count - 1; i >= 0; i--)
            {
                if (s_loaded[i] == null) s_loaded.RemoveAt(i);
                else s_loaded[i].ResetRuntime();
            }
        }
    }
}
