// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Music;
using UnityEngine;
using UnityEngine.Events;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// The musical clock of whatever plays (MIDI or stems): current bar, beat, beat fraction and tempo, beat/bar/
    /// marker events (C# and UnityEvents) and helpers to sync gameplay to the music — lights pulsing on the beat
    /// (<see cref="BeatPulse"/>), enemies attacking on the next bar (<see cref="TimeToNextBar"/>), sounds scheduled
    /// on the DSP clock (<see cref="QuantizeToNextBeat"/>).
    /// <para>Events are raised in Update when the position crosses a beat (frame-accurate); for sample-accurate
    /// audio use the DSP times.</para>
    /// <example>
    /// <code>
    /// var clock = GetComponent&lt;MusicClock&gt;();
    /// clock.BeatReached += p =&gt; light.intensity = p.Beat == 0 ? 2f : 1f;
    /// float pulse = clock.BeatPulse;                      // 1 on the beat → 0
    /// Invoke(nameof(Attack), clock.TimeToNextBar());      // attack on the downbeat
    /// audioSource.PlayScheduled(clock.QuantizeToNextBeat());
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Music/Music Clock")]
    [DefaultExecutionOrder(100)]
    public sealed class MusicClock : MonoBehaviour
    {
        [Tooltip("The music to follow: a music player, the MusicDirector or a MidiPlayer. Empty = MusicDirector.Instance.")]
        [SerializeField] private UnityEngine.Object source;

        [Tooltip("A beat started (zero-based bar, zero-based beat).")]
        [SerializeField] private UnityEvent<int, int> onBeat = new UnityEvent<int, int>();

        [Tooltip("A bar started (zero-based bar).")]
        [SerializeField] private UnityEvent<int> onBar = new UnityEvent<int>();

        [Tooltip("A marker was reached (name).")]
        [SerializeField] private UnityEvent<string> onMarker = new UnityEvent<string>();

        private IMusicClockSource _source;
        private IMusicClockSource _subscribed;
        private MusicPosition _position;
        private bool _has;
        private int _lastBar = int.MinValue, _lastBeat = int.MinValue;

        /// <summary>A beat started (the position at that moment).</summary>
        public event Action<MusicPosition> BeatReached;

        /// <summary>A bar started.</summary>
        public event Action<MusicPosition> BarReached;

        /// <summary>A marker was reached.</summary>
        public event Action<string> MarkerReached;

        /// <summary>UnityEvent: beat.</summary>
        public UnityEvent<int, int> OnBeat => onBeat;

        /// <summary>UnityEvent: bar.</summary>
        public UnityEvent<int> OnBar => onBar;

        /// <summary>UnityEvent: marker.</summary>
        public UnityEvent<string> OnMarker => onMarker;

        /// <summary>The source followed (any <see cref="IMusicClockSource"/>; null = the MusicDirector).</summary>
        public IMusicClockSource Source
        {
            get => _source ?? (source != null ? (_source = MusicUnityUtility.AsClockSource(source)) : MusicDirector.Instance);
            set
            {
                _source = value;
                Resubscribe();
            }
        }

        /// <summary>The position as of this frame.</summary>
        public MusicPosition Position => _position;

        /// <summary>True if music plays.</summary>
        public bool IsPlaying => _has && _position.IsPlaying;

        /// <summary>Zero-based bar.</summary>
        public int Bar => _position.Bar;

        /// <summary>Zero-based beat within the bar.</summary>
        public int Beat => _position.Beat;

        /// <summary>Progress through the current beat (0–1).</summary>
        public float BeatFraction => (float)_position.BeatFraction;

        /// <summary>Tempo (beats per minute).</summary>
        public float Bpm => (float)_position.Bpm;

        /// <summary>1 on the beat decaying to 0 (for pulsing visuals).</summary>
        public float BeatPulse => _position.BeatPulse;

        /// <summary>Seconds until the next beat (∞ if nothing plays).</summary>
        public float TimeToNextBeat() => IsPlaying ? (float)_position.TimeToNextBeat : float.PositiveInfinity;

        /// <summary>Seconds until the next bar (∞ if nothing plays).</summary>
        public float TimeToNextBar() => IsPlaying ? (float)_position.TimeToNextBar : float.PositiveInfinity;

        /// <summary>DSP time of the next beat (now if nothing plays).</summary>
        public double QuantizeToNextBeat() => GetDspTimeOf(MusicTiming.NextBeat);

        /// <summary>DSP time of the next bar (now if nothing plays).</summary>
        public double QuantizeToNextBar() => GetDspTimeOf(MusicTiming.NextBar);

        /// <summary>DSP time of the next boundary of <paramref name="timing"/> (now if nothing plays).</summary>
        public double GetDspTimeOf(MusicTiming timing)
        {
            var t = Source?.GetDspTimeOf(timing) ?? -1;
            return t >= 0 ? t : AudioSettings.dspTime;
        }

        /// <summary>Seconds from now until the next boundary of <paramref name="timing"/>.</summary>
        public float SecondsUntil(MusicTiming timing) => (float)Math.Max(0, GetDspTimeOf(timing) - AudioSettings.dspTime);

        private void OnEnable() => Resubscribe();

        private void OnDisable()
        {
            if (_subscribed != null) _subscribed.MusicMarker -= OnSourceMarker;
            _subscribed = null;
        }

        private void Resubscribe()
        {
            var s = Source;
            if (s == _subscribed) return;
            if (_subscribed != null) _subscribed.MusicMarker -= OnSourceMarker;
            _subscribed = s;
            if (s != null && isActiveAndEnabled) s.MusicMarker += OnSourceMarker;
        }

        private void Update()
        {
            Resubscribe();
            var s = Source;
            _has = s != null && s.TryGetMusicPosition(out _position);
            if (!_has || !_position.IsPlaying)
            {
                _lastBar = _lastBeat = int.MinValue;
                return;
            }
            if (_position.Bar == _lastBar && _position.Beat == _lastBeat) return;
            _lastBar = _position.Bar;
            _lastBeat = _position.Beat;
            try
            {
                if (_position.Beat == 0)
                {
                    BarReached?.Invoke(_position);
                    onBar.Invoke(_position.Bar);
                }
                BeatReached?.Invoke(_position);
                onBeat.Invoke(_position.Bar, _position.Beat);
            }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }

        private void OnSourceMarker(string marker)
        {
            try
            {
                MarkerReached?.Invoke(marker);
                onMarker.Invoke(marker);
            }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }
    }
}
