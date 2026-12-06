// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>
    /// Reads the final mix from the AudioListener once per frame (waveform + FFT) and derives smoothed
    /// logarithmic bands and a level for visualisers. Main thread only; no allocation after start-up.
    /// </summary>
    public static class AudioAnalyzer
    {
        /// <summary>Waveform length.</summary>
        public const int WaveSize = 2048;
        /// <summary>FFT bins.</summary>
        public const int SpectrumSize = 1024;
        /// <summary>Number of log bands.</summary>
        public const int BandCount = 48;

        /// <summary>Latest waveform (mono mix, oldest first).</summary>
        public static readonly float[] Wave = new float[WaveSize];
        /// <summary>Latest spectrum magnitudes.</summary>
        public static readonly float[] Spectrum = new float[SpectrumSize];
        /// <summary>Smoothed band levels 0..1 (logarithmically spaced 40 Hz – 16 kHz).</summary>
        public static readonly float[] Bands = new float[BandCount];
        /// <summary>Peak-hold band levels 0..1.</summary>
        public static readonly float[] BandPeaks = new float[BandCount];

        private static readonly float[] s_left = new float[WaveSize];
        private static readonly float[] s_right = new float[WaveSize];
        private static readonly float[] s_specR = new float[SpectrumSize];
        private static int s_frame = -1;

        /// <summary>Smoothed RMS level of the mix (0..~1).</summary>
        public static float Level { get; private set; }
        /// <summary>Smoothed bass energy 0..1 (good for pulsing visuals).</summary>
        public static float Bass { get; private set; }
        /// <summary>Peak absolute sample of the latest block.</summary>
        public static float Peak { get; private set; }

        /// <summary>Updates the analysis (once per frame; extra calls in the same frame are ignored).</summary>
        public static void Tick()
        {
            if (s_frame == Time.frameCount) return;
            s_frame = Time.frameCount;
            AudioListener.GetOutputData(s_left, 0);
            AudioListener.GetOutputData(s_right, 1);
            float sum = 0f, peak = 0f;
            for (var i = 0; i < WaveSize; i++)
            {
                var m = 0.5f * (s_left[i] + s_right[i]);
                Wave[i] = m;
                sum += m * m;
                var a = m < 0 ? -m : m;
                if (a > peak) peak = a;
            }
            Peak = peak;
            var rms = Mathf.Sqrt(sum / WaveSize);
            var dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            Level = Mathf.Lerp(Level, rms, 1f - Mathf.Exp(-dt * (rms > Level ? 30f : 6f)));

            AudioListener.GetSpectrumData(Spectrum, 0, FFTWindow.BlackmanHarris);
            AudioListener.GetSpectrumData(s_specR, 1, FFTWindow.BlackmanHarris);
            for (var i = 0; i < SpectrumSize; i++) Spectrum[i] = 0.5f * (Spectrum[i] + s_specR[i]);

            var nyquist = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate * 0.5f : 24000f;
            float bass = 0f;
            for (var b = 0; b < BandCount; b++)
            {
                var f0 = 40f * Mathf.Pow(400f, b / (float)BandCount);
                var f1 = 40f * Mathf.Pow(400f, (b + 1) / (float)BandCount);
                var i0 = Mathf.Clamp((int)(f0 / nyquist * SpectrumSize), 0, SpectrumSize - 1);
                var i1 = Mathf.Clamp((int)(f1 / nyquist * SpectrumSize), i0 + 1, SpectrumSize);
                float e = 0f;
                for (var i = i0; i < i1; i++) e += Spectrum[i];
                // Log magnitude scaled into 0..1 (about 60 dB of range), tilted up for the highs.
                var db = 20f * Mathf.Log10(e + 1e-7f) + b * 0.35f;
                var v = Mathf.Clamp01((db + 62f) / 56f);
                var k = v > Bands[b] ? 0.55f : 0.12f;
                Bands[b] = Mathf.Lerp(Bands[b], v, 1f - Mathf.Pow(1f - k, dt * 60f));
                BandPeaks[b] = Mathf.Max(BandPeaks[b] - dt * 0.35f, Bands[b]);
                if (b < 8) bass += Bands[b];
            }
            bass /= 8f;
            Bass = Mathf.Lerp(Bass, bass, 1f - Mathf.Exp(-dt * (bass > Bass ? 25f : 5f)));
        }

        /// <summary>
        /// Index in <see cref="Wave"/> of a rising zero crossing near the middle, for a stable scope trace
        /// (returns 0 if none is found).
        /// </summary>
        public static int FindTrigger(int window)
        {
            var start = WaveSize / 2 - window / 2;
            for (var i = Mathf.Max(1, start - window / 2); i < WaveSize - window; i++)
                if (Wave[i - 1] <= 0f && Wave[i] > 0f) return i;
            return Mathf.Clamp(start, 0, WaveSize - window);
        }
    }
}
