// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Auditions synthesizers in the Editor without entering Play Mode: renders a short phrase offline into an
    /// AudioClip and plays it on a hidden AudioSource.
    /// </summary>
    public static class SoundFontPreviewPlayer
    {
        private const int Rate = 44100;
        private static AudioSource _source;

        /// <summary>Renders and plays a phrase: an arpeggio and chord for melodic programs, a groove for drum kits.</summary>
        public static void Play(ISynthesizer synth, int bank, int program, bool drums)
        {
            if (synth == null) return;
            Stop();
            synth.Initialize(Rate);
            var ch = drums ? 9 : 0;
            synth.ProcessMidiMessage(MidiMessage.ControlChange(ch, MidiController.BankSelectMsb, drums ? 0 : Mathf.Clamp(bank, 0, 127)));
            synth.ProcessMidiMessage(MidiMessage.ProgramChange(ch, program));

            var seconds = drums ? 2.6 : 3.2;
            var frames = (int)(seconds * Rate);
            var l = new float[frames];
            var r = new float[frames];
            var events = drums ? DrumEvents() : MelodicEvents();
            var next = 0;
            for (var pos = 0; pos < frames;)
            {
                while (next < events.Length && events[next].Frame <= pos)
                {
                    var e = events[next++];
                    synth.ProcessMidiMessage(e.On
                        ? MidiMessage.NoteOn(ch, e.Note, e.Velocity)
                        : MidiMessage.NoteOff(ch, e.Note));
                }
                var until = next < events.Length ? Math.Min(frames, events[next].Frame) : frames;
                var n = Math.Max(1, Math.Min(1024, until - pos));
                n = Math.Min(n, frames - pos);
                synth.Render(new Span<float>(l, pos, n), new Span<float>(r, pos, n));
                pos += n;
            }

            var interleaved = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                interleaved[2 * i] = Mathf.Clamp(l[i], -1f, 1f);
                interleaved[2 * i + 1] = Mathf.Clamp(r[i], -1f, 1f);
            }
            var clip = AudioClip.Create("Cadence Preview", frames, 2, Rate, false);
            clip.SetData(interleaved, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;

            if (_source == null)
            {
                var go = EditorUtility.CreateGameObjectWithHideFlags("Cadence Preview", HideFlags.HideAndDontSave, typeof(AudioSource));
                _source = go.GetComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
            }
            _source.clip = clip;
            _source.Play();
        }

        /// <summary>Stops the preview and frees its clip.</summary>
        public static void Stop()
        {
            if (_source == null) return;
            _source.Stop();
            if (_source.clip != null) UnityEngine.Object.DestroyImmediate(_source.clip);
            _source.clip = null;
        }

        /// <summary>True while a preview is playing.</summary>
        public static bool IsPlaying => _source != null && _source.isPlaying;

        private struct Event
        {
            public int Frame, Note, Velocity;
            public bool On;
        }

        private static Event[] MelodicEvents()
        {
            int[] arp = { 60, 64, 67, 72 };
            var list = new System.Collections.Generic.List<Event>();
            for (var i = 0; i < arp.Length; i++)
            {
                var t = (int)(i * 0.22 * Rate);
                list.Add(new Event { Frame = t, Note = arp[i], Velocity = 100, On = true });
                list.Add(new Event { Frame = t + (int)(0.2 * Rate), Note = arp[i], On = false });
            }
            var chord = (int)(1.0 * Rate);
            foreach (var n in new[] { 48, 60, 64, 67 })
            {
                list.Add(new Event { Frame = chord, Note = n, Velocity = 90, On = true });
                list.Add(new Event { Frame = chord + (int)(1.4 * Rate), Note = n, On = false });
            }
            list.Sort((a, b) => a.Frame.CompareTo(b.Frame));
            return list.ToArray();
        }

        private static Event[] DrumEvents()
        {
            var list = new System.Collections.Generic.List<Event>();
            const double step = 0.15;
            for (var i = 0; i < 16; i++)
            {
                var t = (int)(i * step * Rate);
                void Hit(int note, int vel)
                {
                    list.Add(new Event { Frame = t, Note = note, Velocity = vel, On = true });
                    list.Add(new Event { Frame = t + (int)(0.05 * Rate), Note = note, On = false });
                }
                Hit(i == 14 ? 46 : 42, i % 2 == 0 ? 90 : 60);
                if (i % 8 == 0 || i == 11) Hit(36, 110);
                if (i % 8 == 4) Hit(38, 110);
                if (i == 0) Hit(49, 100);
                if (i >= 12 && i % 2 == 1) Hit(i == 13 ? 48 : 45, 100);
            }
            list.Sort((a, b) => a.Frame.CompareTo(b.Frame));
            return list.ToArray();
        }
    }
}
