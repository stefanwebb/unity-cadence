// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// Plays a <see cref="MidiSequence"/> into an <see cref="IMidiReceiver"/> with sample-accurate timing.
    /// <para>
    /// <b>Threading:</b> not thread-safe. Every member must be called from the thread that renders audio
    /// (or from <see cref="ISequencerListener"/> callbacks, which run there). From the main thread, use
    /// <see cref="MidiPlaybackEngine"/>, which queues commands to the audio thread. The only members meant
    /// for another thread are <see cref="Events"/> (the consumer side) and reading <see cref="Sequence"/>.
    /// </para>
    /// <para>
    /// <b>Driving it:</b> a host renders a block of N frames like this (this is what
    /// <see cref="MidiPlaybackEngine.Render"/> does):
    /// <code>
    /// for (int done = 0; done &lt; n; ) {
    ///     sequencer.ProcessDueEvents();                     // sends MIDI due at the current frame
    ///     int seg = sequencer.FramesUntilNextEvent(n - done); // frames until the next event (≥ 1)
    ///     synth.Render(left.Slice(done, seg), right.Slice(done, seg));
    ///     sequencer.Advance(seg);
    ///     done += seg;
    /// }
    /// </code>
    /// An event at tick T is sent exactly before rendering frame <c>ceil(time(T) × sampleRate)</c>,
    /// independent of the block size. Times are computed from anchors, not accumulated per block, so
    /// there is no drift.
    /// </para>
    /// <para>
    /// <b>Features:</b> play/pause/stop; seek by tick, second or bar with controller chase (programs, banks,
    /// controllers, RPN bend range/tuning, pitch bend and pending SysEx are re-sent so the synth matches
    /// the song state at the target) and note-offs for every sounding note; looping (whole song, explicit
    /// region, <c>loopStart</c>/<c>loopEnd</c> markers, CC 111); tempo scale; transpose; per-channel
    /// mute, solo, volume and volume ramps (applied by rescaling CC 7 so they compose with the song's own
    /// CC 7/CC 11); scheduled jumps and sample-accurate song changes; synchronous listener callbacks; and
    /// lock-free event reporting to the main thread.
    /// </para>
    /// </summary>
    public sealed class MidiSequencer
    {
        /// <summary>Maximum number of pending scheduled jumps / song changes.</summary>
        public const int MaxTransitions = 16;

        /// <summary>Frames between per-channel volume ramp updates while a ramp is running.</summary>
        public const int RampUpdateInterval = 64;

        private const int MaxItemsPerDispatch = 100000;
        private const int Unset = -1;
        private static readonly TempoMap DefaultMap = new TempoMap(480);

        private IMidiReceiver _output;
        private int _sampleRate;
        private MidiSequence _seq;
        private MidiEvent[] _events = Array.Empty<MidiEvent>();
        private string[] _texts = Array.Empty<string>();
        private TempoMap _map;
        private int _ppq = 480;
        private long _length;

        private SequencerState _state = SequencerState.Stopped;
        private int _index;
        private long _clock;          // frames advanced while playing
        private long _renderFrames;   // frames advanced in total (drives ramps)
        private double _anchorTick, _anchorFrame, _spt = 1;
        private int _tempoMicros = TempoMap.DefaultMicrosecondsPerQuarter;
        private double _tempoScale = 1.0;
        private long _nextBeatTick = long.MaxValue;
        private bool _inDispatch;
        private long _dispatchTick;
        private int _sysexSentIndex;

        // Looping
        private bool _loopEnabled;
        private int _loopCount = -1;
        private int _loopsDone;
        private long _loopStartOverride = Unset, _loopEndOverride = Unset;
        private bool _useSongLoopPoints = true;
        private bool _loopEndArmed;

        // Transitions
        private struct Transition
        {
            public bool Active, Armed, AtSongEnd, ReleaseNotes;
            public long AtTick, ToTick;
            public MidiSequence Sequence;
            public int Id;
        }
        private readonly Transition[] _transitions = new Transition[MaxTransitions];
        private int _nextTransitionId = 1;

        // Notes: per (channel, source key) count and the pitch actually sent.
        private readonly byte[] _noteCount = new byte[16 * 128];
        private readonly byte[] _notePitch = new byte[16 * 128];
        private readonly int[] _channelNotes = new int[16];
        private int _transpose;

        // Channel gain (mute/solo/volume/ramps), applied through CC 7.
        private readonly float[] _gain = new float[16];
        private readonly float[] _rampFrom = new float[16], _rampTo = new float[16];
        private readonly long[] _rampStart = new long[16], _rampLength = new long[16];
        private int _rampMask;
        private long _nextRampFrame;
        private int _muteMask, _soloMask;
        private readonly byte[] _songVolume = new byte[16];
        private readonly short[] _sentVolume = new short[16];

        // State tables for chase.
        private readonly ChannelStateTable _out = new ChannelStateTable();
        private readonly ChannelStateTable _target = new ChannelStateTable();
        private readonly ChannelStateTable _defaults = new ChannelStateTable();

        /// <summary>Creates a sequencer sending to <paramref name="output"/> at <paramref name="sampleRate"/> Hz.</summary>
        public MidiSequencer(IMidiReceiver output, int sampleRate)
        {
            _output = output;
            _sampleRate = Math.Max(1, sampleRate);
            Events = new SpscQueue<SequencerEvent>(1024);
            for (var i = 0; i < 16; i++) { _gain[i] = 1f; _rampTo[i] = 1f; }
            _defaults.SetDefaults();
            ResetOutputState();
            _map = DefaultMap;
            UpdateSamplesPerTick();
        }

        // =========================================================================================
        // Properties
        // =========================================================================================

        /// <summary>Where MIDI goes (a synth, a <see cref="MidiRouter"/>, a recorder...).</summary>
        public IMidiReceiver Output
        {
            get => _output;
            set => _output = value;
        }

        /// <summary>Output sample rate. Changing it keeps the musical position.</summary>
        public int SampleRate
        {
            get => _sampleRate;
            set
            {
                if (value <= 0 || value == _sampleRate) return;
                Reanchor();
                var ratio = (double)value / _sampleRate;
                _sampleRate = value;
                for (var c = 0; c < 16; c++) _rampLength[c] = (long)(_rampLength[c] * ratio);
                UpdateSamplesPerTick();
            }
        }

        /// <summary>The sequence being played, or null. Safe to read from any thread.</summary>
        public MidiSequence Sequence => _seq;

        /// <summary>Transport state.</summary>
        public SequencerState State => _state;

        /// <summary>True while playing.</summary>
        public bool IsPlaying => _state == SequencerState.Playing;

        /// <summary>
        /// Synchronous audio-thread callbacks (see <see cref="ISequencerListener"/>). May be null. Unlike the
        /// rest of the API this property may be assigned from any thread (a reference write is atomic);
        /// the callbacks themselves always run on the audio thread.
        /// </summary>
        public ISequencerListener Listener { get; set; }

        /// <summary>
        /// Events for the main thread (markers, lyrics, beats, loops, end...). The audio thread produces;
        /// exactly one other thread may consume with <see cref="SpscQueue{T}.TryDequeue"/>. When nobody
        /// consumes, the queue fills and new events are dropped (playback is unaffected).
        /// </summary>
        public SpscQueue<SequencerEvent> Events { get; }

        /// <summary>Queue <see cref="SequencerEventType.Beat"/>/<see cref="SequencerEventType.Bar"/> events (default true). Listener beat callbacks are always made.</summary>
        public bool EmitBeatEvents { get; set; } = true;

        /// <summary>Frames of playback rendered (advances only while playing). The time base of <see cref="SequencerEvent.Frame"/>.</summary>
        public long ClockFrames => _clock;

        /// <summary>Current position in (fractional) ticks.</summary>
        public double PositionTicksExact => _anchorTick + (_clock - _anchorFrame) / _spt;

        /// <summary>Current position in whole ticks.</summary>
        public long PositionTicks
        {
            get
            {
                var t = (long)Math.Floor(PositionTicksExact + 1e-9);
                return t < 0 ? 0 : t;
            }
        }

        /// <summary>Current position in song seconds (at the song's own tempo, ignoring <see cref="TempoScale"/>).</summary>
        public double PositionSeconds => _map.TicksToSeconds(PositionTicksExact);

        /// <summary>Current bar/beat/tick (zero-based).</summary>
        public MusicalPosition MusicalPosition => _map.TicksToMusicalPosition(PositionTicks);

        /// <summary>Song length in ticks (0 if nothing is loaded).</summary>
        public long LengthTicks => _length;

        /// <summary>The tempo map of the loaded sequence (a 120 BPM 4/4 map if none).</summary>
        public TempoMap TempoMap => _map;

        /// <summary>Current tempo in BPM including <see cref="TempoScale"/>.</summary>
        public double CurrentBpm => 60000000.0 / _tempoMicros * _tempoScale;

        /// <summary>Playback speed multiplier (1 = as written, 2 = twice as fast). Clamped to 0.01–100.</summary>
        public double TempoScale
        {
            get => _tempoScale;
            set
            {
                var v = Math.Max(0.01, Math.Min(100.0, value));
                if (Math.Abs(v - _tempoScale) < 1e-12) return;
                Reanchor();
                _tempoScale = v;
                UpdateSamplesPerTick();
            }
        }

        /// <summary>
        /// Transposition in semitones applied to every note on non-percussion channels
        /// (see <see cref="PercussionChannelMask"/>). Sounding notes keep their pitch until released.
        /// </summary>
        public int Transpose
        {
            get => _transpose;
            set => _transpose = Math.Max(-127, Math.Min(127, value));
        }

        /// <summary>Bit mask of channels that are never transposed (default: bit 9, the GM drum channel).</summary>
        public int PercussionChannelMask { get; set; } = 1 << 9;

        /// <summary>Number of notes currently sounding (sent and not yet released).</summary>
        public int ActiveNoteCount
        {
            get
            {
                var n = 0;
                for (var c = 0; c < 16; c++) n += _channelNotes[c];
                return n;
            }
        }

        // ---- Looping ---------------------------------------------------------------------------

        /// <summary>
        /// Whether playback loops. The loop region is the explicit region (<see cref="SetLoopRegion"/>), else
        /// the song's loop points (<c>loopStart</c>/<c>loopEnd</c> markers or CC 111, if
        /// <see cref="UseSongLoopPoints"/>), else the whole song.
        /// </summary>
        public bool LoopEnabled
        {
            get => _loopEnabled;
            set
            {
                _loopEnabled = value;
                RearmLoopEnd(PositionTicks);
            }
        }

        /// <summary>How many times to jump back before playing on to the end (−1 = forever, default).</summary>
        public int LoopCount
        {
            get => _loopCount;
            set
            {
                _loopCount = value;
                RearmLoopEnd(PositionTicks);
            }
        }

        /// <summary>Loops completed since the song started.</summary>
        public int LoopsCompleted => _loopsDone;

        /// <summary>Honour the song's own loop markers / CC 111 when looping (default true).</summary>
        public bool UseSongLoopPoints
        {
            get => _useSongLoopPoints;
            set
            {
                _useSongLoopPoints = value;
                RearmLoopEnd(PositionTicks);
            }
        }

        /// <summary>The loop start that will be used (tick).</summary>
        public long EffectiveLoopStart
        {
            get
            {
                if (_loopStartOverride >= 0) return _loopStartOverride;
                if (_useSongLoopPoints && _seq != null && _seq.LoopStartTick >= 0) return _seq.LoopStartTick;
                return 0;
            }
        }

        /// <summary>The loop end that will be used (tick).</summary>
        public long EffectiveLoopEnd
        {
            get
            {
                long e;
                if (_loopEndOverride >= 0) e = _loopEndOverride;
                else if (_useSongLoopPoints && _seq != null && _seq.LoopEndTick >= 0) e = _seq.LoopEndTick;
                else e = _length;
                return Math.Min(e, _length);
            }
        }

        /// <summary>Sets an explicit loop region in ticks (−1 for either end = use the song's / the song bounds).</summary>
        public void SetLoopRegion(long startTick, long endTick)
        {
            _loopStartOverride = startTick;
            _loopEndOverride = endTick;
            RearmLoopEnd(PositionTicks);
        }

        /// <summary>Removes the explicit loop region.</summary>
        public void ClearLoopRegion() => SetLoopRegion(Unset, Unset);

        // =========================================================================================
        // Transport
        // =========================================================================================

        /// <summary>
        /// Loads a sequence (or null to unload), stopping playback and releasing notes. The synth keeps its
        /// state; the next <see cref="Play"/> from the start resets controllers the new song does not set.
        /// For a seamless change while playing use <see cref="QueueSequence"/>.
        /// </summary>
        public void Load(MidiSequence sequence)
        {
            ReleaseNotesAndPedals(false);
            SetSequence(sequence);
            ClearScheduledJumps();
            _state = SequencerState.Stopped;
            SetPosition(0, _clock);
            _loopsDone = 0;
        }

        /// <summary>
        /// Starts or resumes playback. From <see cref="SequencerState.Stopped"/> at tick 0 or from
        /// <see cref="SequencerState.Finished"/>, the song starts at the beginning and controllers changed
        /// by earlier playback are reset to defaults first.
        /// </summary>
        public void Play()
        {
            if (_seq == null || _state == SequencerState.Playing) return;
            if (_state == SequencerState.Finished || (_state == SequencerState.Stopped && PositionTicks == 0))
            {
                _loopsDone = 0;
                _sysexSentIndex = 0;
                SetPosition(0, _clock);
                Chase(0, true);
                _state = SequencerState.Playing;
                Emit(SequencerEventType.Started, 0, 0);
                return;
            }
            var wasStopped = _state == SequencerState.Stopped;
            _state = SequencerState.Playing;
            if (wasStopped) Emit(SequencerEventType.Started, PositionTicks, PositionTicks);
        }

        /// <summary>Pauses at the current position. Notes are released; <see cref="Play"/> resumes.</summary>
        public void Pause()
        {
            if (_state != SequencerState.Playing) return;
            Reanchor();
            _state = SequencerState.Paused;
            ReleaseNotesAndPedals(false);
        }

        /// <summary>Resumes after <see cref="Pause"/> (same as <see cref="Play"/>).</summary>
        public void Resume() => Play();

        /// <summary>
        /// Stops, releases every note (and the sustain pedal) and rewinds to the start. With
        /// <paramref name="immediate"/>, also sends All Sound Off so release tails are cut.
        /// </summary>
        public void Stop(bool immediate = false)
        {
            var was = _state;
            ReleaseNotesAndPedals(immediate);
            _state = SequencerState.Stopped;
            SetPosition(0, _clock);
            _loopsDone = 0;
            if (was == SequencerState.Playing || was == SequencerState.Paused) Emit(SequencerEventType.Stopped, 0, 0);
        }

        /// <summary>
        /// Moves to a tick: releases sounding notes and chases controllers so the synth matches the song state there
        /// (controllers, programs, bend and RPNs the song only sets later return to their power-on defaults).
        /// </summary>
        public void Seek(long tick)
        {
            if (_seq == null) return;
            tick = Math.Max(0, Math.Min(tick, _length));
            ReleaseNotesAndPedals(false);
            var frame = _inDispatch ? ExactFrameOfTick(_dispatchTick) : _clock;
            SetPosition(tick, frame);
            Chase(tick, false);
            if (_state == SequencerState.Finished) _state = SequencerState.Paused;
        }

        /// <summary>Moves to a time in song seconds (at the song's own tempo).</summary>
        public void SeekSeconds(double seconds) => Seek((long)Math.Round(_map.SecondsToTicks(Math.Max(0, seconds))));

        /// <summary>Moves to a zero-based bar and beat.</summary>
        public void SeekBar(int bar, int beat = 0) => Seek(_map.MusicalPositionToTicks(Math.Max(0, bar), Math.Max(0, beat), 0));

        // =========================================================================================
        // Jumps and song changes (adaptive-music hooks)
        // =========================================================================================

        /// <summary>
        /// Jumps to <paramref name="toTick"/> now. Inside a listener callback the jump happens at the exact
        /// time of the event being processed (sample-accurate). Note-offs due at the jump point are sent,
        /// sounding notes are released (unless <paramref name="releaseNotes"/> is false) and controllers are
        /// chased to the target. Queues a <see cref="SequencerEventType.Jumped"/> event.
        /// </summary>
        public void JumpTo(long toTick, bool releaseNotes = true)
        {
            if (_seq == null) return;
            var from = _inDispatch ? _dispatchTick : PositionTicks;
            var frame = _inDispatch ? ExactFrameOfTick(_dispatchTick) : _clock;
            ExecuteJump(from, frame, toTick, releaseNotes, SequencerEventType.Jumped, 0);
        }

        /// <summary>Jumps to the first marker / cue point with the given name (case-insensitive). Returns false if there is none.</summary>
        public bool JumpToMarker(string name, bool releaseNotes = true)
        {
            var t = _seq?.FindMarker(name) ?? -1;
            if (t < 0) return false;
            JumpTo(t, releaseNotes);
            return true;
        }

        /// <summary>
        /// Schedules a one-shot jump: when playback reaches <paramref name="atTick"/> it continues from
        /// <paramref name="toTick"/>, sample-accurately. If <paramref name="atTick"/> is behind the current
        /// position, the jump waits until playback gets there again (after a loop or jump). Returns an id
        /// for <see cref="CancelJump"/>, or −1 if the transition table is full.
        /// </summary>
        public int ScheduleJump(long atTick, long toTick, bool releaseNotes = true) =>
            AddTransition(atTick, toTick, null, false, releaseNotes, 0);

        /// <summary>
        /// Schedules a jump at the next beat, bar or marker (or at song end, at <paramref name="atTick"/>, or
        /// immediately). For <see cref="TransitionTiming.NextMarker"/>, <paramref name="markerName"/> optionally
        /// restricts the marker; <paramref name="atTick"/> is used only with <see cref="TransitionTiming.AtTick"/>.
        /// Same parameter order as <see cref="MidiPlaybackEngine.ScheduleJump(TransitionTiming,long,string,long,bool)"/>.
        /// Returns the id, or −1 if no such position exists (including <see cref="TransitionTiming.AtTick"/>
        /// with a negative tick) or the table is full.
        /// </summary>
        public int ScheduleJump(TransitionTiming timing, long toTick, string markerName = null, long atTick = -1, bool releaseNotes = true) =>
            ScheduleTransition(timing, toTick, null, markerName, releaseNotes, atTick, 0);

        /// <summary>
        /// Old parameter order (releaseNotes before atTick) of
        /// <see cref="ScheduleJump(TransitionTiming,long,string,long,bool)"/>, kept for existing callers.
        /// </summary>
        [Obsolete("Use ScheduleJump(timing, toTick, markerName, atTick, releaseNotes), which matches MidiPlaybackEngine.ScheduleJump.")]
        public int ScheduleJump(TransitionTiming timing, long toTick, string markerName, bool releaseNotes, long atTick = -1) =>
            ScheduleTransition(timing, toTick, null, markerName, releaseNotes, atTick, 0);

        /// <summary>
        /// Switches to another sequence at a sample-accurate moment, keeping the synth (seamless song
        /// transitions). At the transition, note-offs due at that point are sent, sounding notes are
        /// released, all other pending transitions are cancelled, the new song is chased to
        /// <paramref name="startTick"/> (controllers the new song does not set return to defaults) and
        /// playback continues there. Loop settings stay; the loop counter restarts.
        /// Returns the transition id, or −1 if the position does not exist or the table is full.
        /// </summary>
        public int QueueSequence(MidiSequence sequence, TransitionTiming timing, long startTick = 0, string markerName = null, long atTick = -1) =>
            ScheduleTransition(timing, startTick, sequence, markerName, true, atTick, 0);

        /// <summary>Cancels a scheduled jump or song change. Returns false if it already happened or was never scheduled.</summary>
        public bool CancelJump(int id)
        {
            for (var i = 0; i < MaxTransitions; i++)
            {
                if (_transitions[i].Active && _transitions[i].Id == id)
                {
                    _transitions[i] = default;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Cancels every scheduled jump and song change.</summary>
        public void ClearScheduledJumps()
        {
            for (var i = 0; i < MaxTransitions; i++) _transitions[i] = default;
        }

        /// <summary>Number of scheduled jumps/song changes still pending.</summary>
        public int PendingTransitionCount
        {
            get
            {
                var n = 0;
                for (var i = 0; i < MaxTransitions; i++) if (_transitions[i].Active) n++;
                return n;
            }
        }

        /// <summary>The tick at which a pending transition will happen (−2 = at song end), or −1 if it is not pending.</summary>
        public long GetTransitionTick(int id)
        {
            for (var i = 0; i < MaxTransitions; i++)
                if (_transitions[i].Active && _transitions[i].Id == id) return _transitions[i].AtSongEnd ? -2 : _transitions[i].AtTick;
            return -1;
        }

        /// <summary>Engine use: schedules with a caller-chosen id (ids ≥ 0x40000000 are reserved for <see cref="MidiPlaybackEngine"/>).</summary>
        internal int ScheduleTransition(TransitionTiming timing, long toTick, MidiSequence sequence, string markerName, bool releaseNotes, long atTick, int id)
        {
            if (_seq == null && sequence == null) return -1;
            var refTick = _inDispatch ? _dispatchTick : PositionTicks;
            switch (timing)
            {
                case TransitionTiming.Immediate:
                {
                    var frame = _inDispatch ? ExactFrameOfTick(_dispatchTick) : _clock;
                    if (id == 0) id = _nextTransitionId++;
                    if (sequence != null) ExecuteSwap(refTick, frame, sequence, toTick, id);
                    else ExecuteJump(refTick, frame, toTick, releaseNotes, SequencerEventType.Jumped, id);
                    return id;
                }
                case TransitionTiming.NextBeat: atTick = _map.NextBeatTick(refTick); break;
                case TransitionTiming.NextBar: atTick = _map.NextBarTick(refTick); break;
                case TransitionTiming.NextMarker:
                    atTick = _seq?.NextMarkerTick(refTick, markerName) ?? -1;
                    if (atTick < 0) return -1;
                    break;
                case TransitionTiming.SongEnd: return AddTransition(0, toTick, sequence, true, releaseNotes, id);
                case TransitionTiming.AtTick:
                    if (atTick < 0) return -1;
                    break;
            }
            return AddTransition(atTick, toTick, sequence, false, releaseNotes, id);
        }

        private int AddTransition(long atTick, long toTick, MidiSequence sequence, bool atEnd, bool release, int id)
        {
            for (var i = 0; i < MaxTransitions; i++)
            {
                if (_transitions[i].Active) continue;
                if (id == 0) id = _nextTransitionId++;
                var reference = _inDispatch ? _dispatchTick : PositionTicks;
                _transitions[i] = new Transition
                {
                    Active = true,
                    Armed = atEnd || atTick >= reference,
                    AtSongEnd = atEnd,
                    AtTick = Math.Max(0, atTick),
                    ToTick = Math.Max(0, toTick),
                    Sequence = sequence,
                    ReleaseNotes = release,
                    Id = id,
                };
                return id;
            }
            return -1;
        }

        // =========================================================================================
        // Channels
        // =========================================================================================

        /// <summary>Sets a channel's volume multiplier (linear gain, 1 = as the song wrote it) immediately, cancelling any ramp.</summary>
        public void SetChannelVolume(int channel, float gain)
        {
            channel &= 15;
            gain = Math.Max(0f, Math.Min(1f, gain));
            _rampMask &= ~(1 << channel);
            _gain[channel] = gain;
            _rampTo[channel] = gain;
            ApplyChannelGain(channel);
        }

        /// <summary>
        /// Ramps a channel's volume multiplier linearly to <paramref name="target"/> (0–1) over
        /// <paramref name="seconds"/> of real time (updates every <see cref="RampUpdateInterval"/> frames,
        /// while playing or not). Use it for Zelda-64-style layering: fade instrument layers in and out
        /// while every layer keeps playing in sync.
        /// </summary>
        public void FadeChannel(int channel, float target, double seconds)
        {
            channel &= 15;
            target = Math.Max(0f, Math.Min(1f, target));
            var frames = (long)Math.Round(Math.Max(0, seconds) * _sampleRate);
            if (frames <= 0)
            {
                SetChannelVolume(channel, target);
                return;
            }
            _rampFrom[channel] = _gain[channel];
            _rampTo[channel] = target;
            _rampStart[channel] = _renderFrames;
            _rampLength[channel] = frames;
            if (_rampMask == 0) _nextRampFrame = _renderFrames;
            _rampMask |= 1 << channel;
        }

        /// <summary>Ramps a channel's volume over a number of beats (quarter notes) at the current tempo.</summary>
        public void FadeChannelBeats(int channel, float target, double beats) =>
            FadeChannel(channel, target, beats * _ppq * _spt / _sampleRate);

        /// <summary>Ramps several channels (bit mask, bit 0 = channel 1) at once.</summary>
        public void FadeChannels(int channelMask, float target, double seconds)
        {
            for (var c = 0; c < 16; c++) if ((channelMask & (1 << c)) != 0) FadeChannel(c, target, seconds);
        }

        /// <summary>The channel's current volume multiplier (mid-ramp values included).</summary>
        public float GetChannelVolume(int channel) => _gain[channel & 15];

        /// <summary>The value the channel's volume is ramping to (or its current value).</summary>
        public float GetChannelTargetVolume(int channel) => _rampTo[channel & 15];

        /// <summary>True while the channel's volume is ramping.</summary>
        public bool IsChannelFading(int channel) => (_rampMask & (1 << (channel & 15))) != 0;

        /// <summary>Mutes or unmutes a channel (notes keep playing silently, so unmuting is seamless).</summary>
        public void SetChannelMute(int channel, bool mute)
        {
            channel &= 15;
            if (mute) _muteMask |= 1 << channel; else _muteMask &= ~(1 << channel);
            ApplyChannelGain(channel);
        }

        /// <summary>True if the channel is muted.</summary>
        public bool IsChannelMuted(int channel) => (_muteMask & (1 << (channel & 15))) != 0;

        /// <summary>Solos a channel: while any channel is soloed, only soloed channels are heard.</summary>
        public void SetChannelSolo(int channel, bool solo)
        {
            channel &= 15;
            if (solo) _soloMask |= 1 << channel; else _soloMask &= ~(1 << channel);
            for (var c = 0; c < 16; c++) ApplyChannelGain(c);
        }

        /// <summary>True if the channel is soloed.</summary>
        public bool IsChannelSoloed(int channel) => (_soloMask & (1 << (channel & 15))) != 0;

        /// <summary>Bit mask of muted channels.</summary>
        public int MuteMask => _muteMask;

        /// <summary>Bit mask of soloed channels.</summary>
        public int SoloMask => _soloMask;

        /// <summary>True if the channel is currently audible (not muted, not excluded by solo, volume &gt; 0).</summary>
        public bool IsChannelAudible(int channel) => EffectiveGain(channel & 15) > 0f;

        /// <summary>True if the key is sounding on the channel (by source note number, before transposition).</summary>
        public bool IsNoteActive(int channel, int note) => _noteCount[((channel & 15) << 7) | (note & 127)] > 0;

        // =========================================================================================
        // Direct MIDI
        // =========================================================================================

        /// <summary>
        /// Sends a message through the sequencer's output stage (transpose, channel volume scaling, note
        /// tracking) as if it came from the song — for live input mixed with the song.
        /// </summary>
        public void SendMessage(MidiMessage message) => SendChannel(message, false, 0);

        /// <summary>Sends a SysEx message to the output.</summary>
        public void SendSysEx(ReadOnlySpan<byte> data) => SendSysExInternal(data);

        /// <summary>Releases every sounding note with Note Offs (release tails continue).</summary>
        public void AllNotesOff() => ReleaseAllNotes();

        /// <summary>Releases notes, lifts sustain pedals and sends All Sound Off on every channel.</summary>
        public void Panic() => ReleaseNotesAndPedals(true);

        /// <summary>
        /// Forget what was sent to the synth (call after resetting the synth yourself): controller state is
        /// assumed to be at power-on defaults again and channel volume scaling is re-applied.
        /// </summary>
        public void ResetOutputState()
        {
            _out.SetDefaults();
            for (var c = 0; c < 16; c++)
            {
                _songVolume[c] = 100;
                _sentVolume[c] = 100;
            }
            Array.Clear(_noteCount, 0, _noteCount.Length);
            Array.Clear(_channelNotes, 0, _channelNotes.Length);
            for (var c = 0; c < 16; c++) ApplyChannelGain(c);
        }

        // =========================================================================================
        // Rendering interface
        // =========================================================================================

        /// <summary>
        /// Number of frames that can be rendered before the next event is due (between 1 and
        /// <paramref name="maxFrames"/>). Call after <see cref="ProcessDueEvents"/>.
        /// </summary>
        public int FramesUntilNextEvent(int maxFrames)
        {
            long limit = maxFrames;
            if (_rampMask != 0) limit = Math.Min(limit, _nextRampFrame - _renderFrames);
            if (_state == SequencerState.Playing && _seq != null)
            {
                var t = NextDueTick(out _);
                if (t != long.MaxValue) limit = Math.Min(limit, FrameOfTick(t) - _clock);
            }
            if (limit < 1) limit = 1;
            return (int)Math.Min(limit, maxFrames);
        }

        /// <summary>Advances time by <paramref name="frames"/> (which must not exceed <see cref="FramesUntilNextEvent"/>).</summary>
        public void Advance(int frames)
        {
            if (frames <= 0) return;
            _renderFrames += frames;
            if (_state == SequencerState.Playing) _clock += frames;
        }

        /// <summary>Sends everything due at the current frame: ramp updates, transitions, beats, loop jumps and song events.</summary>
        public void ProcessDueEvents()
        {
            if (_rampMask != 0 && _renderFrames >= _nextRampFrame) UpdateRamps();
            if (_state != SequencerState.Playing || _seq == null) return;

            for (var guard = 0; guard < MaxItemsPerDispatch && _state == SequencerState.Playing; guard++)
            {
                var tick = NextDueTick(out var kind);
                if (tick == long.MaxValue || FrameOfTick(tick) > _clock) break;

                _inDispatch = true;
                _dispatchTick = tick;
                try
                {
                    switch (kind)
                    {
                        case DueKind.Transition: FireTransitionsAt(tick); break;
                        case DueKind.LoopEnd: DoLoop(tick); break;
                        case DueKind.Beat: DoBeat(tick); break;
                        case DueKind.Event: DispatchEvent(_index++); break;
                    }
                }
                finally { _inDispatch = false; }
            }
        }

        // =========================================================================================
        // Internals: timing
        // =========================================================================================

        private enum DueKind { None, Transition, LoopEnd, Beat, Event }

        private long NextDueTick(out DueKind kind)
        {
            var best = long.MaxValue;
            kind = DueKind.None;
            for (var i = 0; i < MaxTransitions; i++)
            {
                ref var tr = ref _transitions[i];
                if (tr.Active && tr.Armed && !tr.AtSongEnd && tr.AtTick < best) { best = tr.AtTick; kind = DueKind.Transition; }
            }
            if (_loopEndArmed && LoopActive)
            {
                var le = EffectiveLoopEnd;
                if (le < _length && le < best) { best = le; kind = DueKind.LoopEnd; }
            }
            if (_nextBeatTick < best && _nextBeatTick < _length) { best = _nextBeatTick; kind = DueKind.Beat; }
            if (_index < _events.Length && _events[_index].Tick < best) { best = _events[_index].Tick; kind = DueKind.Event; }
            return best;
        }

        private double ExactFrameOfTick(long tick) => _anchorFrame + (tick - _anchorTick) * _spt;

        private long FrameOfTick(long tick) => TempoMap.FrameOf(ExactFrameOfTick(tick));

        private void UpdateSamplesPerTick() =>
            _spt = _tempoMicros * (double)_sampleRate / (1000000.0 * _ppq) / _tempoScale;

        /// <summary>Re-bases the anchor at the current position so timing parameters can change.</summary>
        private void Reanchor()
        {
            if (_inDispatch)
            {
                _anchorFrame = ExactFrameOfTick(_dispatchTick);
                _anchorTick = _dispatchTick;
            }
            else
            {
                _anchorTick = PositionTicksExact;
                _anchorFrame = _clock;
            }
        }

        private void SetPosition(long tick, double exactFrame)
        {
            // Inside a listener callback the jump destination becomes the "current event" position, so
            // further scheduling from the same callback (e.g. from OnTransition) is relative to it.
            if (_inDispatch) _dispatchTick = tick;
            _index = _seq != null ? _seq.IndexOfTick(tick) : 0;
            _anchorTick = tick;
            _anchorFrame = exactFrame;
            _tempoMicros = _map.MicrosecondsPerQuarterAt(tick);
            UpdateSamplesPerTick();
            _nextBeatTick = _map.CeilingBeatTick(tick);
            RearmTransitions(tick);
            RearmLoopEnd(tick, true);
        }

        private void RearmTransitions(long tick)
        {
            for (var i = 0; i < MaxTransitions; i++)
                if (_transitions[i].Active && !_transitions[i].AtSongEnd) _transitions[i].Armed = _transitions[i].AtTick >= tick;
        }

        private void RearmLoopEnd(long tick, bool landing = false)
        {
            var le = EffectiveLoopEnd;
            // Landing on the loop end (after a jump) plays past it; a settings change at the loop end loops.
            _loopEndArmed = landing ? le > tick : le >= tick;
        }

        private bool LoopActive => _loopEnabled && (_loopCount < 0 || _loopsDone < _loopCount) && EffectiveLoopEnd > EffectiveLoopStart;

        private void SetSequence(MidiSequence seq)
        {
            _seq = seq;
            if (seq == null)
            {
                _events = Array.Empty<MidiEvent>();
                _texts = Array.Empty<string>();
                _ppq = DefaultMap.TicksPerQuarterNote;
                _map = DefaultMap;
                _length = 0;
            }
            else
            {
                _events = seq.EventArray;
                _texts = seq.Texts;
                _ppq = seq.TicksPerQuarterNote;
                _map = seq.TempoMap;
                _length = seq.LengthTicks;
            }
            _sysexSentIndex = 0;
            _loopsDone = 0;
        }

        // =========================================================================================
        // Internals: dispatch
        // =========================================================================================

        private void DispatchEvent(int i)
        {
            var e = _events[i];
            switch (e.Kind)
            {
                case MidiEventKind.Channel:
                    SendChannel(e.Message, true, e.Tick);
                    break;

                case MidiEventKind.SysEx:
                    if (e.Data != null && (Listener == null || Listener.OnSysEx(this, e.Tick, e.Data))) SendSysExInternal(e.Data);
                    if (i + 1 > _sysexSentIndex) _sysexSentIndex = i + 1;
                    break;

                case MidiEventKind.SysExEscape:
                    if (e.Data != null && e.Data.Length > 1 && e.Data[0] == 0xF0 && e.Data[e.Data.Length - 1] == 0xF7)
                        SendSysExInternal(e.Data);
                    break;

                case MidiEventKind.Meta:
                    DispatchMeta(i, e);
                    break;
            }
        }

        private void DispatchMeta(int i, MidiEvent e)
        {
            var text = _texts[i];
            switch (e.MetaType)
            {
                case MetaEventType.EndOfTrack:
                    if (i == _events.Length - 1) { DoSongEnd(e.Tick); return; }
                    break;
                case MetaEventType.Tempo:
                    _anchorFrame = ExactFrameOfTick(e.Tick);
                    _anchorTick = e.Tick;
                    _tempoMicros = Math.Max(1, e.TempoMicroseconds);
                    UpdateSamplesPerTick();
                    Emit(SequencerEventType.TempoChanged, e.Tick, e.Tick, null, 60000000.0 / _tempoMicros);
                    break;
                case MetaEventType.TimeSignature:
                    Emit(SequencerEventType.TimeSignatureChanged, e.Tick, e.Tick, null, e.TimeSignatureNumerator, e.TimeSignatureDenominator);
                    break;
                case MetaEventType.Marker: Emit(SequencerEventType.Marker, e.Tick, e.Tick, text); break;
                case MetaEventType.CuePoint: Emit(SequencerEventType.CuePoint, e.Tick, e.Tick, text); break;
                case MetaEventType.Lyric: Emit(SequencerEventType.Lyric, e.Tick, e.Tick, text); break;
                case MetaEventType.Text: Emit(SequencerEventType.Text, e.Tick, e.Tick, text); break;
            }
            Listener?.OnMetaEvent(this, in e, text);
        }

        private void DoBeat(long tick)
        {
            var pos = _map.TicksToMusicalPosition(tick);
            _nextBeatTick = _map.NextBeatTick(tick);
            if (EmitBeatEvents)
            {
                if (pos.Beat == 0) Emit(SequencerEventType.Bar, tick, tick);
                Emit(SequencerEventType.Beat, tick, tick);
            }
            Listener?.OnBeat(this, tick, pos.Bar, pos.Beat);
        }

        private void DoLoop(long tick)
        {
            _loopsDone++;
            ExecuteJump(tick, ExactFrameOfTick(tick), EffectiveLoopStart, true, SequencerEventType.Looped, _loopsDone);
        }

        private void DoSongEnd(long tick)
        {
            // 1. A queued "at song end" transition wins.
            for (var i = 0; i < MaxTransitions; i++)
            {
                if (!_transitions[i].Active || !_transitions[i].AtSongEnd) continue;
                var tr = _transitions[i];
                _transitions[i] = default;
                var frame = ExactFrameOfTick(tick);
                if (tr.Sequence != null) ExecuteSwap(tick, frame, tr.Sequence, tr.ToTick, tr.Id);
                else ExecuteJump(tick, frame, tr.ToTick, tr.ReleaseNotes, SequencerEventType.Jumped, tr.Id);
                return;
            }
            // 2. Looping.
            if (_loopEnabled && (_loopCount < 0 || _loopsDone < _loopCount) && _length > EffectiveLoopStart)
            {
                DoLoop(tick);
                return;
            }
            // 3. Let the listener continue playback.
            var before = _index;
            var seqBefore = _seq;
            Listener?.OnSongEnd(this);
            if (_index != before || _seq != seqBefore || _state != SequencerState.Playing) return;
            // 4. Finish.
            ReleaseAllNotes();
            Reanchor();
            _state = SequencerState.Finished;
            Emit(SequencerEventType.Finished, tick, tick);
        }

        private void FireTransitionsAt(long tick)
        {
            for (var i = 0; i < MaxTransitions; i++)
            {
                if (!_transitions[i].Active || !_transitions[i].Armed || _transitions[i].AtSongEnd || _transitions[i].AtTick != tick) continue;
                var tr = _transitions[i];
                _transitions[i] = default;
                var frame = ExactFrameOfTick(tick);
                if (tr.Sequence != null) ExecuteSwap(tick, frame, tr.Sequence, tr.ToTick, tr.Id);
                else ExecuteJump(tick, frame, tr.ToTick, tr.ReleaseNotes, SequencerEventType.Jumped, tr.Id);
                return; // the next transition at this tick (if any) is re-evaluated against the new position
            }
        }

        private void SendNoteOffsAt(long tick)
        {
            for (var i = _index; i < _events.Length && _events[i].Tick == tick; i++)
            {
                if (_events[i].Kind == MidiEventKind.Channel && _events[i].Message.IsNoteOff) SendChannel(_events[i].Message, true, tick);
            }
        }

        private void ExecuteJump(long fromTick, double exactFrame, long toTick, bool releaseNotes, SequencerEventType kind, int id)
        {
            toTick = Math.Max(0, Math.Min(toTick, _length));
            if (_inDispatch) SendNoteOffsAt(fromTick);
            if (releaseNotes) ReleaseNotesAndPedals(false);
            SetPosition(toTick, exactFrame);
            Chase(toTick, false);
            Emit(kind, toTick, fromTick, null, id, id);
            Listener?.OnTransition(this, kind, fromTick, toTick);
        }

        private void ExecuteSwap(long fromTick, double exactFrame, MidiSequence next, long toTick, int id)
        {
            if (_inDispatch) SendNoteOffsAt(fromTick);
            ReleaseNotesAndPedals(false);
            ClearScheduledJumps();
            SetSequence(next);
            toTick = Math.Max(0, Math.Min(toTick, _length));
            SetPosition(toTick, exactFrame);
            Chase(toTick, true);
            if (_state == SequencerState.Finished) _state = SequencerState.Playing;
            Emit(SequencerEventType.SequenceChanged, toTick, fromTick, null, id, id);
            Listener?.OnTransition(this, SequencerEventType.SequenceChanged, fromTick, toTick);
        }

        private void Emit(SequencerEventType type, long tick, long fromTick, string text = null, double value = 0, int data = 0)
        {
            var pos = _map.TicksToMusicalPosition(tick);
            Events.TryEnqueue(new SequencerEvent
            {
                Type = type,
                Tick = tick,
                FromTick = fromTick,
                Bar = pos.Bar,
                Beat = pos.Beat,
                Frame = _clock,
                Text = text,
                Value = value,
                Data = data,
                Sequence = _seq,
            });
        }

        // =========================================================================================
        // Internals: output stage
        // =========================================================================================

        private void SendChannel(MidiMessage m, bool fromSong, long tick)
        {
            if (fromSong && Listener != null && !Listener.OnChannelMessage(this, tick, ref m)) return;
            var output = _output;
            var ch = m.Channel;
            var key = (ch << 7) | m.Data1;
            switch (m.Command)
            {
                case MidiCommand.NoteOn when m.Data2 > 0:
                {
                    var pitch = (PercussionChannelMask & (1 << ch)) != 0 ? m.Data1 : m.Data1 + _transpose;
                    if (pitch < 0 || pitch > 127) return;
                    if (_noteCount[key] > 0 && _notePitch[key] != pitch)
                        output?.ProcessMidiMessage(MidiMessage.NoteOff(ch, _notePitch[key]));
                    if (_noteCount[key] == 0) _channelNotes[ch]++;
                    if (_noteCount[key] < 255) _noteCount[key]++;
                    _notePitch[key] = (byte)pitch;
                    output?.ProcessMidiMessage(MidiMessage.NoteOn(ch, pitch, m.Data2));
                    return;
                }
                case MidiCommand.NoteOn:
                case MidiCommand.NoteOff:
                {
                    if (_noteCount[key] == 0) return; // never started (e.g. began before a seek)
                    if (--_noteCount[key] == 0) _channelNotes[ch]--;
                    output?.ProcessMidiMessage(MidiMessage.NoteOff(ch, _notePitch[key], m.Command == MidiCommand.NoteOff ? m.Data2 : 0));
                    return;
                }
                case MidiCommand.PolyPressure:
                {
                    if (_noteCount[key] == 0) return;
                    output?.ProcessMidiMessage(MidiMessage.PolyPressure(ch, _notePitch[key], m.Data2));
                    return;
                }
                case MidiCommand.ControlChange:
                {
                    var cc = m.Data1;
                    _out.Apply(m);
                    if (cc == MidiController.Volume)
                    {
                        _songVolume[ch] = m.Data2;
                        var v = ScaledVolume(ch);
                        _sentVolume[ch] = (short)v;
                        output?.ProcessMidiMessage(MidiMessage.ControlChange(ch, MidiController.Volume, v));
                        return;
                    }
                    if (cc == MidiController.AllNotesOff || (cc >= MidiController.OmniOff && cc <= MidiController.PolyOn) || cc == MidiController.AllSoundOff)
                    {
                        ClearChannelNotes(ch);
                    }
                    output?.ProcessMidiMessage(m);
                    if (cc == MidiController.ResetAllControllers)
                    {
                        // The synth reset its volume to the default; re-apply our scaling.
                        _songVolume[ch] = 100;
                        _sentVolume[ch] = 100;
                        ApplyChannelGain(ch);
                    }
                    return;
                }
                default:
                    _out.Apply(m);
                    output?.ProcessMidiMessage(m);
                    return;
            }
        }

        private void SendSysExInternal(ReadOnlySpan<byte> data)
        {
            _output?.ProcessSysEx(data);
            if (IsResetSysEx(data))
            {
                _out.SetDefaults();
                for (var c = 0; c < 16; c++)
                {
                    _songVolume[c] = 100;
                    _sentVolume[c] = 100;
                    ApplyChannelGain(c);
                }
            }
        }

        /// <summary>GM System On, GM2 On, GS Reset or XG System On.</summary>
        internal static bool IsResetSysEx(ReadOnlySpan<byte> d)
        {
            if (d.Length < 6 || d[0] != 0xF0) return false;
            if (d[1] == 0x7E && d[3] == 0x09 && (d[4] == 0x01 || d[4] == 0x03)) return true;
            if (d[1] == 0x41 && d.Length >= 11 && d[3] == 0x42 && d[4] == 0x12 && d[5] == 0x40 && d[6] == 0x00 && d[7] == 0x7F) return true;
            if (d[1] == 0x43 && d.Length >= 9 && d[3] == 0x4C && d[4] == 0x00 && d[5] == 0x00 && d[6] == 0x7E) return true;
            return false;
        }

        private void ClearChannelNotes(int ch)
        {
            for (var n = 0; n < 128; n++) _noteCount[(ch << 7) | n] = 0;
            _channelNotes[ch] = 0;
        }

        private void ReleaseAllNotes()
        {
            var output = _output;
            for (var ch = 0; ch < 16; ch++)
            {
                if (_channelNotes[ch] == 0) continue;
                var b = ch << 7;
                for (var n = 0; n < 128; n++)
                {
                    if (_noteCount[b | n] == 0) continue;
                    _noteCount[b | n] = 0;
                    output?.ProcessMidiMessage(MidiMessage.NoteOff(ch, _notePitch[b | n]));
                }
                _channelNotes[ch] = 0;
            }
        }

        private void ReleaseNotesAndPedals(bool soundOff)
        {
            ReleaseAllNotes();
            var output = _output;
            for (var ch = 0; ch < 16; ch++)
            {
                if (_out.CC[(ch << 7) | MidiController.Sustain] >= 64)
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.Sustain, 0), false, 0);
                if (_out.CC[(ch << 7) | MidiController.Sostenuto] >= 64)
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.Sostenuto, 0), false, 0);
                if (soundOff) output?.ProcessMidiMessage(MidiMessage.ControlChange(ch, MidiController.AllSoundOff, 0));
            }
        }

        // ---- Channel gain ----------------------------------------------------------------------

        private float EffectiveGain(int ch)
        {
            if ((_muteMask & (1 << ch)) != 0) return 0f;
            if (_soloMask != 0 && (_soloMask & (1 << ch)) == 0) return 0f;
            return _gain[ch];
        }

        private int ScaledVolume(int ch)
        {
            var g = EffectiveGain(ch);
            if (g >= 0.99999f) return _songVolume[ch];
            // Synths apply CC 7 with a squared (40·log10) curve, so scale CC 7 by √gain.
            var v = (int)Math.Round(_songVolume[ch] * Math.Sqrt(g));
            if (v == 0 && g > 0f && _songVolume[ch] > 0) v = 1;
            return v < 0 ? 0 : v > 127 ? 127 : v;
        }

        private void ApplyChannelGain(int ch)
        {
            var v = ScaledVolume(ch);
            if (v == _sentVolume[ch]) return;
            _sentVolume[ch] = (short)v;
            _output?.ProcessMidiMessage(MidiMessage.ControlChange(ch, MidiController.Volume, v));
        }

        private void UpdateRamps()
        {
            for (var ch = 0; ch < 16; ch++)
            {
                if ((_rampMask & (1 << ch)) == 0) continue;
                var t = (double)(_renderFrames - _rampStart[ch]) / Math.Max(1, _rampLength[ch]);
                if (t >= 1.0)
                {
                    _gain[ch] = _rampTo[ch];
                    _rampMask &= ~(1 << ch);
                }
                else _gain[ch] = (float)(_rampFrom[ch] + (_rampTo[ch] - _rampFrom[ch]) * t);
                ApplyChannelGain(ch);
            }
            _nextRampFrame = _renderFrames + RampUpdateInterval;
        }

        // ---- Chase -----------------------------------------------------------------------------

        /// <summary>
        /// Brings the synth to the song state just before <paramref name="tick"/>: sends SysEx not yet sent,
        /// then for each channel bank/program, controllers, RPN 0–2, pitch bend and channel pressure that
        /// differ from what was last sent. State the song sets somewhere, but not before the tick, returns to
        /// its power-on default (so seeking backwards undoes later changes); with <paramref name="resetUnset"/>,
        /// all state the song does not set before the tick returns to defaults.
        /// </summary>
        private void Chase(long tick, bool resetUnset)
        {
            if (_seq == null) return;
            var ever = _seq.EverSet;
            var end = _seq.IndexOfTick(tick);
            _target.Clear();
            for (var i = 0; i < end; i++)
            {
                ref var e = ref _events[i];
                if (e.Kind == MidiEventKind.Channel) _target.Apply(e.Message);
                else if (e.Kind == MidiEventKind.SysEx && i >= _sysexSentIndex && e.Data != null)
                {
                    SendSysExInternal(e.Data);
                    if (IsResetSysEx(e.Data)) _target.Clear(); // state before a reset no longer applies
                }
            }
            if (end > _sysexSentIndex) _sysexSentIndex = end;

            for (var ch = 0; ch < 16; ch++)
            {
                var b = ch << 7;
                // Bank + program.
                var msb = Pick(_target.BankMsb[ch], _defaults.BankMsb[ch], resetUnset || ever.BankMsb[ch] >= 0);
                var lsb = Pick(_target.BankLsb[ch], _defaults.BankLsb[ch], resetUnset || ever.BankLsb[ch] >= 0);
                var prg = Pick(_target.Program[ch], _defaults.Program[ch], resetUnset || ever.Program[ch] >= 0);
                var bankChanged = false;
                if (msb >= 0 && msb != _out.BankMsb[ch]) { SendChannel(MidiMessage.ControlChange(ch, 0, msb), false, 0); bankChanged = true; }
                if (lsb >= 0 && lsb != _out.BankLsb[ch]) { SendChannel(MidiMessage.ControlChange(ch, 32, lsb), false, 0); bankChanged = true; }
                if (prg < 0 && bankChanged) prg = _out.Program[ch];
                if (prg >= 0 && (prg != _out.Program[ch] || bankChanged)) SendChannel(MidiMessage.ProgramChange(ch, prg), false, 0);

                // Controllers.
                for (var cc = 1; cc < 120; cc++)
                {
                    if (!ChannelStateTable.IsChased(cc)) continue;
                    var v = Pick(_target.CC[b | cc], _defaults.CC[b | cc], resetUnset || ever.CC[b | cc] >= 0);
                    if (v >= 0 && v != _out.CC[b | cc]) SendChannel(MidiMessage.ControlChange(ch, cc, v), false, 0);
                }

                // RPN 0 (bend range), 1 (fine tune), 2 (coarse tune).
                var rpnSent = false;
                for (var r = 0; r < 3; r++)
                {
                    var v = Pick(_target.Rpn[ch * 3 + r], _defaults.Rpn[ch * 3 + r], resetUnset || ever.Rpn[ch * 3 + r] >= 0);
                    if (v < 0 || v == _out.Rpn[ch * 3 + r]) continue;
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.RpnMsb, 0), false, 0);
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.RpnLsb, r), false, 0);
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.DataEntryMsb, v >> 7), false, 0);
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.DataEntryLsb, v & 127), false, 0);
                    rpnSent = true;
                }
                var sel = _target.RpnSel[ch] >= 0 ? _target.RpnSel[ch] : (short)0x3FFF;
                if (rpnSent || sel != _out.RpnSel[ch])
                {
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.RpnMsb, sel >> 7), false, 0);
                    SendChannel(MidiMessage.ControlChange(ch, MidiController.RpnLsb, sel & 127), false, 0);
                }

                var bend = Pick(_target.Bend[ch], _defaults.Bend[ch], resetUnset || ever.Bend[ch] >= 0);
                if (bend >= 0 && bend != _out.Bend[ch]) SendChannel(MidiMessage.PitchBend(ch, bend), false, 0);
                var pressure = Pick(_target.Pressure[ch], _defaults.Pressure[ch], resetUnset || ever.Pressure[ch] >= 0);
                if (pressure >= 0 && pressure != _out.Pressure[ch]) SendChannel(MidiMessage.ChannelPressure(ch, pressure), false, 0);
            }
        }

        private static int Pick(short target, short fallback, bool useFallback) => target >= 0 ? target : useFallback ? fallback : -1;

        /// <summary>Per-channel MIDI state (−1 = unknown) used for chasing.</summary>
        internal sealed class ChannelStateTable
        {
            public readonly short[] CC = new short[16 * 128];
            public readonly short[] Program = new short[16];
            public readonly short[] BankMsb = new short[16];
            public readonly short[] BankLsb = new short[16];
            public readonly short[] Bend = new short[16];
            public readonly short[] Pressure = new short[16];
            public readonly short[] Rpn = new short[48];
            public readonly short[] RpnSel = new short[16];

            /// <summary>Controllers restored by chase (bank, data entry, RPN/NRPN selection and mode messages are handled separately or skipped).</summary>
            public static bool IsChased(int cc) =>
                cc != 0 && cc != 32 && cc != 6 && cc != 38 && (cc < 96 || cc > 101) && cc != 111 && cc < 120;

            public void Clear()
            {
                Fill(CC, -1); Fill(Program, -1); Fill(BankMsb, -1); Fill(BankLsb, -1);
                Fill(Bend, -1); Fill(Pressure, -1); Fill(Rpn, -1); Fill(RpnSel, -1);
            }

            /// <summary>Power-on state, matching <see cref="MidiChannelState.Reset"/>.</summary>
            public void SetDefaults()
            {
                Fill(CC, 0); Fill(Program, 0); Fill(BankMsb, 0); Fill(BankLsb, 0);
                Fill(Bend, 8192); Fill(Pressure, 0); Fill(RpnSel, 0x3FFF);
                for (var ch = 0; ch < 16; ch++)
                {
                    ResetControllers(ch);
                    Rpn[ch * 3 + 0] = 2 << 7;
                    Rpn[ch * 3 + 1] = 8192;
                    Rpn[ch * 3 + 2] = 64 << 7;
                }
            }

            private void ResetControllers(int ch)
            {
                var b = ch << 7;
                CC[b | MidiController.Volume] = 100;
                CC[b | MidiController.Expression] = 127;
                CC[b | MidiController.Pan] = 64;
                CC[b | MidiController.Balance] = 64;
                CC[b | MidiController.ModulationWheel] = 0;
                CC[b | MidiController.Sustain] = 0;
                CC[b | MidiController.Sostenuto] = 0;
                CC[b | MidiController.SoftPedal] = 0;
                CC[b | MidiController.ReverbSend] = 40;
                CC[b | MidiController.ChorusSend] = 0;
                CC[b | MidiController.Brightness] = 64;
                CC[b | MidiController.Resonance] = 64;
                CC[b | MidiController.AttackTime] = 64;
                CC[b | MidiController.ReleaseTime] = 64;
                Bend[ch] = 8192;
                Pressure[ch] = 0;
                RpnSel[ch] = 0x3FFF;
            }

            public void Apply(MidiMessage m)
            {
                var ch = m.Channel;
                switch (m.Command)
                {
                    case MidiCommand.ControlChange:
                    {
                        int cc = m.Data1, v = m.Data2;
                        CC[(ch << 7) | cc] = (short)v;
                        var sel = RpnSel[ch] < 0 ? 0x3FFF : RpnSel[ch];
                        switch (cc)
                        {
                            case 0: BankMsb[ch] = (short)v; break;
                            case 32: BankLsb[ch] = (short)v; break;
                            case MidiController.RpnMsb: RpnSel[ch] = (short)((v << 7) | (sel & 127)); break;
                            case MidiController.RpnLsb: RpnSel[ch] = (short)((sel & ~127) | v); break;
                            case MidiController.NrpnMsb:
                            case MidiController.NrpnLsb: RpnSel[ch] = 0x3FFF; break;
                            case MidiController.DataEntryMsb:
                                if (sel < 3)
                                {
                                    var old = Rpn[ch * 3 + sel];
                                    Rpn[ch * 3 + sel] = (short)((v << 7) | (old >= 0 ? old & 127 : 0));
                                }
                                break;
                            case MidiController.DataEntryLsb:
                                if (sel < 3)
                                {
                                    var old = Rpn[ch * 3 + sel];
                                    Rpn[ch * 3 + sel] = (short)(((old >= 0 ? old >> 7 : 0) << 7) | v);
                                }
                                break;
                            case MidiController.ResetAllControllers: ResetControllers(ch); break;
                        }
                        break;
                    }
                    case MidiCommand.ProgramChange: Program[ch] = m.Data1; break;
                    case MidiCommand.PitchBend: Bend[ch] = (short)m.PitchBendValue; break;
                    case MidiCommand.ChannelPressure: Pressure[ch] = m.Data1; break;
                }
            }

            private static void Fill(short[] a, short v)
            {
                for (var i = 0; i < a.Length; i++) a[i] = v;
            }
        }
    }
}
