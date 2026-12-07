using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.LA;

namespace StefanWebb.Cadence.Tests.LA
{
    /// <summary>Helpers shared by the LA synthesizer tests.</summary>
    internal static class LATestUtil
    {
        public const int Rate = 48000;

        public static LASynthesizer Create(Action<LASynthesizer> configure = null)
        {
            var s = new LASynthesizer();
            configure?.Invoke(s);
            s.Initialize(Rate);
            return s;
        }

        /// <summary>A near-sine single synth partial: square through a low-pass at the fundamental.</summary>
        public static LATimbre SineTimbre(string name = "Test Sine", int semitones = 0)
        {
            var t = new LATimbre(name) { Structure12 = LAStructure.SS, Structure34 = LAStructure.SS, PartialMask = 1 };
            t[0].Square().Pitch(semitones).Filter(38, 0, LAKeyFollow.Normal).Level(100, 0)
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

        public static void Send(LASynthesizer s, byte[] message) => s.ProcessSysEx(message);

        public static void Note(LASynthesizer s, int channel, int key, int velocity = 100) =>
            s.ProcessMidiMessage(MidiMessage.NoteOn(channel, key, velocity));

        public static void Off(LASynthesizer s, int channel, int key) =>
            s.ProcessMidiMessage(MidiMessage.NoteOff(channel, key));
    }
}
