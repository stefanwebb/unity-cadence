// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// The sound-effect playback service: a fixed pool of AudioSources ("voices") with a global voice limit,
    /// priority-based stealing, per-event instance limits and cooldowns, fades, following, buses and ducking.
    /// <para>
    /// Created automatically (DontDestroyOnLoad) the first time <see cref="Instance"/> is used in Play mode, or
    /// place one in your first scene to configure it. After warm-up, playing a sound allocates no managed
    /// memory. All methods must be called on the main thread.
    /// </para>
    /// </summary>
    /// <example><code>
    /// SoundHandle h = SoundManager.Instance.Play(footstep, transform.position);
    /// SoundManager.Instance.PlayUI(clickSound);
    /// SoundManager.Instance.Play(engineLoop, carTransform).SetPitch(1.2f);
    /// </code></example>
    [AddComponentMenu("Cadence/Sound Manager")]
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class SoundManager : MonoBehaviour
    {
        [Tooltip("Size of the voice pool: the maximum number of simultaneous sounds.")]
        [SerializeField, Range(1, 256)] private int maxVoices = 32;

        [Tooltip("When all voices are busy, a new sound steals the lowest-priority voice (never a higher-priority one). Among equal priorities this decides which.")]
        [SerializeField] private VoiceStealPolicy stealPolicy = VoiceStealPolicy.Quietest;

        [Tooltip("Fade-out time for instances stopped by an event's Max Instances limit.")]
        [SerializeField, Min(0f)] private float stealFadeTime = 0.04f;

        [Tooltip("The root bus (shown in the Voice Monitor; optional).")]
        [SerializeField] private SoundBus masterBus;

        [Tooltip("Bus for sound events that don't specify one (typically SFX).")]
        [SerializeField] private SoundBus defaultBus;

        [Tooltip("Bus for PlayUI sounds that don't specify one.")]
        [SerializeField] private SoundBus uiBus;

        [Tooltip("Other buses to load at startup (so persisted volumes are restored and ducking runs even before they're used).")]
        [SerializeField] private List<SoundBus> buses = new List<SoundBus>();

        [Tooltip("Events whose clips are loaded/generated at startup.")]
        [SerializeField] private List<SoundEvent> preloadEvents = new List<SoundEvent>();

        [Tooltip("Keep the manager (and its playing sounds) alive across scene loads.")]
        [SerializeField] private bool persistAcrossScenes = true;

        [Tooltip("Raise SoundStarted/SoundFinished events on the Zero-Alloc Events bus (requires com.stefanwebb.events).")]
        [SerializeField] private bool raiseSoundNotifications;

        [Tooltip("EventSoundMap assets that are active for the whole session (requires com.stefanwebb.events). Other asset types are ignored, with a warning.")]
        [SerializeField] private List<ScriptableObject> globalEventSoundMaps = new List<ScriptableObject>();

        private sealed class Voice
        {
            public int Index;
            public int Id;
            public GameObject GameObject;
            public Transform Transform;
            public AudioSource Source;
            public AudioLowPassFilter LowPass;
            public SoundVoiceState State;
            public SoundVoiceState StateBeforePause;
            public SoundEvent Event;
            public SoundBus Bus;
            public int Priority;
            public int Group;
            public float BaseVolume, BasePitch, UserPitch, OcclusionGain, LowPassHz;
            public GainRamp UserVolume;
            public GainRamp Fade;
            public float CurrentVolume;
            public float DelayLeft;
            public double StartTime;
            public int StartFrame;
            public Transform Follow;
            public bool Is3D, BusCounted, InstanceCounted;
        }

        private static SoundManager s_instance;
        private static bool s_quitting;
        private static int s_nextId = 1;

        private Voice[] _voices = Array.Empty<Voice>();
        private VoiceCandidate[] _candidates = Array.Empty<VoiceCandidate>();
        private SoundEvent _clipTemplate2D, _clipTemplate3D;
        private bool _initialized;
        private int _activeCount;

        // ---- Static access & lifecycle ------------------------------------------------------------

        /// <summary>
        /// The manager. In Play mode it is found in the scene or created on first access; in Edit mode or
        /// while the application quits it is null.
        /// </summary>
        public static SoundManager Instance
        {
            get
            {
                if (s_instance != null) return s_instance;
                if (!Application.isPlaying || s_quitting) return null;
                var existing = FindAnyObjectByType<SoundManager>();
                if (existing != null) { existing.Initialize(); return s_instance; }
                var go = new GameObject("Cadence Sound Manager");
                go.AddComponent<SoundManager>();
                return s_instance;
            }
        }

        /// <summary>True if a manager exists (never creates one).</summary>
        public static bool HasInstance => s_instance != null;

        /// <summary>Raised when a manager has initialized its voice pool.</summary>
        public static event Action<SoundManager> Initialized;

        /// <summary>
        /// Raised when a voice actually starts playing (after any delay). Event is null for plain clips.
        /// <para>
        /// For a sound without a start delay this is raised <b>synchronously inside</b>
        /// <see cref="Play(SoundEvent,float,float)"/> (and the other Play methods), i.e. before the caller has
        /// received the returned <see cref="SoundHandle"/>. Handlers therefore cannot compare the handle with one the
        /// caller stored from that call; identify the sound by its event or position, or let the caller act on the
        /// returned handle. Delayed sounds raise it later, from the manager's <c>Update</c>.
        /// </para>
        /// </summary>
        public static event Action<SoundHandle, SoundEvent, Vector3> SoundStarted;

        /// <summary>Raised when a voice is released (finished, stopped or stolen). Event is null for plain clips.</summary>
        public static event Action<SoundHandle, SoundEvent> SoundFinished;

        /// <summary>Size of the voice pool.</summary>
        public int MaxVoices => maxVoices;

        /// <summary>Number of voices in use.</summary>
        public int ActiveVoiceCount => _activeCount;

        /// <summary>Root bus, for tools (optional).</summary>
        public SoundBus MasterBus { get => masterBus; set => masterBus = value; }

        /// <summary>Bus for events without a bus.</summary>
        public SoundBus DefaultBus { get => defaultBus; set => defaultBus = value; }

        /// <summary>Bus for UI sounds without a bus.</summary>
        public SoundBus UIBus { get => uiBus; set => uiBus = value; }

        /// <summary>Additional buses configured on the manager.</summary>
        public IReadOnlyList<SoundBus> Buses => buses;

        /// <summary>Policy for choosing among equal-priority voices when the pool is full.</summary>
        public VoiceStealPolicy StealPolicy { get => stealPolicy; set => stealPolicy = value; }

        /// <summary>Whether the event-bus integration raises SoundStarted/SoundFinished notifications.</summary>
        public bool RaiseSoundNotifications { get => raiseSoundNotifications; set => raiseSoundNotifications = value; }

        /// <summary>
        /// Session-wide EventSoundMap assets (used by the Zero-Alloc Events integration). Typed as
        /// ScriptableObject because the runtime assembly cannot reference the optional Events assembly; entries
        /// of any other type are ignored (the component warns about them in the Inspector / console).
        /// </summary>
        public IReadOnlyList<ScriptableObject> GlobalEventSoundMaps => globalEventSoundMaps;

        private const string EventSoundMapTypeName = "StefanWebb.Cadence.Events.EventSoundMap";

        private void OnValidate()
        {
            if (globalEventSoundMaps == null) return;
            for (var i = 0; i < globalEventSoundMaps.Count; i++)
            {
                var map = globalEventSoundMaps[i];
                if (map == null || map.GetType().FullName == EventSoundMapTypeName) continue;
                Debug.LogWarning($"[Cadence] SoundManager '{name}': Global Event Sound Maps element {i} ('{map.name}') is a " +
                                 $"{map.GetType().Name}, not an EventSoundMap, and will be ignored.", this);
            }
        }

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Debug.LogWarning("[Cadence] A second SoundManager was found and disabled; only the first one is used.", this);
                enabled = false;
                return;
            }
            Initialize();
        }

        private void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            s_instance = this;
            if (persistAcrossScenes)
            {
                if (transform.parent == null) DontDestroyOnLoad(gameObject);
                else Debug.LogWarning("[Cadence] SoundManager is not a root object, so it can't persist across scenes.", this);
            }

            _voices = new Voice[maxVoices];
            _candidates = new VoiceCandidate[maxVoices];
            for (var i = 0; i < maxVoices; i++)
            {
                var go = new GameObject("Voice " + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                var lp = go.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = 22000f;
                lp.enabled = false;
                _voices[i] = new Voice { Index = i, GameObject = go, Transform = go.transform, Source = src, LowPass = lp };
            }

            _clipTemplate2D = CreateTemplate(SoundSpatialMode.TwoD);
            _clipTemplate3D = CreateTemplate(SoundSpatialMode.ThreeD);

            if (masterBus != null) masterBus.EnsureLoaded();
            if (defaultBus != null) defaultBus.EnsureLoaded();
            if (uiBus != null) uiBus.EnsureLoaded();
            foreach (var b in buses) if (b != null) b.EnsureLoaded();
            foreach (var e in preloadEvents) if (e != null) e.Preload();

            Initialized?.Invoke(this);
        }

        private static SoundEvent CreateTemplate(SoundSpatialMode mode)
        {
            var t = ScriptableObject.CreateInstance<SoundEvent>();
            t.name = "Clip";
            t.hideFlags = HideFlags.HideAndDontSave;
            t.spatialMode = mode;
            t.fadeOut = 0.02f;
            return t;
        }

        private void OnDestroy()
        {
            if (s_instance != this) return;
            for (var i = 0; i < _voices.Length; i++) Release(_voices[i]);
            if (_clipTemplate2D != null) Destroy(_clipTemplate2D);
            if (_clipTemplate3D != null) Destroy(_clipTemplate3D);
            s_instance = null;
        }

        private static void OnQuitting() => s_quitting = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance = null;
            s_quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
            Initialized = null;
            SoundStarted = null;
            SoundFinished = null;
        }

        // ---- Playback -----------------------------------------------------------------------------

        private struct PlayArgs
        {
            public Vector3 Position;
            public Transform Follow;
            public bool HasPosition, UI;
            public float Volume, Pitch;
        }

        /// <summary>Plays an event non-positionally (2D).</summary>
        public SoundHandle Play(SoundEvent soundEvent, float volume = 1f, float pitch = 1f)
        {
            var a = new PlayArgs { Volume = volume, Pitch = pitch };
            return PlayInternal(soundEvent, null, null, ref a);
        }

        /// <summary>Plays an event at a world position (2D events ignore the position).</summary>
        public SoundHandle Play(SoundEvent soundEvent, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            var a = new PlayArgs { Position = position, HasPosition = true, Volume = volume, Pitch = pitch };
            return PlayInternal(soundEvent, null, null, ref a);
        }

        /// <summary>Plays an event that follows <paramref name="follow"/> while it plays (stays put if the transform is destroyed).</summary>
        public SoundHandle Play(SoundEvent soundEvent, Transform follow, float volume = 1f, float pitch = 1f)
        {
            var a = new PlayArgs { Follow = follow, HasPosition = follow != null, Position = follow != null ? follow.position : default, Volume = volume, Pitch = pitch };
            return PlayInternal(soundEvent, null, null, ref a);
        }

        /// <summary>Plays an event as a UI sound: always 2D, on the UI bus unless the event has a bus, ignoring listener pause.</summary>
        public SoundHandle PlayUI(SoundEvent soundEvent, float volume = 1f, float pitch = 1f)
        {
            var a = new PlayArgs { UI = true, Volume = volume, Pitch = pitch };
            return PlayInternal(soundEvent, null, null, ref a);
        }

        /// <summary>Plays a plain clip at a position in 3D (default 3D settings) on <paramref name="bus"/> (or the default bus).</summary>
        public SoundHandle PlayClip(AudioClip clip, Vector3 position, SoundBus bus = null, float volume = 1f, float pitch = 1f)
        {
            if (clip == null) return SoundHandle.None;
            if (!_initialized) Initialize();
            var a = new PlayArgs { Position = position, HasPosition = true, Volume = volume, Pitch = pitch };
            return PlayInternal(_clipTemplate3D, clip, bus, ref a);
        }

        /// <summary>Plays a plain clip non-positionally on <paramref name="bus"/> (or the default bus).</summary>
        public SoundHandle PlayClip2D(AudioClip clip, SoundBus bus = null, float volume = 1f, float pitch = 1f)
        {
            if (clip == null) return SoundHandle.None;
            if (!_initialized) Initialize();
            var a = new PlayArgs { Volume = volume, Pitch = pitch };
            return PlayInternal(_clipTemplate2D, clip, bus, ref a);
        }

        private SoundHandle PlayInternal(SoundEvent evt, AudioClip clipOverride, SoundBus busOverride, ref PlayArgs a)
        {
            if (evt == null || !enabled) return SoundHandle.None;
            if (!_initialized) Initialize();
            var now = Time.unscaledTime;
            var isClip = clipOverride != null;

            SoundEventEntry entry = null;
            var clip = clipOverride;
            if (!isClip)
            {
                if (evt.IsCoolingDown(now)) return SoundHandle.None;
                if (!evt.TrySelect(out entry, out clip)) return SoundHandle.None;
            }

            // Decide everything before stopping anything: if the new sound can't get a voice, nothing changes.
            var atInstanceLimit = !isClip && evt.maxInstances > 0 && evt.ActiveInstances >= evt.maxInstances;
            var index = -1;
            var instanceVictim = -1;
            if (!atInstanceLimit)
                for (var i = 0; i < _voices.Length; i++) if (_voices[i].State == SoundVoiceState.Free) { index = i; break; }
            if (index < 0)
            {
                FillCandidates();
                if (!VoiceStealing.TryAllocate(_candidates, evt.RuntimeId, atInstanceLimit, evt.stealPolicy, evt.priority, stealPolicy,
                        out index, out instanceVictim))
                    return SoundHandle.None;
            }
            // An instance over the event's limit fades out; when the pool is full the new sound reuses its voice instead.
            if (instanceVictim >= 0) BeginStop(_voices[instanceVictim], stealFadeTime);
            if (_voices[index].State != SoundVoiceState.Free) Release(_voices[index]);

            var v = _voices[index];
            var src = v.Source;
            var is3D = !a.UI && a.HasPosition && evt.Is3D;
            var bus = busOverride != null ? busOverride : evt.bus != null ? evt.bus : a.UI && uiBus != null ? uiBus : defaultBus;

            src.clip = clip;
            src.loop = evt.loop;
            src.priority = Mathf.Clamp(Mathf.RoundToInt(256f - evt.priority * 2.56f), 0, 256);
            src.outputAudioMixerGroup = evt.mixerGroup != null ? evt.mixerGroup : bus != null ? bus.ResolveMixerGroup() : null;
            src.ignoreListenerPause = evt.ignoreListenerPause || a.UI;
            src.reverbZoneMix = evt.reverbZoneMix;
            if (is3D)
            {
                src.spatialBlend = evt.spatialBlend;
                src.minDistance = evt.minDistance;
                src.maxDistance = Mathf.Max(evt.maxDistance, evt.minDistance + 0.01f);
                src.rolloffMode = evt.rolloff;
                if (evt.rolloff == AudioRolloffMode.Custom && evt.customRolloff != null)
                    src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, evt.customRolloff);
                src.dopplerLevel = evt.dopplerLevel;
                src.spread = evt.spread;
                src.panStereo = 0f;
            }
            else
            {
                src.spatialBlend = 0f;
                src.dopplerLevel = 0f;
                src.spread = 0f;
                src.panStereo = evt.stereoPan;
            }

            var entryVolume = entry != null ? entry.volume : 1f;
            var entryPitch = entry != null && entry.semitones != 0f ? SoundMath.SemitonesToRatio(entry.semitones) : 1f;
            v.BaseVolume = evt.SampleVolume() * entryVolume * Mathf.Max(0f, a.Volume);
            v.BasePitch = evt.SamplePitch() * entryPitch * (a.Pitch > 0f ? a.Pitch : 1f);
            v.UserPitch = 1f;
            v.UserVolume.Set(1f);
            v.OcclusionGain = 1f;
            v.LowPassHz = 22000f;
            v.LowPass.enabled = false;
            src.pitch = v.BasePitch;

            v.Follow = a.Follow;
            v.Transform.position = a.HasPosition ? a.Position : SoundListenerTracker.Position;
            v.Is3D = is3D;

            if (evt.fadeIn > 0f) { v.Fade.Set(0f); v.Fade.Start(1f, evt.fadeIn); }
            else v.Fade.Set(1f);

            if (++s_nextId <= 0) s_nextId = 1;
            v.Id = s_nextId;
            v.Event = isClip ? null : evt;
            v.Bus = bus;
            v.Priority = evt.priority;
            v.Group = isClip ? -1 : evt.RuntimeId;
            v.StartTime = Time.unscaledTimeAsDouble;
            v.BusCounted = false;
            v.InstanceCounted = !isClip;
            if (!isClip) evt.OnInstanceStarted(now);
            _activeCount++;

            var delay = isClip ? 0f : evt.SampleDelay();
            if (delay > 0f) { v.State = SoundVoiceState.Delayed; v.DelayLeft = delay; }
            else StartVoice(v);
            ApplyVolume(v);
            return new SoundHandle(index, v.Id);
        }

        private void StartVoice(Voice v)
        {
            v.State = SoundVoiceState.Playing;
            v.StartFrame = Time.frameCount;
            v.Source.Play();
            if (v.Bus != null) { v.Bus.AddVoice(); v.BusCounted = true; }
            SoundStarted?.Invoke(new SoundHandle(v.Index, v.Id), v.Event, v.Transform.position);
        }

        private void FillCandidates()
        {
            var listener = SoundListenerTracker.Position;
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                ref var c = ref _candidates[i];
                c.Active = v.State != SoundVoiceState.Free;
                c.Priority = v.Priority;
                c.StartTime = v.StartTime;
                c.Group = v.Group;
                c.Protected = v.State == SoundVoiceState.Stopping;
                if (v.Is3D)
                {
                    var d = Vector3.Distance(v.Transform.position, listener);
                    c.Distance = d;
                    var min = Mathf.Max(0.01f, v.Source.minDistance);
                    c.Volume = v.CurrentVolume * (d <= min ? 1f : min / d);
                }
                else
                {
                    c.Distance = 0f;
                    c.Volume = v.CurrentVolume;
                }
            }
        }

        private void ApplyVolume(Voice v)
        {
            var vol = v.BaseVolume * v.UserVolume.Value * v.OcclusionGain * v.Fade.Value;
            if (v.Bus != null) vol *= v.Bus.EffectiveVolume;
            v.CurrentVolume = vol;
            v.Source.volume = vol;
        }

        private void BeginStop(Voice v, float fade)
        {
            if (v.State == SoundVoiceState.Free || v.State == SoundVoiceState.Stopping) return;
            if (v.State == SoundVoiceState.Delayed || v.State == SoundVoiceState.Paused || fade <= 0f || v.Fade.Value <= 0f)
            {
                Release(v);
                return;
            }
            v.State = SoundVoiceState.Stopping;
            v.Fade.Start(0f, fade * v.Fade.Value);
            if (v.InstanceCounted && v.Event != null) v.Event.OnInstanceEnded();
            v.InstanceCounted = false;
        }

        private void Release(Voice v)
        {
            if (v == null || v.State == SoundVoiceState.Free) return;
            if (v.Source != null)
            {
                v.Source.Stop();
                v.Source.clip = null;
            }
            if (v.LowPass != null) v.LowPass.enabled = false;
            if (v.BusCounted && v.Bus != null) v.Bus.RemoveVoice();
            if (v.InstanceCounted && v.Event != null) v.Event.OnInstanceEnded();
            var evt = v.Event;
            var handle = new SoundHandle(v.Index, v.Id);
            v.State = SoundVoiceState.Free;
            v.Event = null;
            v.Bus = null;
            v.Follow = null;
            v.BusCounted = v.InstanceCounted = false;
            _activeCount--;
            SoundFinished?.Invoke(handle, evt);
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            SoundBus.UpdateAll(dt);
            var listenerPaused = AudioListener.pause;
            var frame = Time.frameCount;

            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                switch (v.State)
                {
                    case SoundVoiceState.Free:
                    case SoundVoiceState.Paused:
                        continue;

                    case SoundVoiceState.Delayed:
                        if (listenerPaused && !v.Source.ignoreListenerPause) break;
                        v.DelayLeft -= dt;
                        if (v.DelayLeft <= 0f) StartVoice(v);
                        break;

                    default:
                        v.UserVolume.Update(dt);
                        v.Fade.Update(dt);
                        if (v.State == SoundVoiceState.Stopping && v.Fade.Value <= 0f) { Release(v); continue; }
                        if (!v.Source.isPlaying && frame - v.StartFrame > 1 && !(listenerPaused && !v.Source.ignoreListenerPause))
                        {
                            var clip = v.Source.clip;
                            if (clip == null || clip.loadState != AudioDataLoadState.Loading) { Release(v); continue; }
                        }
                        break;
                }
                ApplyVolume(v);
            }
        }

        private void LateUpdate()
        {
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (v.State == SoundVoiceState.Free || ReferenceEquals(v.Follow, null)) continue;
                if (v.Follow == null) { v.Follow = null; continue; } // destroyed: stay where it is
                v.Transform.position = v.Follow.position;
            }
        }

        // ---- Handle operations --------------------------------------------------------------------

        private Voice Get(SoundHandle h)
        {
            if (h.Id == 0 || (uint)h.Index >= (uint)_voices.Length) return null;
            var v = _voices[h.Index];
            return v.Id == h.Id && v.State != SoundVoiceState.Free ? v : null;
        }

        /// <summary>True while the handle's sound exists.</summary>
        public bool IsValid(SoundHandle handle) => Get(handle) != null;

        /// <summary>True while the handle's sound is delayed or playing (not paused, not fading out to stop).</summary>
        public bool IsPlaying(SoundHandle handle)
        {
            var v = Get(handle);
            return v != null && (v.State == SoundVoiceState.Playing || v.State == SoundVoiceState.Delayed);
        }

        /// <summary>Event of the handle's sound (null for clips or invalid handles).</summary>
        public SoundEvent GetEvent(SoundHandle handle) => Get(handle)?.Event;

        /// <summary>Playback position of the handle's sound in seconds.</summary>
        public float GetTime(SoundHandle handle)
        {
            var v = Get(handle);
            return v != null && v.State != SoundVoiceState.Delayed ? v.Source.time : 0f;
        }

        /// <summary>Stops a sound with a fade (negative = the event's fade-out time).</summary>
        public void Stop(SoundHandle handle, float fadeOut = -1f)
        {
            var v = Get(handle);
            if (v == null) return;
            BeginStop(v, fadeOut >= 0f ? fadeOut : v.Event != null ? v.Event.fadeOut : 0.02f);
        }

        /// <summary>Sets a sound's volume multiplier, optionally fading.</summary>
        public void SetVolume(SoundHandle handle, float volume, float fadeTime = 0f)
        {
            var v = Get(handle);
            if (v == null) return;
            v.UserVolume.Start(Mathf.Max(0f, volume), fadeTime);
            ApplyVolume(v);
        }

        /// <summary>Sets a sound's pitch multiplier.</summary>
        public void SetPitch(SoundHandle handle, float pitch)
        {
            var v = Get(handle);
            if (v == null) return;
            v.UserPitch = pitch;
            v.Source.pitch = v.BasePitch * pitch;
        }

        /// <summary>Moves a sound and stops it following a transform.</summary>
        public void SetPosition(SoundHandle handle, Vector3 position)
        {
            var v = Get(handle);
            if (v == null) return;
            v.Follow = null;
            v.Transform.position = position;
        }

        /// <summary>Makes a sound follow a transform.</summary>
        public void SetFollow(SoundHandle handle, Transform target)
        {
            var v = Get(handle);
            if (v == null) return;
            v.Follow = target;
            if (target != null) v.Transform.position = target.position;
        }

        /// <summary>Applies occlusion gain and low-pass cutoff (Hz; ≥ 22000 disables the filter) to a sound.</summary>
        public void SetOcclusion(SoundHandle handle, float gain, float lowPassHz)
        {
            var v = Get(handle);
            if (v == null) return;
            v.OcclusionGain = Mathf.Clamp01(gain);
            v.LowPassHz = Mathf.Clamp(lowPassHz, 10f, 22000f);
            var on = v.LowPassHz < 21900f;
            if (v.LowPass.enabled != on) v.LowPass.enabled = on;
            if (on) v.LowPass.cutoffFrequency = v.LowPassHz;
            ApplyVolume(v);
        }

        /// <summary>Pauses or resumes a sound.</summary>
        public void SetPaused(SoundHandle handle, bool paused)
        {
            var v = Get(handle);
            if (v != null) SetPaused(v, paused);
        }

        private static void SetPaused(Voice v, bool paused)
        {
            if (paused)
            {
                if (v.State != SoundVoiceState.Playing && v.State != SoundVoiceState.Delayed) return;
                v.StateBeforePause = v.State;
                if (v.State == SoundVoiceState.Playing) v.Source.Pause();
                v.State = SoundVoiceState.Paused;
            }
            else
            {
                if (v.State != SoundVoiceState.Paused) return;
                v.State = v.StateBeforePause;
                if (v.State == SoundVoiceState.Playing) { v.Source.UnPause(); v.StartFrame = Time.frameCount; }
            }
        }

        // ---- Bulk operations ----------------------------------------------------------------------

        /// <summary>Stops every sound.</summary>
        public void StopAll(float fadeOut = -1f)
        {
            for (var i = 0; i < _voices.Length; i++) Stop(new SoundHandle(i, _voices[i].Id), fadeOut);
        }

        /// <summary>Stops every instance of <paramref name="soundEvent"/>.</summary>
        public void StopAll(SoundEvent soundEvent, float fadeOut = -1f)
        {
            if (soundEvent == null) return;
            for (var i = 0; i < _voices.Length; i++)
                if (_voices[i].Event == soundEvent) Stop(new SoundHandle(i, _voices[i].Id), fadeOut);
        }

        /// <summary>Stops every sound on <paramref name="bus"/> or its child buses.</summary>
        public void StopBus(SoundBus bus, float fadeOut = -1f)
        {
            if (bus == null) return;
            for (var i = 0; i < _voices.Length; i++)
                if (_voices[i].Bus != null && _voices[i].Bus.IsSelfOrDescendantOf(bus)) Stop(new SoundHandle(i, _voices[i].Id), fadeOut);
        }

        /// <summary>Pauses every sound (UI sounds too, unless <paramref name="exceptIgnoringListenerPause"/>).</summary>
        public void PauseAll(bool exceptIgnoringListenerPause = true)
        {
            for (var i = 0; i < _voices.Length; i++)
                if (!(exceptIgnoringListenerPause && _voices[i].Source.ignoreListenerPause)) SetPaused(_voices[i], true);
        }

        /// <summary>Resumes every paused sound.</summary>
        public void ResumeAll()
        {
            for (var i = 0; i < _voices.Length; i++) SetPaused(_voices[i], false);
        }

        /// <summary>Fills <paramref name="results"/> with a snapshot of every active voice (for tools; allocation-free with a reused list).</summary>
        public void GetActiveVoices(List<SoundVoiceInfo> results)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            results.Clear();
            var now = Time.unscaledTimeAsDouble;
            for (var i = 0; i < _voices.Length; i++)
            {
                var v = _voices[i];
                if (v.State == SoundVoiceState.Free) continue;
                var clip = v.Source.clip;
                results.Add(new SoundVoiceInfo
                {
                    Handle = new SoundHandle(i, v.Id),
                    Event = v.Event,
                    Clip = clip,
                    Bus = v.Bus,
                    State = v.State,
                    Priority = v.Priority,
                    Volume = v.CurrentVolume,
                    Pitch = v.Source.pitch,
                    Time = v.State == SoundVoiceState.Delayed ? 0f : v.Source.time,
                    Length = clip != null ? clip.length : 0f,
                    Age = (float)(now - v.StartTime),
                    Is3D = v.Is3D,
                    Loop = v.Source.loop,
                    Position = v.Transform.position,
                    Source = v.Source,
                });
            }
        }
    }
}
