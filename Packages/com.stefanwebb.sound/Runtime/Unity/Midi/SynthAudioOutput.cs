// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Sound.Midi;
using UnityEngine;

namespace StefanWebb.Sound
{
    /// <summary>
    /// Shared plumbing for components that render a <see cref="MidiPlaybackEngine"/> inside
    /// <c>OnAudioFilterRead</c>: scratch buffers, writing stereo into Unity's interleaved buffer
    /// (overwriting it, or multiplying by it to inherit the AudioSource's 3D attenuation and panning)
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

        /// <summary>Audio thread: renders into Unity's buffer.</summary>
        public void Process(float[] data, int channels, bool spatialize, float gain)
        {
            if (channels <= 0) return;
            var frames = data.Length / channels;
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

            float peakL = 0f, peakR = 0f;
            for (var i = 0; i < frames; i++)
            {
                var a = l[i] * gain;
                var b = r[i] * gain;
                if (float.IsNaN(a) || float.IsInfinity(a)) a = 0f;
                if (float.IsNaN(b) || float.IsInfinity(b)) b = 0f;
                l[i] = a;
                r[i] = b;
                if (a < 0f) a = -a;
                if (b < 0f) b = -b;
                if (a > peakL) peakL = a;
                if (b > peakR) peakR = b;
            }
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

        /// <summary>Main thread: a looping mono clip of constant 1.0 for the AudioSource to play.</summary>
        public static AudioClip CreateConstantClip(int sampleRate)
        {
            var length = Math.Max(256, sampleRate);
            var clip = AudioClip.Create("Sonority Synth Carrier", length, 1, Math.Max(1000, sampleRate), false);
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
