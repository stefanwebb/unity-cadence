// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Estimates the musical position of a <see cref="MidiPlayer"/> between audio blocks: the engine publishes
    /// its position once per block; this interpolates with the DSP clock so beat-synchronised gameplay moves
    /// smoothly, and never runs backwards by less than a sixteenth (jitter) so beat detection is stable.
    /// </summary>
    internal sealed class MidiClockTracker
    {
        private readonly MidiPlayer _player;
        private long _lastFrames = -1;
        private double _lastDsp;
        private long _lastTick;
        private double _estimate;
        private MidiSequence _seq;

        public MidiClockTracker(MidiPlayer player) => _player = player;

        /// <summary>Optional: the next decision point after a tick in the playing sequence (−1 if none).</summary>
        public Func<MidiSequence, long, long> NextDecision;

        /// <summary>The estimated position in fractional ticks (valid after <see cref="Update"/>).</summary>
        public double Tick => _estimate;

        public bool IsPlaying => _player != null && _player.IsPlaying;

        public MidiSequence Sequence => _seq;

        public void Update()
        {
            if (_player == null) return;
            var engine = _player.Engine;
            if (engine == null) return;
            var seq = engine.CurrentSequence;
            var frames = engine.RenderedFrames;
            var dsp = AudioSettings.dspTime;
            var tick = engine.PositionTicks;
            if (frames != _lastFrames || seq != _seq)
            {
                _lastFrames = frames;
                _lastDsp = dsp;
                _lastTick = tick;
            }
            if (seq == null)
            {
                _seq = null;
                _estimate = 0;
                return;
            }
            var est = (double)_lastTick;
            if (engine.State == SequencerState.Playing)
            {
                var elapsed = Math.Max(0, Math.Min(0.1, dsp - _lastDsp));
                var tps = seq.TempoMap.BpmAt(_lastTick) / 60.0 * seq.TicksPerQuarterNote * engine.TempoScale;
                est += elapsed * tps;
            }
            // Hold small backward steps (the estimate overshot the next published block) on every call. This used
            // to be skipped for a second call in the same frame (TryGetPosition and GetDspTimeOf both update), so
            // a new audio block arriving mid-frame could move the position backwards across a beat boundary and
            // make MusicClock raise that beat again.
            if (seq == _seq && est < _estimate && _estimate - est < seq.TicksPerQuarterNote / 4.0) est = _estimate;
            _seq = seq;
            _estimate = est;
        }

        public bool TryGetPosition(out MusicPosition position)
        {
            Update();
            var engine = _player != null ? _player.Engine : null;
            if (engine == null || _seq == null)
            {
                position = default;
                return false;
            }
            position = MusicPositionMath.FromTicks(_seq.TempoMap, _estimate, engine.TempoScale, engine.State == SequencerState.Playing);
            return position.IsPlaying;
        }

        public double GetDspTimeOf(MusicTiming timing)
        {
            Update();
            var engine = _player != null ? _player.Engine : null;
            if (engine == null || _seq == null || engine.State != SequencerState.Playing) return -1;
            var now = AudioSettings.dspTime;
            if (timing == MusicTiming.Immediate) return now;
            var map = _seq.TempoMap;
            var pos = (long)Math.Floor(_estimate);
            long target;
            switch (timing)
            {
                case MusicTiming.NextBeat: target = map.NextBeatTick(pos); break;
                case MusicTiming.EndOfCue:
                    target = engine.Sequencer != null && _seq.LoopEndTick > pos ? _seq.LoopEndTick : _seq.LengthTicks;
                    break;
                case MusicTiming.NextDecisionPoint:
                    target = NextDecision != null ? NextDecision(_seq, pos) : -1;
                    if (target < 0) target = map.NextBarTick(pos);
                    break;
                default: target = map.NextBarTick(pos); break;
            }
            var seconds = (map.TicksToSeconds(target) - map.TicksToSeconds(_estimate)) / Math.Max(0.01, engine.TempoScale);
            return now + Math.Max(0, seconds);
        }
    }

    /// <summary>Exposes a plain <see cref="MidiPlayer"/> as an <see cref="IMusicClockSource"/> (markers come from the player).</summary>
    public sealed class MidiPlayerClockSource : IMusicClockSource
    {
        private readonly MidiClockTracker _tracker;
        private readonly MidiPlayer _player;
        private Action<string> _marker;

        /// <summary>Wraps a player.</summary>
        public MidiPlayerClockSource(MidiPlayer player)
        {
            _player = player;
            _tracker = new MidiClockTracker(player);
        }

        /// <summary>The wrapped player.</summary>
        public MidiPlayer Player => _player;

        /// <inheritdoc/>
        public bool TryGetMusicPosition(out MusicPosition position) => _tracker.TryGetPosition(out position);

        /// <inheritdoc/>
        public double GetDspTimeOf(MusicTiming timing) => _tracker.GetDspTimeOf(timing);

        /// <inheritdoc/>
        public event Action<string> MusicMarker
        {
            add
            {
                if (_marker == null && _player != null) _player.MarkerReached += OnMarker;
                _marker += value;
            }
            remove
            {
                _marker -= value;
                if (_marker == null && _player != null) _player.MarkerReached -= OnMarker;
            }
        }

        private void OnMarker(string name) => _marker?.Invoke(name);
    }
}
