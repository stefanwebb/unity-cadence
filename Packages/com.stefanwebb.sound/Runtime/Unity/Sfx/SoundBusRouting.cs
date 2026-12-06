// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace StefanWebb.Sound
{
    /// <summary>
    /// Routes AudioSources that are not played by the <see cref="SoundManager"/> (music and MIDI players,
    /// synthesizers, video, legacy sources) through a <see cref="SoundBus"/>: every frame it sets their
    /// volume to <see cref="Volume"/> × the bus's effective volume (parents, mute, solo and ducking), and
    /// while they play it marks the bus active so the bus's ducking rules fire.
    /// <para>
    /// Add it next to the AudioSource(s). This component owns the sources' <c>volume</c>; set
    /// <see cref="Volume"/> instead. Audio generated in <c>OnAudioFilterRead</c> is scaled too.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonority/Sound Bus Routing")]
    [DefaultExecutionOrder(900)]
    public sealed class SoundBusRouting : MonoBehaviour
    {
        [Tooltip("The bus whose volume and ducking apply to the AudioSources.")]
        [SerializeField] private SoundBus bus;

        [Tooltip("Local volume of these sources before the bus.")]
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        [Tooltip("Sources to control; empty = every AudioSource on this GameObject.")]
        [SerializeField] private AudioSource[] sources = new AudioSource[0];

        [Tooltip("While a source plays, treat the bus as active (triggers its ducking rules, e.g. Voice ducks Music).")]
        [SerializeField] private bool countAsBusActivity = true;

        [Tooltip("Assign the bus's AudioMixerGroup (if it has one) to the sources.")]
        [SerializeField] private bool applyMixerGroup = true;

        private AudioSource[] _targets;
        private AudioOcclusion _occlusion;

        /// <summary>The bus to follow.</summary>
        public SoundBus Bus
        {
            get => bus;
            set { bus = value; ApplyMixerGroup(); }
        }

        /// <summary>Local volume before the bus (linear 0..1).</summary>
        public float Volume { get => volume; set => volume = Mathf.Clamp01(value); }

        /// <summary>The volume currently applied to the sources.</summary>
        public float AppliedVolume { get; private set; }

        /// <summary>Re-reads the controlled sources (call after adding AudioSources at runtime).</summary>
        public void RefreshSources()
        {
            _targets = sources != null && sources.Length > 0 ? sources : GetComponents<AudioSource>();
            _occlusion = GetComponent<AudioOcclusion>();
            ApplyMixerGroup();
        }

        private void ApplyMixerGroup()
        {
            if (!applyMixerGroup || bus == null || _targets == null) return;
            var group = bus.ResolveMixerGroup();
            if (group == null) return;
            foreach (var s in _targets) if (s != null) s.outputAudioMixerGroup = group;
        }

        private void OnEnable()
        {
            RefreshSources();
            Apply();
        }

        private void LateUpdate() => Apply();

        private void Apply()
        {
            if (_targets == null) return;
            SoundBus.UpdateAll(Time.unscaledDeltaTime);
            var v = volume * SoundBus.GetEffectiveVolume(bus);
            if (_occlusion != null && _occlusion.isActiveAndEnabled) v *= _occlusion.CurrentGain;
            AppliedVolume = v;
            var playing = false;
            for (var i = 0; i < _targets.Length; i++)
            {
                var s = _targets[i];
                if (s == null) continue;
                s.volume = v;
                if (s.isPlaying) playing = true;
            }
            if (playing && countAsBusActivity && bus != null) bus.MarkActive();
        }
    }
}
