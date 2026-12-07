using System;
using System.IO;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Tests
{
    /// <summary>Shared helpers: offline rendering, WAV dumps and signal statistics.</summary>
    public static class TestUtil
    {
        /// <summary>Folder for rendered WAVs (git-ignored): Tools/out/.</summary>
        public static string OutDir
        {
            get
            {
                var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../out"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        /// <summary>Renders <paramref name="seconds"/> of audio from a synth in blocks of <paramref name="block"/> frames.</summary>
        public static (float[] L, float[] R) Render(ISynthesizer synth, double seconds, int block = 512, Action<int> beforeBlock = null)
        {
            var frames = (int)(seconds * synth.SampleRate);
            var l = new float[frames];
            var r = new float[frames];
            for (int pos = 0, b = 0; pos < frames; pos += block, b++)
            {
                beforeBlock?.Invoke(pos);
                var n = Math.Min(block, frames - pos);
                synth.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
            }
            return (l, r);
        }

        public static string SaveWav(string name, float[] l, float[] r, int sampleRate)
        {
            var path = Path.Combine(OutDir, name.EndsWith(".wav") ? name : name + ".wav");
            WavFile.Write(path, WavFile.Interleave(l, r), 2, sampleRate);
            return path;
        }

        public static float Peak(float[] x) { var p = 0f; foreach (var v in x) p = Math.Max(p, Math.Abs(v)); return p; }

        public static double Rms(float[] x, int start = 0, int count = -1)
        {
            if (count < 0) count = x.Length - start;
            double s = 0; for (var i = start; i < start + count; i++) s += x[i] * x[i];
            return Math.Sqrt(s / Math.Max(1, count));
        }

        public static bool AllFinite(float[] x) { foreach (var v in x) if (float.IsNaN(v) || float.IsInfinity(v)) return false; return true; }

        /// <summary>Estimates the fundamental frequency of a segment (Hz) with the YIN difference function.</summary>
        public static double EstimatePitch(float[] x, int sampleRate, int start, int length, double minHz = 40, double maxHz = 4000)
        {
            int minLag = Math.Max(2, (int)(sampleRate / maxHz)), maxLag = (int)(sampleRate / minHz);
            maxLag = Math.Min(maxLag, x.Length - start - length - 1);
            var d = new double[maxLag + 2];
            for (var lag = 1; lag <= maxLag + 1; lag++)
            {
                double s = 0;
                for (var i = 0; i < length; i++) { var t = x[start + i] - x[start + i + lag]; s += t * t; }
                d[lag] = s;
            }
            // cumulative mean normalised difference
            double running = 0; var cm = new double[maxLag + 2]; cm[0] = 1;
            for (var lag = 1; lag <= maxLag + 1; lag++) { running += d[lag]; cm[lag] = d[lag] * lag / Math.Max(1e-12, running); }
            var best = -1;
            for (var lag = minLag; lag <= maxLag; lag++)
            {
                if (cm[lag] < 0.15) { while (lag + 1 <= maxLag && cm[lag + 1] < cm[lag]) lag++; best = lag; break; }
            }
            if (best < 0) { best = minLag; for (var lag = minLag; lag <= maxLag; lag++) if (cm[lag] < cm[best]) best = lag; }
            // parabolic interpolation
            double y0 = cm[best - 1], y1 = cm[best], y2 = cm[best + 1];
            var denom = y0 - 2 * y1 + y2;
            var shift = Math.Abs(denom) > 1e-12 ? 0.5 * (y0 - y2) / denom : 0;
            return sampleRate / (best + shift);
        }
    }
}
