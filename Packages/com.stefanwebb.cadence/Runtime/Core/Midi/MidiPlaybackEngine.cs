// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Threading;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// A complete MIDI playback engine: a <see cref="MidiSequencer"/> driving one or more synthesizers
    /// through a <see cref="MidiRouter"/>, rendered sample-accurately by splitting each audio block at
    /// event times. This is what <c>MidiPlayer</c> runs inside <c>OnAudioFilterRead</c>, what the
    /// offline renderer uses, and what adaptive-music systems drive.
    /// <para>
    /// <b>Threading model.</b> <see cref="Render"/> runs on the audio thread. Every other public method
    /// is <b>thread-safe</b>: it queues a command that executes at the start of the next
    /// <see cref="Render"/> call (block-accurate; for sample-accurate musical timing schedule a jump or
    /// song change at a tick, or act inside an <see cref="ISequencerListener"/> callback). Getters such
    /// as <see cref="State"/> and <see cref="PositionTicks"/> return values published after each block.
    /// <see cref="Sequencer"/> gives direct, immediate access for code that already runs on the audio
    /// thread (listener callbacks, <see cref="Invoke"/>) or for offline rendering.
    /// </para>
    /// <example>
    /// <code>
    /// var synth = new SineSynthesizer();
    /// var engine = new MidiPlaybackEngine(synth, 48000);  // initializes the synth at 48 kHz
    /// engine.Load(song);                                 // MidiFile or MidiSequence
    /// engine.SetLoop(true);
    /// engine.Play();
    /// // audio thread, per block (Render ADDS into the buffers):
    /// engine.Render(left, right);
    /// // main thread, per frame:
    /// while (engine.Events.TryDequeue(out var e)) Debug.Log(e);
    /// </code>
    /// </example>
    /// </summary>
    public sealed class MidiPlaybackEngine
    {
        private enum Cmd : byte
        {
            Play, Pause, Stop, Load, Queue, Seek, SeekSeconds, SeekBar, JumpTo, JumpToMarker,
            ScheduleAt, ScheduleTiming, CancelJump, ClearJumps, Loop, LoopRegion, SongLoopPoints,
            TempoScale, Transpose, ChannelVolume, ChannelFade, ChannelFadeBeats, ChannelMute, ChannelSolo,
            Message, SysEx, AllNotesOff, Panic, ResetSynths, Invoke, BeatEvents,
        }

        private struct Command
        {
            public Cmd Type;
            public long A, B;
            public double D;
            public int I, J;
            public bool Flag;
            public object Obj;
            public string Name;
        }

        private readonly SpscQueue<Command> _commands = new SpscQueue<Command>(2048);
        private readonly object _postLock = new object();
        private readonly MidiSequencer _sequencer;
        private readonly MidiRouter _router;
        private readonly MidiActivityMonitor _activity;
        private int _nextId = 0x40000000;

        // Published by the audio thread.
        private long _pubTick;
        private int _pubState;
        private int _pubLoops;
        private MidiSequence _pubSequence;
        private long _pubFrames;
        private readonly float[] _pubVolumes = new float[16];

        // Main-thread mirrors of settings.
        private double _tempoScale = 1;
        private int _transpose;
        private int _muteMask, _soloMask;
        private bool _loop;
        private MidiSequence _requestedSequence;

        /// <summary>Creates an engine rendering every synthesizer the router sends to, initializing any synth whose sample rate differs.</summary>
        public MidiPlaybackEngine(MidiRouter router, int sampleRate)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
            _router = router ?? new MidiRouter();
            foreach (var s in _router.Synthesizers)
                if (s.SampleRate != sampleRate) s.Initialize(sampleRate);
            _activity = new MidiActivityMonitor(_router);
            _sequencer = new MidiSequencer(_activity, sampleRate);
            for (var i = 0; i < 16; i++) _pubVolumes[i] = 1f;
        }

        /// <summary>Creates an engine playing through a single synthesizer on all channels.</summary>
        public MidiPlaybackEngine(ISynthesizer synthesizer, int sampleRate)
            : this(new MidiRouter(synthesizer), sampleRate)
        {
        }

        /// <summary>Output sample rate.</summary>
        public int SampleRate { get; }

        /// <summary>The sequencer. <b>Audio thread only</b> (or offline, or inside <see cref="Invoke"/>/listener callbacks).</summary>
        public MidiSequencer Sequencer => _sequencer;

        /// <summary>The router fanning channels out to synthesizers (configuration is thread-safe).</summary>
        public MidiRouter Router => _router;

        /// <summary>Per-channel activity (notes on, levels, programs, voices) for visualisers; readable from the main thread.</summary>
        public MidiActivityMonitor Activity => _activity;

        /// <summary>Main-thread consumer side of the sequencer's event queue (markers, beats, loops, end...).</summary>
        public SpscQueue<SequencerEvent> Events => _sequencer.Events;

        // ---- Published state -------------------------------------------------------------------

        /// <summary>Transport state as of the last rendered block.</summary>
        public SequencerState State => (SequencerState)Volatile.Read(ref _pubState);

        /// <summary>True if playing (as of the last block).</summary>
        public bool IsPlaying => State == SequencerState.Playing;

        /// <summary>The sequence playing (as of the last block), or the one most recently requested if none yet.</summary>
        public MidiSequence CurrentSequence => Volatile.Read(ref _pubSequence) ?? Volatile.Read(ref _requestedSequence);

        /// <summary>The sequence most recently passed to <see cref="Load(MidiSequence)"/> (main-thread view, updated immediately).</summary>
        public MidiSequence LoadedSequence => Volatile.Read(ref _requestedSequence);

        /// <summary>Position in ticks as of the last block.</summary>
        public long PositionTicks => Interlocked.Read(ref _pubTick);

        /// <summary>Position in song seconds (at the song's own tempo).</summary>
        public double PositionSeconds => CurrentSequence?.TempoMap.TicksToSeconds(PositionTicks) ?? 0;

        /// <summary>Position as bar/beat/tick (zero-based).</summary>
        public MusicalPosition MusicalPosition => CurrentSequence?.TempoMap.TicksToMusicalPosition(PositionTicks) ?? default;

        /// <summary>Length of the current sequence in seconds (at its own tempo).</summary>
        public double DurationSeconds => CurrentSequence?.DurationSeconds ?? 0;

        /// <summary>Loops completed (as of the last block).</summary>
        public int LoopsCompleted => Volatile.Read(ref _pubLoops);

        /// <summary>Total frames rendered.</summary>
        public long RenderedFrames => Interlocked.Read(ref _pubFrames);

        /// <summary>A channel's current volume multiplier (including ramps) as of the last block.</summary>
        public float GetChannelVolume(int channel) => Volatile.Read(ref _pubVolumes[channel & 15]);

        /// <summary>True if the channel was muted through this engine.</summary>
        public bool IsChannelMuted(int channel) => (_muteMask & (1 << (channel & 15))) != 0;

        /// <summary>True if the channel was soloed through this engine.</summary>
        public bool IsChannelSoloed(int channel) => (_soloMask & (1 << (channel & 15))) != 0;

        // ---- Transport (queued) ----------------------------------------------------------------

        /// <summary>Loads a sequence (stops playback). Pass the same instance again to reuse it.</summary>
        public void Load(MidiSequence sequence)
        {
            Volatile.Write(ref _requestedSequence, sequence);
            Post(new Command { Type = Cmd.Load, Obj = sequence });
        }

        /// <summary>Compiles (on the calling thread) and loads a file.</summary>
        public void Load(MidiFile file) => Load(file?.ToSequence());

        /// <summary>Loads and plays a sequence from the start.</summary>
        public void Play(MidiSequence sequence)
        {
            Load(sequence);
            Play();
        }

        /// <summary>Starts or resumes playback.</summary>
        public void Play() => Post(new Command { Type = Cmd.Play });

        /// <summary>Pauses (notes are released).</summary>
        public void Pause() => Post(new Command { Type = Cmd.Pause });

        /// <summary>Resumes after a pause.</summary>
        public void Resume() => Play();

        /// <summary>Stops and rewinds; <paramref name="immediate"/> also cuts release tails.</summary>
        public void Stop(bool immediate = false) => Post(new Command { Type = Cmd.Stop, Flag = immediate });

        /// <summary>Seeks to a tick with controller chase.</summary>
        public void Seek(long tick) => Post(new Command { Type = Cmd.Seek, A = tick });

        /// <summary>Seeks to a time in song seconds.</summary>
        public void SeekSeconds(double seconds) => Post(new Command { Type = Cmd.SeekSeconds, D = seconds });

        /// <summary>Seeks to a zero-based bar and beat.</summary>
        public void SeekBar(int bar, int beat = 0) => Post(new Command { Type = Cmd.SeekBar, I = bar, J = beat });

        /// <summary>Sets looping: enabled, and how many times (−1 = forever).</summary>
        public void SetLoop(bool enabled, int count = -1)
        {
            _loop = enabled;
            Post(new Command { Type = Cmd.Loop, Flag = enabled, I = count });
        }

        /// <summary>True if looping was enabled through this engine.</summary>
        public bool LoopEnabled => _loop;

        /// <summary>Sets an explicit loop region in ticks (−1 = song default for that end).</summary>
        public void SetLoopRegion(long startTick, long endTick) => Post(new Command { Type = Cmd.LoopRegion, A = startTick, B = endTick });

        /// <summary>Removes the explicit loop region.</summary>
        public void ClearLoopRegion() => SetLoopRegion(-1, -1);

        /// <summary>Whether to honour loop markers / CC 111 in songs (default true).</summary>
        public void SetUseSongLoopPoints(bool use) => Post(new Command { Type = Cmd.SongLoopPoints, Flag = use });

        /// <summary>Playback speed multiplier (1 = normal).</summary>
        public double TempoScale
        {
            get => _tempoScale;
            set
            {
                _tempoScale = value;
                Post(new Command { Type = Cmd.TempoScale, D = value });
            }
        }

        /// <summary>Transposition in semitones (percussion channel excluded).</summary>
        public int Transpose
        {
            get => _transpose;
            set
            {
                _transpose = value;
                Post(new Command { Type = Cmd.Transpose, I = value });
            }
        }

        /// <summary>Whether beat/bar events are queued to <see cref="Events"/> (default true).</summary>
        public void SetEmitBeatEvents(bool emit) => Post(new Command { Type = Cmd.BeatEvents, Flag = emit });

        // ---- Jumps and song changes (queued) ---------------------------------------------------

        /// <summary>Jumps to a tick at the start of the next block.</summary>
        public void JumpTo(long tick, bool releaseNotes = true) => Post(new Command { Type = Cmd.JumpTo, A = tick, Flag = releaseNotes });

        /// <summary>Jumps to a named marker at the start of the next block.</summary>
        public void JumpToMarker(string name, bool releaseNotes = true) => Post(new Command { Type = Cmd.JumpToMarker, Name = name, Flag = releaseNotes });

        /// <summary>
        /// Schedules a sample-accurate jump from <paramref name="atTick"/> to <paramref name="toTick"/>.
        /// Returns its id, or −1 if the request was dropped because <paramref name="atTick"/> is negative or the
        /// command queue is full (nobody is rendering). See the remarks on
        /// <see cref="ScheduleJump(TransitionTiming,long,string,long,bool)"/> about later drops.
        /// </summary>
        public int ScheduleJump(long atTick, long toTick, bool releaseNotes = true)
        {
            if (atTick < 0) return -1;
            var id = Interlocked.Increment(ref _nextId);
            return Post(new Command { Type = Cmd.ScheduleAt, A = atTick, B = toTick, Flag = releaseNotes, J = id }) ? id : -1;
        }

        /// <summary>
        /// Schedules a sample-accurate jump at the next beat / bar / marker, at song end, at
        /// <paramref name="atTick"/> (with <see cref="TransitionTiming.AtTick"/>) or immediately; the position is
        /// resolved on the audio thread when the command executes.
        /// Returns its id, or −1 if the request was dropped at once: <see cref="TransitionTiming.AtTick"/> with a
        /// negative <paramref name="atTick"/>, or the command queue is full (nobody is rendering).
        /// A returned id can still be dropped silently on the audio thread if the position does not exist
        /// (e.g. no further marker) or <see cref="MidiSequencer.MaxTransitions"/> transitions are already pending;
        /// <see cref="MidiSequencer.GetTransitionTick"/> tells whether it is pending.
        /// </summary>
        public int ScheduleJump(TransitionTiming timing, long toTick, string markerName = null, long atTick = -1, bool releaseNotes = true)
        {
            if (timing == TransitionTiming.AtTick && atTick < 0) return -1;
            var id = Interlocked.Increment(ref _nextId);
            return Post(new Command { Type = Cmd.ScheduleTiming, I = (int)timing, B = toTick, Name = markerName, A = atTick, Flag = releaseNotes, J = id }) ? id : -1;
        }

        /// <summary>
        /// Switches to another sequence at a sample-accurate moment, keeping the synth (see
        /// <see cref="MidiSequencer.QueueSequence"/>). <paramref name="atTick"/> is used only with
        /// <see cref="TransitionTiming.AtTick"/>. Returns the transition id, or −1 if the request was dropped at
        /// once (<see cref="TransitionTiming.AtTick"/> with a negative tick, or the command queue is full); like
        /// <see cref="ScheduleJump(TransitionTiming,long,string,long,bool)"/>, the audio thread may still drop it.
        /// </summary>
        public int QueueSequence(MidiSequence sequence, TransitionTiming timing, long startTick = 0, string markerName = null, long atTick = -1)
        {
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            if (timing == TransitionTiming.AtTick && atTick < 0) return -1;
            var id = Interlocked.Increment(ref _nextId);
            return Post(new Command { Type = Cmd.Queue, Obj = sequence, I = (int)timing, B = startTick, Name = markerName, A = atTick, J = id }) ? id : -1;
        }

        /// <summary>Cancels a scheduled jump or song change.</summary>
        public void CancelJump(int id) => Post(new Command { Type = Cmd.CancelJump, J = id });

        /// <summary>Cancels every scheduled jump and song change.</summary>
        public void ClearScheduledJumps() => Post(new Command { Type = Cmd.ClearJumps });

        /// <summary>
        /// Runs <paramref name="action"/> on the audio thread at the start of the next block, with direct
        /// access to the sequencer. The delegate itself must not allocate or block.
        /// </summary>
        public void Invoke(Action<MidiSequencer> action)
        {
            if (action != null) Post(new Command { Type = Cmd.Invoke, Obj = action });
        }

        // ---- Channels (queued) -----------------------------------------------------------------

        /// <summary>Sets a channel's volume multiplier (0–1) immediately.</summary>
        public void SetChannelVolume(int channel, float gain) => Post(new Command { Type = Cmd.ChannelVolume, I = channel, D = gain });

        /// <summary>Fades a channel's volume multiplier to <paramref name="target"/> over <paramref name="seconds"/>.</summary>
        public void FadeChannel(int channel, float target, double seconds) =>
            Post(new Command { Type = Cmd.ChannelFade, I = channel, D = target, A = BitConverter.DoubleToInt64Bits(seconds) });

        /// <summary>Fades a channel's volume multiplier over a number of beats (quarter notes) at the current tempo.</summary>
        public void FadeChannelBeats(int channel, float target, double beats) =>
            Post(new Command { Type = Cmd.ChannelFadeBeats, I = channel, D = target, A = BitConverter.DoubleToInt64Bits(beats) });

        /// <summary>Fades several channels (bit mask, bit 0 = channel 1).</summary>
        public void FadeChannels(int channelMask, float target, double seconds)
        {
            for (var c = 0; c < 16; c++) if ((channelMask & (1 << c)) != 0) FadeChannel(c, target, seconds);
        }

        /// <summary>Mutes or unmutes a channel.</summary>
        public void SetChannelMute(int channel, bool mute)
        {
            if (mute) _muteMask |= 1 << (channel & 15); else _muteMask &= ~(1 << (channel & 15));
            Post(new Command { Type = Cmd.ChannelMute, I = channel, Flag = mute });
        }

        /// <summary>Solos or unsolos a channel.</summary>
        public void SetChannelSolo(int channel, bool solo)
        {
            if (solo) _soloMask |= 1 << (channel & 15); else _soloMask &= ~(1 << (channel & 15));
            Post(new Command { Type = Cmd.ChannelSolo, I = channel, Flag = solo });
        }

        // ---- Live MIDI (queued) ----------------------------------------------------------------

        /// <summary>Sends a short message through the sequencer's output stage (block-accurate).</summary>
        public void SendMessage(MidiMessage message) =>
            Post(new Command { Type = Cmd.Message, I = message.Status | (message.Data1 << 8) | (message.Data2 << 16) });

        /// <summary>Sends a SysEx message (complete, F0…F7). Do not modify the array afterwards.</summary>
        public void SendSysEx(byte[] message)
        {
            if (message != null && message.Length > 0) Post(new Command { Type = Cmd.SysEx, Obj = message });
        }

        /// <summary>Releases every sounding note.</summary>
        public void AllNotesOff() => Post(new Command { Type = Cmd.AllNotesOff });

        /// <summary>Releases notes, lifts pedals and cuts all sound.</summary>
        public void Panic() => Post(new Command { Type = Cmd.Panic });

        /// <summary>Resets every synthesizer to power-on state (and the sequencer's knowledge of it).</summary>
        public void ResetSynthesizers() => Post(new Command { Type = Cmd.ResetSynths });

        // ---- Rendering -------------------------------------------------------------------------

        /// <summary>
        /// Audio thread: executes queued commands, then renders <c>left.Length</c> frames, sending MIDI at
        /// the exact frames it is due. ADDS into the buffers (clear them first if needed).
        /// </summary>
        public void Render(Span<float> left, Span<float> right)
        {
            var n = Math.Min(left.Length, right.Length);
            ExecuteCommands();
            var synths = _router.SynthArray;
            var seq = _sequencer;
            var done = 0;
            while (done < n)
            {
                seq.ProcessDueEvents();
                var seg = seq.FramesUntilNextEvent(n - done);
                var l = left.Slice(done, seg);
                var r = right.Slice(done, seg);
                for (var i = 0; i < synths.Length; i++) synths[i].Render(l, r);
                seq.Advance(seg);
                done += seg;
            }

            var voices = 0;
            for (var i = 0; i < synths.Length; i++) voices += synths[i].ActiveVoiceCount;
            _activity.SetVoiceCount(voices);
            _activity.Advance(n, SampleRate);
            Publish(n);
        }

        private void Publish(int frames)
        {
            var seq = _sequencer;
            Interlocked.Exchange(ref _pubTick, seq.PositionTicks);
            Volatile.Write(ref _pubState, (int)seq.State);
            Volatile.Write(ref _pubLoops, seq.LoopsCompleted);
            Volatile.Write(ref _pubSequence, seq.Sequence);
            Interlocked.Add(ref _pubFrames, frames);
            for (var c = 0; c < 16; c++) Volatile.Write(ref _pubVolumes[c], seq.GetChannelVolume(c));
        }

        private bool Post(in Command c)
        {
            lock (_postLock) return _commands.TryEnqueue(c); // producers serialise; the audio thread never locks
        }

        private void ExecuteCommands()
        {
            var s = _sequencer;
            while (_commands.TryDequeue(out var c))
            {
                switch (c.Type)
                {
                    case Cmd.Play: s.Play(); break;
                    case Cmd.Pause: s.Pause(); break;
                    case Cmd.Stop: s.Stop(c.Flag); break;
                    case Cmd.Load: s.Load((MidiSequence)c.Obj); break;
                    case Cmd.Queue: s.ScheduleTransition((TransitionTiming)c.I, c.B, (MidiSequence)c.Obj, c.Name, true, c.A, c.J); break;
                    case Cmd.Seek: s.Seek(c.A); break;
                    case Cmd.SeekSeconds: s.SeekSeconds(c.D); break;
                    case Cmd.SeekBar: s.SeekBar(c.I, c.J); break;
                    case Cmd.JumpTo: s.JumpTo(c.A, c.Flag); break;
                    case Cmd.JumpToMarker: s.JumpToMarker(c.Name, c.Flag); break;
                    case Cmd.ScheduleAt: s.ScheduleTransition(TransitionTiming.AtTick, c.B, null, null, c.Flag, c.A, c.J); break;
                    case Cmd.ScheduleTiming: s.ScheduleTransition((TransitionTiming)c.I, c.B, null, c.Name, c.Flag, c.A, c.J); break;
                    case Cmd.CancelJump: s.CancelJump(c.J); break;
                    case Cmd.ClearJumps: s.ClearScheduledJumps(); break;
                    case Cmd.Loop: s.LoopEnabled = c.Flag; s.LoopCount = c.I; break;
                    case Cmd.LoopRegion: s.SetLoopRegion(c.A, c.B); break;
                    case Cmd.SongLoopPoints: s.UseSongLoopPoints = c.Flag; break;
                    case Cmd.TempoScale: s.TempoScale = c.D; break;
                    case Cmd.Transpose: s.Transpose = c.I; break;
                    case Cmd.BeatEvents: s.EmitBeatEvents = c.Flag; break;
                    case Cmd.ChannelVolume: s.SetChannelVolume(c.I, (float)c.D); break;
                    case Cmd.ChannelFade: s.FadeChannel(c.I, (float)c.D, BitConverter.Int64BitsToDouble(c.A)); break;
                    case Cmd.ChannelFadeBeats: s.FadeChannelBeats(c.I, (float)c.D, BitConverter.Int64BitsToDouble(c.A)); break;
                    case Cmd.ChannelMute: s.SetChannelMute(c.I, c.Flag); break;
                    case Cmd.ChannelSolo: s.SetChannelSolo(c.I, c.Flag); break;
                    case Cmd.Message: s.SendMessage(new MidiMessage((byte)c.I, (byte)(c.I >> 8), (byte)(c.I >> 16))); break;
                    case Cmd.SysEx: s.SendSysEx((byte[])c.Obj); break;
                    case Cmd.AllNotesOff: s.AllNotesOff(); break;
                    case Cmd.Panic: s.Panic(); break;
                    case Cmd.ResetSynths:
                        foreach (var syn in _router.SynthArray) syn.Reset();
                        _activity.Reset();
                        s.ResetOutputState();
                        break;
                    case Cmd.Invoke: ((Action<MidiSequencer>)c.Obj)(s); break;
                }
            }
        }
    }
}
