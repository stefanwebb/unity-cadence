// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Shared plumbing for components that render a <see cref="MidiPlaybackEngine"/> inside
    /// <c>OnAudioFilterRead</c>: scratch buffers, writing stereo into Unity's interleaved buffer
    /// (overwriting it, or multiplying by it to inherit the AudioSource's 3D attenuation and panning),
    /// a smoothed output gain (component volume × bus × AudioSource volume), activity detection for buses
    /// and the constant-1.0 clip that makes the multiply trick work.
    /// </summary>
    internal sealed class SynthAudioOutput
    {
        private float[] _left = new float[4096];
        private float[] _right = new float[4096];

        public SynthAudioOutput(MidiPlaybackEngine engine)
        {
            Engine = engine;
        }

        public MidiPlaybackEngine Engine { get; }

        public int SampleRate => Engine.SampleRate;

        /// <summary>Below this raw (pre-gain) peak the synth counts as silent for <see cref="IsProducingSound"/> (−80 dBFS).</summary>
        public const float SilenceThreshold = 1e-4f;

        private float _appliedGain = -1f; // audio thread: gain at the end of the last block (−1 = none yet)
        private volatile float _rawPeak;

        /// <summary>Peak of the last block before any gain (main thread may read).</summary>
        public float RawPeak => _rawPeak;

        /// <summary>
        /// Main thread: true while the engine is playing a song, the synths have active voices, or the last
        /// block was audible (release / effect tails). Used to mark buses active only while there is sound.
        /// </summary>
        public bool IsProducingSound =>
            Engine.State == SequencerState.Playing || Engine.Activity.VoiceCount > 0 || _rawPeak > SilenceThreshold;

        /// <summary>
        /// Audio thread: renders into Unity's buffer. <paramref name="gain"/> is the target output gain; the gain
        /// actually applied ramps linearly from the previous block's value across this block, so volume, bus and
        /// ducking changes made once per frame never cause zipper noise.
        /// </summary>
        public void Process(float[] data, int channels, bool spatialize, float gain)
        {
            if (channels <= 0) return;
            var frames = data.Length / channels;
            if (frames <= 0) return;
            if (_left.Length < frames)
            {
                // Only if the DSP buffer grows; unavoidable one-off allocation.
                _left = new float[frames];
                _right = new float[frames];
            }
            var l = _left.AsSpan(0, frames);
            var r = _right.AsSpan(0, frames);
            l.Clear();
            r.Clear();
            Engine.Render(l, r);

            if (float.IsNaN(gain) || gain < 0f) gain = 0f;
            var g = _appliedGain < 0f ? gain : _appliedGain;
            var step = (gain - g) / frames;
            _appliedGain = gain;

            float peakL = 0f, peakR = 0f, raw = 0f;
            for (var i = 0; i < frames; i++)
            {
                g += step;
                var a = l[i];
                var b = r[i];
                if (float.IsNaN(a) || float.IsInfinity(a)) a = 0f;
                if (float.IsNaN(b) || float.IsInfinity(b)) b = 0f;
                var ra = a < 0f ? -a : a;
                var rb = b < 0f ? -b : b;
                if (ra > raw) raw = ra;
                if (rb > raw) raw = rb;
                a *= g;
                b *= g;
                l[i] = a;
                r[i] = b;
                ra *= g;
                rb *= g;
                if (ra > peakL) peakL = ra;
                if (rb > peakR) peakR = rb;
            }
            _rawPeak = raw;
            Engine.Activity.SetOutputPeak(peakL, peakR);

            if (channels == 1)
            {
                for (var i = 0; i < frames; i++)
                {
                    var m = 0.5f * (l[i] + r[i]);
                    data[i] = spatialize ? data[i] * m : m;
                }
                return;
            }

            for (var i = 0; i < frames; i++)
            {
                var o = i * channels;
                if (spatialize)
                {
                    for (var c = 0; c < channels; c++) data[o + c] *= (c & 1) == 0 ? l[i] : r[i];
                }
                else
                {
                    data[o] = l[i];
                    data[o + 1] = r[i];
                    for (var c = 2; c < channels; c++) data[o + c] = 0f;
                }
            }
        }

        /// <summary>
        /// Main thread, once per frame: the target gain to pass to <see cref="Process"/> for a host component:
        /// its own <paramref name="volume"/> × the effective volume of its optional <paramref name="bus"/>
        /// (parents, mute, solo, ducking) × — when not spatialized — the AudioSource's volume (0 if muted). When
        /// spatialized the AudioSource's volume already reaches the output through the carrier signal. Also marks
        /// <paramref name="bus"/> active while <paramref name="output"/> produces sound, so its ducking rules fire.
        /// </summary>
        public static float ComputeHostGain(SynthAudioOutput output, float volume, SoundBus bus, AudioSource source, bool spatialize)
        {
            var g = volume;
            if (bus != null)
            {
                SoundBus.UpdateAll(Time.unscaledDeltaTime);
                g *= bus.EffectiveVolume;
                if (output != null && output.IsProducingSound) bus.MarkActive();
            }
            if (!spatialize && source != null) g *= source.mute ? 0f : source.volume;
            return g;
        }

        /// <summary>Main thread: a looping mono clip of constant 1.0 for the AudioSource to play.</summary>
        public static AudioClip CreateConstantClip(int sampleRate)
        {
            var length = Math.Max(256, sampleRate);
            var clip = AudioClip.Create("Cadence Synth Carrier", length, 1, Math.Max(1000, sampleRate), false);
            var ones = new float[length];
            for (var i = 0; i < length; i++) ones[i] = 1f;
            clip.SetData(ones, 0);
            clip.hideFlags = HideFlags.DontSave;
            return clip;
        }

        /// <summary>Main thread: makes the AudioSource play the carrier clip so OnAudioFilterRead is called.</summary>
        public static void StartSource(AudioSource source, AudioClip carrier)
        {
            if (source == null || carrier == null) return;
            source.playOnAwake = false;
            source.loop = true;
            if (source.clip != carrier)
            {
                source.Stop();
                source.clip = carrier;
            }
            if (!source.isPlaying) source.Play();
        }

        /// <summary>Main thread: stops the source and destroys the carrier clip.</summary>
        public static void StopSource(AudioSource source, ref AudioClip carrier)
        {
            if (source != null && source.clip == carrier && carrier != null)
            {
                source.Stop();
                source.clip = null;
            }
            if (carrier != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(carrier);
                else UnityEngine.Object.DestroyImmediate(carrier);
            }
            carrier = null;
        }
    }
}
