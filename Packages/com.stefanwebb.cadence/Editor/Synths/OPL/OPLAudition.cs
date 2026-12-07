// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.OPL;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Editor-only preview playback for OPL instruments: renders offline into an AudioClip and plays
    /// it on a hidden AudioSource (HideFlags.HideAndDontSave), so auditioning works in Edit Mode.
    /// </summary>
    internal static class OPLAudition
    {
        private const int Rate = 44100;
        private static GameObject _host;
        private static AudioSource _source;
        private static AudioClip _clip;

        /// <summary>A timed MIDI event in seconds.</summary>
        public struct TimedMessage
        {
            public double Time;
            public MidiMessage Message;
            public TimedMessage(double time, MidiMessage message) { Time = time; Message = message; }
        }

        /// <summary>Plays one instrument: a single note (drums) or a short arpeggio (melodic).</summary>
        public static void PlayInstrument(OPLInstrument instrument, bool percussion, int note, OPLSynthesizerSettings settings)
        {
            if (instrument == null || instrument.Empty) return;
            var bank = new OPLBank { Name = "Audition" };
            var events = new List<TimedMessage>();
            if (percussion)
            {
                bank.Percussion[note] = instrument;
                events.Add(new TimedMessage(0, MidiMessage.NoteOn(9, note, 110)));
                events.Add(new TimedMessage(0.4, MidiMessage.NoteOff(9, note)));
                events.Add(new TimedMessage(0.5, MidiMessage.NoteOn(9, note, 80)));
                events.Add(new TimedMessage(0.9, MidiMessage.NoteOff(9, note)));
            }
            else
            {
                bank.Melodic[0] = instrument;
                int[] steps = { 0, 4, 7, 12 };
                for (var i = 0; i < steps.Length; i++)
                {
                    events.Add(new TimedMessage(i * 0.3, MidiMessage.NoteOn(0, note + steps[i], 100)));
                    events.Add(new TimedMessage(i * 0.3 + 0.27, MidiMessage.NoteOff(0, note + steps[i])));
                }
                foreach (var s in new[] { 0, 4, 7 }) events.Add(new TimedMessage(1.3, MidiMessage.NoteOn(0, note + s, 100)));
                foreach (var s in new[] { 0, 4, 7 }) events.Add(new TimedMessage(2.3, MidiMessage.NoteOff(0, note + s)));
            }
            var synth = new OPLSynthesizer(settings, bank);
            Play(synth, events, percussion ? 1.6 : 3.3, instrument.Name);
        }

        /// <summary>A short original demo phrase on several GM programs and drums.</summary>
        public static List<TimedMessage> DemoPhrase()
        {
            var e = new List<TimedMessage>();
            const double beat = 0.24;
            e.Add(new TimedMessage(0, MidiMessage.ProgramChange(0, 33)));
            e.Add(new TimedMessage(0, MidiMessage.ProgramChange(1, 80)));
            e.Add(new TimedMessage(0, MidiMessage.ProgramChange(2, 48)));
            int[] bass = { 36, 36, 48, 36, 41, 41, 53, 43 };
            int[] lead = { 72, 76, 79, 76, 77, 81, 79, 74 };
            for (var i = 0; i < 16; i++)
            {
                var t = i * beat;
                e.Add(new TimedMessage(t, MidiMessage.NoteOn(0, bass[i % 8], 110)));
                e.Add(new TimedMessage(t + beat * 0.9, MidiMessage.NoteOff(0, bass[i % 8])));
                if (i % 2 == 0)
                {
                    e.Add(new TimedMessage(t, MidiMessage.NoteOn(1, lead[(i / 2) % 8], 100)));
                    e.Add(new TimedMessage(t + beat * 1.8, MidiMessage.NoteOff(1, lead[(i / 2) % 8])));
                }
                e.Add(new TimedMessage(t, MidiMessage.NoteOn(9, i % 4 == 0 ? 36 : i % 4 == 2 ? 38 : 42, 100)));
                e.Add(new TimedMessage(t + 0.1, MidiMessage.NoteOff(9, i % 4 == 0 ? 36 : i % 4 == 2 ? 38 : 42)));
            }
            foreach (var n in new[] { 60, 64, 67 }) e.Add(new TimedMessage(0, MidiMessage.NoteOn(2, n, 80)));
            foreach (var n in new[] { 60, 64, 67 }) e.Add(new TimedMessage(16 * beat, MidiMessage.NoteOff(2, n)));
            e.Sort((a, b) => a.Time.CompareTo(b.Time));
            return e;
        }

        /// <summary>Renders <paramref name="events"/> through <paramref name="synth"/> and plays the result.</summary>
        public static void Play(ISynthesizer synth, List<TimedMessage> events, double seconds, string name)
        {
            synth.Initialize(Rate);
            var frames = (int)(seconds * Rate);
            var l = new float[frames];
            var r = new float[frames];
            var e = 0;
            for (var pos = 0; pos < frames;)
            {
                while (e < events.Count && events[e].Time * Rate <= pos) synth.ProcessMidiMessage(events[e++].Message);
                var next = e < events.Count ? (int)(events[e].Time * Rate) : frames;
                var n = Math.Max(1, Math.Min(Math.Min(512, frames - pos), next - pos));
                synth.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
                pos += n;
            }
            var data = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                data[2 * i] = Mathf.Clamp(l[i], -1f, 1f);
                data[2 * i + 1] = Mathf.Clamp(r[i], -1f, 1f);
            }
            PlayData(data, name);
        }

        private static void PlayData(float[] interleaved, string name)
        {
            Stop();
            if (_host == null)
            {
                _host = new GameObject("Cadence OPL Audition") { hideFlags = HideFlags.HideAndDontSave };
                _source = _host.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
            }
            if (_clip != null) UnityEngine.Object.DestroyImmediate(_clip);
            _clip = AudioClip.Create("OPL Audition: " + name, interleaved.Length / 2, 2, Rate, false);
            _clip.hideFlags = HideFlags.HideAndDontSave;
            _clip.SetData(interleaved, 0);
            _source.clip = _clip;
            _source.Play();
        }

        /// <summary>Stops any preview.</summary>
        public static void Stop()
        {
            if (_source != null) _source.Stop();
        }
    }
}
