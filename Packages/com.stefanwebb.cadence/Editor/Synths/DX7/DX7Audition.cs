// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Reflection;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.DX7;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Plays DX7 patches in the Editor without entering Play Mode: renders a note offline into an
    /// AudioClip and plays it on a hidden AudioSource.
    /// </summary>
    public static class DX7Audition
    {
        private const string HostName = "DX7 Audition";
        private static GameObject _host;
        private static AudioSource _source;
        private static AudioClip _clip;

        /// <summary>
        /// Renders <paramref name="patch"/> playing <paramref name="notes"/> together for
        /// <paramref name="holdSeconds"/>, then its release (up to 4 s), and plays the result.
        /// </summary>
        /// <param name="patch">The voice to play.</param>
        /// <param name="notes">MIDI notes (a single note or a chord).</param>
        /// <param name="velocity">Velocity 1–127.</param>
        /// <param name="holdSeconds">Key-down time.</param>
        /// <param name="vintage">Render with the vintage output stage.</param>
        /// <param name="operatorMask">DX7 operator on/off mask (bit 5 = OP1 … bit 0 = OP6).</param>
        /// <param name="modWheel">Mod wheel position 0–127.</param>
        public static void Play(DX7Patch patch, int[] notes, int velocity, float holdSeconds, bool vintage = false, int operatorMask = 63, int modWheel = 0)
        {
            if (patch == null || notes == null || notes.Length == 0) return;
            var rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            var data = Render(patch, notes, velocity, holdSeconds, rate, vintage, operatorMask, modWheel);
            var frames = data.Length / 2;
            if (frames == 0) return;

            EnsureSource();
            _source.Stop();
            if (_clip != null) UnityEngine.Object.DestroyImmediate(_clip);
            _clip = AudioClip.Create("DX7 Audition", frames, 2, rate, false);
            _clip.hideFlags = HideFlags.HideAndDontSave;
            _clip.SetData(data, 0);
            // A hidden 2D AudioSource needs an enabled AudioListener; scenes without one fall back to
            // the Editor's own clip preview player.
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null && TryPreview(_clip)) return;
            _source.clip = _clip;
            _source.Play();
        }

        private static Type AudioUtil => typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AudioUtil");

        private static bool TryPreview(AudioClip clip)
        {
            try
            {
                var util = AudioUtil;
                if (util == null) return false;
                util.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, null);
                var play = util.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
                if (play == null) return false;
                play.Invoke(null, new object[] { clip, 0, false });
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Stops any audition that is playing.</summary>
        public static void Stop()
        {
            if (_source != null) _source.Stop();
            try
            {
                AudioUtil?.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, null);
            }
            catch (Exception)
            {
                // Preview API unavailable; nothing else to stop.
            }
        }

        /// <summary>
        /// Renders a note (or chord) offline and returns interleaved stereo samples. Trailing silence
        /// after the release is trimmed.
        /// </summary>
        public static float[] Render(DX7Patch patch, int[] notes, int velocity, float holdSeconds, int sampleRate,
            bool vintage = false, int operatorMask = 63, int modWheel = 0)
        {
            var synth = new DX7Synthesizer(16, 16) { VintageMode = vintage };
            synth.Initialize(sampleRate);
            synth.QueuePatch(0, patch);
            synth.QueueParameter(0, DX7Parameters.OperatorEnable, operatorMask);
            synth.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.Volume, 127));
            if (modWheel > 0) synth.ProcessMidiMessage(MidiMessage.ControlChange(0, MidiController.ModulationWheel, modWheel));
            foreach (var n in notes) synth.ProcessMidiMessage(MidiMessage.NoteOn(0, Mathf.Clamp(n, 0, 127), Mathf.Clamp(velocity, 1, 127)));

            var holdFrames = (int)(Mathf.Clamp(holdSeconds, 0.05f, 20f) * sampleRate);
            var maxFrames = holdFrames + 4 * sampleRate;
            var l = new float[maxFrames];
            var r = new float[maxFrames];
            const int block = 512;
            var pos = 0;
            var released = false;
            var silentBlocks = 0;
            while (pos < maxFrames)
            {
                if (!released && pos >= holdFrames)
                {
                    foreach (var n in notes) synth.ProcessMidiMessage(MidiMessage.NoteOff(0, Mathf.Clamp(n, 0, 127)));
                    released = true;
                }
                var count = Math.Min(block, maxFrames - pos);
                if (!released) count = Math.Min(count, holdFrames - pos);
                synth.Render(l.AsSpan(pos, count), r.AsSpan(pos, count));
                pos += count;
                if (released && synth.ActiveVoiceCount == 0 && !vintage) { if (++silentBlocks > 2) break; }
            }

            // Interleave, with a short fade at the very end to avoid a click if the release was cut off.
            var frames = pos;
            var fade = Math.Min(frames, sampleRate / 50);
            var data = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                var g = i >= frames - fade ? (frames - i) / (float)fade : 1f;
                data[2 * i] = l[i] * g;
                data[2 * i + 1] = r[i] * g;
            }
            return data;
        }

        private static void EnsureSource()
        {
            if (_source != null) return;
            // Reuse the hidden host left over from before a domain reload instead of leaking a new one.
            foreach (var s in Resources.FindObjectsOfTypeAll<AudioSource>())
            {
                if (s == null || s.gameObject.name != HostName || (s.gameObject.hideFlags & HideFlags.HideAndDontSave) == 0) continue;
                _source = s;
                _host = s.gameObject;
                return;
            }
            _host = new GameObject(HostName) { hideFlags = HideFlags.HideAndDontSave };
            _source = _host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.bypassEffects = true;
            _source.bypassListenerEffects = true;
            _source.bypassReverbZones = true;
        }
    }
}
