// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;
using UnityEngine.Audio;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Plays <see cref="MusicStinger"/>s in time with the music: each stinger is scheduled with
    /// <c>AudioSource.PlayScheduled</c> at the music's next beat or bar (from any <see cref="IMusicClockSource"/>:
    /// a MIDI or stem player, or the <see cref="MusicDirector"/>), and can duck the music bus while it plays.
    /// Works with MIDI and stem music alike.
    /// </summary>
    [AddComponentMenu("Cadence/Music/Stinger Player")]
    [DisallowMultipleComponent]
    public sealed class StingerPlayer : MonoBehaviour
    {
        private sealed class Pending
        {
            public MusicStinger Stinger;
            public AudioSource Source;
            public double Time;
            public double End;
            public bool Ducked;
        }

        [Tooltip("The music to align to (a music player, MusicDirector or MidiPlayer). Empty = the MusicDirector.")]
        [SerializeField] private UnityEngine.Object clockSource;

        [Tooltip("Bus ducked while stingers play (usually Music).")]
        [SerializeField] private SoundBus duckBus;

        [Tooltip("Bus the stingers play on (volume, mute; e.g. Music or SFX).")]
        [SerializeField] private SoundBus outputBus;

        [Tooltip("Optional mixer group for the stinger sources.")]
        [SerializeField] private AudioMixerGroup outputGroup;

        [Tooltip("Maximum stingers sounding at once.")]
        [SerializeField, Range(1, 8)] private int voices = 3;

        [Tooltip("Stingers rendered from MIDI on Awake (avoids a hitch on first use).")]
        [SerializeField] private List<MusicStinger> prewarm = new List<MusicStinger>();

        private readonly List<AudioSource> _sources = new List<AudioSource>();
        private readonly List<Pending> _pending = new List<Pending>();
        private IMusicClockSource _clock;

        /// <summary>Raised when a stinger is scheduled: (stinger, DSP start time).</summary>
        public event Action<MusicStinger, double> StingerScheduled;

        /// <summary>The clock used for alignment (null = the MusicDirector's).</summary>
        public IMusicClockSource Clock
        {
            get => _clock ?? (clockSource != null ? (_clock = MusicUnityUtility.AsClockSource(clockSource)) : MusicDirector.Instance);
            set => _clock = value;
        }

        /// <summary>The ducked bus.</summary>
        public SoundBus DuckBus { get => duckBus; set => duckBus = value; }

        /// <summary>The output bus.</summary>
        public SoundBus OutputBus { get => outputBus; set => outputBus = value; }

        /// <summary>
        /// Schedules a stinger at its quantization point (the music's next beat/bar; immediately if no music plays).
        /// Returns the DSP time it starts, or −1 if it has no audio.
        /// </summary>
        public double Play(MusicStinger stinger) => stinger == null ? -1 : Play(stinger, stinger.Quantize);

        /// <summary>Schedules a stinger with an explicit quantization.</summary>
        public double Play(MusicStinger stinger, MusicTiming quantize)
        {
            if (stinger == null) return -1;
            var clip = stinger.GetClip();
            if (clip == null) return -1;
            var now = AudioSettings.dspTime;
            var earliest = now + 0.03;
            var t = Clock?.GetDspTimeOf(quantize) ?? -1;
            if (t < earliest)
            {
                // Too close (or no music): take the boundary after, or play now.
                t = quantize == MusicTiming.Immediate || t < 0 ? earliest : Clock.GetDspTimeOf(MusicTiming.NextBeat);
                if (t < earliest) t = earliest;
            }
            var src = GetSource(now);
            src.clip = clip;
            src.volume = stinger.Volume * SoundBus.GetEffectiveVolume(outputBus);
            src.PlayScheduled(t);
            _pending.Add(new Pending { Stinger = stinger, Source = src, Time = t, End = t + clip.length });
            StingerScheduled?.Invoke(stinger, t);
            return t;
        }

        /// <summary>Stops every stinger.</summary>
        public void StopAll()
        {
            foreach (var s in _sources) s.Stop();
            _pending.Clear();
            if (duckBus != null) duckBus.ReleaseDuck();
        }

        private AudioSource GetSource(double now)
        {
            foreach (var s in _sources)
            {
                var busy = false;
                foreach (var p in _pending) if (p.Source == s && p.End > now) { busy = true; break; }
                if (!busy) return s;
            }
            if (_sources.Count < voices)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.outputAudioMixerGroup = outputGroup != null ? outputGroup : outputBus != null ? outputBus.ResolveMixerGroup() : null;
                _sources.Add(src);
                return src;
            }
            // Steal the oldest.
            var oldest = _pending[0];
            _pending.RemoveAt(0);
            oldest.Source.Stop();
            return oldest.Source;
        }

        private void Awake()
        {
            foreach (var s in prewarm) if (s != null) s.Prewarm();
        }

        private void Update()
        {
            var now = AudioSettings.dspTime;
            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (!p.Ducked && now >= p.Time - p.Stinger.DuckAttack)
                {
                    p.Ducked = true;
                    if (duckBus != null && p.Stinger.DuckDb < -0.01f)
                        duckBus.Duck(p.Stinger.DuckDb, p.Stinger.DuckAttack, Mathf.Max(0.05f, (float)(p.End - now) - p.Stinger.DuckRelease * 0.5f), p.Stinger.DuckRelease);
                }
                if (now > p.End + 0.1) _pending.RemoveAt(i);
                else if (p.Source != null) p.Source.volume = p.Stinger.Volume * SoundBus.GetEffectiveVolume(outputBus);
            }
        }
    }
}
