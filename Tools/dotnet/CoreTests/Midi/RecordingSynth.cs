using System;
using System.Collections.Generic;
using System.Linq;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Tests.Midi
{
    /// <summary>A fake synthesizer that records every message with the sample frame at which it arrived.</summary>
    public sealed class RecordingSynth : ISynthesizer
    {
        public readonly List<(long Frame, MidiMessage Message)> Messages = new List<(long, MidiMessage)>();
        public readonly List<(long Frame, byte[] Data)> SysEx = new List<(long, byte[])>();
        public long Frame;
        public int Resets;

        public string Name => "Recorder";
        public int SampleRate { get; private set; }
        public int ActiveVoiceCount => 0;
        public float MasterVolume { get; set; } = 1f;

        public void Initialize(int sampleRate) { SampleRate = sampleRate; }
        public void Reset() { Resets++; }
        public void Render(Span<float> left, Span<float> right) { Frame += left.Length; }
        public void ProcessMidiMessage(MidiMessage message) => Messages.Add((Frame, message));
        public void ProcessSysEx(ReadOnlySpan<byte> data) => SysEx.Add((Frame, data.ToArray()));

        public List<(long Frame, MidiMessage Message)> NoteOns => Messages.Where(m => m.Message.IsNoteOn).ToList();
        public List<(long Frame, MidiMessage Message)> NoteOffs => Messages.Where(m => m.Message.IsNoteOff).ToList();

        public List<(long Frame, MidiMessage Message)> CCs(int controller, int channel = -1) =>
            Messages.Where(m => m.Message.Command == MidiCommand.ControlChange && m.Message.Data1 == controller
                                && (channel < 0 || m.Message.Channel == channel)).ToList();

        public void Clear()
        {
            Messages.Clear();
            SysEx.Clear();
        }
    }

    public static class MidiTestUtil
    {
        /// <summary>Renders an engine for <paramref name="frames"/> frames in blocks of the given sizes (cycled).</summary>
        public static void Run(MidiPlaybackEngine engine, long frames, params int[] blockSizes)
        {
            if (blockSizes.Length == 0) blockSizes = new[] { 512 };
            var buf = new float[blockSizes.Max()];
            long done = 0;
            var i = 0;
            while (done < frames)
            {
                var n = (int)Math.Min(blockSizes[i++ % blockSizes.Length], frames - done);
                engine.Render(buf.AsSpan(0, n), buf.AsSpan(0, n));
                done += n;
            }
        }

        /// <summary>One half-beat note per beat for <paramref name="beats"/> beats, pitch 60 + beat index.</summary>
        public static MidiBuilder Scale(int beats, double bpm = 120)
        {
            var b = new MidiBuilder(480).Tempo(bpm);
            var t = b.Track("Notes", 0, 0);
            for (var i = 0; i < beats; i++) t.Note(i, 0.5, 60 + i, 100);
            b.LengthBeats(beats);
            return b;
        }

        /// <summary>Frames per beat at 120 BPM and 48 kHz.</summary>
        public const int Beat = 24000;
    }
}
