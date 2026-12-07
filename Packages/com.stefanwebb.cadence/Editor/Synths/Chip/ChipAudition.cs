// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Offline-renders short MIDI phrases through a synthesizer and plays the result in the Editor on a
    /// hidden <see cref="AudioSource"/> (HideFlags.HideAndDontSave), for inspector audition buttons.
    /// </summary>
    internal static class ChipAudition
    {
        private static GameObject _host;
        private static AudioSource _source;
        private static AudioClip _clip;
        private static bool _hooked;

        /// <summary>A MIDI message at a time in seconds.</summary>
        public struct TimedMessage
        {
            public double Time;
            public MidiMessage Message;
            public TimedMessage(double time, MidiMessage message) { Time = time; Message = message; }
        }

        /// <summary>True while an audition clip is playing.</summary>
        public static bool IsPlaying => _source != null && _source.isPlaying;

        /// <summary>The sample rate auditions render at (the Editor's output rate).</summary>
        public static int SampleRate
        {
            get
            {
                var sr = AudioSettings.outputSampleRate;
                return sr > 0 ? sr : 48000;
            }
        }

        /// <summary>Adds a note (on at <paramref name="time"/>, off after <paramref name="length"/> seconds) to an event list.</summary>
        public static void Note(List<TimedMessage> events, int channel, double time, double length, int note, int velocity = 110)
        {
            events.Add(new TimedMessage(time, MidiMessage.NoteOn(channel, note, velocity)));
            events.Add(new TimedMessage(time + length, MidiMessage.NoteOff(channel, note)));
        }

        /// <summary>Renders <paramref name="events"/> through an initialised synth (sample-accurately) and plays the result.</summary>
        public static void RenderAndPlay(ISynthesizer synth, List<TimedMessage> events, double seconds, string clipName)
        {
            events.Sort((a, b) => a.Time.CompareTo(b.Time));
            var sr = synth.SampleRate;
            var frames = Math.Max(1, (int)(seconds * sr));
            var l = new float[frames];
            var r = new float[frames];
            int pos = 0, e = 0;
            while (pos < frames)
            {
                while (e < events.Count && (int)(events[e].Time * sr) <= pos) synth.ProcessMidiMessage(events[e++].Message);
                var next = e < events.Count ? Math.Min(frames, (int)(events[e].Time * sr)) : frames;
                var n = Math.Min(1024, Math.Max(1, next - pos));
                synth.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
                pos += n;
            }
            Play(l, r, sr, clipName);
        }

        /// <summary>Plays stereo audio on the hidden audition source, replacing anything already playing.</summary>
        public static void Play(float[] left, float[] right, int sampleRate, string clipName)
        {
            Stop();
            EnsureSource();
            var interleaved = new float[left.Length * 2];
            for (var i = 0; i < left.Length; i++)
            {
                interleaved[2 * i] = Mathf.Clamp(left[i], -1f, 1f);
                interleaved[2 * i + 1] = Mathf.Clamp(right[i], -1f, 1f);
            }
            _clip = AudioClip.Create(clipName, left.Length, 2, sampleRate, false);
            _clip.hideFlags = HideFlags.HideAndDontSave;
            _clip.SetData(interleaved, 0);
            _source.clip = _clip;
            _source.Play();
        }

        /// <summary>Stops playback and frees the clip.</summary>
        public static void Stop()
        {
            if (_source != null) { _source.Stop(); _source.clip = null; }
            if (_clip != null) { UnityEngine.Object.DestroyImmediate(_clip); _clip = null; }
        }

        /// <summary>Stops playback and destroys the hidden host object.</summary>
        public static void Dispose()
        {
            Stop();
            if (_host != null) UnityEngine.Object.DestroyImmediate(_host);
            _host = null;
            _source = null;
        }

        private static void EnsureSource()
        {
            if (!_hooked)
            {
                _hooked = true;
                AssemblyReloadEvents.beforeAssemblyReload += Dispose;
                EditorApplication.quitting += Dispose;
            }
            if (_source != null) return;
            _host = EditorUtility.CreateGameObjectWithHideFlags("Cadence Audition", HideFlags.HideAndDontSave, typeof(AudioSource));
            _source = _host.GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.loop = false;
            _source.volume = 1f;
        }
    }
}
