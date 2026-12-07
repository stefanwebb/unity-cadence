using System;
using System.IO;
using System.Linq;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class OfflineRenderTests
    {
        /// <summary>An original 16-bar tune ("Lantern Road") written with the builder.</summary>
        public static MidiFile LanternRoad()
        {
            var song = new MidiBuilder(480).Title("Lantern Road").Tempo(112).TimeSignature(4, 4).KeySignature(0)
                .Marker(0, "A").Marker(32, "B").Loop(0, 64).LengthBars(16);

            song.Track("Melody", 0, GeneralMidiProgram.Flute)
                .Volume(0, 110).Pan(0, 70)
                .Melody(0, "E5:1 G5:0.5 A5:0.5 G5:1 E5:1 | D5:1 E5:0.5 D5:0.5 C5:2 | A4:1 C5:1 D5:1 E5:1 | D5:3 r:1")
                .Melody(16, "E5:1 G5:0.5 A5:0.5 C6:1 B5:1 | A5:1 G5:0.5 E5:0.5 D5:2 | C5:1 D5:0.5 E5:0.5 G5:1 E5:1 | C5:4")
                .Melody(32, "A5:1.5 G5:0.5 E5:1 G5:1 | F5:1 E5:1 D5:2 | G5:1.5 F5:0.5 E5:1 D5:1 | E5:4")
                .Melody(48, "A5:1 C6:1 B5:1 G5:1 | A5:1 G5:0.5 E5:0.5 D5:2 | C5:1 E5:1 D5:1 B4:1 | C5:4");

            var chords = new[] { "C", "G", "Am", "G", "C", "G", "F", "C", "Am", "F", "C", "G", "F", "G", "Am", "C" };
            var pad = song.Track("Chords", 1, GeneralMidiProgram.StringEnsemble1).Volume(0, 70);
            var bass = song.Track("Bass", 2, GeneralMidiProgram.ElectricBassFinger).Volume(0, 95);
            for (var bar = 0; bar < 16; bar++)
            {
                var notes = Chord.Parse(chords[bar], 4);
                pad.Chord(bar * 4, 4, notes, 60);
                var root = notes[0] - 24;
                bass.Note(bar * 4, 1.5, root, 100).Note(bar * 4 + 1.5, 0.5, root + 7, 80).Note(bar * 4 + 2, 2, root, 90);
            }
            song.DrumTrack().RepeatBars(0, 1, 16, d => d
                .Drums("x.......x.......", "kick")
                .Drums("....x.......x...", "snare")
                .Drums("x.x.x.x.x.x.x.x.", "hat", velocity: 60));
            return song.Build();
        }

        [Fact]
        public void RenderOriginalTune_ThroughSineSynth()
        {
            var file = LanternRoad();
            var result = MidiOfflineRenderer.Render(file, new SineSynthesizer(48), new OfflineRenderOptions { SampleRate = 44100, TailSeconds = 1.5 });
            Assert.False(result.Cancelled);
            var expected = file.DurationSeconds;
            Assert.InRange(result.Seconds, expected, expected + 1.6);
            Assert.True(TestUtil.AllFinite(result.Left));
            Assert.True(TestUtil.Peak(result.Left) < 1f && TestUtil.Peak(result.Right) < 1f);
            Assert.True(TestUtil.Rms(result.Left) > 0.01);
            // First note E5 (659 Hz) is the highest pitch at the start; the mix starts with C major + E5.
            TestUtil.SaveWav("midi-lantern-road", result.Left, result.Right, 44100);
            File.WriteAllBytes(Path.Combine(TestUtil.OutDir, "midi-lantern-road.mid"), file.ToBytes());
            Assert.Equal(file.NoteCount, MidiFile.Read(File.ReadAllBytes(Path.Combine(TestUtil.OutDir, "midi-lantern-road.mid"))).NoteCount);
        }

        [Fact]
        public void Render_IsDeterministic_AcrossBlockSizes()
        {
            var file = LanternRoad();
            var seq = file.ToSequence();
            var a = MidiOfflineRenderer.Render(seq, new SineSynthesizer(), new OfflineRenderOptions { BlockSize = 64, MaxSeconds = 6 });
            var b = MidiOfflineRenderer.Render(seq, new SineSynthesizer(), new OfflineRenderOptions { BlockSize = 1000, MaxSeconds = 6 });
            Assert.Equal(a.Frames, b.Frames);
            var maxDiff = 0f;
            for (var i = 0; i < a.Frames; i++) maxDiff = Math.Max(maxDiff, Math.Abs(a.Left[i] - b.Left[i]));
            // Sine synth pans per render call, so tiny float differences are possible but no timing differences.
            Assert.True(maxDiff < 1e-4f, $"max diff {maxDiff}");
        }

        [Fact]
        public void Render_LoopsAndCancel()
        {
            var seq = MidiTestUtil.Scale(4).BuildSequence();
            var looped = MidiOfflineRenderer.Render(seq, new SineSynthesizer(), new OfflineRenderOptions { Loops = 2, TailSeconds = 0.5 });
            Assert.InRange(looped.Seconds, 6.0, 6.6);
            var calls = 0;
            var cancelled = MidiOfflineRenderer.Render(seq, new SineSynthesizer(), new OfflineRenderOptions { Progress = p => ++calls < 3 });
            Assert.True(cancelled.Cancelled);
            Assert.True(cancelled.Seconds < 1.5);
            var wav = looped.ToWavBytes();
            Assert.Equal((byte)'R', wav[0]);
        }

        private sealed class JumpingListener : SequencerListener
        {
            public int Markers;
            public override void OnMetaEvent(MidiSequencer sequencer, in MidiEvent metaEvent, string text)
            {
                if (metaEvent.MetaType != MetaEventType.Marker) return;
                Markers++;
                if (text == "B") sequencer.ScheduleJump(TransitionTiming.NextBar, 0);
            }
        }

        [Fact]
        public void AudioThread_DoesNotAllocate()
        {
            var seq = LanternRoad().ToSequence();
            var other = MidiTestUtil.Scale(8).BuildSequence();
            var synth = new SineSynthesizer(64);
            var engine = new MidiPlaybackEngine(synth, 48000);
            var listener = new JumpingListener();
            engine.Sequencer.Listener = listener;
            engine.Load(seq);
            engine.SetLoop(true);
            engine.Play();
            var l = new float[1024];
            var r = new float[1024];
            // Warm up (JIT, first-time paths).
            for (var i = 0; i < 200; i++) engine.Render(l.AsSpan(0, 1024), r.AsSpan(0, 1024));

            var before = GC.GetAllocatedBytesForCurrentThread();
            var s = engine.Sequencer;
            for (var i = 0; i < 3000; i++)
            {
                var n = 128 + (i * 37) % 896;
                if (i == 100) s.FadeChannel(1, 0.2f, 2);
                if (i == 400) s.Seek(20 * 480);
                if (i == 600) s.SetChannelMute(0, true);
                if (i == 700) s.QueueSequence(other, TransitionTiming.NextBar);
                if (i == 1200) s.QueueSequence(seq, TransitionTiming.NextBeat, 8 * 480);
                if (i == 1300) s.TempoScale = 1.3;
                if (i == 1500) s.Transpose = 2;
                while (engine.Events.TryDequeue(out _)) { }
                engine.Render(l.AsSpan(0, n), r.AsSpan(0, n));
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
            Assert.True(listener.Markers > 2);
        }
    }
}
