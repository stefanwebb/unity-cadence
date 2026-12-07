// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>Settings for <see cref="MidiOfflineRenderer"/>.</summary>
    public sealed class OfflineRenderOptions
    {
        /// <summary>Output sample rate. Default 48000.</summary>
        public int SampleRate = 48000;

        /// <summary>Render block size in frames (affects nothing audible; events are sample-accurate). Default 512.</summary>
        public int BlockSize = 512;

        /// <summary>Maximum seconds rendered after the song ends while voices are still sounding. Default 3.</summary>
        public double TailSeconds = 3.0;

        /// <summary>Hard limit on the output length in seconds (protects against endless loops). Default 900.</summary>
        public double MaxSeconds = 900.0;

        /// <summary>How many times to loop before playing to the end (0 = no looping). Default 0.</summary>
        public int Loops;

        /// <summary>Tempo multiplier. Default 1.</summary>
        public double TempoScale = 1.0;

        /// <summary>Transposition in semitones (percussion excluded). Default 0.</summary>
        public int Transpose;

        /// <summary>Peak-normalise the result to this level (e.g. 0.89 ≈ −1 dBFS); 0 = leave as rendered. Default 0.</summary>
        public float NormalizeTo;

        /// <summary>
        /// Called now and then with progress 0–1; return false to cancel (the partial result is returned with
        /// <see cref="OfflineRenderResult.Cancelled"/> set). Called on the rendering thread.
        /// </summary>
        public Func<double, bool> Progress;

        /// <summary>Optional listener attached to the sequencer during rendering.</summary>
        public ISequencerListener Listener;
    }

    /// <summary>Audio rendered by <see cref="MidiOfflineRenderer"/>.</summary>
    public sealed class OfflineRenderResult
    {
        /// <summary>Left channel samples.</summary>
        public float[] Left;
        /// <summary>Right channel samples.</summary>
        public float[] Right;
        /// <summary>Sample rate.</summary>
        public int SampleRate;
        /// <summary>True if the progress callback cancelled rendering.</summary>
        public bool Cancelled;

        /// <summary>Number of frames.</summary>
        public int Frames => Left?.Length ?? 0;

        /// <summary>Length in seconds.</summary>
        public double Seconds => SampleRate > 0 ? (double)Frames / SampleRate : 0;

        /// <summary>Interleaved stereo samples (allocates).</summary>
        public float[] ToInterleaved() => WavFile.Interleave(Left, Right);

        /// <summary>Encodes the audio as a 16-bit (or 32-bit float) stereo WAV file.</summary>
        public byte[] ToWavBytes(bool floatFormat = false)
        {
            using (var ms = new MemoryStream())
            {
                WavFile.Write(ms, ToInterleaved(), 2, SampleRate, floatFormat);
                return ms.ToArray();
            }
        }

        /// <summary>Writes the audio as a WAV file.</summary>
        public void SaveWav(string path, bool floatFormat = false) => WavFile.Write(path, ToInterleaved(), 2, SampleRate, floatFormat);
    }

    /// <summary>
    /// Renders MIDI songs to audio faster than real time, for tests, editor previews and baking music
    /// into AudioClips. Uses the same <see cref="MidiPlaybackEngine"/> as live playback, so the result is
    /// sample-identical to what a player would produce.
    /// <example>
    /// <code>
    /// var result = MidiOfflineRenderer.Render(song, new SineSynthesizer(), new OfflineRenderOptions { SampleRate = 44100 });
    /// result.SaveWav("song.wav");
    /// </code>
    /// </example>
    /// </summary>
    public static class MidiOfflineRenderer
    {
        /// <summary>Renders a file through a synthesizer (initialized at the requested rate if needed).</summary>
        public static OfflineRenderResult Render(MidiFile file, ISynthesizer synthesizer, OfflineRenderOptions options = null) =>
            Render(file.ToSequence(), new MidiRouter(synthesizer), options);

        /// <summary>Renders a sequence through a synthesizer.</summary>
        public static OfflineRenderResult Render(MidiSequence sequence, ISynthesizer synthesizer, OfflineRenderOptions options = null) =>
            Render(sequence, new MidiRouter(synthesizer), options);

        /// <summary>Renders a sequence through a router (several synthesizers).</summary>
        public static OfflineRenderResult Render(MidiSequence sequence, MidiRouter router, OfflineRenderOptions options = null)
        {
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            options = options ?? new OfflineRenderOptions();
            var sr = Math.Max(1000, options.SampleRate);
            var block = Math.Max(16, options.BlockSize);
            var engine = new MidiPlaybackEngine(router, sr);
            var seq = engine.Sequencer;
            seq.EmitBeatEvents = false;
            seq.Listener = options.Listener;
            seq.TempoScale = options.TempoScale;
            seq.Transpose = options.Transpose;
            seq.LoopEnabled = options.Loops > 0;
            seq.LoopCount = options.Loops;
            seq.Load(sequence);
            seq.Play();

            var expected = sequence.DurationSeconds * (options.Loops + 1) / Math.Max(0.01, options.TempoScale) + options.TailSeconds;
            var capacity = (int)Math.Min(options.MaxSeconds * sr, Math.Max(block, expected * sr + block));
            var left = new float[capacity];
            var right = new float[capacity];
            var maxFrames = (long)(options.MaxSeconds * sr);
            var tailFrames = (long)(Math.Max(0, options.TailSeconds) * sr);
            long pos = 0, tail = 0;
            var cancelled = false;
            var nextProgress = 0L;

            while (pos < maxFrames)
            {
                var playing = seq.State == SequencerState.Playing;
                if (!playing)
                {
                    var voices = 0;
                    foreach (var s in router.Synthesizers) voices += s.ActiveVoiceCount;
                    if (tail >= tailFrames || voices == 0) break;
                }
                var n = (int)Math.Min(block, maxFrames - pos);
                if (pos + n > left.Length)
                {
                    var size = (int)Math.Min(maxFrames, Math.Max(left.Length * 2L, pos + n));
                    Array.Resize(ref left, size);
                    Array.Resize(ref right, size);
                }
                engine.Render(left.AsSpan((int)pos, n), right.AsSpan((int)pos, n));
                pos += n;
                if (!playing) tail += n;

                if (options.Progress != null && pos >= nextProgress)
                {
                    nextProgress = pos + sr / 4;
                    var p = Math.Min(1.0, pos / Math.Max(1.0, expected * sr));
                    if (!options.Progress(p)) { cancelled = true; break; }
                }
            }

            Array.Resize(ref left, (int)pos);
            Array.Resize(ref right, (int)pos);
            if (options.NormalizeTo > 0f)
            {
                var peak = 0f;
                for (var i = 0; i < left.Length; i++) peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
                if (peak > 1e-6f)
                {
                    var g = options.NormalizeTo / peak;
                    for (var i = 0; i < left.Length; i++) { left[i] *= g; right[i] *= g; }
                }
            }
            options.Progress?.Invoke(1.0);
            return new OfflineRenderResult { Left = left, Right = right, SampleRate = sr, Cancelled = cancelled };
        }

        /// <summary>Renders a file and writes a 16-bit stereo WAV.</summary>
        public static void RenderToWav(MidiFile file, ISynthesizer synthesizer, string path, OfflineRenderOptions options = null) =>
            Render(file, synthesizer, options).SaveWav(path);
    }
}
