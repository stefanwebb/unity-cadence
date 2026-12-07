// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;

namespace StefanWebb.Cadence.Dsp
{
    /// <summary>Decoded PCM audio: interleaved floats in −1..1.</summary>
    public sealed class AudioBuffer
    {
        public int SampleRate;
        public int Channels;
        /// <summary>Interleaved samples; length = Frames × Channels.</summary>
        public float[] Samples;
        public int Frames => Channels == 0 ? 0 : Samples.Length / Channels;
        public double Duration => SampleRate == 0 ? 0 : (double)Frames / SampleRate;
    }

    /// <summary>Minimal RIFF/WAVE reader and writer (PCM 8/16/24/32-bit and IEEE float 32/64).</summary>
    public static class WavFile
    {
        public static AudioBuffer Read(byte[] bytes) => Read(new MemoryStream(bytes, false));

        public static AudioBuffer Read(Stream stream)
        {
            using (var r = new BinaryReader(stream))
            {
                if (new string(r.ReadChars(4)) != "RIFF") throw new InvalidDataException("Not a RIFF file");
                r.ReadInt32();
                if (new string(r.ReadChars(4)) != "WAVE") throw new InvalidDataException("Not a WAVE file");

                int format = 0, channels = 0, rate = 0, bits = 0;
                byte[] data = null;
                while (stream.Position + 8 <= stream.Length)
                {
                    var id = new string(r.ReadChars(4));
                    var size = r.ReadInt32();
                    var next = stream.Position + size + (size & 1);
                    if (id == "fmt ")
                    {
                        format = r.ReadUInt16();
                        channels = r.ReadUInt16();
                        rate = r.ReadInt32();
                        r.ReadInt32();
                        r.ReadUInt16();
                        bits = r.ReadUInt16();
                        if (format == 0xFFFE && size >= 40) // WAVE_FORMAT_EXTENSIBLE: subformat GUID's first 2 bytes
                        {
                            r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
                            format = r.ReadUInt16();
                        }
                    }
                    else if (id == "data")
                    {
                        data = r.ReadBytes(Math.Min(size, (int)(stream.Length - stream.Position)));
                    }
                    if (next > stream.Length) break;
                    stream.Position = next;
                }

                if (data == null || channels == 0) throw new InvalidDataException("WAVE file has no fmt or data chunk");
                var bytesPerSample = bits / 8;
                var count = data.Length / bytesPerSample;
                var samples = new float[count - count % channels];
                for (var i = 0; i < samples.Length; i++)
                {
                    var o = i * bytesPerSample;
                    float s;
                    if (format == 3 && bits == 32) s = BitConverter.ToSingle(data, o);
                    else if (format == 3 && bits == 64) s = (float)BitConverter.ToDouble(data, o);
                    else if (bits == 8) s = (data[o] - 128) / 128f;
                    else if (bits == 16) s = (short)(data[o] | (data[o + 1] << 8)) / 32768f;
                    else if (bits == 24) s = ((data[o] << 8) | (data[o + 1] << 16) | (data[o + 2] << 24)) / 2147483648f;
                    else if (bits == 32) s = BitConverter.ToInt32(data, o) / 2147483648f;
                    else throw new InvalidDataException($"Unsupported WAVE format {format}/{bits}-bit");
                    samples[i] = s;
                }
                return new AudioBuffer { SampleRate = rate, Channels = channels, Samples = samples };
            }
        }

        /// <summary>Writes interleaved float samples as 16-bit PCM (or 32-bit float if <paramref name="floatFormat"/>).</summary>
        public static void Write(Stream stream, float[] interleaved, int channels, int sampleRate, bool floatFormat = false)
        {
            var bits = floatFormat ? 32 : 16;
            var dataBytes = interleaved.Length * (bits / 8);
            var w = new BinaryWriter(stream);
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + dataBytes);
            w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((ushort)(floatFormat ? 3 : 1));
            w.Write((ushort)channels);
            w.Write(sampleRate);
            w.Write(sampleRate * channels * bits / 8);
            w.Write((ushort)(channels * bits / 8));
            w.Write((ushort)bits);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(dataBytes);
            foreach (var x in interleaved)
            {
                if (floatFormat) w.Write(x);
                else
                {
                    var c = x < -1f ? -1f : x > 1f ? 1f : x;
                    w.Write((short)Math.Round(c * 32767f));
                }
            }
            w.Flush();
        }

        public static void Write(string path, float[] interleaved, int channels, int sampleRate, bool floatFormat = false)
        {
            using (var f = File.Create(path)) Write(f, interleaved, channels, sampleRate, floatFormat);
        }

        /// <summary>Interleaves two mono buffers.</summary>
        public static float[] Interleave(float[] left, float[] right)
        {
            var o = new float[left.Length * 2];
            for (var i = 0; i < left.Length; i++) { o[2 * i] = left[i]; o[2 * i + 1] = right[i]; }
            return o;
        }
    }
}
