// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synthesis;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>One sounding note: up to four partials in two pairs.</summary>
    internal sealed class LaNote
    {
        public bool Active;
        public int Part;
        public int Key;
        public long Age;
        public bool Releasing;
        public bool IgnoreNoteOff;
        public bool Reverb;
        public bool OwnPan;
        public float PanL, PanR;
        public float LevelGain;
        public float GainPrev;
        public MT32PairMix Mix12, Mix34;
        public int Mask;
        public readonly LaPartial[] Partials = new LaPartial[4];

        public int PlayingPartials
        {
            get
            {
                var c = 0;
                for (var i = 0; i < 4; i++) if (Partials[i] != null && Partials[i].State == LaPartial.StatePlaying) c++;
                return c;
            }
        }
    }

    /// <summary>Receives an RQ1 reply (a complete DT1 message) on the audio thread. Do not keep the span.</summary>
    public delegate void MT32SysExReplyHandler(ReadOnlySpan<byte> message);

    /// <summary>
    /// A Roland MT-32-style Linear Arithmetic (LA) synthesizer: 8 melodic parts and a rhythm part,
    /// timbres of up to four partials arranged as two pairs with 13 structures (synth, PCM and ring
    /// modulation), a 32-partial limit with per-part partial reserve, the MT-32 SysEx address map
    /// (timbre uploads, patch and rhythm setup, system area, LCD messages), four reverb modes and a
    /// 20-character LCD. All sounds — the 128 presets, rhythm timbres and the PCM bank — are original
    /// designs; no ROM data is used.
    /// <para>
    /// Threading follows <see cref="ISynthesizer"/>: MIDI, SysEx and Render on one thread. From other
    /// threads use <see cref="EnqueueSysEx"/>, and read <see cref="DisplayText"/>,
    /// <see cref="DisplayChangeCount"/>, <see cref="GetPartActivity"/> and <see cref="TryDequeueReply"/>.
    /// </para>
    /// </summary>
    public sealed class MT32Synthesizer : SynthesizerBase, ISynthesizer
    {
        /// <summary>Number of parts (8 melodic + rhythm).</summary>
        public const int PartCount = 9;
        /// <summary>Index of the rhythm part.</summary>
        public const int RhythmPart = 8;
        /// <summary>The hardware partial limit.</summary>
        public const int HardwarePartialLimit = 32;
        /// <summary>The partial count available when the limit is lifted.</summary>
        public const int UnlimitedPartialCount = 256;

        private const int PoolSize = UnlimitedPartialCount + 32;
        private const float PartialScale = 0.45f;
        private const int ReplySlots = 64;
        private const int ReplyChunk = 256;
        private const int ReplySlotSize = ReplyChunk + 10;

        private readonly MT32Memory _mem = new MT32Memory();
        private readonly MT32Lcd _lcd = new MT32Lcd();
        private readonly ConcurrentQueue<byte[]> _inbox = new ConcurrentQueue<byte[]>();
        private readonly ConcurrentQueue<MidiMessage> _midiInbox = new ConcurrentQueue<MidiMessage>();
        private readonly int[] _partUsage = new int[PartCount];
        private readonly int[] _partChannel = new int[PartCount];
        private readonly float[] _partGain = new float[PartCount];
        private readonly float[] _partPanL = new float[PartCount], _partPanR = new float[PartCount];
        private readonly float[] _activity = new float[PartCount];
        private readonly bool[] _held = new bool[PartCount];
        private readonly LaPartControls[] _controls = new LaPartControls[PartCount];
        private readonly byte[] _replySlots = new byte[ReplySlots * ReplySlotSize];
        private readonly int[] _replyLengths = new int[ReplySlots];
        private readonly byte[] _replyBuffer = new byte[ReplySlotSize];
        private int _replyWrite, _replyRead;

        private MT32PcmBank _bank;
        private LaPartial[] _partials;
        private LaPartial[] _freeStack;
        private int _freeCount;
        private LaNote[] _notes;
        private int _playing;
        private long _age;
        private MT32Reverb _reverb;
        private float[] _dryL, _dryR, _wetL, _wetR, _mixL, _mixR;
        private float _masterGain = 1f;
        private float _tuneSemis;
        private int _sysExCount, _checksumErrors, _droppedNotes;

        // Settings (applied on every reset)
        private bool _partialLimitEnabled = true;
        private MT32ChannelMapping _channelMapping = MT32ChannelMapping.Standard;
        private string _powerUpMessage = MT32Lcd.DefaultPowerUpMessage;

        /// <summary>Creates the synthesizer. Call <see cref="ISynthesizer.Initialize"/> before use.</summary>
        public MT32Synthesizer()
        {
            for (var i = 0; i < PartCount; i++) _controls[i] = new LaPartControls();
        }

        /// <summary>
        /// Generates the shared PCM bank, presets and rhythm timbres now (about 0.1–0.3 s the first time,
        /// instant afterwards). Thread-safe; call it during loading (or from a worker thread) so that
        /// <see cref="ISynthesizer.Initialize"/> never does the work on the audio thread.
        /// </summary>
        public static void WarmUp()
        {
            _ = MT32PcmBank.Shared;
            MT32Presets.GetPresetBytes(0);
            MT32RhythmBank.GetTimbreBytes(0);
        }

        /// <inheritdoc />
        public override string Name => "MT-32 LA";

        /// <summary>Number of partials currently sounding (not counting the few that are fading out after being stolen).</summary>
        public override int ActiveVoiceCount => _playing;

        /// <summary>Number of partials currently sounding (same as <see cref="ActiveVoiceCount"/>).</summary>
        public int ActivePartialCount => _playing;

        /// <summary>Number of notes currently sounding.</summary>
        public int ActiveNoteCount
        {
            get { var c = 0; if (_notes != null) foreach (var n in _notes) if (n.Active) c++; return c; }
        }

        /// <summary>Partials currently used by part 0–8.</summary>
        public int GetPartPartialCount(int part) => _partUsage[part];

        /// <summary>Notes dropped since the last reset because no partials were available.</summary>
        public int DroppedNoteCount => _droppedNotes;

        /// <summary>SysEx messages addressed to this unit since the last reset.</summary>
        public int SysExCount => _sysExCount;

        /// <summary>SysEx messages rejected because of a bad checksum since the last reset.</summary>
        public int ChecksumErrorCount => _checksumErrors;

        /// <summary>The raw parameter memory (audio-thread owned; see <see cref="MT32Memory"/>).</summary>
        public MT32Memory Memory => _mem;

        /// <summary>The LCD (thread-safe readers).</summary>
        public MT32Lcd Lcd => _lcd;

        /// <summary>The 20-character LCD text. Safe from any thread; allocates only when the text changed.</summary>
        public string DisplayText => _lcd.Text;

        /// <summary>Incremented whenever <see cref="DisplayText"/> changes. Safe from any thread.</summary>
        public int DisplayChangeCount => _lcd.ChangeCount;

        /// <summary>
        /// Activity of part 0–8 (8 = rhythm) from 0 to 1, like the part indicators on the unit's display: 1 when
        /// the part receives a note and while it holds one (key down or sustain pedal), decaying over ~150 ms once
        /// its notes are released. Parts are zero-based: part 0 is "Part 1" (MIDI channel 2 in the standard
        /// mapping). Safe from any thread.
        /// </summary>
        public float GetPartActivity(int part) => Volatile.Read(ref _activity[part]);

        /// <summary>The SysEx device ID this unit answers to (default 0x10).</summary>
        public byte DeviceId { get; set; } = MT32Address.DefaultDeviceId;

        /// <summary>If true, Roland MT-32 SysEx is accepted for any device ID. Default false.</summary>
        public bool AcceptAnyDeviceId { get; set; }

        /// <summary>
        /// If true, CC 10 uses the General MIDI direction (0 = left). By default CC 10 maps straight onto
        /// the MT-32 panpot (0–14 from right to left), so 0 = right, as on the original unit.
        /// </summary>
        public bool GmPanDirection { get; set; }

        /// <summary>
        /// If true, program changes are General MIDI program numbers, translated to the closest MT-32
        /// preset with <see cref="MT32Presets.GmToMT32"/> (handy for GM files; combine with the
        /// alternate channel mapping). Default false: program n selects patch n, as on the MT-32.
        /// </summary>
        public bool TranslateGmPrograms { get; set; }

        /// <summary>
        /// SysEx messages (complete F0…F7) sent automatically after every reset, like the MT-32 setup a
        /// game uploads at start-up. Set before <see cref="ISynthesizer.Initialize"/>.
        /// </summary>
        public List<byte[]> StartupMessages { get; } = new List<byte[]>();

        /// <summary>Optional callback that receives RQ1 replies on the audio thread (in addition to the reply queue).</summary>
        public MT32SysExReplyHandler ReplyHandler { get; set; }

        /// <summary>The power-up message shown after a reset (max 20 characters).</summary>
        public string PowerUpMessage
        {
            get => _powerUpMessage;
            set { _powerUpMessage = string.IsNullOrEmpty(value) ? MT32Lcd.DefaultPowerUpMessage : value; _lcd.SetPowerUpMessage(_powerUpMessage); }
        }

        /// <summary>
        /// True (default) to enforce the 32-partial limit with partial reserve and note stealing, so
        /// dense music drops notes like the real unit; false lifts the limit to 256 partials.
        /// </summary>
        public bool PartialLimitEnabled
        {
            get => _partialLimitEnabled;
            set => _partialLimitEnabled = value;
        }

        /// <summary>The partial limit currently in effect.</summary>
        public int PartialLimit => _partialLimitEnabled ? HardwarePartialLimit : UnlimitedPartialCount;

        /// <summary>
        /// The MIDI channel mapping. Setting it writes the system area's channel assignments (also
        /// re-applied on reset). Call from the audio thread or before initialisation.
        /// </summary>
        public MT32ChannelMapping ChannelMapping
        {
            get => _channelMapping;
            set
            {
                _channelMapping = value;
                (value == MT32ChannelMapping.Alternate ? MT32Memory.AlternateChannels : MT32Memory.StandardChannels)
                    .CopyTo(_mem.System, MT32SystemOffset.MidiChannel);
                RefreshChannels();
            }
        }

        /// <summary>The reverb mode applied at reset (games usually override it with SysEx).</summary>
        public MT32ReverbMode DefaultReverbMode { get; set; } = MT32ReverbMode.Room;
        /// <summary>The reverb time 0–7 applied at reset.</summary>
        public int DefaultReverbTime { get; set; } = 5;
        /// <summary>The reverb level 0–7 applied at reset.</summary>
        public int DefaultReverbLevel { get; set; } = 3;
        /// <summary>The master volume 0–100 applied at reset.</summary>
        public int DefaultMasterLevel { get; set; } = 100;

        /// <summary>The current reverb mode (system area).</summary>
        public MT32ReverbMode ReverbMode => (MT32ReverbMode)(_mem.System[MT32SystemOffset.ReverbMode] & 3);
        /// <summary>The current reverb time 0–7 (system area).</summary>
        public int ReverbTime => Math.Min(7, (int)_mem.System[MT32SystemOffset.ReverbTime]);
        /// <summary>The current reverb level 0–7 (system area).</summary>
        public int ReverbLevel => Math.Min(7, (int)_mem.System[MT32SystemOffset.ReverbLevel]);
        /// <summary>The current master volume 0–100 (system area).</summary>
        public int MasterLevel => Math.Min(100, (int)_mem.System[MT32SystemOffset.MasterVolume]);

        /// <summary>The MIDI channel (0–15, or −1 if off) part 0–8 listens on.</summary>
        public int GetPartChannel(int part) => _partChannel[part];

        /// <summary>The program (patch number) last selected on part 0–7, or −1 if its patch temp was edited directly.</summary>
        public int GetPartProgram(int part) => _partProgram[part];
        private readonly int[] _partProgram = new int[PartCount];

        /// <summary>The name of the timbre in part 0–7's timbre temp area ("Rhythm" for part 8). Allocates.</summary>
        public string GetPartTimbreName(int part) =>
            part == RhythmPart ? "Rhythm" : MT32Timbre.ReadName(_mem.GetTimbreTemp(part));

        /// <summary>
        /// Queues a SysEx message (complete F0…F7) to be processed at the start of the next render.
        /// Thread-safe: use this from the main thread (UI, game code) while audio is running.
        /// </summary>
        public void EnqueueSysEx(byte[] message)
        {
            if (message != null && message.Length > 0) _inbox.Enqueue(message);
        }

        /// <summary>
        /// Queues a short MIDI message to be processed at the start of the next render (after queued SysEx).
        /// Thread-safe: lets UI or editor code audition notes on a synth that is running on the audio thread.
        /// </summary>
        public void EnqueueMidi(MidiMessage message) => _midiInbox.Enqueue(message);

        /// <summary>
        /// Dequeues the next RQ1 reply (a complete DT1 message). Thread-safe for a single reader;
        /// allocates the returned array. Replies beyond the 64-message queue are dropped.
        /// </summary>
        public bool TryDequeueReply(out byte[] message)
        {
            var r = Volatile.Read(ref _replyRead);
            if (r == Volatile.Read(ref _replyWrite)) { message = null; return false; }
            var slot = r % ReplySlots;
            message = new byte[_replyLengths[slot]];
            Array.Copy(_replySlots, slot * ReplySlotSize, message, 0, message.Length);
            Volatile.Write(ref _replyRead, r + 1);
            return true;
        }

        /// <summary>Reads parameter memory at a packed address (see <see cref="MT32Address"/>). Returns bytes read.</summary>
        public int ReadMemory(int address, Span<byte> dest) => _mem.Read(address, dest);

        /// <summary>
        /// Writes parameter memory exactly like a DT1 message (with all side effects: timbre reloads,
        /// display, reverb, channels). Audio thread only (or before rendering starts).
        /// </summary>
        public void WriteMemory(int address, ReadOnlySpan<byte> data) => ApplyDataSet(address, data);

        /// <summary>Shows a message on the LCD (as a display-area write). Audio thread only; use <see cref="EnqueueSysEx"/> with <see cref="MT32SysEx.DisplayMessage"/> from other threads.</summary>
        public void ShowMessage(string text)
        {
            var b = new byte[MT32Lcd.Width];
            for (var i = 0; i < b.Length; i++) b[i] = (byte)(text != null && i < text.Length && text[i] >= 32 && text[i] < 127 ? text[i] : ' ');
            ApplyDataSet(MT32Address.Display, b);
        }

        // ---- Lifecycle ------------------------------------------------------------------------------

        /// <inheritdoc />
        protected override void OnInitialize(int sampleRate)
        {
            _bank = MT32PcmBank.Shared;
            _partials = new LaPartial[PoolSize];
            _freeStack = new LaPartial[PoolSize];
            _notes = new LaNote[PoolSize];
            for (var i = 0; i < PoolSize; i++)
            {
                _partials[i] = new LaPartial();
                _partials[i].Initialize(sampleRate);
                _notes[i] = new LaNote();
            }
            _reverb = new MT32Reverb(sampleRate);
            _dryL = new float[LaPartial.MaxBlock];
            _dryR = new float[LaPartial.MaxBlock];
            _wetL = new float[LaPartial.MaxBlock];
            _wetR = new float[LaPartial.MaxBlock];
            _mixL = new float[LaPartial.MaxBlock];
            _mixR = new float[LaPartial.MaxBlock];
            _lcd.SetSampleRate(sampleRate);
        }

        /// <inheritdoc />
        protected override void OnReset()
        {
            if (_partials == null) return;
            ResetAllParameters();
            _sysExCount = 0;
            _checksumErrors = 0;
            _droppedNotes = 0;

            // Replay the start-up setup, as a game would after power-on. (Handled directly, so a reset
            // message inside the setup only restores defaults and cannot recurse into this method.)
            foreach (var m in StartupMessages) if (m != null) HandleSysEx(m);
        }

        /// <summary>Power-on state: memory defaults plus this instance's settings, voices silenced, LCD power-up.</summary>
        private void ResetAllParameters()
        {
            KillAll();
            _mem.InitializeDefaults();
            (_channelMapping == MT32ChannelMapping.Alternate ? MT32Memory.AlternateChannels : MT32Memory.StandardChannels)
                .CopyTo(_mem.System, MT32SystemOffset.MidiChannel);
            _mem.System[MT32SystemOffset.ReverbMode] = (byte)((int)DefaultReverbMode & 3);
            _mem.System[MT32SystemOffset.ReverbTime] = (byte)Math.Max(0, Math.Min(7, DefaultReverbTime));
            _mem.System[MT32SystemOffset.ReverbLevel] = (byte)Math.Max(0, Math.Min(7, DefaultReverbLevel));
            _mem.System[MT32SystemOffset.MasterVolume] = (byte)Math.Max(0, Math.Min(100, DefaultMasterLevel));
            for (var p = 0; p < 8; p++) _partProgram[p] = MT32Memory.DefaultPrograms[p];
            _partProgram[RhythmPart] = -1;
            _reverb.Clear();
            ApplySystem();
            for (var i = 0; i < PartCount; i++) _activity[i] = 0f;
            _lcd.SetPowerUpMessage(_powerUpMessage);
            _lcd.ShowPowerUp();
        }

        private void KillAll()
        {
            _freeCount = 0;
            for (var i = 0; i < PoolSize; i++)
            {
                _partials[i].Kill();
                _freeStack[_freeCount++] = _partials[PoolSize - 1 - i];
                var n = _notes[i];
                n.Active = false;
                for (var k = 0; k < 4; k++) n.Partials[k] = null;
            }
            _playing = 0;
            Array.Clear(_partUsage, 0, PartCount);
        }

        private void ApplySystem()
        {
            var s = _mem.System;
            _reverb.Set((MT32ReverbMode)(s[MT32SystemOffset.ReverbMode] & 3), s[MT32SystemOffset.ReverbTime], s[MT32SystemOffset.ReverbLevel]);
            var mv = Math.Min(100, (int)s[MT32SystemOffset.MasterVolume]) / 100f;
            _masterGain = mv * mv;
            _lcd.SetMasterVolume(Math.Min(100, (int)s[MT32SystemOffset.MasterVolume]));
            _tuneSemis = (Math.Min(127, (int)s[MT32SystemOffset.MasterTune]) - 64) * (100f / 128f) / 100f;
            RefreshChannels();
        }

        private void RefreshChannels()
        {
            for (var p = 0; p < PartCount; p++)
            {
                var c = _mem.System[MT32SystemOffset.MidiChannel + p];
                _partChannel[p] = c < 16 ? c : -1;
            }
        }

        // ---- MIDI -----------------------------------------------------------------------------------

        /// <inheritdoc />
        protected override void OnNoteOn(int channel, int note, int velocity)
        {
            for (var p = 0; p < PartCount; p++)
                if (_partChannel[p] == channel) NoteOnPart(p, note, velocity);
        }

        /// <inheritdoc />
        protected override void OnNoteOff(int channel, int note, int velocity)
        {
            for (var p = 0; p < PartCount; p++)
            {
                if (_partChannel[p] != channel) continue;
                foreach (var n in _notes)
                    if (n.Active && n.Part == p && n.Key == note && !n.Releasing && !n.IgnoreNoteOff) ReleaseNote(n);
            }
        }

        /// <inheritdoc />
        protected override void OnAllNotesOff(int channel)
        {
            for (var p = 0; p < PartCount; p++)
            {
                if (_partChannel[p] != channel) continue;
                foreach (var n in _notes)
                    if (n.Active && n.Part == p && !n.Releasing && !n.IgnoreNoteOff) ReleaseNote(n);
            }
        }

        /// <inheritdoc />
        protected override void OnAllSoundOff(int channel)
        {
            for (var p = 0; p < PartCount; p++)
            {
                if (_partChannel[p] != channel) continue;
                foreach (var n in _notes) if (n.Active && n.Part == p) AbortNote(n);
            }
        }

        /// <inheritdoc />
        protected override void OnControlChange(int channel, int controller, int value)
        {
            for (var p = 0; p < PartCount; p++)
            {
                if (_partChannel[p] != channel) continue;
                var o = p * MT32Address.PatchTempSize;
                switch (controller)
                {
                    case MidiController.Volume:
                        _mem.PatchTemp[o + MT32PatchOffset.OutputLevel] = (byte)((value * 100 + 63) / 127);
                        break;
                    case MidiController.Pan:
                        var pan = (value * 14 + 63) / 127;
                        _mem.PatchTemp[o + MT32PatchOffset.Panpot] = (byte)(GmPanDirection ? 14 - pan : pan);
                        break;
                }
            }
        }

        /// <inheritdoc />
        protected override void OnProgramChange(int channel, int program)
        {
            if (TranslateGmPrograms) program = MT32Presets.GmToMT32[program & 127];
            for (var p = 0; p < RhythmPart; p++)
            {
                if (_partChannel[p] != channel) continue;
                _mem.GetPatch(program & 127).CopyTo(_mem.GetPatchTemp(p));
                _mem.LoadTimbreTemp(p);
                _partProgram[p] = program & 127;
                _activity[p] = Math.Max(_activity[p], 0.5f);
            }
        }

        private void NoteOnPart(int part, int key, int velocity)
        {
            ReadOnlySpan<byte> timbre;
            var pitchKey = key;
            float fine = 0f, levelGain = 1f, panL = 0f, panR = 0f;
            bool reverb, ownPan = false;
            if (part == RhythmPart)
            {
                if (key < MT32Address.RhythmFirstKey || key >= MT32Address.RhythmFirstKey + MT32Address.RhythmKeyCount) return;
                var rk = _mem.GetRhythmKey(key);
                var lvl = Math.Min(100, (int)rk[1]);
                if (lvl == 0) return;
                timbre = _mem.GetRhythmTimbre(rk[0] & 127);
                levelGain = lvl / 100f;
                levelGain *= levelGain;
                PanGains(Math.Min(14, (int)rk[2]), out panL, out panR);
                ownPan = true;
                reverb = rk[3] != 0;
                // Re-striking a drum cuts its previous hit (short fade), so fast repeats do not pile up partials.
                foreach (var n in _notes)
                    if (n.Active && n.Part == RhythmPart && n.Key == key) AbortNote(n);
            }
            else
            {
                var pt = _mem.GetPatchTemp(part);
                timbre = _mem.GetTimbreTemp(part);
                pitchKey = key + Math.Min(48, (int)pt[MT32PatchOffset.KeyShift]) - 24;
                fine = Math.Min(100, (int)pt[MT32PatchOffset.FineTune]) - 50;
                reverb = pt[MT32PatchOffset.ReverbSwitch] != 0;
                var assign = pt[MT32PatchOffset.AssignMode] & 3;
                if (assign <= 1)
                {
                    // Single assign: a key that is still sounding is retriggered (released, or cut in POLY 2).
                    foreach (var n in _notes)
                    {
                        if (!n.Active || n.Part != part || n.Key != key) continue;
                        if (assign == 0) { if (!n.Releasing) ReleaseNote(n); }
                        else AbortNote(n);
                    }
                }
            }

            var mask = timbre[MT32TimbreOffset.PartialMute] & 15;
            var needed = ((mask >> 0) & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1) + ((mask >> 3) & 1);
            if (needed == 0) return;
            _activity[part] = 1f;
            if (!EnsurePartials(part, needed)) { _droppedNotes++; return; }

            var note = AcquireNote();
            if (note == null) { _droppedNotes++; return; }
            var noSustain = timbre[MT32TimbreOffset.EnvMode] != 0;
            int s12 = Math.Min(12, (int)timbre[MT32TimbreOffset.Structure12]), s34 = Math.Min(12, (int)timbre[MT32TimbreOffset.Structure34]);
            note.Active = true;
            note.Part = part;
            note.Key = key;
            note.Age = ++_age;
            note.Releasing = false;
            note.IgnoreNoteOff = noSustain && part == RhythmPart;
            note.Reverb = reverb;
            note.OwnPan = ownPan;
            note.PanL = panL;
            note.PanR = panR;
            note.LevelGain = levelGain;
            note.GainPrev = -1f;
            note.Mix12 = MT32Structure.GetMix(s12);
            note.Mix34 = MT32Structure.GetMix(s34);
            note.Mask = mask;
            var tune = _tuneSemis + MasterTuneSemitones;
            for (var i = 0; i < 4; i++)
            {
                note.Partials[i] = null;
                if ((mask & (1 << i)) == 0) continue;
                var p = AcquirePartial();
                var structure = i < 2 ? s12 : s34;
                var pcm = (i & 1) == 0 ? MT32Structure.IsTopPcm(structure) : MT32Structure.IsBottomPcm(structure);
                p.Part = part;
                p.Owner = note;
                p.Start(timbre.Slice(MT32TimbreOffset.FirstPartial + i * MT32PartialParams.Size, MT32PartialParams.Size),
                    pcm, pitchKey, velocity, fine, tune, !noSustain, _bank);
                note.Partials[i] = p;
                _playing++;
                _partUsage[part]++;
            }
        }

        private static void PanGains(int panpot, out float l, out float r)
        {
            // Panpot 0 = right, 7 = centre, 14 = left.
            var pos = (7 - panpot) / 7f; // -1 left .. +1 right
            var angle = (pos + 1f) * 0.25f * (float)Math.PI;
            l = (float)Math.Cos(angle);
            r = (float)Math.Sin(angle);
        }

        private void ReleaseNote(LaNote n)
        {
            n.Releasing = true;
            for (var i = 0; i < 4; i++)
            {
                var p = n.Partials[i];
                if (p != null && p.State == LaPartial.StatePlaying) p.Release();
            }
        }

        /// <summary>Stops a note quickly (stolen): its partials fade out over ~3 ms and stop counting immediately.</summary>
        private void AbortNote(LaNote n)
        {
            if (!n.Active) return;
            var gain = Math.Max(0f, n.GainPrev);
            float pl, pr;
            if (n.OwnPan) { pl = n.PanL; pr = n.PanR; }
            else { pl = _partPanL[n.Part]; pr = _partPanR[n.Part]; }
            for (var i = 0; i < 4; i++)
            {
                var p = n.Partials[i];
                n.Partials[i] = null;
                if (p == null || p.State != LaPartial.StatePlaying) continue;
                var mix = i < 2 ? n.Mix12 : n.Mix34;
                var top = (i & 1) == 0;
                p.OutGain = mix == MT32PairMix.RingOnly || (mix == MT32PairMix.RingWithTop && !top) ? 0f : gain;
                p.OutPanL = mix == MT32PairMix.Stereo ? (top ? 1f : 0f) : pl;
                p.OutPanR = mix == MT32PairMix.Stereo ? (top ? 0f : 1f) : pr;
                p.OutReverb = n.Reverb;
                _playing--;
                _partUsage[p.Part]--;
                p.Abort(SampleRate);
            }
            n.Active = false;
        }

        private LaNote AcquireNote()
        {
            foreach (var n in _notes) if (!n.Active) return n;
            return null;
        }

        private LaPartial AcquirePartial()
        {
            if (_freeCount > 0) return _freeStack[--_freeCount];
            // Every spare partial is busy fading out: cut the quietest one.
            LaPartial best = null;
            foreach (var p in _partials)
                if (p.State == LaPartial.StateAborting && (best == null || p.Amplitude < best.Amplitude)) best = p;
            if (best == null) return _partials[0]; // unreachable: pool > limit
            best.Kill();
            return best;
        }

        private void FreePartial(LaPartial p)
        {
            if (_freeCount < _freeStack.Length) _freeStack[_freeCount++] = p;
        }

        /// <summary>
        /// Makes room for <paramref name="needed"/> partials on <paramref name="part"/>, MT-32 style:
        /// free partials first; then, if the part is within its reserve, steal from parts exceeding
        /// theirs (releasing notes first, then oldest); then recycle the part's own oldest notes.
        /// Returns false (note dropped) if that cannot free enough.
        /// </summary>
        private bool EnsurePartials(int part, int needed)
        {
            var limit = PartialLimit;
            if (needed > limit) return false;
            var deficit = needed - (limit - _playing);
            if (deficit <= 0) return true;

            var reserve = _partialLimitEnabled ? _mem.System[MT32SystemOffset.PartialReserve + part] : 0;
            var withinReserve = _partUsage[part] + needed <= reserve;

            // Feasibility check before stealing anything.
            var available = _partUsage[part];
            if (withinReserve)
                for (var q = 0; q < PartCount; q++)
                    if (q != part) available += Math.Max(0, _partUsage[q] - _mem.System[MT32SystemOffset.PartialReserve + q]);
            if (available < deficit) return false;

            while (deficit > 0)
            {
                LaNote victim = null;
                if (withinReserve)
                {
                    foreach (var n in _notes)
                    {
                        if (!n.Active || n.Part == part) continue;
                        if (_partUsage[n.Part] <= _mem.System[MT32SystemOffset.PartialReserve + n.Part]) continue;
                        if (Better(n, victim)) victim = n;
                    }
                }
                if (victim == null)
                {
                    foreach (var n in _notes)
                        if (n.Active && n.Part == part && Better(n, victim)) victim = n;
                }
                if (victim == null) break;
                var freed = victim.PlayingPartials;
                AbortNote(victim);
                if (freed == 0) continue;
                deficit -= freed;
            }
            return deficit <= 0;
        }

        /// <summary>Steal preference: releasing notes before held ones, then the oldest.</summary>
        private static bool Better(LaNote candidate, LaNote current)
        {
            if (current == null) return true;
            if (candidate.Releasing != current.Releasing) return candidate.Releasing;
            return candidate.Age < current.Age;
        }

        // ---- SysEx ----------------------------------------------------------------------------------

        /// <summary>
        /// If true (default), General MIDI / GS / XG resets and the universal master volume message are
        /// ignored, as on the original MT-32, so a MIDI player's "GM System On" cannot wipe timbres
        /// uploaded by MT-32 SysEx. Set false to let them reset the synth like other Sonority synths.
        /// </summary>
        public bool IgnoreUniversalSysEx { get; set; } = true;

        /// <summary>
        /// Universal GM / GS / XG resets and master volume/balance are swallowed while
        /// <see cref="IgnoreUniversalSysEx"/> is true; otherwise handled like other Sonority synths.
        /// Roland MT-32 DT1/RQ1 messages for this unit's device ID are handled in <see cref="OnSysEx"/>.
        /// </summary>
        protected override bool HandleUniversalSysEx(ReadOnlySpan<byte> data)
        {
            if (IgnoreUniversalSysEx && IsUniversal(data)) return true;
            return base.HandleUniversalSysEx(data);
        }

        private static bool IsUniversal(ReadOnlySpan<byte> d)
        {
            if (d.Length < 6) return false;
            if (d[1] == 0x7E && d[3] == 0x09) return true;                                  // GM / GM2 system on/off
            if (d[1] == 0x7F && d[3] == 0x04) return true;                                  // universal master volume/balance
            if (d[1] == 0x41 && d.Length >= 11 && d[3] == 0x42 && d[5] == 0x40 && d[6] == 0x00 && d[7] == 0x7F) return true; // GS reset
            if (d[1] == 0x43 && d.Length >= 9 && d[3] == 0x4C && d[4] == 0x00 && d[5] == 0x00 && d[6] == 0x7E) return true;  // XG system on
            return false;
        }

        /// <inheritdoc />
        protected override void OnSysEx(ReadOnlySpan<byte> data) => HandleSysEx(data);

        private void HandleSysEx(ReadOnlySpan<byte> data)
        {
            if (data.Length < 10 || data[0] != 0xF0 || data[1] != MT32Address.RolandId || data[3] != MT32Address.ModelId) return;
            if (data[2] != DeviceId && !AcceptAnyDeviceId) return;
            var end = data.Length - 1;
            if (data[end] != 0xF7) return;
            _sysExCount++;

            // Checksum: address + data + checksum must sum to 0 (mod 128).
            var sum = 0;
            for (var i = 5; i < end; i++) sum += data[i];
            if ((sum & 0x7F) != 0)
            {
                _checksumErrors++;
                _lcd.ShowError("SysEx checksum error");
                return;
            }

            var address = MT32Address.Pack(data[5], data[6], data[7]);
            switch (data[4])
            {
                case MT32Address.CommandDt1:
                    ApplyDataSet(address, data.Slice(8, end - 9));
                    break;
                case MT32Address.CommandRq1:
                    if (data.Length >= 13) Reply(address, MT32Address.Pack(data[8], data[9], data[10]));
                    break;
            }
        }

        private void ApplyDataSet(int address, ReadOnlySpan<byte> data)
        {
            var reloadMask = 0;
            bool system = false, display = false, reset = false, programEdited = false;
            int displayFirst = int.MaxValue, displayEnd = 0;
            for (var i = 0; i < data.Length; i++)
            {
                var a = address + i;
                if (!_mem.TryLocate(a, out var arr, out var idx, out var area))
                {
                    if (area == MT32Area.Reset) reset = true;
                    continue;
                }
                arr[idx] = (byte)(data[i] & 0x7F);
                switch (area)
                {
                    case MT32Area.PatchTemp:
                    {
                        var part = idx / MT32Address.PatchTempSize;
                        var off = idx % MT32Address.PatchTempSize;
                        if (part < RhythmPart && off <= MT32PatchOffset.TimbreNumber) { reloadMask |= 1 << part; programEdited = true; }
                        break;
                    }
                    case MT32Area.System: system = true; break;
                    case MT32Area.Display:
                        display = true;
                        displayFirst = Math.Min(displayFirst, idx);
                        displayEnd = Math.Max(displayEnd, idx + 1);
                        break;
                }
            }

            if (reset)
            {
                ResetAllParameters();
                for (var i = 0; i < ChannelCount; i++) Channels[i].Reset();
                return;
            }
            if (reloadMask != 0)
            {
                for (var p = 0; p < RhythmPart; p++)
                    if ((reloadMask & (1 << p)) != 0) { _mem.LoadTimbreTemp(p); if (programEdited) _partProgram[p] = -1; }
            }
            if (system) ApplySystem();
            if (display)
            {
                // A message written from the first character replaces the whole line.
                if (displayFirst == 0) for (var i = displayEnd; i < _mem.Display.Length; i++) _mem.Display[i] = (byte)' ';
                _lcd.ShowMessage(_mem.Display);
            }
        }

        private void Reply(int address, int size)
        {
            if (size <= 0) return;
            size = Math.Min(size, 0x10000);
            var pos = 0;
            while (pos < size)
            {
                var chunk = Math.Min(ReplyChunk, size - pos);
                var a = address + pos;
                var buf = _replyBuffer;
                buf[0] = 0xF0; buf[1] = MT32Address.RolandId; buf[2] = DeviceId; buf[3] = MT32Address.ModelId; buf[4] = MT32Address.CommandDt1;
                MT32Address.Unpack(a, out buf[5], out buf[6], out buf[7]);
                var read = _mem.Read(a, buf.AsSpan(8, chunk));
                if (read == 0) return;
                var sum = 0;
                for (var i = 5; i < 8 + read; i++) sum += buf[i];
                buf[8 + read] = (byte)((128 - (sum & 0x7F)) & 0x7F);
                buf[9 + read] = 0xF7;
                var len = read + 10;
                ReplyHandler?.Invoke(buf.AsSpan(0, len));
                var w = _replyWrite;
                if (w - Volatile.Read(ref _replyRead) < ReplySlots)
                {
                    var slot = w % ReplySlots;
                    Array.Copy(buf, 0, _replySlots, slot * ReplySlotSize, len);
                    _replyLengths[slot] = len;
                    Volatile.Write(ref _replyWrite, w + 1);
                }
                if (read < chunk) return;
                pos += read;
            }
        }

        // ---- Rendering ------------------------------------------------------------------------------

        /// <inheritdoc />
        protected override void RenderVoices(Span<float> left, Span<float> right)
        {
            while (_inbox.TryDequeue(out var msg)) ProcessSysEx(msg);
            while (_midiInbox.TryDequeue(out var midi)) ProcessMidiMessage(midi);

            var total = left.Length;
            var off = 0;
            while (off < total)
            {
                var len = Math.Min(LaPartial.MaxBlock, total - off);
                RenderBlock(len);
                var g = _masterGain;
                for (var i = 0; i < len; i++)
                {
                    left[off + i] += SoftClip(_dryL[i] * g);
                    right[off + i] += SoftClip(_dryR[i] * g);
                }
                off += len;
            }
        }

        private static float SoftClip(float x)
        {
            const float knee = 0.8f;
            if (x > knee) return knee + (1f - knee) * (float)Math.Tanh((x - knee) / (1f - knee));
            if (x < -knee) return -knee - (1f - knee) * (float)Math.Tanh((-x - knee) / (1f - knee));
            return x;
        }

        private void UpdateControls()
        {
            for (var p = 0; p < PartCount; p++)
            {
                var o = p * MT32Address.PatchTempSize;
                var level = Math.Min(100, (int)_mem.PatchTemp[o + MT32PatchOffset.OutputLevel]) / 100f;
                var gain = level * level;
                var ctl = _controls[p];
                var ch = _partChannel[p];
                if (ch >= 0)
                {
                    var state = Channels[ch];
                    var e = state.Expression / 127f;
                    gain *= e * e;
                    ctl.Modulation = state.ModWheel / 127f;
                    var range = p == RhythmPart ? 0 : Math.Min(24, (int)_mem.PatchTemp[o + MT32PatchOffset.BenderRange]);
                    ctl.BendSemitones = (state.PitchBend - 8192) / 8192f * range;
                }
                else
                {
                    ctl.Modulation = 0f;
                    ctl.BendSemitones = 0f;
                }
                _partGain[p] = gain;
                PanGains(Math.Min(14, (int)_mem.PatchTemp[o + MT32PatchOffset.Panpot]), out _partPanL[p], out _partPanR[p]);
            }
        }

        private void RenderBlock(int len)
        {
            Array.Clear(_dryL, 0, len);
            Array.Clear(_dryR, 0, len);
            Array.Clear(_wetL, 0, len);
            Array.Clear(_wetR, 0, len);
            UpdateControls();

            foreach (var n in _notes)
                if (n.Active) RenderNote(n, len);

            // Stolen partials fading out on their own.
            foreach (var p in _partials)
            {
                if (p.State != LaPartial.StateAborting) continue;
                p.Render(len, _controls[p.Part]);
                var b = p.Buffer;
                float g = p.OutGain, l = p.OutPanL * g, r = p.OutPanR * g;
                for (var i = 0; i < len; i++) { _dryL[i] += b[i] * l; _dryR[i] += b[i] * r; }
                if (p.OutReverb)
                {
                    for (var i = 0; i < len; i++) { _wetL[i] += b[i] * l; _wetR[i] += b[i] * r; }
                }
                if (p.State == LaPartial.StateFree) FreePartial(p);
            }

            // The reverb always runs so tails continue after the notes end.
            _reverb.Process(_wetL.AsSpan(0, len), _wetR.AsSpan(0, len), _dryL.AsSpan(0, len), _dryR.AsSpan(0, len));

            _lcd.Tick(len);
            // Part indicators: lit while the part holds a note (key down or sustained by the pedal), then fading
            // over ~150 ms, so a held chord keeps its LED on and short notes still flash.
            var decay = (float)Math.Exp(-len / (0.15 * SampleRate));
            for (var p = 0; p < PartCount; p++) _held[p] = false;
            foreach (var n in _notes)
                if (n.Active && !n.Releasing) _held[n.Part] = true;
            for (var p = 0; p < PartCount; p++) Volatile.Write(ref _activity[p], _held[p] ? 1f : _activity[p] * decay);
        }

        private bool RenderPartial(LaPartial p, int len)
        {
            if (p == null || p.State != LaPartial.StatePlaying) return false;
            p.Render(len, _controls[p.Part]);
            if (p.State == LaPartial.StateFree)
            {
                _playing--;
                _partUsage[p.Part]--;
                FreePartial(p);
            }
            return true;
        }

        private void RenderNote(LaNote n, int len)
        {
            var target = _partGain[n.Part] * n.LevelGain * PartialScale;
            var g0 = n.GainPrev < 0f ? target : n.GainPrev;
            n.GainPrev = target;
            float pl, pr;
            if (n.OwnPan) { pl = n.PanL; pr = n.PanR; }
            else { pl = _partPanL[n.Part]; pr = _partPanR[n.Part]; }

            var mixL = _mixL;
            var mixR = _mixR;
            var stereo = false;
            var any = false;
            Array.Clear(mixL, 0, len);
            for (var pair = 0; pair < 2; pair++)
            {
                var a = n.Partials[pair * 2];
                var b = n.Partials[pair * 2 + 1];
                var aOn = RenderPartial(a, len);
                var bOn = RenderPartial(b, len);
                if (!aOn && !bOn) continue;
                any = true;
                var mix = pair == 0 ? n.Mix12 : n.Mix34;
                if (aOn && bOn)
                {
                    float[] ab = a.Buffer, bb = b.Buffer;
                    switch (mix)
                    {
                        case MT32PairMix.RingWithTop:
                            for (var i = 0; i < len; i++) mixL[i] += ab[i] + ab[i] * bb[i] * 2f;
                            break;
                        case MT32PairMix.RingOnly:
                            for (var i = 0; i < len; i++) mixL[i] += ab[i] * bb[i] * 2f;
                            break;
                        case MT32PairMix.Stereo:
                            if (!stereo) { Array.Copy(mixL, mixR, len); stereo = true; }
                            for (var i = 0; i < len; i++) { mixL[i] += ab[i] * 1.2f; mixR[i] += bb[i] * 1.2f; }
                            break;
                        default:
                            for (var i = 0; i < len; i++) mixL[i] += ab[i] + bb[i];
                            break;
                    }
                }
                else
                {
                    // A lone partial (the other is muted or finished). A finished ring partner silences the ring.
                    var lone = aOn ? a.Buffer : b.Buffer;
                    var partnerMuted = (n.Mask & (1 << (pair * 2 + (aOn ? 1 : 0)))) == 0;
                    if (!partnerMuted && (mix == MT32PairMix.RingOnly || (mix == MT32PairMix.RingWithTop && !aOn))) { }
                    else if (mix == MT32PairMix.Stereo)
                    {
                        if (!stereo) { Array.Copy(mixL, mixR, len); stereo = true; }
                        var dst = aOn ? mixL : mixR;
                        for (var i = 0; i < len; i++) dst[i] += lone[i] * 1.2f;
                    }
                    else for (var i = 0; i < len; i++) mixL[i] += lone[i];
                }
                if (a != null && a.State != LaPartial.StatePlaying) n.Partials[pair * 2] = null;
                if (b != null && b.State != LaPartial.StatePlaying) n.Partials[pair * 2 + 1] = null;
            }

            if (any)
            {
                var dg = (target - g0) / len;
                var g = g0;
                if (!stereo)
                {
                    for (var i = 0; i < len; i++)
                    {
                        var s = mixL[i] * g;
                        g += dg;
                        _dryL[i] += s * pl;
                        _dryR[i] += s * pr;
                        if (n.Reverb) { _wetL[i] += s * pl; _wetR[i] += s * pr; }
                    }
                }
                else
                {
                    // Stereo structure: left/right buses keep their sides, the pan position shifts the balance.
                    float sl = Math.Min(1f, pl * 1.4142f), sr = Math.Min(1f, pr * 1.4142f);
                    for (var i = 0; i < len; i++)
                    {
                        var l = mixL[i] * g * sl;
                        var r = mixR[i] * g * sr;
                        g += dg;
                        _dryL[i] += l;
                        _dryR[i] += r;
                        if (n.Reverb) { _wetL[i] += l; _wetR[i] += r; }
                    }
                }
            }

            var alive = false;
            for (var i = 0; i < 4; i++) if (n.Partials[i] != null) { alive = true; break; }
            if (!alive) n.Active = false;
        }
    }
}
