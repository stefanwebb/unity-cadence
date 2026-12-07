// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Hosts a synthesizer on an <see cref="AudioSource"/> so it can be played live from scripts
    /// (instruments, procedural music, UI sounds) and routed through Unity's mixer groups.
    /// <para>
    /// The synth renders inside <c>OnAudioFilterRead</c> at <see cref="AudioSettings.outputSampleRate"/>.
    /// All public methods are thread-safe and may be called from the main thread: MIDI is queued
    /// lock-free to the audio thread and applied at the start of the next audio block (typically
    /// 5–20 ms). For sample-accurate timing play a sequence through <see cref="MidiPlayer"/> instead.
    /// </para>
    /// <para>
    /// <b>Spatialize:</b> when enabled, the AudioSource plays a constant 1.0 signal and the synth output
    /// is multiplied by it, so the AudioSource's 3D rolloff, spatial blend and panning apply. When disabled, the
    /// synth overwrites the signal (2D: the AudioSource's 3D settings are ignored). In both modes the output gain is
    /// <see cref="Volume"/> × the <see cref="Bus"/>'s effective volume × the AudioSource's <c>volume</c> (0 while it
    /// is muted), smoothed per audio block, and mixer groups apply.
    /// </para>
    /// <para>
    /// <b>Buses:</b> set <see cref="Bus"/> (or add a <see cref="SoundBusRouting"/>, not both) to follow a bus's
    /// volume, mute, solo and ducking. The bus counts as active only while <see cref="IsProducingSound"/>.
    /// </para>
    /// <example>
    /// <code>
    /// var src = gameObject.AddComponent&lt;SynthesizerSource&gt;();
    /// src.Synthesizer = myFmSynthAsset;
    /// src.ProgramChange(0, 5);
    /// src.NoteOn(0, 60, 110);
    /// // later
    /// src.NoteOff(0, 60);
    /// </code>
    /// </example>
    /// </summary>
    [AddComponentMenu("Cadence/Synthesizer Source")]
    [RequireComponent(typeof(AudioSource))]
    [DisallowMultipleComponent]
    public sealed class SynthesizerSource : MonoBehaviour, ISynthAudioHost
    {
        [Tooltip("The synthesizer to host. If empty, the built-in General MIDI SoundFont synth (procedural Cadence GM bank) is used.")]
        [SerializeField] private SynthesizerAsset synthesizer;

        [Tooltip("Multiply the synth by the AudioSource's signal so its 3D attenuation and panning apply (its volume applies either way).")]
        [SerializeField] private bool spatialize;

        [Tooltip("Output gain applied to the synth.")]
        [SerializeField, Range(0f, 2f)] private float volume = 1f;

        [Tooltip("Optional bus. Its effective volume (parents, mute, solo, ducking) is applied to the synth output, and the bus " +
                 "counts as active while voices sound, so its ducking rules fire. Use this or a SoundBusRouting, not both.")]
        [SerializeField] private SoundBus bus;

        [Tooltip("SysEx files sent to the synth whenever it is created (e.g. an MT-32-format patch setup).")]
        [SerializeField] private SysExAsset[] startupSysEx = Array.Empty<SysExAsset>();

        private volatile SynthAudioOutput _output;
        private volatile bool _spatialize;
        private volatile float _gain = 1f;
        private AudioSource _source;
        private AudioClip _carrier;
        private ISynthesizer _synth;
        private int _sampleRate;

        /// <summary>Raised on the main thread after the synthesizer was (re)created.</summary>
        public event Action SynthesizerCreated;

        // ---- Properties ------------------------------------------------------------------------

        /// <summary>
        /// The synthesizer asset. Changing it recreates the synth (sounding notes stop). Null = the built-in General MIDI
        /// SoundFont synth (see <see cref="MidiPlayer.Synthesizer"/>).
        /// </summary>
        public SynthesizerAsset Synthesizer
        {
            get => synthesizer;
            set
            {
                if (synthesizer == value) return;
                synthesizer = value;
                if (isActiveAndEnabled && _output != null) Rebuild();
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
        /// fire. Use this <i>or</i> a <see cref="SoundBusRouting"/>, not both (the bus volume would apply twice).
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
        /// True while synth voices are active (release tails included), a sequence plays on <see cref="Engine"/>, or
        /// the output is audible. This, not <see cref="AudioSource.isPlaying"/> (the carrier clip always plays),
        /// decides whether the bus counts as active.
        /// </summary>
        public bool IsProducingSound => _output?.IsProducingSound ?? false;

        AudioSource ISynthAudioHost.HostSource => _source != null ? _source : (_source = GetComponent<AudioSource>());

        /// <summary>
        /// Whether the AudioSource's 3D settings apply (see class docs). Its <c>volume</c> applies in both modes.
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

        /// <summary>True once the synth is created and rendering.</summary>
        public bool IsReady => _output != null;

        /// <summary>
        /// The live synthesizer instance. <b>Audio-thread object:</b> do not call its methods from the main
        /// thread while it renders; use the methods of this component instead.
        /// </summary>
        public ISynthesizer SynthesizerInstance => _synth;

        /// <summary>The engine wrapping the synth (thread-safe command API; can also play sequences).</summary>
        public MidiPlaybackEngine Engine => _output?.Engine;

        /// <summary>Per-channel activity (notes on, levels, programs, voice count, output peak).</summary>
        public MidiActivityMonitor Activity => _output?.Engine.Activity;

        /// <summary>Active synth voices as of the last audio block.</summary>
        public int ActiveVoiceCount => Activity?.VoiceCount ?? 0;

        /// <summary>The sample rate the synth runs at.</summary>
        public int SampleRate => _sampleRate;

        // ---- MIDI (thread-safe) ----------------------------------------------------------------

        /// <summary>Sends a short MIDI message.</summary>
        public void Send(MidiMessage message) => _output?.Engine.SendMessage(message);

        /// <summary>Note On (zero-based channel).</summary>
        public void NoteOn(int channel, int note, int velocity = 100) => Send(MidiMessage.NoteOn(channel, note, velocity));

        /// <summary>Note Off.</summary>
        public void NoteOff(int channel, int note, int velocity = 0) => Send(MidiMessage.NoteOff(channel, note, velocity));

        /// <summary>Control Change.</summary>
        public void ControlChange(int channel, int controller, int value) => Send(MidiMessage.ControlChange(channel, controller, value));

        /// <summary>Program Change (zero-based program).</summary>
        public void ProgramChange(int channel, int program) => Send(MidiMessage.ProgramChange(channel, program));

        /// <summary>Pitch bend, 14-bit 0–16383 (8192 = centre).</summary>
        public void PitchBend(int channel, int value14) => Send(MidiMessage.PitchBend(channel, value14));

        /// <summary>Sends a complete SysEx message (F0…F7). Do not modify the array afterwards.</summary>
        public void SendSysEx(byte[] message) => _output?.Engine.SendSysEx(message);

        /// <summary>Releases every sounding note (release tails continue).</summary>
        public void AllNotesOff() => _output?.Engine.AllNotesOff();

        /// <summary>Releases notes, lifts pedals and cuts all sound immediately.</summary>
        public void Panic() => _output?.Engine.Panic();

        /// <summary>Resets the synthesizer to power-on state.</summary>
        public void ResetSynthesizer() => _output?.Engine.ResetSynthesizers();

        /// <summary>Copies the current activity into a reusable snapshot (no allocation).</summary>
        public void GetActivity(MidiActivitySnapshot snapshot) => Activity?.CopyTo(snapshot);

        // ---- Lifecycle -------------------------------------------------------------------------

        private void Awake() => _source = GetComponent<AudioSource>();

        private void OnEnable()
        {
            _spatialize = spatialize;
            UpdateOutputGain();
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            Rebuild();
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            Teardown();
        }

        private void OnValidate()
        {
            volume = Mathf.Clamp(volume, 0f, 2f);
            _spatialize = spatialize;
            if (Application.isPlaying) UpdateOutputGain();
            else _gain = volume;
        }

        private void Update() => UpdateOutputGain();

        private void UpdateOutputGain()
        {
            if (_source == null) _source = GetComponent<AudioSource>();
            _gain = SynthAudioOutput.ComputeHostGain(_output, volume, bus, _source, spatialize);
        }

        private void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (!isActiveAndEnabled || _output == null) return;
            Rebuild();
        }

        /// <summary>Recreates the synthesizer (e.g. after changing the asset's settings).</summary>
        public void Rebuild()
        {
            Teardown();
            if (_source == null) _source = GetComponent<AudioSource>();
            _sampleRate = AudioSettings.outputSampleRate;
            if (_sampleRate <= 0) _sampleRate = 48000;
            _synth = SynthesizerFactory.Create(synthesizer, this);
            MidiPlaybackEngine engine;
            try
            {
                engine = new MidiPlaybackEngine(_synth, _sampleRate);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                _synth = new SineSynthesizer();
                engine = new MidiPlaybackEngine(_synth, _sampleRate);
            }
            engine.SetEmitBeatEvents(false);
            if (startupSysEx != null)
                foreach (var s in startupSysEx)
                    if (s != null)
                        foreach (var m in s.GetMessages()) engine.SendSysEx(m);
            _output = new SynthAudioOutput(engine);
            _carrier = SynthAudioOutput.CreateConstantClip(_sampleRate);
            SynthAudioOutput.StartSource(_source, _carrier);
            SynthesizerCreated?.Invoke();
        }

        private void Teardown()
        {
            _output = null;
            SynthAudioOutput.StopSource(_source, ref _carrier);
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var output = _output;
            if (output == null)
            {
                Array.Clear(data, 0, data.Length); // never let the carrier's DC through
                return;
            }
            output.Process(data, channels, _spatialize, _gain);
        }
    }
}
