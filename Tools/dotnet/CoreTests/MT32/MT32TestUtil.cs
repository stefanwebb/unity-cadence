using System;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;

namespace StefanWebb.Sound.Tests.MT32
{
    /// <summary>Helpers shared by the MT-32 tests.</summary>
    internal static class MT32TestUtil
    {
        public const int Rate = 48000;

        public static MT32Synthesizer Create(Action<MT32Synthesizer> configure = null)
        {
            var s = new MT32Synthesizer();
            configure?.Invoke(s);
            s.Initialize(Rate);
            return s;
        }

        /// <summary>A near-sine single synth partial: square through a low-pass at the fundamental.</summary>
        public static MT32Timbre SineTimbre(string name = "Test Sine", int semitones = 0)
        {
            var t = new MT32Timbre(name) { Structure12 = MT32Structure.SS, Structure34 = MT32Structure.SS, PartialMask = 1 };
            t[0].Square().Pitch(semitones).Filter(38, 0, MT32KeyFollow.Normal).Level(100, 0)
                .AmpEnv(0, 0, 0, 0, 30, 100, 100, 100, 100);
            return t;
        }

        /// <summary>Energy of a frequency in a segment (Goertzel), normalised by length.</summary>
        public static double Goertzel(float[] x, int start, int length, double hz, int rate = Rate)
        {
            var w = 2 * Math.PI * hz / rate;
            var c = 2 * Math.Cos(w);
            double s1 = 0, s2 = 0;
            for (var i = 0; i < length; i++)
            {
                // Hann window to limit leakage
                var win = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1));
                var s0 = x[start + i] * win + c * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            var p = s1 * s1 + s2 * s2 - c * s1 * s2;
            return p / ((double)length * length);
        }

        public static void Send(MT32Synthesizer s, byte[] message) => s.ProcessSysEx(message);

        public static void Note(MT32Synthesizer s, int channel, int key, int velocity = 100) =>
            s.ProcessMidiMessage(MidiMessage.NoteOn(channel, key, velocity));

        public static void Off(MT32Synthesizer s, int channel, int key) =>
            s.ProcessMidiMessage(MidiMessage.NoteOff(channel, key));
    }
}
