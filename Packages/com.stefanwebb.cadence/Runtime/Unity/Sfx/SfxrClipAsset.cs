// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Sfxr;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A procedural sound effect stored as <see cref="SfxrParams"/> (a few hundred bytes) that generates its
    /// <see cref="AudioClip"/> on first use and caches it. Use it in a <see cref="SoundEvent"/> instead of an
    /// AudioClip, or read <see cref="Clip"/> wherever a clip is needed. Design sounds in
    /// <b>Window ▸ Cadence ▸ SFX Generator</b>.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Sfxr Clip", fileName = "New Sfxr Clip", order = 1102)]
    public sealed class SfxrClipAsset : ScriptableObject
    {
        /// <summary>The generator settings.</summary>
        [Tooltip("Generator settings. Edit them with Window > Cadence > SFX Generator.")]
        public SfxrParams parameters = new SfxrParams();

        /// <summary>Sample rate of the generated clip.</summary>
        [Tooltip("Sample rate of the generated clip.")]
        [Range(8000, 96000)] public int sampleRate = SfxrGenerator.DefaultSampleRate;

        /// <summary>If true, the clip is generated as soon as the asset loads instead of on first use.</summary>
        [Tooltip("Generate the clip when the asset loads (avoids a tiny hitch on first play).")]
        public bool generateOnLoad = true;

        [NonSerialized] private AudioClip _clip;
        [NonSerialized] private int _clipHash;
        [NonSerialized] private float[] _samples;

        /// <summary>The generated clip (created on first access and cached; regenerated after edits).</summary>
        public AudioClip Clip
        {
            get
            {
                if (_clip == null) return Generate();
#if UNITY_EDITOR
                if (_clipHash != ComputeHash()) return Generate();
#endif
                return _clip;
            }
        }

        /// <summary>True if the clip has been generated and is current.</summary>
        public bool IsGenerated => _clip != null && _clipHash == ComputeHash();

        /// <summary>The rendered samples of the current clip (mono, read-only; may be null before generation).</summary>
        public float[] Samples => _samples;

        /// <summary>Length of the sound in seconds (computed from the parameters, without rendering).</summary>
        public float Duration => parameters != null ? SfxrGenerator.GetMaxLength(parameters, sampleRate) / (float)sampleRate : 0f;

        /// <summary>(Re)generates the clip now and returns it.</summary>
        public AudioClip Generate()
        {
            if (parameters == null) parameters = new SfxrParams();
            var rate = Mathf.Clamp(sampleRate, 8000, 96000);
            _samples = SfxrGenerator.Render(parameters, rate);
            if (_clip != null && (_clip.samples != _samples.Length || _clip.frequency != rate))
            {
                DestroyClip();
            }
            if (_clip == null)
            {
                _clip = AudioClip.Create(name, _samples.Length, 1, rate, false);
                _clip.hideFlags = HideFlags.DontSave;
            }
            _clip.name = name;
            _clip.SetData(_samples, 0);
            _clipHash = ComputeHash();
            return _clip;
        }

        /// <summary>Releases the cached clip; it is regenerated on next access.</summary>
        public void Invalidate()
        {
            DestroyClip();
            _samples = null;
        }

        private int ComputeHash() => (parameters != null ? parameters.GetContentHash() : 0) * 31 + sampleRate;

        private void DestroyClip()
        {
            if (_clip == null) return;
            if (Application.isPlaying) Destroy(_clip); else DestroyImmediate(_clip);
            _clip = null;
        }

        private void OnEnable()
        {
            if (generateOnLoad && Application.isPlaying && _clip == null) Generate();
        }

        private void OnDisable() => DestroyClip();

        private void OnValidate()
        {
            parameters?.Validate();
        }
    }
}
