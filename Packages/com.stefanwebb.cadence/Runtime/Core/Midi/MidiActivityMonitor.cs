// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Threading;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// A pass-through <see cref="IMidiReceiver"/> that records per-channel activity for visualisers:
    /// which notes are on, a decaying "MIDI level" per channel (note velocity × CC 7/CC 11 gain, like the
    /// meters on a keyboard), the current program, plus the host's voice count and output peak.
    /// <para>
    /// The audio thread updates it (through <see cref="ProcessMidiMessage"/> and <see cref="Advance"/>);
    /// the main thread reads it with the getters or <see cref="CopyTo"/>. Reads are lock-free and may
    /// see a state that is a few microseconds old or momentarily mixed between two updates, which is
    /// harmless for display. Nothing allocates after construction.
    /// </para>
    /// </summary>
    public sealed class MidiActivityMonitor : IMidiReceiver
    {
        private readonly long[] _noteBits = new long[32];  // 16 channels × 128 bits
        private readonly int[] _noteCounts = new int[16];
        private readonly float[] _levels = new float[16];
        private readonly byte[] _programs = new byte[16];
        private readonly byte[] _volume = new byte[16];
        private readonly byte[] _expression = new byte[16];
        private readonly int[] _noteOnTotals = new int[16];
        private int _voiceCount;
        private float _peakL, _peakR;

        /// <summary>Creates a monitor that forwards to <paramref name="inner"/> (may be null to only observe).</summary>
        public MidiActivityMonitor(IMidiReceiver inner = null)
        {
            Inner = inner;
            Reset();
        }

        /// <summary>The receiver messages are forwarded to.</summary>
        public IMidiReceiver Inner { get; set; }

        /// <summary>Seconds for a channel level to fall by about 63 %. Default 0.25.</summary>
        public float LevelDecaySeconds { get; set; } = 0.25f;

        /// <summary>Clears all activity (audio thread or while not rendering).</summary>
        public void Reset()
        {
            Array.Clear(_noteBits, 0, _noteBits.Length);
            Array.Clear(_noteCounts, 0, 16);
            Array.Clear(_levels, 0, 16);
            Array.Clear(_programs, 0, 16);
            for (var i = 0; i < 16; i++) { _volume[i] = 100; _expression[i] = 127; }
        }

        // ---- Audio thread ----------------------------------------------------------------------

        /// <inheritdoc/>
        public void ProcessMidiMessage(MidiMessage m)
        {
            var ch = m.Channel;
            switch (m.Command)
            {
                case MidiCommand.NoteOn when m.Data2 > 0:
                {
                    if (SetBit(ch, m.Data1, true)) _noteCounts[ch]++;
                    var v = m.Data2 / 127f;
                    var vol = _volume[ch] / 127f;
                    var expr = _expression[ch] / 127f;
                    var level = v * vol * expr;
                    if (level > _levels[ch]) _levels[ch] = level;
                    Interlocked.Increment(ref _noteOnTotals[ch]);
                    break;
                }
                case MidiCommand.NoteOn:
                case MidiCommand.NoteOff:
                    if (SetBit(ch, m.Data1, false)) _noteCounts[ch]--;
                    break;
                case MidiCommand.ProgramChange:
                    _programs[ch] = m.Data1;
                    break;
                case MidiCommand.ControlChange:
                    switch (m.Data1)
                    {
                        case MidiController.Volume: _volume[ch] = m.Data2; break;
                        case MidiController.Expression: _expression[ch] = m.Data2; break;
                        case MidiController.AllNotesOff:
                        case MidiController.AllSoundOff:
                            _noteBits[ch * 2] = 0;
                            _noteBits[ch * 2 + 1] = 0;
                            _noteCounts[ch] = 0;
                            break;
                        case MidiController.ResetAllControllers:
                            _volume[ch] = 100;
                            _expression[ch] = 127;
                            break;
                    }
                    break;
            }
            Inner?.ProcessMidiMessage(m);
        }

        /// <inheritdoc/>
        public void ProcessSysEx(ReadOnlySpan<byte> data)
        {
            if (MidiSequencer.IsResetSysEx(data))
            {
                Array.Clear(_programs, 0, 16);
                for (var i = 0; i < 16; i++) { _volume[i] = 100; _expression[i] = 127; }
            }
            Inner?.ProcessSysEx(data);
        }

        /// <summary>Audio thread: lets channel levels decay over <paramref name="frames"/> frames.</summary>
        public void Advance(int frames, int sampleRate)
        {
            if (frames <= 0 || sampleRate <= 0) return;
            var k = (float)Math.Exp(-frames / (Math.Max(0.01, LevelDecaySeconds) * sampleRate));
            for (var c = 0; c < 16; c++)
            {
                // Held notes decay to a floor so sustained chords still show.
                var floor = _noteCounts[c] > 0 ? 0.15f * _volume[c] / 127f * _expression[c] / 127f : 0f;
                var l = _levels[c] * k;
                _levels[c] = l < floor ? Math.Min(floor, _levels[c]) : l;
                if (_levels[c] < 1e-4f) _levels[c] = 0f;
            }
        }

        /// <summary>Audio thread: records the host's active voice count.</summary>
        public void SetVoiceCount(int count) => Volatile.Write(ref _voiceCount, count);

        /// <summary>Audio thread: records the output peak of the last block (absolute sample values).</summary>
        public void SetOutputPeak(float left, float right)
        {
            _peakL = left;
            _peakR = right;
        }

        // ---- Main thread -----------------------------------------------------------------------

        /// <summary>True if the note is on (between Note On and Note Off) on the zero-based channel.</summary>
        public bool IsNoteOn(int channel, int note)
        {
            var word = Volatile.Read(ref _noteBits[((channel & 15) << 1) | ((note >> 6) & 1)]);
            return (word & (1L << (note & 63))) != 0;
        }

        /// <summary>Number of notes on in a channel.</summary>
        public int GetNoteCount(int channel) => Math.Max(0, Volatile.Read(ref _noteCounts[channel & 15]));

        /// <summary>Decaying activity level 0–1 of a channel.</summary>
        public float GetLevel(int channel) => _levels[channel & 15];

        /// <summary>Last program change seen on a channel.</summary>
        public int GetProgram(int channel) => _programs[channel & 15];

        /// <summary>Total Note Ons seen on a channel since creation (wraps). Compare between frames to flash lights for very short notes.</summary>
        public int GetNoteOnTotal(int channel) => Volatile.Read(ref _noteOnTotals[channel & 15]);

        /// <summary>Active synthesizer voices as last reported by the host.</summary>
        public int VoiceCount => Volatile.Read(ref _voiceCount);

        /// <summary>Output peak (left) of the last rendered block.</summary>
        public float PeakLeft => _peakL;

        /// <summary>Output peak (right) of the last rendered block.</summary>
        public float PeakRight => _peakR;

        /// <summary>Copies everything into a reusable snapshot (no allocation).</summary>
        public void CopyTo(MidiActivitySnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            for (var i = 0; i < 32; i++) snapshot.NoteBits[i] = Volatile.Read(ref _noteBits[i]);
            for (var c = 0; c < 16; c++)
            {
                snapshot.NoteCounts[c] = GetNoteCount(c);
                snapshot.Levels[c] = _levels[c];
                snapshot.Programs[c] = _programs[c];
                snapshot.NoteOnTotals[c] = GetNoteOnTotal(c);
            }
            snapshot.VoiceCount = VoiceCount;
            snapshot.PeakLeft = _peakL;
            snapshot.PeakRight = _peakR;
        }

        private bool SetBit(int ch, int note, bool on)
        {
            var i = (ch << 1) | ((note >> 6) & 1);
            var mask = 1L << (note & 63);
            var old = _noteBits[i];
            var was = (old & mask) != 0;
            if (was == on) return false;
            Volatile.Write(ref _noteBits[i], on ? old | mask : old & ~mask);
            return true;
        }
    }

    /// <summary>A reusable copy of <see cref="MidiActivityMonitor"/> state, for drawing on the main thread.</summary>
    public sealed class MidiActivitySnapshot
    {
        /// <summary>Note-on bits: channel c, note n is bit (n &amp; 63) of NoteBits[c * 2 + n / 64].</summary>
        public readonly long[] NoteBits = new long[32];
        /// <summary>Notes on per channel.</summary>
        public readonly int[] NoteCounts = new int[16];
        /// <summary>Decaying level 0–1 per channel.</summary>
        public readonly float[] Levels = new float[16];
        /// <summary>Program per channel.</summary>
        public readonly int[] Programs = new int[16];
        /// <summary>Running Note On totals per channel.</summary>
        public readonly int[] NoteOnTotals = new int[16];
        /// <summary>Active synthesizer voices.</summary>
        public int VoiceCount;
        /// <summary>Output peak, left.</summary>
        public float PeakLeft;
        /// <summary>Output peak, right.</summary>
        public float PeakRight;

        /// <summary>True if the note is on.</summary>
        public bool IsNoteOn(int channel, int note) =>
            (NoteBits[((channel & 15) << 1) | ((note >> 6) & 1)] & (1L << (note & 63))) != 0;
    }
}
