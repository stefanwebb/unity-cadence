// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Synthesis
{
    /// <summary>Anything that consumes MIDI: a synthesizer, a router, a recorder.</summary>
    public interface IMidiReceiver
    {
        /// <summary>Handles one short MIDI message.</summary>
        void ProcessMidiMessage(MidiMessage message);

        /// <summary>
        /// Handles a System Exclusive message. <paramref name="data"/> holds the complete message
        /// including the leading 0xF0 and trailing 0xF7.
        /// </summary>
        void ProcessSysEx(ReadOnlySpan<byte> data);
    }

    /// <summary>
    /// A software synthesizer driven by MIDI that renders stereo float audio.
    /// <para>
    /// Threading: an implementation is not thread-safe. All calls (MIDI and Render) must come from
    /// the same thread, normally the audio thread; hosts queue MIDI from other threads and deliver it
    /// between (or within, for sample accuracy) render calls.
    /// </para>
    /// <para>
    /// Real-time rules: <see cref="ProcessMidiMessage"/>, <see cref="ProcessSysEx"/> and
    /// <see cref="Render"/> must not allocate managed memory, lock, or block.
    /// </para>
    /// </summary>
    public interface ISynthesizer : IMidiReceiver
    {
        /// <summary>Human-readable name, e.g. "SoundFont Sampler".</summary>
        string Name { get; }

        /// <summary>The sample rate passed to <see cref="Initialize"/>, or 0 before.</summary>
        int SampleRate { get; }

        /// <summary>Prepares the synth to render at <paramref name="sampleRate"/> Hz. May allocate. Call before anything else.</summary>
        void Initialize(int sampleRate);

        /// <summary>Silences every voice immediately and resets all channels to power-on defaults.</summary>
        void Reset();

        /// <summary>
        /// Renders the next <c>left.Length</c> frames and ADDS them into the buffers (it does not clear
        /// them first), so several synths can share one output. Both spans have the same length.
        /// </summary>
        void Render(Span<float> left, Span<float> right);

        /// <summary>Number of voices currently sounding (for meters and debugging).</summary>
        int ActiveVoiceCount { get; }

        /// <summary>Linear output gain applied to everything this synth renders. Default 1.</summary>
        float MasterVolume { get; set; }
    }
}
