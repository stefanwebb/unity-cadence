// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using UnityEngine;
using UnityEngine.Audio;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A mixing bus: a named volume control in a hierarchy (e.g. Master → Music, SFX, UI, Voice,
    /// Ambience) with mute, solo, ducking and optional volume persistence for options menus.
    /// <see cref="SoundEvent"/>s play through a bus; any other AudioSource (MIDI players, music systems)
    /// can follow a bus with a <see cref="SoundBusRouting"/> component, or by multiplying its own gain by
    /// <see cref="GetEffectiveVolume"/>.
    /// <para>
    /// The serialized volume/mute/solo are the <b>defaults</b>. At runtime the bus keeps separate live values
    /// (<see cref="Volume"/>, <see cref="Mute"/>, <see cref="Solo"/>), so changing volume from game code or an
    /// options menu never modifies the asset; with <see cref="persistVolume"/> the live values are stored in
    /// PlayerPrefs. Buses are processed once per frame by <see cref="UpdateAll"/> (called automatically by
    /// the <see cref="SoundManager"/> and by every <see cref="SoundBusRouting"/>).
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Sound Bus", fileName = "New Sound Bus", order = 1101)]
    public sealed class SoundBus : ScriptableObject
    {
        private const int MaxDepth = 16;

        [Tooltip("Parent bus; its volume, mute and ducking also apply to this bus. Leave empty for the master bus.")]
        [SerializeField] private SoundBus parent;

        [Tooltip("Default volume (linear 0..1).")]
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        [Tooltip("Default mute state.")]
        [SerializeField] private bool mute;

        [Tooltip("Default solo state. While any bus is soloed, only soloed buses (and their parents and children) are heard.")]
        [SerializeField] private bool solo;

        [Tooltip("Optional AudioMixerGroup for sounds on this bus (used when the sound event has none). Inherited from the parent if empty.")]
        [SerializeField] private AudioMixerGroup mixerGroup;

        [Tooltip("While anything plays on this bus (or its children), duck these buses.")]
        [SerializeField] private List<DuckingRule> ducking = new List<DuckingRule>();

        /// <summary>If true, the live volume and mute are saved to / loaded from PlayerPrefs.</summary>
        [Tooltip("Save the live volume and mute in PlayerPrefs (for options menus).")]
        public bool persistVolume;

        /// <summary>PlayerPrefs key for persistence; empty = "Cadence.Bus." + asset name.</summary>
        [Tooltip("PlayerPrefs key; empty = \"Cadence.Bus.\" + asset name.")]
        public string persistenceKey;

        // ---- Runtime state ----------------------------------------------------------------------

        private static readonly List<SoundBus> s_all = new List<SoundBus>();
        private static int s_lastUpdateFrame = -1;
        private static bool s_soloDirty = true;
        private static bool s_anySolo;

        private float _volume = 1f;
        private bool _mute, _solo, _soloSilenced, _runtimeReady;
        private int _activeVoices;
        private int _externalActiveFrame = -10;
        private bool _activeSelf, _activeTree;
        private float _duckDb, _duckGain = 1f, _duckAccum;
        private DuckingEnvelope _manualEnvelope;
        private float _manualDb, _manualAttack, _manualHoldLeft, _manualRelease;
        private bool _manualInfinite;
        private GainRamp _volumeFade;
        private bool _fading;

        /// <summary>Every bus asset currently loaded.</summary>
        public static IReadOnlyList<SoundBus> All => s_all;

        /// <summary>Finds a loaded bus by asset name (case-sensitive), or null.</summary>
        public static SoundBus Find(string busName)
        {
            for (var i = 0; i < s_all.Count; i++) if (s_all[i] != null && s_all[i].name == busName) return s_all[i];
            return null;
        }

        /// <summary>
        /// Effective linear volume of <paramref name="bus"/> including parents, mute, solo and ducking;
        /// 1 if <paramref name="bus"/> is null. Use it to route any custom audio through a bus.
        /// </summary>
        public static float GetEffectiveVolume(SoundBus bus) => bus != null ? bus.EffectiveVolume : 1f;

        /// <summary>Parent bus (null for a root).</summary>
        public SoundBus Parent
        {
            get => parent;
            set { parent = value; s_soloDirty = true; }
        }

        /// <summary>The ducking rules triggered by this bus.</summary>
        public List<DuckingRule> DuckingRules => ducking;

        /// <summary>Default (serialized) volume.</summary>
        public float DefaultVolume { get => volume; set => volume = Mathf.Clamp01(value); }

        /// <summary>Live linear volume 0..1. Setting it cancels a running <see cref="FadeVolume"/> and saves if persistent.</summary>
        public float Volume
        {
            get { EnsureRuntime(); return _volume; }
            set
            {
                EnsureRuntime();
                _fading = false;
                _volume = Mathf.Clamp01(value);
                if (persistVolume) SaveVolume();
            }
        }

        /// <summary>Live volume in dB (−80 = silent).</summary>
        public float VolumeDb
        {
            get => SoundMath.LinearToDb(Volume);
            set => Volume = SoundMath.DbToLinear(value);
        }

        /// <summary>Live mute state (saved if persistent).</summary>
        public bool Mute
        {
            get { EnsureRuntime(); return _mute; }
            set { EnsureRuntime(); _mute = value; if (persistVolume) SaveVolume(); }
        }

        /// <summary>Live solo state.</summary>
        public bool Solo
        {
            get { EnsureRuntime(); return _solo; }
            set { EnsureRuntime(); _solo = value; s_soloDirty = true; RecomputeSoloIfDirty(); }
        }

        /// <summary>True while this bus is silenced because another bus is soloed.</summary>
        public bool IsSoloSilenced { get { RecomputeSoloIfDirty(); return _soloSilenced; } }

        /// <summary>Current ducking applied to this bus, in dB (0 = none).</summary>
        public float CurrentDuckDb => _duckDb;

        /// <summary>Current ducking gain (linear, 1 = none).</summary>
        public float DuckGain => _duckGain;

        /// <summary>Voices currently playing directly on this bus.</summary>
        public int ActiveVoiceCount => _activeVoices;

        /// <summary>True if anything plays on this bus or one of its children (as of the last update).</summary>
        public bool IsActive => _activeTree;

        /// <summary>
        /// Volume of this bus alone: live volume × ducking, or 0 if muted or solo-silenced (parents not included).
        /// </summary>
        public float LocalVolume
        {
            get
            {
                EnsureRuntime();
                RecomputeSoloIfDirty();
                return _mute || _soloSilenced ? 0f : _volume * _duckGain;
            }
        }

        /// <summary>Effective linear volume including all parents, mute, solo and ducking.</summary>
        public float EffectiveVolume
        {
            get
            {
                var v = 1f;
                var b = this;
                for (var depth = 0; b != null && depth < MaxDepth; depth++, b = b.parent) v *= b.LocalVolume;
                return v;
            }
        }

        /// <summary>The mixer group for this bus: its own, else the nearest parent's, else null.</summary>
        public AudioMixerGroup ResolveMixerGroup()
        {
            var b = this;
            for (var depth = 0; b != null && depth < MaxDepth; depth++, b = b.parent)
                if (b.mixerGroup != null) return b.mixerGroup;
            return null;
        }

        /// <summary>True if <paramref name="other"/> is this bus or one of its ancestors.</summary>
        public bool IsSelfOrDescendantOf(SoundBus other)
        {
            var b = this;
            for (var depth = 0; b != null && depth < MaxDepth; depth++, b = b.parent) if (b == other) return true;
            return false;
        }

        /// <summary>Fades the live volume to <paramref name="target"/> over <paramref name="seconds"/> (unscaled time).</summary>
        public void FadeVolume(float target, float seconds)
        {
            EnsureRuntime();
            if (seconds <= 0f) { Volume = target; return; }
            _volumeFade.Set(_volume);
            _volumeFade.Start(Mathf.Clamp01(target), seconds);
            _fading = true;
        }

        /// <summary>
        /// Ducks this bus by <paramref name="amountDb"/> (negative) for <paramref name="hold"/> seconds, with the
        /// given attack and release. Retriggering extends the hold. Pass <c>float.PositiveInfinity</c> as hold to
        /// stay ducked until <see cref="ReleaseDuck"/>.
        /// </summary>
        public void Duck(float amountDb, float attack = 0.1f, float hold = 1f, float release = 0.5f)
        {
            _manualDb = Mathf.Min(0f, amountDb);
            _manualAttack = Mathf.Max(0f, attack);
            _manualRelease = Mathf.Max(0f, release);
            _manualInfinite = float.IsPositiveInfinity(hold);
            _manualHoldLeft = _manualInfinite ? 0f : Mathf.Max(0.0001f, hold);
        }

        /// <summary>Ends a manual <see cref="Duck"/> (the volume returns over its release time).</summary>
        public void ReleaseDuck()
        {
            _manualInfinite = false;
            _manualHoldLeft = 0f;
        }

        /// <summary>Marks this bus as active for the current frame (for audio not played through the SoundManager).</summary>
        public void MarkActive() => _externalActiveFrame = Time.frameCount;

        /// <summary>Initializes the live values (restoring persisted volume) if not done yet.</summary>
        public void EnsureLoaded() => EnsureRuntime();

        internal void AddVoice() => _activeVoices++;
        internal void RemoveVoice() { if (_activeVoices > 0) _activeVoices--; }

        // ---- Persistence --------------------------------------------------------------------------

        /// <summary>The PlayerPrefs key used for persistence.</summary>
        public string PersistenceKey => string.IsNullOrEmpty(persistenceKey) ? "Cadence.Bus." + name : persistenceKey;

        /// <summary>Writes the live volume and mute to PlayerPrefs (does not call PlayerPrefs.Save).</summary>
        public void SaveVolume()
        {
            PlayerPrefs.SetFloat(PersistenceKey, _volume);
            PlayerPrefs.SetInt(PersistenceKey + ".mute", _mute ? 1 : 0);
        }

        /// <summary>Loads the live volume and mute from PlayerPrefs (if stored).</summary>
        public void LoadVolume()
        {
            var key = PersistenceKey;
            if (PlayerPrefs.HasKey(key)) _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(key, volume));
            if (PlayerPrefs.HasKey(key + ".mute")) _mute = PlayerPrefs.GetInt(key + ".mute", 0) != 0;
        }

        /// <summary>Deletes this bus's stored settings and restores the defaults.</summary>
        public void ResetToDefaults()
        {
            if (persistVolume)
            {
                PlayerPrefs.DeleteKey(PersistenceKey);
                PlayerPrefs.DeleteKey(PersistenceKey + ".mute");
            }
            _runtimeReady = false;
            EnsureRuntime();
        }

        /// <summary>Saves every persistent bus and flushes PlayerPrefs to disk.</summary>
        public static void SaveAll()
        {
            for (var i = 0; i < s_all.Count; i++) if (s_all[i] != null && s_all[i].persistVolume) s_all[i].SaveVolume();
            PlayerPrefs.Save();
        }

        // ---- Per-frame processing -----------------------------------------------------------------

        /// <summary>
        /// Advances ducking envelopes and volume fades of all buses. Runs at most once per frame (extra
        /// calls in the same frame do nothing), so every system that depends on bus volumes may call it.
        /// </summary>
        public static void UpdateAll(float deltaTime)
        {
            var frame = Time.frameCount;
            if (frame == s_lastUpdateFrame) return;
            s_lastUpdateFrame = frame;
            RecomputeSoloIfDirty();

            var count = s_all.Count;
            for (var i = 0; i < count; i++)
            {
                var b = s_all[i];
                b.EnsureRuntime();
                b._activeSelf = b._activeVoices > 0 || b._externalActiveFrame >= frame - 1;
                b._activeTree = false;
                b._duckAccum = 0f;
            }
            for (var i = 0; i < count; i++)
            {
                if (!s_all[i]._activeSelf) continue;
                var b = s_all[i];
                for (var depth = 0; b != null && depth < MaxDepth && !b._activeTree; depth++, b = b.parent) b._activeTree = true;
            }
            for (var i = 0; i < count; i++)
            {
                var b = s_all[i];
                var rules = b.ducking;
                if (rules != null)
                {
                    for (var r = 0; r < rules.Count; r++)
                    {
                        var rule = rules[r];
                        if (rule == null || rule.target == null || rule.target == b) continue;
                        var amount = rule.Envelope.Update(b._activeTree, deltaTime, rule.attack, rule.hold, rule.release);
                        var db = rule.duckDb * amount;
                        if (db < rule.target._duckAccum) rule.target._duckAccum = db;
                    }
                }

                var manualActive = b._manualInfinite || b._manualHoldLeft > 0f;
                if (b._manualHoldLeft > 0f) b._manualHoldLeft -= deltaTime;
                if (manualActive || b._manualEnvelope.IsActive)
                {
                    var amount = b._manualEnvelope.Update(manualActive, deltaTime, b._manualAttack, 0f, b._manualRelease);
                    var db = b._manualDb * amount;
                    if (db < b._duckAccum) b._duckAccum = db;
                }

                if (b._fading)
                {
                    if (b._volumeFade.Update(deltaTime)) b._fading = false;
                    b._volume = b._volumeFade.Value;
                    if (!b._fading && b.persistVolume) b.SaveVolume();
                }
            }
            for (var i = 0; i < count; i++)
            {
                var b = s_all[i];
                b._duckDb = b._duckAccum;
                b._duckGain = b._duckAccum >= -0.001f ? 1f : SoundMath.DbToLinear(b._duckAccum);
            }
        }

        private static void RecomputeSoloIfDirty()
        {
            if (!s_soloDirty) return;
            s_soloDirty = false;
            s_anySolo = false;
            for (var i = 0; i < s_all.Count; i++) if (s_all[i] != null && s_all[i].SoloRaw) { s_anySolo = true; break; }
            for (var i = 0; i < s_all.Count; i++)
            {
                var b = s_all[i];
                if (b == null) continue;
                if (!s_anySolo) { b._soloSilenced = false; continue; }
                var audible = false;
                // Self or an ancestor soloed?
                var a = b;
                for (var depth = 0; a != null && depth < MaxDepth; depth++, a = a.parent) if (a.SoloRaw) { audible = true; break; }
                // A descendant soloed?
                if (!audible)
                    for (var j = 0; j < s_all.Count && !audible; j++)
                        if (s_all[j] != null && s_all[j] != b && s_all[j].SoloRaw && s_all[j].IsSelfOrDescendantOf(b)) audible = true;
                b._soloSilenced = !audible;
            }
        }

        private bool SoloRaw { get { EnsureRuntime(); return _solo; } }

        private void EnsureRuntime()
        {
            if (_runtimeReady) return;
            _runtimeReady = true;
            _volume = volume;
            _mute = mute;
            _solo = solo;
            _fading = false;
            _duckDb = 0f;
            _duckGain = 1f;
            _manualEnvelope.Reset();
            _manualHoldLeft = 0f;
            _manualInfinite = false;
            if (ducking != null) for (var i = 0; i < ducking.Count; i++) if (ducking[i] != null) ducking[i].Envelope.Reset();
            if (persistVolume && Application.isPlaying) LoadVolume();
            s_soloDirty = true;
        }

        private void OnEnable()
        {
            if (!s_all.Contains(this)) s_all.Add(this);
            _runtimeReady = false;
            s_soloDirty = true;
        }

        private void OnDisable()
        {
            s_all.Remove(this);
            s_soloDirty = true;
        }

        private void OnValidate()
        {
            // Edits to the defaults in edit mode apply immediately; in play mode they don't override live values.
            if (!Application.isPlaying) _runtimeReady = false;
            s_soloDirty = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeState()
        {
            s_lastUpdateFrame = -1;
            s_soloDirty = true;
            for (var i = s_all.Count - 1; i >= 0; i--)
            {
                if (s_all[i] == null) { s_all.RemoveAt(i); continue; }
                s_all[i]._runtimeReady = false;
                s_all[i]._activeVoices = 0;
                s_all[i]._externalActiveFrame = -10;
            }
        }
    }
}
