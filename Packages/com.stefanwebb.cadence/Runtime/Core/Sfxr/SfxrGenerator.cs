// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using StefanWebb.Cadence.Dsp;

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>
    /// Offline rendering of <see cref="SfxrParams"/> to mono PCM. Output is always finite and within ±1,
    /// and identical for identical parameters (including <see cref="SfxrParams.seed"/>).
    /// </summary>
    public static class SfxrGenerator
    {
        /// <summary>Default output sample rate.</summary>
        public const int DefaultSampleRate = 44100;

        [ThreadStatic] private static SfxrSynth _synth;

        private static SfxrSynth Synth => _synth ?? (_synth = new SfxrSynth());

        /// <summary>
        /// Planned length in samples: attack + sustain + decay. The rendered sound can be shorter when a
        /// downward slide passes <see cref="SfxrParams.minFrequency"/>.
        /// </summary>
        public static int GetMaxLength(SfxrParams p, int sampleRate = DefaultSampleRate)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            var s = p.Clone();
            s.Validate();
            return Math.Max(1, (int)(SfxrParams.EnvelopeSeconds(s.attackTime) * sampleRate)
                + (int)(SfxrParams.EnvelopeSeconds(s.sustainTime) * sampleRate)
                + (int)(SfxrParams.EnvelopeSeconds(s.decayTime) * sampleRate));
        }

        /// <summary>Renders the whole sound as mono samples at <paramref name="sampleRate"/>.</summary>
        public static float[] Render(SfxrParams p, int sampleRate = DefaultSampleRate)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            var synth = Synth;
            synth.Start(p, sampleRate);
            var buffer = new float[synth.TotalSamples];
            var n = synth.Generate(buffer);
            if (n == buffer.Length) return buffer;
            var trimmed = new float[Math.Max(1, n)];
            Array.Copy(buffer, trimmed, Math.Min(n, trimmed.Length));
            return trimmed;
        }

        /// <summary>
        /// Renders into a caller-provided buffer (no allocation once the thread's synth is warm) and returns
        /// the number of samples written; renders at most <c>output.Length</c> samples.
        /// </summary>
        public static int Render(SfxrParams p, int sampleRate, Span<float> output)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            var synth = Synth;
            synth.Start(p, sampleRate);
            return synth.Generate(output);
        }

        /// <summary>Renders and encodes as a 16-bit mono WAV file in memory.</summary>
        public static byte[] RenderWav(SfxrParams p, int sampleRate = DefaultSampleRate)
        {
            var samples = Render(p, sampleRate);
            using (var ms = new MemoryStream())
            {
                WavFile.Write(ms, samples, 1, sampleRate);
                return ms.ToArray();
            }
        }
    }
}
