// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Threading;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// A DX7-compatible six-operator FM synthesizer, 16-part multitimbral.
    /// <para>
    /// Each MIDI channel has its own edit buffer (current patch), selected by Program Change from
    /// the loaded 32-voice banks: programs 0–31 play bank 0, 32–63 bank 1 and so on (wrapping
    /// around the loaded banks), and Bank Select (CC 0, or CC 32 when CC 0 is 0) adds 4 banks per step.
    /// With <see cref="GeneralMidiMapping"/> on, GM program numbers are mapped to the closest
    /// built-in patch while no user banks are loaded, and channel 10 plays an FM drum kit; once user banks are
    /// loaded (<see cref="SetBanks"/> or a received bulk dump) program changes select from them.
    /// </para>
    /// <para>
    /// Patches can be edited live from any thread with <see cref="QueueParameter"/>,
    /// <see cref="QueueOperatorParameter"/>, <see cref="QueueFunctionParameter"/> and
    /// <see cref="QueuePatch"/>; the edits are applied on the audio thread at the start of the next
    /// render block. DX7 SysEx (bulk dumps, single-voice dumps and parameter changes) received
    /// through <see cref="IMidiReceiver.ProcessSysEx"/> is applied directly; the device channel of
    /// voice dumps and parameter changes selects the MIDI channel whose edit buffer changes; a bulk
    /// dump replaces the first bank.
    /// </para>
    /// <para>
    /// Controllers: pitch bend uses the channel's RPN 0 range; mod wheel (CC 1), breath (CC 2),
    /// foot (CC 4) and channel aftertouch are routed to LFO pitch / amplitude modulation and EG bias
    /// by the per-channel <see cref="DX7FunctionSettings"/> (default: mod wheel and aftertouch →
    /// vibrato). CC 65 + CC 5 enable portamento, CC 126 / CC 127 switch mono / poly mode.
    /// </para>
    /// </summary>
    public sealed class DX7Synthesizer : SynthesizerBase
    {
        /// <summary>Control-rate block: envelopes, LFO and pitch update every 16 samples.</summary>
        public const int SubBlock = 16;
        private const int ChunkFrames = 1024;
        private const int SubBlocksPerChunk = ChunkFrames / SubBlock;
        private const int FadeSubBlocks = 4;
        private const float VoiceOutputGain = 0.5f;
        // A full-scale modulator (output level 99, EG at maximum) deviates the carrier's phase by
        // ±2 cycles, i.e. a modulation index of 4π, like the hardware.
        private const float ModulationScale = 2f * 4294967296f;
        private const float SilenceGain = 2e-5f;

        private sealed class Channel
        {
            public readonly DX7Patch Edit = new DX7Patch();
            public readonly DX7CompiledPatch Compiled = new DX7CompiledPatch();
            public readonly DX7FunctionSettings Function = new DX7FunctionSettings();
            public int Serial;
            public int OperatorEnable = 63;
            public int BankIndex, VoiceIndex;
            public bool BuiltIn;
            public double LfoPhase;
            public float ShValue;
            public readonly float[] LfoPm = new float[SubBlocksPerChunk];
            public readonly float[] LfoAm = new float[SubBlocksPerChunk];
            public float PmDepth, AmDepth, EgBias;
            public float LastPitch = -1f;
            public readonly int[] NoteStack = new int[16];
            public int NoteStackCount;
        }

        private sealed class BankSet
        {
            public DX7Bank[] Banks;
            public DX7CompiledPatch[][] Compiled;
            public bool IsUser; // banks supplied by the user (SetBanks or a received bulk dump), not the built-in copies
        }

        private readonly int _perChannel;
        private readonly DX7Voice[] _voices;
        private readonly Channel[] _ch = new Channel[ChannelCount];
        private readonly DX7CommandQueue _queue = new DX7CommandQueue(2048);
        private BankSet _user;
        private BankSet _builtIn;
        private long _order;
        private uint _rng = 0x9E3779B9u;

        // Scratch (per synth; voices render one after another)
        private readonly float[][] _opOut = new float[6][];
        private readonly float[] _modSum = new float[SubBlock];
        private readonly float[] _mix = new float[SubBlock];
        private readonly uint[] _inc = new uint[6];
        private readonly float[] _gainTarget = new float[6];
        private readonly float[] _chunkL = new float[ChunkFrames];
        private readonly float[] _chunkR = new float[ChunkFrames];

        // Vintage output stage
        private Biquad _vintageL, _vintageR;
        private uint _noiseSeed = 22222u;

        /// <summary>
        /// Creates the synth. <paramref name="polyphonyPerChannel"/> limits the voices one channel may
        /// use; <paramref name="maxVoices"/> is the total voice pool shared by all channels.
        /// </summary>
        public DX7Synthesizer(int polyphonyPerChannel = 16, int maxVoices = 64)
        {
            _perChannel = Math.Max(1, Math.Min(polyphonyPerChannel, 128));
            maxVoices = Math.Max(1, Math.Min(maxVoices, 256));
            _voices = new DX7Voice[maxVoices];
            for (var i = 0; i < maxVoices; i++) _voices[i] = new DX7Voice();
            for (var i = 0; i < ChannelCount; i++) _ch[i] = new Channel();
            for (var i = 0; i < 6; i++) _opOut[i] = new float[SubBlock];
            DX7Tables.Warm();
            _builtIn = CompileBanks(DX7BuiltInBanks.CreateAll());
            _user = CompileBanks(DX7BuiltInBanks.CreateAll());
        }

        /// <inheritdoc />
        public override string Name => "DX7 FM";

        /// <summary>Maximum voices one channel may use.</summary>
        public int PolyphonyPerChannel => _perChannel;

        /// <summary>Size of the shared voice pool.</summary>
        public int MaxVoices => _voices.Length;

        /// <summary>
        /// Map General MIDI program numbers to the nearest built-in patch (see <see cref="DX7GmMap"/>) and play
        /// channel 10 (percussion channels) as an FM drum kit. The program mapping applies only while no user banks are
        /// loaded (<see cref="UserBanksLoaded"/>): once banks are passed to <see cref="SetBanks"/> or a 32-voice bulk
        /// dump is received, melodic program changes select voices from those banks by number, so they are heard; the
        /// FM drum kit stays. Set before playback; takes effect at the next Program Change or Reset.
        /// </summary>
        public bool GeneralMidiMapping { get; set; }

        /// <summary>
        /// True once user banks are loaded: a non-empty <see cref="SetBanks"/> (after it was applied) or a received
        /// 32-voice bulk dump. Then melodic programs come from <see cref="Banks"/> even with <see cref="GeneralMidiMapping"/>.
        /// </summary>
        public bool UserBanksLoaded => Volatile.Read(ref _user).IsUser;

        /// <summary>
        /// Emulates the DX7's lo-fi output stage: 12-bit floating-point DAC quantisation, a gentle
        /// output low-pass and a faint noise floor. Off = clean.
        /// </summary>
        public bool VintageMode { get; set; }

        /// <summary>Program selected on each channel at power-on / Reset (index = MIDI channel).</summary>
        public readonly int[] InitialPrograms = new int[ChannelCount];

        /// <inheritdoc />
        public override int ActiveVoiceCount
        {
            get { var c = 0; foreach (var v in _voices) if (v.Active) c++; return c; }
        }

        /// <summary>The banks programs are chosen from (the built-in banks unless <see cref="SetBanks"/> was called).</summary>
        public IReadOnlyList<DX7Bank> Banks => _user.Banks;

        // ---- Bank management ----------------------------------------------------------------

        /// <summary>
        /// Replaces the banks programs are chosen from. Pass null or an empty list to use the built-in
        /// banks. Allocates (compiles patches) on the calling thread; the swap itself is queued and
        /// happens on the audio thread, after which every channel re-selects its current program.
        /// The synth keeps its own copies, so later edits to the passed banks have no effect.
        /// </summary>
        public void SetBanks(IList<DX7Bank> banks)
        {
            BankSet set;
            if (banks == null || banks.Count == 0) set = CompileBanks(DX7BuiltInBanks.CreateAll());
            else
            {
                var copy = new DX7Bank[banks.Count];
                for (var i = 0; i < copy.Length; i++) copy[i] = banks[i].Clone();
                set = CompileBanks(copy);
                set.IsUser = true;
            }
            if (SampleRate == 0) { _user = set; return; }
            Enqueue(new DX7Command { Kind = DX7CommandKind.SetBanks, Payload = set });
        }

        private static BankSet CompileBanks(DX7Bank[] banks)
        {
            var set = new BankSet { Banks = banks, Compiled = new DX7CompiledPatch[banks.Length][] };
            for (var b = 0; b < banks.Length; b++)
            {
                set.Compiled[b] = new DX7CompiledPatch[DX7SysEx.BankSize];
                for (var v = 0; v < DX7SysEx.BankSize; v++)
                {
                    set.Compiled[b][v] = new DX7CompiledPatch();
                    set.Compiled[b][v].Compile(banks[b].Voices[v]);
                }
            }
            return set;
        }

        // ---- Thread-safe live editing --------------------------------------------------------

        /// <summary>
        /// Queues a voice parameter change (DX7 VCED parameter 0–155, see <see cref="DX7Parameters"/>)
        /// for a channel's edit buffer. Thread-safe and lock-free; applied at the next render block
        /// and heard on notes already sounding. Returns false if the queue is full.
        /// </summary>
        public bool QueueParameter(int channel, int parameter, int value) =>
            Enqueue(new DX7Command { Kind = DX7CommandKind.VoiceParameter, Channel = channel & 15, Parameter = parameter, Value = value });

        /// <summary>Queues an operator parameter change. <paramref name="op"/> is 0 (OP1) … 5 (OP6). Thread-safe.</summary>
        public bool QueueOperatorParameter(int channel, int op, DX7OperatorParam parameter, int value) =>
            QueueParameter(channel, DX7Parameters.OperatorParameter(op, parameter), value);

        /// <summary>Queues a function parameter change (64–77) for a channel. Thread-safe.</summary>
        public bool QueueFunctionParameter(int channel, int parameter, int value) =>
            Enqueue(new DX7Command { Kind = DX7CommandKind.FunctionParameter, Channel = channel & 15, Parameter = parameter, Value = value });

        /// <summary>
        /// Queues a whole patch into a channel's edit buffer (copied now, on the calling thread, so the
        /// caller may keep editing its instance). Thread-safe.
        /// </summary>
        public bool QueuePatch(int channel, DX7Patch patch) =>
            patch != null && Enqueue(new DX7Command { Kind = DX7CommandKind.SetPatch, Channel = channel & 15, Payload = patch.Clone() });

        /// <summary>Queues a program selection (bank-relative voice index) for a channel without MIDI. Thread-safe.</summary>
        public bool QueueProgram(int channel, int program) =>
            Enqueue(new DX7Command { Kind = DX7CommandKind.SelectVoice, Channel = channel & 15, Value = program & 127 });

        /// <summary>Sets mono (true) or poly mode for a channel. Thread-safe (queued).</summary>
        public bool SetMonoMode(int channel, bool mono) => QueueFunctionParameter(channel, DX7Parameters.FunctionMonoMode, mono ? 1 : 0);

        /// <summary>
        /// Returns a copy of a channel's current edit buffer. Call from the audio thread or while not
        /// rendering; from other threads the copy may mix old and new values of an edit in flight.
        /// </summary>
        public DX7Patch GetChannelPatch(int channel) => _ch[channel & 15].Edit.Clone();

        /// <summary>The function settings of a channel (read-only view; change them with <see cref="QueueFunctionParameter"/>).</summary>
        public DX7FunctionSettings GetFunctionSettings(int channel) => _ch[channel & 15].Function;

        private bool Enqueue(in DX7Command cmd)
        {
            if (SampleRate == 0)
            {
                // Not rendering yet: apply immediately on the calling thread.
                Apply(cmd);
                return true;
            }
            return _queue.TryEnqueue(cmd);
        }

        private void DrainQueue()
        {
            while (_queue.TryDequeue(out var cmd)) Apply(cmd);
        }

        private void Apply(in DX7Command cmd)
        {
            var ch = _ch[cmd.Channel & 15];
            switch (cmd.Kind)
            {
                case DX7CommandKind.VoiceParameter:
                    ApplyVoiceParameter(cmd.Channel & 15, cmd.Parameter, cmd.Value);
                    break;
                case DX7CommandKind.FunctionParameter:
                    ApplyFunctionParameter(cmd.Channel & 15, cmd.Parameter, cmd.Value);
                    break;
                case DX7CommandKind.SetPatch:
                    ch.Edit.CopyFrom((DX7Patch)cmd.Payload);
                    RecompileChannel(cmd.Channel & 15, true);
                    break;
                case DX7CommandKind.SetBanks:
                    _user = (BankSet)cmd.Payload;
                    for (var c = 0; c < ChannelCount; c++) SelectProgram(c);
                    break;
                case DX7CommandKind.SelectVoice:
                    Channels[cmd.Channel & 15].Program = cmd.Value;
                    SelectProgram(cmd.Channel & 15);
                    break;
            }
        }

        private void ApplyVoiceParameter(int channel, int parameter, int value)
        {
            var ch = _ch[channel];
            if (parameter == DX7Parameters.OperatorEnable)
            {
                ch.OperatorEnable = value & 63;
                RecompileChannel(channel, false);
                return;
            }
            if (!ch.Edit.SetParameter(parameter, value)) return;
            RecompileChannel(channel, false);
        }

        private void ApplyFunctionParameter(int channel, int parameter, int value)
        {
            var ch = _ch[channel];
            if (parameter == DX7Parameters.FunctionPitchBendRange)
            {
                Channels[channel].PitchBendRange = Math.Min(12, value);
                return;
            }
            var wasMono = ch.Function.Mono;
            ch.Function.Apply(parameter, value);
            if (wasMono != ch.Function.Mono) ch.NoteStackCount = 0;
        }

        /// <summary>Recompiles a channel's edit buffer and pushes it to the voices playing it.</summary>
        private void RecompileChannel(int channel, bool newSerial)
        {
            var ch = _ch[channel];
            ch.Compiled.Compile(ch.Edit);
            ch.Compiled.OperatorEnable = ch.OperatorEnable;
            if (newSerial) { ch.Serial++; return; }
            foreach (var v in _voices)
            {
                if (!v.Active || v.Channel != channel || v.Serial != ch.Serial || v.IgnoreNoteOff) continue;
                v.Patch.CopyFrom(ch.Compiled);
                v.StaticDirty = true;
            }
        }

        // ---- SynthesizerBase -----------------------------------------------------------------

        /// <inheritdoc />
        protected override void OnInitialize(int sampleRate)
        {
            _vintageL.Set(BiquadType.LowPass, sampleRate, Math.Min(11500f, sampleRate * 0.45f), 0.6f);
            _vintageR.Set(BiquadType.LowPass, sampleRate, Math.Min(11500f, sampleRate * 0.45f), 0.6f);
        }

        /// <inheritdoc />
        protected override void OnReset()
        {
            DrainQueue();
            foreach (var v in _voices) { v.Active = false; v.HasPending = false; v.FadingOut = false; }
            for (var c = 0; c < ChannelCount; c++)
            {
                var ch = _ch[c];
                ch.Function.Reset();
                ch.OperatorEnable = 63;
                ch.LfoPhase = 0;
                ch.LastPitch = -1f;
                ch.NoteStackCount = 0;
                Channels[c].Program = InitialPrograms[c] & 127;
                SelectProgram(c);
            }
            _vintageL.Reset();
            _vintageR.Reset();
        }

        /// <inheritdoc />
        protected override void OnProgramChange(int channel, int program) => SelectProgram(channel);

        private bool IsDrumChannel(int channel) => GeneralMidiMapping && Channels[channel].IsPercussion;

        private void SelectProgram(int channel)
        {
            var ch = _ch[channel];
            var state = Channels[channel];
            BankSet set;
            int bank, voice;
            if (GeneralMidiMapping && !_user.IsUser && !state.IsPercussion && _builtIn.Banks.Length > 0)
            {
                DX7GmMap.GetMelodic(state.Program, out bank, out voice);
                set = _builtIn;
                ch.BuiltIn = true;
            }
            else
            {
                set = _user;
                ch.BuiltIn = false;
                var bankSel = state.BankMsb > 0 ? state.BankMsb : state.BankLsb;
                var abs = bankSel * 128 + state.Program;
                bank = set.Banks.Length == 0 ? 0 : (abs / 32) % set.Banks.Length;
                voice = abs % 32;
            }
            if (set.Banks.Length == 0) return;
            bank %= set.Banks.Length;
            ch.BankIndex = bank;
            ch.VoiceIndex = voice;
            ch.Edit.CopyFrom(set.Banks[bank].Voices[voice]);
            ch.Compiled.CopyFrom(set.Compiled[bank][voice]);
            ch.Compiled.OperatorEnable = ch.OperatorEnable;
            ch.Serial++;
        }

        /// <summary>The bank and voice index currently selected on a channel (before any live edits).</summary>
        public void GetChannelProgram(int channel, out int bank, out int voice, out bool builtIn)
        {
            var ch = _ch[channel & 15];
            bank = ch.BankIndex;
            voice = ch.VoiceIndex;
            builtIn = ch.BuiltIn;
        }

        /// <inheritdoc />
        protected override void OnSysEx(ReadOnlySpan<byte> data)
        {
            if (data.Length < 6 || data[1] != DX7SysEx.YamahaId) return;
            if (DX7SysEx.TryParseParameterChange(data, out var dev, out var group, out var param, out var value))
            {
                if (group == 0) ApplyVoiceParameter(dev, param, value);
                else if (group == 2) ApplyFunctionParameter(dev, param, value);
                return;
            }
            if (DX7SysEx.IsSingleVoiceDump(data))
            {
                var c = DX7SysEx.DeviceChannel(data);
                DX7SysEx.TryParseSingleVoiceDump(data, _ch[c].Edit, out _);
                RecompileChannel(c, true);
                return;
            }
            if (DX7SysEx.IsBulkDump(data))
            {
                // Loads into the first bank (like the DX7's internal memory). The synth owns copies
                // of its banks, so this never touches the shared built-in data.
                if (_user.Banks.Length == 0) return;
                var bank = _user.Banks[0];
                if (!DX7SysEx.TryParseBulkDump(data, bank.Voices, out var ok)) return;
                bank.ChecksumValid = ok;
                for (var v = 0; v < DX7SysEx.BankSize; v++) _user.Compiled[0][v].Compile(bank.Voices[v]);
                // A received bank is user data: from now on melodic programs select from the user banks even with
                // GM mapping on (otherwise the dump would never be heard).
                var becameUser = !_user.IsUser;
                _user.IsUser = true;
                for (var c = 0; c < ChannelCount; c++)
                    if ((becameUser && _ch[c].BuiltIn) || (!_ch[c].BuiltIn && _ch[c].BankIndex == 0)) SelectProgram(c);
            }
        }

        /// <inheritdoc />
        protected override void OnNoteOn(int channel, int note, int velocity)
        {
            DrainQueue(); // so a patch queued just before this note is heard on it
            var ch = _ch[channel];
            if (IsDrumChannel(channel))
            {
                if (!DX7GmMap.TryGetDrum(note, out var bank, out var voice, out var pitchNote)) return;
                if (bank >= _builtIn.Banks.Length) return;
                // Re-striking a drum cuts the previous hit of the same drum note.
                foreach (var v in _voices)
                    if (v.Active && !v.FadingOut && v.Channel == channel && v.Note == note) BeginFade(v);
                var slot = AllocateVoice(channel);
                Trigger(slot, channel, note, pitchNote, velocity, _builtIn.Compiled[bank][voice], -1, true, pitchNote, 0f);
                return;
            }

            var startPitch = (float)note;
            var porta = PortamentoCoef(channel, out var portaTime);
            var anyHeld = ch.NoteStackCount > 0;
            if (portaTime > 0f && ch.LastPitch >= 0f && (!ch.Function.PortamentoFingered || anyHeld)) startPitch = ch.LastPitch;
            else porta = 0f;

            if (ch.Function.Mono)
            {
                PushNote(ch, note);
                DX7Voice mono = null;
                foreach (var v in _voices)
                    if (v.Active && !v.FadingOut && v.Channel == channel) { mono = v; break; }
                if (mono != null)
                {
                    if (anyHeld && !mono.Released)
                    {
                        // Legato: retune without restarting the envelopes.
                        mono.Note = note;
                        mono.PitchNote = note;
                        mono.TargetPitch = note;
                        mono.PortaCoef = porta;
                        if (porta <= 0f) mono.Pitch = note;
                    }
                    else Retrigger(mono, channel, note, velocity, startPitch, porta);
                    ch.LastPitch = note;
                    return;
                }
            }

            var slotV = AllocateVoice(channel);
            Trigger(slotV, channel, note, note, velocity, ch.Compiled, ch.Serial, false, startPitch, porta);
            ch.LastPitch = note;
        }

        private float PortamentoCoef(int channel, out float seconds)
        {
            var state = Channels[channel];
            int time;
            if (state.Controllers[MidiController.Portamento] >= 64)
                time = state.Controllers[MidiController.PortamentoTime] * 99 / 127;
            else time = _ch[channel].Function.PortamentoTime;
            seconds = DX7Tables.PortamentoSeconds(time);
            if (seconds <= 0f) return 0f;
            // The glide covers ~99% of the interval in the given time (time constant = time / 4.6).
            return 1f - (float)Math.Exp(-SubBlock * 4.6 / (seconds * SampleRate));
        }

        private static void PushNote(Channel ch, int note)
        {
            RemoveNote(ch, note);
            if (ch.NoteStackCount == ch.NoteStack.Length)
            {
                Array.Copy(ch.NoteStack, 1, ch.NoteStack, 0, ch.NoteStack.Length - 1);
                ch.NoteStackCount--;
            }
            ch.NoteStack[ch.NoteStackCount++] = note;
        }

        private static void RemoveNote(Channel ch, int note)
        {
            for (var i = 0; i < ch.NoteStackCount; i++)
            {
                if (ch.NoteStack[i] != note) continue;
                for (var j = i; j < ch.NoteStackCount - 1; j++) ch.NoteStack[j] = ch.NoteStack[j + 1];
                ch.NoteStackCount--;
                return;
            }
        }

        /// <inheritdoc />
        protected override void OnNoteOff(int channel, int note, int velocity)
        {
            var ch = _ch[channel];
            if (ch.Function.Mono && !IsDrumChannel(channel))
            {
                RemoveNote(ch, note);
                foreach (var v in _voices)
                {
                    if (!v.Active || v.FadingOut || v.Channel != channel || v.Note != note || v.Released) continue;
                    if (ch.NoteStackCount > 0)
                    {
                        var back = ch.NoteStack[ch.NoteStackCount - 1];
                        v.Note = back;
                        v.PitchNote = back;
                        v.TargetPitch = back;
                        v.PortaCoef = PortamentoCoef(channel, out var t);
                        if (t <= 0f) v.Pitch = back;
                        ch.LastPitch = back;
                    }
                    else Release(v);
                }
                if (ch.NoteStackCount == 0)
                    foreach (var v in _voices)
                        if (v.HasPending && v.PendingChannel == channel && v.PendingNote == note) v.PendingReleased = true;
                return;
            }

            foreach (var v in _voices)
            {
                if (v.HasPending && v.PendingChannel == channel && v.PendingNote == note && !v.PendingIgnoreNoteOff) v.PendingReleased = true;
                if (!v.Active || v.FadingOut || v.Channel != channel || v.Note != note || v.Released || v.IgnoreNoteOff) continue;
                Release(v);
            }
        }

        /// <inheritdoc />
        protected override void OnAllSoundOff(int channel)
        {
            _ch[channel].NoteStackCount = 0;
            foreach (var v in _voices)
            {
                if (v.HasPending && v.PendingChannel == channel) v.HasPending = false;
                if (v.Active && v.Channel == channel) BeginFade(v);
            }
        }

        /// <inheritdoc />
        protected override void OnAllNotesOff(int channel)
        {
            _ch[channel].NoteStackCount = 0;
            foreach (var v in _voices)
                if (v.Active && !v.FadingOut && v.Channel == channel && !v.Released && !v.IgnoreNoteOff) Release(v);
        }

        /// <inheritdoc />
        protected override void OnModeChange(int channel, bool mono) => _ch[channel].Function.Mono = mono;

        // ---- Voice allocation ----------------------------------------------------------------

        private DX7Voice AllocateVoice(int channel)
        {
            // Count this channel's voices (including notes waiting to start).
            var count = 0;
            DX7Voice free = null;
            foreach (var v in _voices)
            {
                if (v.Active && !v.FadingOut && v.Channel == channel) count++;
                else if (v.HasPending && v.PendingChannel == channel) count++;
                if (!v.Active && !v.HasPending && free == null) free = v;
            }

            if (count < _perChannel && free != null) return free;

            // Steal: within the channel if it is at its limit, otherwise globally.
            var limitChannel = count >= _perChannel;
            DX7Voice best = null;
            var bestScore = long.MaxValue;
            foreach (var v in _voices)
            {
                if (v.HasPending) continue;
                if (limitChannel && (!v.Active || v.Channel != channel)) continue;
                // Prefer voices already fading, then released ones, then the oldest.
                long score = v.StartOrder;
                if (v.FadingOut) score -= 3L << 40;
                else if (v.Released) score -= 1L << 40;
                if (score < bestScore) { bestScore = score; best = v; }
            }
            return best ?? free ?? _voices[0];
        }

        private void Trigger(DX7Voice v, int channel, int note, int pitchNote, int velocity, DX7CompiledPatch patch,
            int serial, bool ignoreNoteOff, float startPitch, float porta)
        {
            if (v.Active)
            {
                // Steal: fade the old note out quickly, then start this one.
                v.HasPending = true;
                v.PendingChannel = channel;
                v.PendingNote = note;
                v.PendingPitchNote = pitchNote;
                v.PendingVelocity = velocity;
                v.PendingSerial = serial;
                v.PendingIgnoreNoteOff = ignoreNoteOff;
                v.PendingReleased = false;
                v.PendingStartPitch = startPitch;
                v.PendingPortaCoef = porta;
                v.PendingPatch.CopyFrom(patch);
                if (!v.FadingOut) BeginFade(v);
                return;
            }
            Start(v, channel, note, pitchNote, velocity, patch, serial, ignoreNoteOff, startPitch, porta, true);
        }

        private void BeginFade(DX7Voice v)
        {
            v.FadingOut = true;
        }

        private void Start(DX7Voice v, int channel, int note, int pitchNote, int velocity, DX7CompiledPatch patch,
            int serial, bool ignoreNoteOff, float startPitch, float porta, bool fresh)
        {
            var ch = _ch[channel];
            v.Patch.CopyFrom(patch);
            v.Active = true;
            v.FadingOut = false;
            v.Fade = 1f;
            v.Channel = channel;
            v.Note = note;
            v.PitchNote = pitchNote;
            v.Velocity = velocity;
            v.Released = false;
            v.IgnoreNoteOff = ignoreNoteOff;
            v.StartOrder = ++_order;
            v.Serial = serial;
            v.Pitch = startPitch;
            v.TargetPitch = pitchNote;
            v.PortaCoef = porta;
            v.LfoTime = 0f;
            var p = v.Patch;
            for (var o = 0; o < 6; o++)
            {
                if (fresh)
                {
                    v.EgDb[o] = p.EgTargetDb[o * 4 + 3];
                    v.Gain[o] = 0f;
                    if (!p.OscSync) v.Phase[o] = NextRandom();
                }
                if (p.OscSync) v.Phase[o] = 0u;
                v.Stage[o] = 0;
                v.Holding[o] = false;
            }
            if (fresh || p.OscSync) { v.Fb1 = 0f; v.Fb2 = 0f; }
            UpdateStatic(v);
            v.PegLevel = p.PitchLevel[3];
            v.PegStage = 0;
            v.PegHolding = false;
            if (fresh) { v.GainL = 0f; v.GainR = 0f; }
            if (p.LfoSync && !ignoreNoteOff) { ch.LfoPhase = 0; ch.ShValue = NextBipolar(); }
        }

        private void Retrigger(DX7Voice v, int channel, int note, int velocity, float startPitch, float porta)
        {
            var ch = _ch[channel];
            Start(v, channel, note, note, velocity, ch.Compiled, ch.Serial, false, startPitch, porta, false);
        }

        private void UpdateStatic(DX7Voice v)
        {
            var p = v.Patch;
            for (var o = 0; o < 6; o++)
            {
                v.NoteDb[o] = p.NoteAttenuationDb(o, v.PitchNote, v.Velocity);
                v.RateScaleQ[o] = (float)DX7Tables.RateScalingQ(v.PitchNote, p.RateScaling[o]);
                for (var st = 0; st < 4; st++)
                    v.EgSpeed[o * 4 + st] = (float)DX7Tables.EgDbPerSecond(p.EgQ[o * 4 + st] + v.RateScaleQ[o]);
            }
            v.StaticDirty = false;
        }

        private void Release(DX7Voice v)
        {
            v.Released = true;
            for (var o = 0; o < 6; o++) { v.Stage[o] = 3; v.Holding[o] = false; }
            v.PegStage = 3;
            v.PegHolding = false;
        }

        private uint NextRandom()
        {
            var x = _rng;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            _rng = x;
            return x;
        }

        private float NextBipolar() => (NextRandom() >> 8) * (2f / 16777216f) - 1f;

        // ---- Rendering -----------------------------------------------------------------------

        /// <inheritdoc />
        protected override void RenderVoices(Span<float> left, Span<float> right)
        {
            DrainQueue();
            var total = left.Length;
            for (var pos = 0; pos < total; pos += ChunkFrames)
            {
                var n = Math.Min(ChunkFrames, total - pos);
                Array.Clear(_chunkL, 0, n);
                Array.Clear(_chunkR, 0, n);
                var subBlocks = (n + SubBlock - 1) / SubBlock;
                PrepareChannels(subBlocks);
                foreach (var v in _voices)
                    if (v.Active) RenderVoice(v, n);
                if (VintageMode) ApplyVintage(n);
                for (var i = 0; i < n; i++)
                {
                    left[pos + i] += _chunkL[i];
                    right[pos + i] += _chunkR[i];
                }
            }
        }

        private void PrepareChannels(int subBlocks)
        {
            var dt = (double)SubBlock / SampleRate;
            for (var c = 0; c < ChannelCount; c++)
            {
                var ch = _ch[c];
                var state = Channels[c];
                var f = ch.Function;
                var p = ch.Compiled;

                // Controller contributions (0..1)
                float pm = p.LfoPmd, am = p.LfoAmd, bias = 0f;
                AddController(f.ModWheelAssign, f.ModWheelRange, state.Controllers[MidiController.ModulationWheel], ref pm, ref am, ref bias);
                AddController(f.BreathAssign, f.BreathRange, state.Controllers[MidiController.BreathController], ref pm, ref am, ref bias);
                AddController(f.FootAssign, f.FootRange, state.Controllers[MidiController.FootController], ref pm, ref am, ref bias);
                AddController(f.AftertouchAssign, f.AftertouchRange, state.ChannelPressure, ref pm, ref am, ref bias);
                ch.PmDepth = Math.Min(1f, pm);
                ch.AmDepth = Math.Min(1f, am);
                ch.EgBias = Math.Min(1f, bias);

                var inc = p.LfoHz * dt;
                var wave = p.LfoWave;
                for (var s = 0; s < subBlocks; s++)
                {
                    var ph = ch.LfoPhase;
                    float bip;
                    switch (wave)
                    {
                        case 0: bip = (float)(ph < 0.5 ? 4 * ph - 1 : 3 - 4 * ph); break;   // triangle
                        case 1: bip = (float)(1 - 2 * ph); break;                          // saw down
                        case 2: bip = (float)(2 * ph - 1); break;                          // saw up
                        case 3: bip = ph < 0.5 ? 1f : -1f; break;                          // square
                        case 4: bip = (float)Math.Sin(2 * Math.PI * ph); break;            // sine
                        default: bip = ch.ShValue; break;                                  // sample & hold
                    }
                    ch.LfoPm[s] = bip;
                    ch.LfoAm[s] = 0.5f * (1f - bip); // unipolar 0..1, 0 at the waveform's top
                    ph += inc;
                    if (ph >= 1.0)
                    {
                        ph -= Math.Floor(ph);
                        ch.ShValue = NextBipolar();
                    }
                    ch.LfoPhase = ph;
                }
            }
        }

        private static void AddController(DX7ControllerAssign assign, int range, int value, ref float pm, ref float am, ref float bias)
        {
            if (assign == DX7ControllerAssign.None || range == 0 || value == 0) return;
            var amount = range / 99f * value / 127f;
            if ((assign & DX7ControllerAssign.Pitch) != 0) pm += amount;
            if ((assign & DX7ControllerAssign.Amplitude) != 0) am += amount;
            if ((assign & DX7ControllerAssign.EgBias) != 0) bias += amount;
        }

        private void RenderVoice(DX7Voice v, int frames)
        {
            var sr = SampleRate;
            for (var pos = 0; pos < frames && v.Active; pos += SubBlock)
            {
                var n = Math.Min(SubBlock, frames - pos);
                RenderSubBlock(v, pos, n, pos / SubBlock, sr);
            }
        }

        private void RenderSubBlock(DX7Voice v, int offset, int n, int sb, int sr)
        {
            var p = v.Patch;
            var ch = _ch[v.Channel];
            var state = Channels[v.Channel];
            var dt = (float)n / sr;
            if (v.StaticDirty) UpdateStatic(v);

            // ---- pitch ----
            if (v.PortaCoef > 0f) v.Pitch += (v.TargetPitch - v.Pitch) * v.PortaCoef;
            else v.Pitch = v.TargetPitch;

            var pegSemis = 0f;
            if (p.PitchEgActive) pegSemis = UpdatePitchEg(v, p, dt);

            var drum = v.IgnoreNoteOff;
            float lfoRamp = 1f;
            v.LfoTime += dt;
            if (p.LfoDelay > 0f)
            {
                var fade = 0.25f + p.LfoDelay * 0.5f;
                lfoRamp = (v.LfoTime - p.LfoDelay) / fade;
                if (lfoRamp < 0f) lfoRamp = 0f; else if (lfoRamp > 1f) lfoRamp = 1f;
            }
            var pmSemis = drum ? 0f : ch.LfoPm[sb] * ch.PmDepth * p.PmsSemitones * lfoRamp;
            var amAmount = drum ? 0f : ch.LfoAm[sb] * ch.AmDepth * lfoRamp * DX7Tables.AmpModRangeDb;
            var biasDb = drum ? 0f : ch.EgBias * DX7Tables.AmpModRangeDb;

            var keySemis = v.Pitch + p.Transpose + (drum ? 0f : state.PitchOffsetSemitones + MasterTuneSemitones);
            var semis = (double)keySemis + pegSemis + pmSemis;
            double keyHz;
            if (semis == v.LastPitchSemis) keyHz = v.LastKeyHz;
            else
            {
                keyHz = 440.0 * Math.Pow(2.0, (semis - 69.0) / 12.0);
                v.LastPitchSemis = semis;
                v.LastKeyHz = keyHz;
            }
            var fixedMul = pegSemis != 0f || pmSemis != 0f ? Math.Pow(2.0, (pegSemis + pmSemis) / 12.0) : 1.0;
            var phaseScale = 4294967296.0 / sr;
            var nyquist = sr * 0.5;
            for (var o = 0; o < 6; o++)
            {
                var hz = p.Fixed[o] ? p.FreqFactor[o] * fixedMul : keyHz * p.FreqFactor[o];
                if (hz >= nyquist) hz = nyquist - 1.0; // keep the accumulator sane; hardware aliases too
                _inc[o] = (uint)(long)(hz * phaseScale);
            }

            // ---- envelopes ----
            var allCarriersDone = true;
            var enable = p.OperatorEnable;
            for (var o = 0; o < 6; o++)
            {
                var eg = UpdateEnvelope(v, p, o, dt);
                var baseDb = eg + v.NoteDb[o];
                var ams = p.AmsScale[o];
                var db = baseDb + (ams > 0f ? (amAmount + biasDb) * ams : 0f);
                var on = (enable & (1 << (5 - o))) != 0;
                _gainTarget[o] = on ? DX7Tables.DbToGain(db) : 0f;
                if ((p.CarrierMask & (1 << o)) != 0 && on && allCarriersDone)
                {
                    if (DX7Tables.DbToGain(baseDb) > SilenceGain || !EnvelopeCanOnlyFall(v, p, o)) allCarriersDone = false;
                }
            }

            // ---- operators ----
            var inv = 1f / n;
            var alg = p.Algorithm;
            var loop = alg == 3 || alg == 5; // algorithms 4 and 6: multi-operator feedback loops
            if (loop) RenderLoop(v, p, n, alg == 3 ? 3 : 4);
            for (var o = 5; o >= 0; o--)
            {
                if (loop && o >= (alg == 3 ? 3 : 4)) continue;
                var g0 = v.Gain[o];
                var g1 = _gainTarget[o];
                var dg = (g1 - g0) * inv;
                var outBuf = _opOut[o];
                if (g0 == 0f && g1 == 0f)
                {
                    Array.Clear(outBuf, 0, n);
                    v.Phase[o] += (uint)(_inc[o] * (uint)n);
                    if (o == p.FeedbackTarget) { v.Fb1 = 0f; v.Fb2 = 0f; }
                }
                else
                {
                    var mask = p.ModMask[o];
                    if (o == p.FeedbackTarget && p.FeedbackScale > 0f && mask == 0)
                        RenderFeedback(ref v.Phase[o], _inc[o], g0, dg, ref v.Fb1, ref v.Fb2, p.FeedbackScale * 4294967296f, outBuf, n);
                    else if (mask == 0)
                        RenderPlain(ref v.Phase[o], _inc[o], g0, dg, outBuf, n);
                    else
                    {
                        float[] mod;
                        if ((mask & (mask - 1)) == 0) mod = _opOut[Log2(mask)];
                        else
                        {
                            mod = _modSum;
                            Array.Clear(mod, 0, n);
                            for (var m = 0; m < 6; m++)
                            {
                                if ((mask & (1 << m)) == 0) continue;
                                var src = _opOut[m];
                                for (var i = 0; i < n; i++) mod[i] += src[i];
                            }
                        }
                        RenderModulated(ref v.Phase[o], _inc[o], g0, dg, mod, outBuf, n);
                    }
                }
                v.Gain[o] = g1;
            }

            // ---- carriers → voice output ----
            Array.Clear(_mix, 0, n);
            var cm = p.CarrierMask;
            for (var o = 0; o < 6; o++)
            {
                if ((cm & (1 << o)) == 0) continue;
                var src = _opOut[o];
                for (var i = 0; i < n; i++) _mix[i] += src[i];
            }

            var fade0 = v.Fade;
            var fade1 = fade0;
            if (v.FadingOut)
            {
                fade1 = fade0 - 1f / FadeSubBlocks;
                if (fade1 < 0f) fade1 = 0f;
                v.Fade = fade1;
            }
            state.GetPanGains(0f, out var pl, out var pr);
            var cg = state.Gain * VoiceOutputGain * p.CarrierGain;
            var tl = cg * pl * fade1;
            var tr = cg * pr * fade1;
            var gl = v.GainL;
            var gr = v.GainR;
            var dl = (tl - gl) * inv;
            var dr = (tr - gr) * inv;
            for (var i = 0; i < n; i++)
            {
                var s = _mix[i];
                _chunkL[offset + i] += s * gl;
                _chunkR[offset + i] += s * gr;
                gl += dl;
                gr += dr;
            }
            v.GainL = tl;
            v.GainR = tr;

            // Ends the voice (and starts a note waiting for it) when the steal fade is over or the
            // carriers have gone silent for good.
            if ((v.FadingOut && fade1 <= 0f) || allCarriersDone) FinishFade(v);
        }

        private void FinishFade(DX7Voice v)
        {
            v.Active = false;
            v.FadingOut = false;
            if (!v.HasPending) return;
            v.HasPending = false;
            Start(v, v.PendingChannel, v.PendingNote, v.PendingPitchNote, v.PendingVelocity, v.PendingPatch,
                v.PendingSerial, v.PendingIgnoreNoteOff, v.PendingStartPitch, v.PendingPortaCoef, true);
            if (v.PendingReleased) Release(v);
        }

        private static int Log2(int powerOfTwo)
        {
            var r = 0;
            while ((powerOfTwo >>= 1) != 0) r++;
            return r;
        }

        /// <summary>True if the operator's remaining envelope segments can only get quieter.</summary>
        private static bool EnvelopeCanOnlyFall(DX7Voice v, DX7CompiledPatch p, int o)
        {
            var cur = v.EgDb[o] - 0.01f;
            var stage = v.Stage[o];
            if (stage < 3)
            {
                for (var s = stage; s < 3; s++) if (p.EgTargetDb[o * 4 + s] < cur) return false;
            }
            return p.EgTargetDb[o * 4 + 3] >= cur;
        }

        /// <summary>Advances one operator envelope by <paramref name="dt"/> seconds; returns its attenuation in dB.</summary>
        private static float UpdateEnvelope(DX7Voice v, DX7CompiledPatch p, int o, float dt)
        {
            var att = v.EgDb[o];
            if (v.Holding[o]) return att;
            var stage = v.Stage[o];
            var remaining = dt;
            // A segment can finish mid-block; carry the leftover time into the next one.
            for (var guard = 0; guard < 4 && remaining > 0f; guard++)
            {
                var target = p.EgTargetDb[o * 4 + stage];
                var speed = v.EgSpeed[o * 4 + stage];
                if (att > target)
                {
                    // Rising: the hardware attack runs faster the quieter the level (exponential in dB).
                    if (att > DX7Tables.AttackJumpDb) att = DX7Tables.AttackJumpDb;
                    const float c = DX7Tables.AttackCurveDb;
                    var x0 = 1f + att / c;
                    var xt = 1f + target / c;
                    var k = speed / c;
                    var x1 = x0 * (float)Math.Exp(-k * remaining);
                    if (x1 > xt) { att = (x1 - 1f) * c; remaining = 0f; break; }
                    // reached the target: time used = ln(x0/xt)/k
                    remaining -= (float)Math.Log(x0 / xt) / k;
                    att = target;
                }
                else if (att < target)
                {
                    var a1 = att + speed * remaining;
                    if (a1 < target) { att = a1; remaining = 0f; break; }
                    remaining -= (target - att) / speed;
                    att = target;
                }
                // Target reached: advance.
                if (stage == 2 || stage == 3) { v.Holding[o] = true; break; }
                stage++;
            }
            v.Stage[o] = stage;
            v.EgDb[o] = att;
            return att;
        }

        private static float UpdatePitchEg(DX7Voice v, DX7CompiledPatch p, float dt)
        {
            if (!v.PegHolding)
            {
                var remaining = dt;
                for (var guard = 0; guard < 4 && remaining > 0f; guard++)
                {
                    var target = p.PitchLevel[v.PegStage];
                    var speed = p.PitchSpeed[v.PegStage];
                    var dist = target - v.PegLevel;
                    var step = speed * remaining;
                    if (Math.Abs(dist) > step)
                    {
                        v.PegLevel += dist > 0 ? step : -step;
                        break;
                    }
                    remaining -= Math.Abs(dist) / speed;
                    v.PegLevel = target;
                    if (v.PegStage >= 2) { v.PegHolding = true; break; }
                    v.PegStage++;
                }
            }
            return DX7Tables.PitchEgSemitones(v.PegLevel);
        }

        // ---- Operator kernels ----------------------------------------------------------------

        private static void RenderPlain(ref uint phase, uint inc, float g, float dg, float[] output, int n)
        {
            var sine = DX7Tables.Sine;
            var ph = phase;
            for (var i = 0; i < n; i++)
            {
                output[i] = sine[(int)((ph + DX7Tables.SineHalfStep) >> DX7Tables.SineShift)] * g;
                g += dg;
                ph += inc;
            }
            phase = ph;
        }

        private static void RenderModulated(ref uint phase, uint inc, float g, float dg, float[] mod, float[] output, int n)
        {
            var sine = DX7Tables.Sine;
            var ph = phase;
            for (var i = 0; i < n; i++)
            {
                var p = ph + (uint)(long)(mod[i] * ModulationScale) + DX7Tables.SineHalfStep;
                output[i] = sine[(int)(p >> DX7Tables.SineShift)] * g;
                g += dg;
                ph += inc;
            }
            phase = ph;
        }

        private static void RenderFeedback(ref uint phase, uint inc, float g, float dg, ref float y1, ref float y2, float fbScale, float[] output, int n)
        {
            var sine = DX7Tables.Sine;
            var ph = phase;
            var a1 = y1;
            var a2 = y2;
            for (var i = 0; i < n; i++)
            {
                var p = ph + (uint)(long)((a1 + a2) * fbScale) + DX7Tables.SineHalfStep;
                var y = sine[(int)(p >> DX7Tables.SineShift)] * g;
                output[i] = y;
                a2 = a1;
                a1 = y;
                g += dg;
                ph += inc;
            }
            // Flush denormals in the feedback path.
            if (Math.Abs(a1) < 1e-20f) a1 = 0f;
            if (Math.Abs(a2) < 1e-20f) a2 = 0f;
            y1 = a1;
            y2 = a2;
            phase = ph;
        }

        /// <summary>
        /// Algorithms 4 and 6: OP6 is fed back from OP4 (chain 6→5→4) or OP5 (chain 6→5), so these
        /// operators are rendered sample by sample together.
        /// </summary>
        private void RenderLoop(DX7Voice v, DX7CompiledPatch p, int n, int lowest)
        {
            var sine = DX7Tables.Sine;
            var inv = 1f / n;
            var fbScale = p.FeedbackScale * 4294967296f;
            float g6 = v.Gain[5], g5 = v.Gain[4], g4 = v.Gain[3];
            float d6 = (_gainTarget[5] - g6) * inv, d5 = (_gainTarget[4] - g5) * inv, d4 = (_gainTarget[3] - g4) * inv;
            uint p6 = v.Phase[5], p5 = v.Phase[4], p4 = v.Phase[3];
            uint i6 = _inc[5], i5 = _inc[4], i4 = _inc[3];
            var o6 = _opOut[5];
            var o5 = _opOut[4];
            var o4 = _opOut[3];
            var a1 = v.Fb1;
            var a2 = v.Fb2;
            const uint half = DX7Tables.SineHalfStep;
            const int shift = DX7Tables.SineShift;
            for (var i = 0; i < n; i++)
            {
                var y6 = sine[(int)((p6 + (uint)(long)((a1 + a2) * fbScale) + half) >> shift)] * g6;
                o6[i] = y6;

                var y5 = sine[(int)((p5 + (uint)(long)(y6 * ModulationScale) + half) >> shift)] * g5;
                o5[i] = y5;

                var last = y5;
                if (lowest == 3)
                {
                    var y4 = sine[(int)((p4 + (uint)(long)(y5 * ModulationScale) + half) >> shift)] * g4;
                    o4[i] = y4;
                    last = y4;
                    p4 += i4;
                    g4 += d4;
                }
                a2 = a1;
                a1 = last;
                p6 += i6; p5 += i5;
                g6 += d6; g5 += d5;
            }
            if (Math.Abs(a1) < 1e-20f) a1 = 0f;
            if (Math.Abs(a2) < 1e-20f) a2 = 0f;
            v.Fb1 = a1; v.Fb2 = a2;
            v.Phase[5] = p6; v.Phase[4] = p5;
            v.Gain[5] = _gainTarget[5]; v.Gain[4] = _gainTarget[4];
            if (lowest == 3) { v.Phase[3] = p4; v.Gain[3] = _gainTarget[3]; }
        }

        // ---- Vintage output stage ------------------------------------------------------------

        private void ApplyVintage(int n)
        {
            var seed = _noiseSeed;
            for (var i = 0; i < n; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                var noise = ((seed >> 9) * (1f / 8388608f) - 1f) * 3e-5f;
                _chunkL[i] = _vintageL.Process(QuantizeDac(_chunkL[i]) + noise);
                seed = seed * 1664525u + 1013904223u;
                noise = ((seed >> 9) * (1f / 8388608f) - 1f) * 3e-5f;
                _chunkR[i] = _vintageR.Process(QuantizeDac(_chunkR[i]) + noise);
            }
            _noiseSeed = seed;
        }

        /// <summary>A 12-bit DAC with a 3-bit gain-ranging exponent, as used by the DX7's output stage.</summary>
        private static float QuantizeDac(float x)
        {
            var a = Math.Abs(x);
            var step = 1f / 2048f;
            for (var e = 0; e < 7 && a < 0.5f; e++) { a *= 2f; step *= 0.5f; }
            return (float)Math.Round(x / step) * step;
        }
    }
}
