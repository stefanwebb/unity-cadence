// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A short musical one-shot (item get, secret found, danger, victory) played over the music, aligned to the
    /// music's next beat or bar, optionally ducking the music bus. The sound is an AudioClip, or a MIDI file
    /// rendered once (on first use or <see cref="Prewarm"/>) through a synthesizer asset into an AudioClip, so it
    /// can be scheduled sample-accurately on the DSP clock.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Music/Stinger", fileName = "New Stinger", order = 1204)]
    public sealed class MusicStinger : ScriptableObject
    {
        [Tooltip("The audio (takes precedence over the MIDI file).")]
        [SerializeField] private AudioClip clip;

        [Tooltip("A MIDI stinger, rendered to audio once through the synthesizer below.")]
        [SerializeField] private MidiFileAsset midi;

        [Tooltip("Synthesizer for the MIDI stinger (empty = the built-in General MIDI SoundFont synth; use the same synth as the music).")]
        [SerializeField] private SynthesizerAsset synthesizer;

        [Tooltip("When it plays relative to the music.")]
        [SerializeField] private MusicTiming quantize = MusicTiming.NextBeat;

        [Tooltip("Volume.")]
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        [Tooltip("Duck the music bus by this many dB while the stinger plays (0 = no ducking).")]
        [SerializeField, Range(-40f, 0f)] private float duckDb = -8f;

        [Tooltip("Ducking attack (seconds).")]
        [SerializeField, Min(0f)] private float duckAttack = 0.05f;

        [Tooltip("Ducking release (seconds).")]
        [SerializeField, Min(0f)] private float duckRelease = 0.6f;

        [Tooltip("Seconds of release tail rendered after a MIDI stinger ends.")]
        [SerializeField, Min(0f)] private float midiTail = 1.5f;

        [NonSerialized] private AudioClip _rendered;

        /// <summary>The clip assigned in the asset (may be null for MIDI stingers).</summary>
        public AudioClip Clip { get => clip; set { clip = value; } }

        /// <summary>The MIDI stinger.</summary>
        public MidiFileAsset Midi { get => midi; set { midi = value; _rendered = null; } }

        /// <summary>Synthesizer for MIDI stingers (null = the built-in General MIDI SoundFont synth, "Cadence GM").</summary>
        public SynthesizerAsset Synthesizer { get => synthesizer; set { synthesizer = value; _rendered = null; } }

        /// <summary>Quantization.</summary>
        public MusicTiming Quantize { get => quantize; set => quantize = value; }

        /// <summary>Volume.</summary>
        public float Volume { get => volume; set => volume = Mathf.Clamp01(value); }

        /// <summary>Music ducking in dB (0 = none).</summary>
        public float DuckDb { get => duckDb; set => duckDb = Mathf.Min(0f, value); }

        /// <summary>Ducking attack seconds.</summary>
        public float DuckAttack { get => duckAttack; set => duckAttack = Mathf.Max(0f, value); }

        /// <summary>Ducking release seconds.</summary>
        public float DuckRelease { get => duckRelease; set => duckRelease = Mathf.Max(0f, value); }

        /// <summary>The audio to play: the clip, or the rendered MIDI (rendered now if needed; main thread).</summary>
        public AudioClip GetClip()
        {
            if (clip != null) return clip;
            if (_rendered != null) return _rendered;
            if (midi == null || midi.Sequence == null) return null;
            var sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            var synth = SynthesizerFactory.Create(synthesizer, this);
            var result = MidiOfflineRenderer.Render(midi.Sequence, synth, new OfflineRenderOptions { SampleRate = sr, TailSeconds = midiTail });
            var frames = Math.Max(1, result.Frames);
            _rendered = AudioClip.Create(name + " (rendered)", frames, 2, sr, false);
            _rendered.hideFlags = HideFlags.DontSave;
            _rendered.SetData(result.ToInterleaved(), 0);
            return _rendered;
        }

        /// <summary>Renders a MIDI stinger ahead of time so the first play has no hitch.</summary>
        public void Prewarm() => GetClip();

        private void OnValidate() => _rendered = null;
    }
}
