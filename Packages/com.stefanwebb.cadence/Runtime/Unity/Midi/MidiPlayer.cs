// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using UnityEngine;
using UnityEngine.Events;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Plays MIDI songs (<see cref="MidiFileAsset"/>, <see cref="MidiFile"/> or <see cref="MidiSequence"/>)
    /// through a synthesizer on this GameObject's <see cref="AudioSource"/>, sample-accurately, with
    /// looping, tempo, transposition, per-channel mute/solo/volume/fades and per-channel synth overrides.
    /// <para>
    /// Rendering happens on the audio thread inside <c>OnAudioFilterRead</c>; this component's API is for
    /// the main thread and forwards to the thread-safe <see cref="Engine"/>. Song events (markers, beats,
    /// lyrics, loops, end) are queued by the audio thread and raised here in <c>Update</c>, both as C#
    /// events and as UnityEvents. Channels are <b>zero-based</b> (0–15) in this API; the Inspector shows 1–16.
    /// Bars and beats are zero-based too (see <see cref="MusicalPosition"/>).
    /// </para>
    /// <para>
    /// <b>Output gain:</b> <see cref="Volume"/> × the optional <see cref="Bus"/>'s effective volume × the
    /// AudioSource's <c>volume</c> (in both <see cref="Spatialize"/> modes), smoothed per audio block. The bus counts
    /// as active only while <see cref="IsProducingSound"/>, so its ducking rules don't fire while the player is stopped.
    /// </para>
    /// <example>
    /// <code>
    /// var player = GetComponent&lt;MidiPlayer&gt;();
    /// player.MarkerReached += name => Debug.Log("Marker " + name);
    /// player.Play(MidiFileAsset.Create(mySongBuilder));
    /// player.FadeChannel(3, 0f, 2.0);                        // fade out the strings over 2 s
    /// player.QueueSong(bossTheme, TransitionTiming.NextBar);  // seamless switch at the next bar
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/MIDI Player")]
    [RequireComponent(typeof(AudioSource))]
    [DisallowMultipleComponent]
    public sealed class MidiPlayer : MonoBehaviour, ISynthAudioHost
    {
        [Tooltip("The song to play.")]
        [SerializeField] private MidiFileAsset song;

        [Tooltip("Start playing when the component is enabled.")]
        [SerializeField] private bool playOnAwake = true;

        [Tooltip("Loop the song (using its loop markers / CC 111 if present, otherwise the whole song).")]
        [SerializeField] private bool loop = true;

        [Tooltip("How many times to loop before playing to the end; -1 = forever.")]
        [SerializeField, Min(-1)] private int loopCount = -1;

        [Tooltip("Default synthesizer for all channels. If empty, the built-in General MIDI SoundFont synth (procedural Cadence GM bank) is used.")]
        [SerializeField] private SynthesizerAsset synthesizer;

        [Tooltip("Send ranges of channels to other synthesizers (e.g. channels 1-8 to the LA-like synth, 10 to a SoundFont).")]
        [SerializeField] private List<ChannelSynthOverride> channelOverrides = new List<ChannelSynthOverride>();

        [Tooltip("SysEx files sent to the synthesizers whenever they are created (e.g. an MT-32-format setup for the LA-like synth).")]
        [SerializeField] private SysExAsset[] startupSysEx = Array.Empty<SysExAsset>();

        [Tooltip("Playback speed multiplier.")]
        [SerializeField, Range(MinTempoScale, MaxTempoScale)] private float tempoScale = 1f;

        [Tooltip("Transposition in semitones (the drum channel is not transposed).")]
        [SerializeField, Range(-MaxTranspose, MaxTranspose)] private int transpose;

        [Tooltip("Output gain.")]
        [SerializeField, Range(0f, 2f)] private float volume = 1f;

        [Tooltip("Optional bus. Its effective volume (parents, mute, solo, ducking) is applied to the synth output, and the bus " +
                 "counts as active while the song plays or notes sound, so its ducking rules fire. Use this or a SoundBusRouting, not both.")]
        [SerializeField] private SoundBus bus;

        [Tooltip("Multiply by the AudioSource's signal so its 3D attenuation and panning apply (its volume applies either way).")]
        [SerializeField] private bool spatialize;

        [Tooltip("Raise beat and bar events (OnBeat / OnBar).")]
        [SerializeField] private bool beatEvents = true;

        [Tooltip("A Marker meta event was reached (name).")]
        [SerializeField] private UnityEvent<string> onMarker = new UnityEvent<string>();

        [Tooltip("A Cue Point meta event was reached (text).")]
        [SerializeField] private UnityEvent<string> onCuePoint = new UnityEvent<string>();

        [Tooltip("A Lyric meta event was reached (text).")]
        [SerializeField] private UnityEvent<string> onLyric = new UnityEvent<string>();

        [Tooltip("A beat started (zero-based bar, zero-based beat).")]
        [SerializeField] private UnityEvent<int, int> onBeat = new UnityEvent<int, int>();

        [Tooltip("A bar started (zero-based bar).")]
        [SerializeField] private UnityEvent<int> onBar = new UnityEvent<int>();

        [Tooltip("The song looped.")]
        [SerializeField] private UnityEvent onLooped = new UnityEvent();

        [Tooltip("A non-looping song finished.")]
        [SerializeField] private UnityEvent onFinished = new UnityEvent();

        /// <summary>Lowest <see cref="TempoScale"/> (the Inspector range).</summary>
        public const float MinTempoScale = 0.25f;
        /// <summary>Highest <see cref="TempoScale"/> (the Inspector range).</summary>
        public const float MaxTempoScale = 4f;
        /// <summary>Largest <see cref="Transpose"/> in either direction, in semitones (the Inspector range).</summary>
        public const int MaxTranspose = 24;

        private volatile SynthAudioOutput _output;
        private volatile bool _spatialize;
        private volatile float _gain = 1f;
        private AudioSource _source;
        private AudioClip _carrier;
        private MidiSequence _sequence;       // what the engine has loaded (or should load)
        private bool _pendingPlay;
        private float _fadeGain = 1f, _fadeRate;
        private bool _fadingOut, _awaitingStop;
        private long _stopFrames;
        private Action _fadeStop;
        private readonly float[] _channelGain = { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
        private int _muteMask, _soloMask;
        private readonly List<ISynthesizer> _synths = new List<ISynthesizer>();

        // ---- Events ---------------------------------------------------------------------------

        /// <summary>A marker was reached (main thread).</summary>
        public event Action<string> MarkerReached;

        /// <summary>A cue point was reached.</summary>
        public event Action<string> CuePointReached;

        /// <summary>A lyric event was reached.</summary>
        public event Action<string> LyricReached;

        /// <summary>A text event was reached.</summary>
        public event Action<string> TextReached;

        /// <summary>A beat started: (zero-based bar, zero-based beat).</summary>
        public event Action<int, int> BeatReached;

        /// <summary>A bar started (zero-based).</summary>
        public event Action<int> BarReached;

        /// <summary>The song looped.</summary>
        public event Action Looped;

        /// <summary>A non-looping song reached its end.</summary>
        public event Action Finished;

        /// <summary>Playback started from stopped/finished.</summary>
        public event Action Started;

        /// <summary>Every sequencer event, raw (also jumps, song changes, tempo changes).</summary>
        public event Action<SequencerEvent> SequencerEventRaised;

        /// <summary>UnityEvent for markers.</summary>
        public UnityEvent<string> OnMarker => onMarker;
        /// <summary>UnityEvent for cue points.</summary>
        public UnityEvent<string> OnCuePoint => onCuePoint;
        /// <summary>UnityEvent for lyrics.</summary>
        public UnityEvent<string> OnLyric => onLyric;
        /// <summary>UnityEvent for beats (bar, beat).</summary>
        public UnityEvent<int, int> OnBeat => onBeat;
        /// <summary>UnityEvent for bars.</summary>
        public UnityEvent<int> OnBar => onBar;
        /// <summary>UnityEvent for loops.</summary>
        public UnityEvent OnLooped => onLooped;
        /// <summary>UnityEvent for the end of a non-looping song.</summary>
        public UnityEvent OnFinished => onFinished;

        // ---- Properties -----------------------------------------------------------------------

        /// <summary>
        /// The engine (sequencer + router + synths). Its methods are thread-safe; use it for everything this
        /// component does not wrap (scheduled jumps, song changes at ticks, live MIDI...). Null while disabled.
        /// Recreated when the synthesizer or the audio configuration changes.
        /// </summary>
        public MidiPlaybackEngine Engine => _output?.Engine;

        /// <summary>Per-channel activity for visualisers (null while disabled).</summary>
        public MidiActivityMonitor Activity => _output?.Engine.Activity;

        /// <summary>Raised on the main thread after the engine was (re)created, so music systems can re-attach listeners.</summary>
        public event Action<MidiPlaybackEngine> EngineCreated;

        /// <summary>The song asset. Setting it while playing switches to the new song from its start.</summary>
        public MidiFileAsset Song
        {
            get => song;
            set
            {
                if (song == value) return;
                song = value;
                var playing = IsPlaying;
                SetSequence(value != null ? value.Sequence : null);
                if (playing && value != null) Play();
            }
        }

        /// <summary>
        /// The default synthesizer. Changing it recreates the synths, keeping the position. Null = the built-in
        /// General MIDI SoundFont synth (procedural "Cadence GM" bank; generated once per session, so the first player
        /// without a synth blocks for about a second unless <see cref="SoundFontSynthesizerAsset.PreloadProceduralBankAsync"/>
        /// ran earlier). Assign a <see cref="SineSynthesizerAsset"/> for the old sine fallback.
        /// </summary>
        public SynthesizerAsset Synthesizer
        {
            get => synthesizer;
            set
            {
                if (synthesizer == value) return;
                synthesizer = value;
                if (isActiveAndEnabled && Application.isPlaying) Rebuild(true);
            }
        }

        /// <summary>Per-channel synthesizer overrides. Call <see cref="Rebuild"/> after editing the list at runtime.</summary>
        public List<ChannelSynthOverride> ChannelOverrides => channelOverrides;

        /// <summary>The sequence loaded (from <see cref="Song"/> or a Play overload), or null.</summary>
        public MidiSequence CurrentSequence => _output?.Engine.CurrentSequence ?? _sequence;

        /// <summary>Start when enabled.</summary>
        public bool PlayOnAwake
        {
            get => playOnAwake;
            set => playOnAwake = value;
        }

        /// <summary>Whether the song loops.</summary>
        public bool Loop
        {
            get => loop;
            set
            {
                loop = value;
                Engine?.SetLoop(loop, loopCount);
            }
        }

        /// <summary>Number of loops before playing to the end (−1 = forever).</summary>
        public int LoopCount
        {
            get => loopCount;
            set
            {
                loopCount = Math.Max(-1, value);
                Engine?.SetLoop(loop, loopCount);
            }
        }

        /// <summary>
        /// Playback speed multiplier, clamped to <see cref="MinTempoScale"/>–<see cref="MaxTempoScale"/> (0.25–4,
        /// the Inspector range). For more extreme values set <see cref="MidiPlaybackEngine.TempoScale"/> on
        /// <see cref="Engine"/> directly (0.01–100); that is not kept across <see cref="Rebuild"/>.
        /// </summary>
        public float TempoScale
        {
            get => tempoScale;
            set
            {
                tempoScale = Mathf.Clamp(value, MinTempoScale, MaxTempoScale);
                if (Engine != null) Engine.TempoScale = tempoScale;
            }
        }

        /// <summary>
        /// Transposition in semitones (drums excluded), clamped to ±<see cref="MaxTranspose"/> (±24, the Inspector
        /// range). For more set <see cref="MidiPlaybackEngine.Transpose"/> on <see cref="Engine"/> directly.
        /// </summary>
        public int Transpose
        {
            get => transpose;
            set
            {
                transpose = Mathf.Clamp(value, -MaxTranspose, MaxTranspose);
                if (Engine != null) Engine.Transpose = transpose;
            }
        }

        /// <summary>
        /// Output gain (0–2). The gain applied on the audio thread is this × the <see cref="Bus"/>'s effective
        /// volume × the AudioSource's volume, smoothed per audio block.
        /// </summary>
        public float Volume
        {
            get => volume;
            set
            {
                volume = Mathf.Clamp(value, 0f, 2f);
                UpdateOutputGain();
            }
        }

        /// <summary>
        /// Optional bus (null = none). Its effective volume (parents, mute, solo and ducking) is applied to the output
        /// as a smoothed gain, and while <see cref="IsProducingSound"/> the bus is marked active so its ducking rules
        /// fire. Use this <i>or</i> a <see cref="SoundBusRouting"/> on the GameObject, not both (the bus volume would
        /// apply twice).
        /// </summary>
        public SoundBus Bus
        {
            get => bus;
            set
            {
                bus = value;
                UpdateOutputGain();
            }
        }

        /// <summary>
        /// True while a song is playing, synth voices are active (release tails included) or the output is audible.
        /// This, not <see cref="AudioSource.isPlaying"/> (the carrier clip always plays), decides whether the bus
        /// counts as active.
        /// </summary>
        public bool IsProducingSound => _output?.IsProducingSound ?? false;

        AudioSource ISynthAudioHost.HostSource => _source != null ? _source : (_source = GetComponent<AudioSource>());

        /// <summary>
        /// Whether the AudioSource's 3D settings apply: when true the synth multiplies the AudioSource's carrier
        /// signal, so 3D rolloff, spatial blend and panning apply; when false it writes a 2D signal. The AudioSource's
        /// <c>volume</c> (and <c>mute</c>) apply in both modes, and mixer groups always apply.
        /// </summary>
        public bool Spatialize
        {
            get => spatialize;
            set
            {
                spatialize = value;
                _spatialize = value;
                UpdateOutputGain();
            }
        }

        /// <summary>Transport state (as of the last audio block).</summary>
        public SequencerState State => Engine?.State ?? SequencerState.Stopped;

        /// <summary>True while playing.</summary>
        public bool IsPlaying => State == SequencerState.Playing;

        /// <summary>True while paused.</summary>
        public bool IsPaused => State == SequencerState.Paused;

        /// <summary>Position in ticks.</summary>
        public long PositionTicks => Engine?.PositionTicks ?? 0;

        /// <summary>Position in song seconds (at the song's own tempo).</summary>
        public double PositionSeconds => Engine?.PositionSeconds ?? 0;

        /// <summary>Position as zero-based bar/beat/tick; <c>ToString()</c> gives one-based "bar.beat.tick".</summary>
        public MusicalPosition MusicalPosition => Engine?.MusicalPosition ?? default;

        /// <summary>Song length in seconds (at its own tempo).</summary>
        public double DurationSeconds => CurrentSequence?.DurationSeconds ?? 0;

        /// <summary>Song length in ticks.</summary>
        public long LengthTicks => CurrentSequence?.LengthTicks ?? 0;

        /// <summary>Number of bars in the song.</summary>
        public int BarCount => CurrentSequence?.BarCount ?? 0;

        /// <summary>Loops completed.</summary>
        public int LoopsCompleted => Engine?.LoopsCompleted ?? 0;

        // ---- Transport -------------------------------------------------------------------------

        /// <summary>Plays (or resumes) the current song.</summary>
        public void Play()
        {
            CancelFadeOut();
            if (_sequence == null && song != null) _sequence = song.Sequence;
            if (_sequence == null)
            {
                if (song != null) Debug.LogWarning($"[Cadence] {name}: '{song.name}' is not a valid MIDI file: {song.ParseError}", this);
                return;
            }
            var engine = Engine;
            if (engine == null)
            {
                _pendingPlay = true;
                return;
            }
            if (engine.LoadedSequence != _sequence && engine.CurrentSequence != _sequence) engine.Load(_sequence);
            engine.Play();
        }

        /// <summary>Loads and plays a song asset from the start.</summary>
        public void Play(MidiFileAsset asset)
        {
            song = asset;
            SetSequence(asset != null ? asset.Sequence : null);
            Play();
        }

        /// <summary>Plays a file from the start (compiled on this thread; cache a <see cref="MidiSequence"/> to avoid recompiling).</summary>
        public void Play(MidiFile file) => Play(file?.ToSequence());

        /// <summary>Plays a sequence from the start.</summary>
        public void Play(MidiSequence sequence)
        {
            SetSequence(sequence);
            Play();
        }

        /// <summary>Stops and rewinds. With <paramref name="immediate"/>, release tails are cut.</summary>
        public void Stop(bool immediate = false)
        {
            CancelFadeOut();
            _pendingPlay = false;
            Engine?.Stop(immediate);
        }

        /// <summary>
        /// Fades the output to silence over <paramref name="seconds"/> (unscaled time), then stops, cuts any remaining
        /// sound and restores the output gain. <paramref name="stop"/> replaces the plain <see cref="Stop(bool)"/> at
        /// the end (music players use it to stop their own engine). With <paramref name="seconds"/> &lt;= 0, or if
        /// nothing is playing, it stops at once. <see cref="Play()"/>, <see cref="Stop(bool)"/> or
        /// <see cref="CancelFadeOut"/> during the fade cancel it and restore the gain.
        /// </summary>
        public void FadeOutAndStop(float seconds, Action stop = null)
        {
            if (seconds <= 0f || Engine == null || !IsPlaying)
            {
                if (stop != null) { CancelFadeOut(); stop(); }
                else Stop();
                return;
            }
            _fadeStop = stop;
            _fadingOut = true;
            _awaitingStop = false;
            _fadeRate = Mathf.Max(_fadeGain, 0.001f) / seconds;
        }

        /// <summary>True while <see cref="FadeOutAndStop"/> is fading or waiting for the stop to take effect.</summary>
        public bool IsFadingOut => _fadingOut || _awaitingStop;

        /// <summary>Cancels a <see cref="FadeOutAndStop"/> in progress and restores the output gain.</summary>
        public void CancelFadeOut()
        {
            if (!_fadingOut && !_awaitingStop && _fadeGain >= 1f) return;
            _fadingOut = _awaitingStop = false;
            _fadeStop = null;
            _fadeGain = 1f;
            UpdateOutputGain();
        }

        private void UpdateFade()
        {
            var engine = Engine;
            if (_fadingOut)
            {
                _fadeGain = Mathf.Max(0f, _fadeGain - _fadeRate * Time.unscaledDeltaTime);
                if (_fadeGain > 0f && engine != null && engine.State == SequencerState.Playing) return;
                _fadingOut = false;
                var stop = _fadeStop;
                _fadeStop = null;
                _fadeGain = 0f;
                _pendingPlay = false;
                if (stop != null)
                {
                    try { stop(); }
                    catch (Exception ex) { Debug.LogException(ex, this); }
                }
                else engine?.Stop(true);
                if (engine == null) { CancelFadeOut(); return; }
                engine.Panic(); // queued after the stop: nothing sounds when the gain comes back
                _stopFrames = engine.RenderedFrames;
                _awaitingStop = true;
                return;
            }
            // Keep the gain at 0 until the audio thread has executed the stop, then restore it.
            if (_awaitingStop && (engine == null || engine.RenderedFrames != _stopFrames)) CancelFadeOut();
        }

        /// <summary>Pauses (notes are released).</summary>
        public void Pause() => Engine?.Pause();

        /// <summary>Resumes after <see cref="Pause"/>.</summary>
        public void Resume() => Engine?.Play();

        /// <summary>Pauses if playing, resumes otherwise.</summary>
        public void TogglePause()
        {
            if (IsPlaying) Pause(); else Play();
        }

        /// <summary>Seeks to a time in song seconds (controllers are chased).</summary>
        public void Seek(double seconds) => Engine?.SeekSeconds(seconds);

        /// <summary>Seeks to a tick.</summary>
        public void SeekTicks(long tick) => Engine?.Seek(tick);

        /// <summary>Seeks to a zero-based bar and beat.</summary>
        public void SeekBar(int bar, int beat = 0) => Engine?.SeekBar(bar, beat);

        /// <summary>Jumps to the first marker with this name (case-insensitive).</summary>
        public void JumpToMarker(string markerName) => Engine?.JumpToMarker(markerName);

        /// <summary>
        /// Switches to another song at a musical moment (next bar, next beat, next marker, song end, or
        /// <paramref name="atTick"/> of the current song with <see cref="TransitionTiming.AtTick"/>),
        /// sample-accurately and seamlessly, starting the new song at <paramref name="startTick"/>.
        /// Returns the transition id, or −1 if the request was dropped (no engine, invalid song, AtTick without a
        /// tick, or a full command queue; see <see cref="MidiPlaybackEngine.QueueSequence"/>).
        /// </summary>
        public int QueueSong(MidiFileAsset next, TransitionTiming timing, long startTick = 0, string markerName = null, long atTick = -1)
        {
            var seq = next != null ? next.Sequence : null;
            if (seq == null) return -1;
            var id = QueueSong(seq, timing, startTick, markerName, atTick);
            if (id >= 0) song = next;
            return id;
        }

        /// <summary>
        /// Switches to another sequence at a musical moment (see the <see cref="MidiFileAsset"/> overload).
        /// If nothing is loaded yet it starts at once and returns 0. Returns the transition id, or −1 if dropped.
        /// </summary>
        public int QueueSong(MidiSequence next, TransitionTiming timing, long startTick = 0, string markerName = null, long atTick = -1)
        {
            var engine = Engine;
            if (engine == null || next == null) return -1;
            if (engine.CurrentSequence == null)
            {
                _sequence = next;
                engine.Load(next);
                engine.Seek(startTick);
                engine.Play();
                return 0;
            }
            var id = engine.QueueSequence(next, timing, startTick, markerName, atTick);
            if (id >= 0) _sequence = next;
            return id;
        }

        // ---- Channels --------------------------------------------------------------------------

        /// <summary>Mutes or unmutes a zero-based channel.</summary>
        public void SetChannelMute(int channel, bool mute)
        {
            channel &= 15;
            if (mute) _muteMask |= 1 << channel; else _muteMask &= ~(1 << channel);
            Engine?.SetChannelMute(channel, mute);
        }

        /// <summary>True if the channel is muted.</summary>
        public bool IsChannelMuted(int channel) => (_muteMask & (1 << (channel & 15))) != 0;

        /// <summary>Solos or unsolos a zero-based channel.</summary>
        public void SetChannelSolo(int channel, bool solo)
        {
            channel &= 15;
            if (solo) _soloMask |= 1 << channel; else _soloMask &= ~(1 << channel);
            Engine?.SetChannelSolo(channel, solo);
        }

        /// <summary>True if the channel is soloed.</summary>
        public bool IsChannelSoloed(int channel) => (_soloMask & (1 << (channel & 15))) != 0;

        /// <summary>Sets a channel's volume multiplier (0–1, applied on top of the song's own volume).</summary>
        public void SetChannelVolume(int channel, float gain)
        {
            _channelGain[channel & 15] = Mathf.Clamp01(gain);
            Engine?.SetChannelVolume(channel, gain);
        }

        /// <summary>Fades a channel's volume multiplier to <paramref name="target"/> over <paramref name="seconds"/>.</summary>
        public void FadeChannel(int channel, float target, double seconds)
        {
            _channelGain[channel & 15] = Mathf.Clamp01(target);
            Engine?.FadeChannel(channel, target, seconds);
        }

        /// <summary>Fades a channel's volume multiplier over a number of beats.</summary>
        public void FadeChannelBeats(int channel, float target, double beats)
        {
            _channelGain[channel & 15] = Mathf.Clamp01(target);
            Engine?.FadeChannelBeats(channel, target, beats);
        }

        /// <summary>Fades several channels (bit mask, bit 0 = channel 0).</summary>
        public void FadeChannels(int channelMask, float target, double seconds)
        {
            for (var c = 0; c < 16; c++) if ((channelMask & (1 << c)) != 0) FadeChannel(c, target, seconds);
        }

        /// <summary>A channel's current volume multiplier (mid-fade values included).</summary>
        public float GetChannelVolume(int channel) => Engine?.GetChannelVolume(channel) ?? _channelGain[channel & 15];

        /// <summary>The last program played on a channel.</summary>
        public int GetChannelProgram(int channel) => Activity?.GetProgram(channel) ?? 0;

        /// <summary>Copies the current activity into a reusable snapshot (no allocation).</summary>
        public void GetActivity(MidiActivitySnapshot snapshot) => Activity?.CopyTo(snapshot);

        // ---- Live MIDI -------------------------------------------------------------------------

        /// <summary>Sends a MIDI message to the synths alongside the song (block-accurate).</summary>
        public void Send(MidiMessage message) => Engine?.SendMessage(message);

        /// <summary>Sends a SysEx message to the synths.</summary>
        public void SendSysEx(byte[] message) => Engine?.SendSysEx(message);

        /// <summary>Releases every sounding note.</summary>
        public void AllNotesOff() => Engine?.AllNotesOff();

        // ---- Lifecycle -------------------------------------------------------------------------

        private void Awake() => _source = GetComponent<AudioSource>();

        private void OnEnable()
        {
            _spatialize = spatialize;
            UpdateOutputGain();
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            Rebuild(false);
            if ((playOnAwake || _pendingPlay) && Application.isPlaying)
            {
                _pendingPlay = false;
                Play();
            }
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            _fadingOut = _awaitingStop = false; // a fade in progress ends with the engine
            _fadeStop = null;
            _fadeGain = 1f;
            Teardown();
        }

        private void OnValidate()
        {
            volume = Mathf.Clamp(volume, 0f, 2f);
            _spatialize = spatialize;
            if (Application.isPlaying) UpdateOutputGain();
            else _gain = volume;
            var engine = Engine;
            if (engine == null) return;
            engine.SetLoop(loop, loopCount);
            engine.TempoScale = tempoScale;
            engine.Transpose = transpose;
            engine.SetEmitBeatEvents(beatEvents);
        }

        private void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (isActiveAndEnabled && _output != null) Rebuild(true);
        }

        private void Update()
        {
            if (_fadingOut || _awaitingStop) UpdateFade();
            UpdateOutputGain();
            var engine = Engine;
            if (engine == null) return;
            var guard = 0;
            while (guard++ < 512 && engine.Events.TryDequeue(out var e)) Dispatch(e);
        }

        /// <summary>
        /// Recreates the synthesizers and engine (after changing <see cref="ChannelOverrides"/> or a
        /// synthesizer asset's settings). With <paramref name="keepPosition"/>, playback continues from the
        /// same position. Kept: the song, position and play/pause state, loop, tempo scale, transpose, beat
        /// events, channel volumes/mutes/solos (fades jump to their targets) and the sequencer's
        /// <see cref="MidiSequencer.Listener"/>. <b>Lost:</b> scheduled jumps and queued song changes (pending
        /// transitions are cancelled), loop regions and other settings made directly on the old <see cref="Engine"/>.
        /// <see cref="EngineCreated"/> is raised afterwards so music systems can re-attach to the new engine.
        /// </summary>
        public void Rebuild(bool keepPosition = true)
        {
            var old = Engine;
            var wasPlaying = old != null && old.State == SequencerState.Playing;
            var wasPaused = old != null && old.State == SequencerState.Paused;
            var tick = old?.PositionTicks ?? 0;
            var seq = old?.CurrentSequence ?? _sequence;
            var listener = old?.Sequencer.Listener; // a reference read is atomic; the property is any-thread
            Teardown();

            if (_source == null) _source = GetComponent<AudioSource>();
            var sampleRate = AudioSettings.outputSampleRate;
            if (sampleRate <= 0) sampleRate = 48000;

            var router = BuildRouter();
            MidiPlaybackEngine engine;
            try
            {
                engine = new MidiPlaybackEngine(router, sampleRate);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                _synths.Clear();
                var fallback = new SineSynthesizer();
                _synths.Add(fallback);
                engine = new MidiPlaybackEngine(fallback, sampleRate);
            }

            engine.Sequencer.Listener = listener; // not rendering yet, so safe from this thread
            engine.SetLoop(loop, loopCount);
            engine.TempoScale = tempoScale;
            engine.Transpose = transpose;
            engine.SetEmitBeatEvents(beatEvents);
            for (var c = 0; c < 16; c++)
            {
                if (_channelGain[c] < 1f) engine.SetChannelVolume(c, _channelGain[c]);
                if ((_muteMask & (1 << c)) != 0) engine.SetChannelMute(c, true);
                if ((_soloMask & (1 << c)) != 0) engine.SetChannelSolo(c, true);
            }
            if (startupSysEx != null)
                foreach (var s in startupSysEx)
                    if (s != null)
                        foreach (var m in s.GetMessages()) engine.SendSysEx(m);

            if (seq == null && song != null) seq = song.Sequence;
            _sequence = seq;
            if (seq != null)
            {
                engine.Load(seq);
                if (keepPosition && tick > 0) engine.Seek(tick);
                if (keepPosition && wasPlaying) engine.Play();
                else if (keepPosition && wasPaused) { engine.Play(); engine.Pause(); }
            }

            _output = new SynthAudioOutput(engine);
            _carrier = SynthAudioOutput.CreateConstantClip(sampleRate);
            SynthAudioOutput.StartSource(_source, _carrier);
            EngineCreated?.Invoke(engine);
        }

        private MidiRouter BuildRouter()
        {
            _synths.Clear();
            var byAsset = new Dictionary<SynthesizerAsset, ISynthesizer>();
            var main = SynthesizerFactory.Create(synthesizer, this);
            _synths.Add(main);
            if (synthesizer != null) byAsset[synthesizer] = main;
            var router = new MidiRouter(main);
            if (channelOverrides == null) return router;
            foreach (var o in channelOverrides)
            {
                if (o == null || o.synthesizer == null) continue;
                if (!byAsset.TryGetValue(o.synthesizer, out var synth))
                {
                    synth = SynthesizerFactory.Create(o.synthesizer, this);
                    byAsset[o.synthesizer] = synth;
                    _synths.Add(synth);
                }
                var first = Mathf.Clamp(Math.Min(o.firstChannel, o.lastChannel), 1, 16) - 1;
                var last = Mathf.Clamp(Math.Max(o.firstChannel, o.lastChannel), 1, 16) - 1;
                for (var ch = first; ch <= last; ch++)
                {
                    var target = o.channelOffset == 0 ? -1 : ((ch + o.channelOffset) % 16 + 16) % 16;
                    if (o.layerWithDefault) router.AddRoute(ch, synth, target);
                    else router.SetRoute(ch, synth, target);
                }
            }
            return router;
        }

        private void UpdateOutputGain()
        {
            if (_source == null) _source = GetComponent<AudioSource>();
            _gain = SynthAudioOutput.ComputeHostGain(_output, volume * _fadeGain, bus, _source, spatialize);
        }

        private void SetSequence(MidiSequence sequence)
        {
            _sequence = sequence;
            var engine = Engine;
            if (engine != null && sequence != null && engine.LoadedSequence != sequence) engine.Load(sequence);
        }

        private void Teardown()
        {
            _output = null;
            SynthAudioOutput.StopSource(_source, ref _carrier);
        }

        private void Dispatch(SequencerEvent e)
        {
            try
            {
                SequencerEventRaised?.Invoke(e);
                switch (e.Type)
                {
                    case SequencerEventType.Marker:
                        MarkerReached?.Invoke(e.Text);
                        onMarker.Invoke(e.Text);
                        break;
                    case SequencerEventType.CuePoint:
                        CuePointReached?.Invoke(e.Text);
                        onCuePoint.Invoke(e.Text);
                        break;
                    case SequencerEventType.Lyric:
                        LyricReached?.Invoke(e.Text);
                        onLyric.Invoke(e.Text);
                        break;
                    case SequencerEventType.Text:
                        TextReached?.Invoke(e.Text);
                        break;
                    case SequencerEventType.Beat:
                        BeatReached?.Invoke(e.Bar, e.Beat);
                        onBeat.Invoke(e.Bar, e.Beat);
                        break;
                    case SequencerEventType.Bar:
                        BarReached?.Invoke(e.Bar);
                        onBar.Invoke(e.Bar);
                        break;
                    case SequencerEventType.Looped:
                        Looped?.Invoke();
                        onLooped.Invoke();
                        break;
                    case SequencerEventType.Finished:
                        Finished?.Invoke();
                        onFinished.Invoke();
                        break;
                    case SequencerEventType.Started:
                        Started?.Invoke();
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var output = _output;
            if (output == null)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }
            output.Process(data, channels, _spatialize, _gain);
        }
    }
}
