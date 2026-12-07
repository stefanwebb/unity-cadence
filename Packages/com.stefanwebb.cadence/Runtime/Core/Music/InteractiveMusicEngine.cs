// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Threading;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Music
{
    /// <summary>Kinds of <see cref="InteractiveMusicEvent"/>.</summary>
    public enum InteractiveMusicEventType : byte
    {
        /// <summary>A cue started from silence (<see cref="InteractiveMusicEngine.Play(string)"/>).</summary>
        CueStarted,
        /// <summary>The playing cue changed (a transition or a <c>cue:</c> action happened).</summary>
        CueChanged,
        /// <summary>A transition's bridge started playing (destination in <see cref="InteractiveMusicEvent.TargetCueId"/>).</summary>
        BridgeStarted,
        /// <summary>A transition was scheduled; <see cref="InteractiveMusicEvent.AtTick"/> is when (−2 = at the end of the cue).</summary>
        TransitionScheduled,
        /// <summary>A pending transition was cancelled or superseded.</summary>
        TransitionCancelled,
        /// <summary>A hooked marker fired; <see cref="InteractiveMusicEvent.Text"/> is the hook name, Value its value before firing.</summary>
        HookFired,
        /// <summary>A queued command ran; Text is its id.</summary>
        CommandExecuted,
        /// <summary>Playback passed a decision point; Text is the marker text.</summary>
        DecisionPoint,
        /// <summary>A <c>notify:</c> action ran; Text is its text.</summary>
        Notify,
        /// <summary>The music was stopped by an action or the API.</summary>
        Stopped,
    }

    /// <summary>A notification from the interactive music engine's audio thread, read on the main thread through <see cref="InteractiveMusicEngine.Events"/>.</summary>
    public struct InteractiveMusicEvent
    {
        /// <summary>What happened.</summary>
        public InteractiveMusicEventType Type;
        /// <summary>The cue playing (for CueChanged: the new cue), or −1.</summary>
        public int CueId;
        /// <summary>For CueChanged: the previous cue; for transitions and bridges: the destination cue; else −1.</summary>
        public int TargetCueId;
        /// <summary>Hook name, marker text, command id or notification text.</summary>
        public string Text;
        /// <summary>Song tick at which it happened.</summary>
        public long Tick;
        /// <summary>For TransitionScheduled: the tick of the change (−1 = immediate, −2 = at the cue's end).</summary>
        public long AtTick;
        /// <summary>Extra value (hook value).</summary>
        public int Value;
        /// <summary>Sequencer clock frame.</summary>
        public long Frame;

        /// <inheritdoc/>
        public override string ToString() => $"{Type} cue={CueId} target={TargetCueId} \"{Text}\" @ {Tick}";
    }

    /// <summary>
    /// iMUSE-style interactive MIDI music on top of a <see cref="MidiPlaybackEngine"/>: cues with decision
    /// points and hooked markers (see <see cref="MarkerScript"/>), transitions between cues at musically valid
    /// moments (optionally through composed bridges, see <see cref="TransitionTable"/>), per-part control
    /// (enable, volume, transpose, instrument) and a command queue that runs actions when markers play.
    /// <para>
    /// <b>How it works.</b> The engine is the sequencer's <see cref="ISequencerListener"/>: it sees every marker
    /// at its exact sample frame and acts there (jumps, song changes, part changes), and it filters the song's
    /// channel messages for part control. The public methods are thread-safe and are meant for the main thread:
    /// they queue commands that run on the audio thread at the start of the next block; anything tied to the
    /// music (hooks, decision points, queued commands) then happens sample-accurately. Nothing on the audio
    /// thread allocates.
    /// </para>
    /// <example>
    /// <code>
    /// var music = new InteractiveMusicEngine();
    /// music.AddCue(new InteractiveCue("Harbour", harbourSeq, music.Hooks));
    /// music.AddCue(new InteractiveCue("Market", marketSeq, music.Hooks));
    /// music.AddCue(new InteractiveCue("HarbourToMarket", bridgeSeq, music.Hooks) { IsBridge = true });
    /// music.Transitions.Add("Harbour", "Market", MusicTiming.NextDecisionPoint, bridge: "HarbourToMarket");
    /// music.RebuildTransitions();
    /// music.Attach(midiPlayer.Engine);
    /// music.Play("Harbour");
    /// music.RequestCue("Market");          // waits for the next decision point, plays the bridge, then Market
    /// music.SetHook("suspicious", 1);      // the next marker with "hook:suspicious ..." fires
    /// music.SetPartEnabled(5, false);      // part (channel) 5 off
    /// </code>
    /// </example>
    /// </summary>
    public sealed class InteractiveMusicEngine : ISequencerListener
    {
        /// <summary>Maximum number of queued commands.</summary>
        public const int MaxCommands = 32;

        private enum CmdType : byte { Play, Request, Action, AddCommand, CancelCommand, ClearCommands, CancelTransition, Stop, Reapply }

        private struct Cmd
        {
            public CmdType Type;
            public int Cue;
            public long Tick;
            public MusicAction Action;
            public MusicCommand Command;
            public string Id;
            public TransitionRule Rule;
            public int Bridge;
        }

        private sealed class Registry
        {
            public InteractiveCue[] Cues = Array.Empty<InteractiveCue>();
            public TransitionRule[] Rules = Array.Empty<TransitionRule>();
            public int[] Bridges = Array.Empty<int>();
            public TransitionRule[] FromNone = Array.Empty<TransitionRule>();
        }

        private struct Pending
        {
            public bool Active, InBridge;
            public int Target, Bridge, SeqId;
            public long Entry, AtTick;
            public TransitionRule Rule;
        }

        private readonly SpscQueue<Cmd> _queue = new SpscQueue<Cmd>(1024);
        private readonly object _postLock = new object();
        private readonly Action<MidiSequencer> _drain;
        private readonly Dictionary<string, InteractiveCue> _byName = new Dictionary<string, InteractiveCue>(StringComparer.OrdinalIgnoreCase);
        private readonly List<InteractiveCue> _cueList = new List<InteractiveCue>();
        private volatile Registry _registry = new Registry();
        private volatile MidiPlaybackEngine _engine;

        // ---- Audio-thread state ----
        private int _playing = -1;
        private Pending _pending;
        private long _eventTick = -1;
        private int _disabledMask;
        private readonly int[] _partTranspose = new int[16];
        private readonly int[] _partProgram = { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
        private readonly int[] _songProgram = { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
        private readonly sbyte[] _noteShift = new sbyte[16 * 128];
        private readonly MusicCommand[] _commands = new MusicCommand[MaxCommands];

        // ---- Published (audio → main) ----
        private int _pubPlaying = -1, _pubPendingTarget = -1, _pubDisabled;
        private long _pubPendingAt = -1;
        private int _pubInBridge;

        // ---- Main-thread mirrors ----
        private readonly float[] _volumeMirror = { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };

        /// <summary>Creates an engine with its own hook table (or a shared one).</summary>
        public InteractiveMusicEngine(MusicHookTable hooks = null)
        {
            Hooks = hooks ?? new MusicHookTable();
            _drain = Drain;
            Events = new SpscQueue<InteractiveMusicEvent>(512);
        }

        // =========================================================================================
        // Setup (main thread)
        // =========================================================================================

        /// <summary>The hook variables. Compile cues with this table so their hook names resolve.</summary>
        public MusicHookTable Hooks { get; }

        /// <summary>The transition rules. Call <see cref="RebuildTransitions"/> after changing them.</summary>
        public TransitionTable Transitions { get; set; } = new TransitionTable();

        /// <summary>Notifications for the main thread (single consumer).</summary>
        public SpscQueue<InteractiveMusicEvent> Events { get; }

        /// <summary>The engine this music plays on (null if not attached).</summary>
        public MidiPlaybackEngine Engine => _engine;

        /// <summary>The cues added so far, in id order.</summary>
        public IReadOnlyList<InteractiveCue> Cues => _cueList;

        /// <summary>
        /// Adds a cue (main thread). Its id is its index. Returns the cue. A cue with the same name replaces
        /// the lookup by name but keeps the old id slot.
        /// </summary>
        public InteractiveCue AddCue(InteractiveCue cue)
        {
            if (cue == null) throw new ArgumentNullException(nameof(cue));
            if (cue.Id >= 0 && cue.Id < _cueList.Count && _cueList[cue.Id] == cue) return cue;
            cue.Id = _cueList.Count;
            _cueList.Add(cue);
            _byName[cue.Name] = cue;
            ResolveTargets();
            RebuildTransitions();
            return cue;
        }

        /// <summary>The cue with this name (case-insensitive), or null.</summary>
        public InteractiveCue GetCue(string name) => name != null && _byName.TryGetValue(name, out var c) ? c : null;

        /// <summary>The cue with this id, or null.</summary>
        public InteractiveCue GetCue(int id) => id >= 0 && id < _cueList.Count ? _cueList[id] : null;

        /// <summary>Re-resolves the transition table into a per-pair matrix (call after editing <see cref="Transitions"/>).</summary>
        public void RebuildTransitions()
        {
            var n = _cueList.Count;
            var reg = new Registry
            {
                Cues = _cueList.ToArray(),
                Rules = new TransitionRule[n * n],
                Bridges = new int[n * n],
                FromNone = new TransitionRule[n],
            };
            var table = Transitions ?? new TransitionTable();
            for (var f = 0; f < n; f++)
            {
                for (var t = 0; t < n; t++)
                {
                    var rule = table.Resolve(_cueList[f].Name, _cueList[t].Name);
                    reg.Rules[f * n + t] = rule;
                    var b = GetCue(rule.Bridge);
                    reg.Bridges[f * n + t] = b != null ? b.Id : -1;
                }
            }
            for (var t = 0; t < n; t++) reg.FromNone[t] = table.Resolve(null, _cueList[t].Name);
            _registry = reg;
        }

        /// <summary>
        /// Attaches to an engine (any thread): becomes its sequencer's listener and re-applies part settings.
        /// Call again whenever the host recreates its engine (e.g. <c>MidiPlayer.EngineCreated</c>).
        /// </summary>
        public void Attach(MidiPlaybackEngine engine)
        {
            var old = _engine;
            if (old != null && old != engine && old.Sequencer.Listener == this) old.Sequencer.Listener = null;
            _engine = engine;
            if (engine == null) return;
            engine.Sequencer.Listener = this;
            for (var c = 0; c < 16; c++) if (_volumeMirror[c] < 1f) engine.SetChannelVolume(c, _volumeMirror[c]);
            Post(new Cmd { Type = CmdType.Reapply });
        }

        /// <summary>Stops listening to the attached engine.</summary>
        public void Detach()
        {
            var e = _engine;
            if (e != null && e.Sequencer.Listener == this) e.Sequencer.Listener = null;
            _engine = null;
        }

        // =========================================================================================
        // Game API (main thread; queued, thread-safe)
        // =========================================================================================

        /// <summary>Starts a cue immediately from its entry point (or from <paramref name="entryMarker"/>).</summary>
        public void Play(string cueName, string entryMarker = null)
        {
            var cue = GetCue(cueName);
            if (cue == null) return;
            Play(cue, entryMarker);
        }

        /// <summary>Starts a cue immediately.</summary>
        public void Play(InteractiveCue cue, string entryMarker = null)
        {
            if (cue == null) return;
            if (cue.Id < 0) AddCue(cue);
            var entry = string.IsNullOrEmpty(entryMarker) ? cue.EntryTick : Math.Max(0, cue.FindLabel(entryMarker));
            Post(new Cmd { Type = CmdType.Play, Cue = cue.Id, Tick = entry });
        }

        /// <summary>
        /// Asks for a cue. The transition table decides when (next decision point, bar, beat, end, now), whether
        /// a bridge plays in between and where the cue starts. Asking for the cue that is playing cancels a
        /// pending transition; asking again for the pending cue does nothing.
        /// </summary>
        public void RequestCue(string cueName, TransitionRule ruleOverride = null)
        {
            var cue = GetCue(cueName);
            if (cue != null) RequestCue(cue, ruleOverride);
        }

        /// <summary>Asks for a cue (see <see cref="RequestCue(string,TransitionRule)"/>).</summary>
        public void RequestCue(InteractiveCue cue, TransitionRule ruleOverride = null)
        {
            if (cue == null) return;
            if (cue.Id < 0) AddCue(cue);
            var bridge = ruleOverride != null ? GetCue(ruleOverride.Bridge) : null;
            Post(new Cmd { Type = CmdType.Request, Cue = cue.Id, Rule = ruleOverride, Bridge = bridge != null ? bridge.Id : -1 });
        }

        /// <summary>Asks for a cue with a specific timing (overrides the table, no bridge).</summary>
        public void RequestCue(string cueName, MusicTiming timing, PositionMapping mapping = PositionMapping.Start, string entryMarker = null) =>
            RequestCue(cueName, new TransitionRule(TransitionRule.Any, TransitionRule.Any, timing, null, entryMarker) { Mapping = mapping });

        /// <summary>Cancels a pending transition (a bridge that already started finishes into its destination).</summary>
        public void CancelTransition() => Post(new Cmd { Type = CmdType.CancelTransition });

        /// <summary>Stops the music (notes are released).</summary>
        public void Stop() => Post(new Cmd { Type = CmdType.Stop });

        /// <summary>Arms (non-zero) or disarms (0) a hook.</summary>
        public void SetHook(string hook, int value) => Hooks.Set(hook, value);

        /// <summary>The current value of a hook.</summary>
        public int GetHook(string hook) => Hooks.Get(hook);

        /// <summary>Enables or disables a part (zero-based channel). Disabled parts release their notes and stay silent until enabled.</summary>
        public void SetPartEnabled(int channel, bool enabled) =>
            Execute(enabled ? MusicAction.EnableParts(MusicAction.Part(channel)) : MusicAction.DisableParts(MusicAction.Part(channel)));

        /// <summary>Fades a part's volume multiplier (0–1) over a duration (0 = immediately).</summary>
        public void SetPartVolume(int channel, float volume, double fade = 0, MusicTimeUnit unit = MusicTimeUnit.Seconds)
        {
            _volumeMirror[channel & 15] = Math.Max(0f, Math.Min(1f, volume));
            Execute(MusicAction.PartVolume(MusicAction.Part(channel), volume, fade, unit));
        }

        /// <summary>Transposes a part by semitones relative to the written notes (sounding notes keep their pitch).</summary>
        public void SetPartTranspose(int channel, int semitones) => Execute(MusicAction.PartTranspose(MusicAction.Part(channel), semitones));

        /// <summary>Changes a part's instrument (GM program 0–127; −1 = back to the song's program).</summary>
        public void SetPartProgram(int channel, int program) => Execute(MusicAction.PartProgram(MusicAction.Part(channel), program));

        /// <summary>Runs an action on the audio thread at the start of the next block.</summary>
        public void Execute(MusicAction action)
        {
            ResolveAction(ref action);
            Post(new Cmd { Type = CmdType.Action, Action = action });
        }

        /// <summary>
        /// Queues a command (the iMUSE command queue): its actions run when its condition is met in the music
        /// (a marker plays, the next decision point, beat, bar, the end of the cue).
        /// </summary>
        public void Enqueue(MusicCommand command)
        {
            if (command == null) return;
            var actions = command.Actions ?? Array.Empty<MusicAction>();
            var copy = new MusicCommand(command.Id, command.When, command.Marker, (MusicAction[])actions.Clone()) { Repeat = command.Repeat };
            for (var i = 0; i < copy.Actions.Length; i++) ResolveAction(ref copy.Actions[i]);
            Post(new Cmd { Type = CmdType.AddCommand, Command = copy });
        }

        /// <summary>Removes queued commands with this id.</summary>
        public void CancelCommand(string id) => Post(new Cmd { Type = CmdType.CancelCommand, Id = id });

        /// <summary>Removes every queued command.</summary>
        public void ClearCommands() => Post(new Cmd { Type = CmdType.ClearCommands });

        // =========================================================================================
        // State (main thread reads; published by the audio thread)
        // =========================================================================================

        /// <summary>The cue playing (a bridge while one plays), or null.</summary>
        public InteractiveCue CurrentCue => GetCue(Volatile.Read(ref _pubPlaying));

        /// <summary>The destination of a pending transition, or null.</summary>
        public InteractiveCue PendingCue => GetCue(Volatile.Read(ref _pubPendingTarget));

        /// <summary>Tick (in the current cue) where the pending transition happens: −1 = none/immediate, −2 = at the cue's end.</summary>
        public long PendingTransitionTick => Interlocked.Read(ref _pubPendingAt);

        /// <summary>True while a bridge plays.</summary>
        public bool IsInBridge => Volatile.Read(ref _pubInBridge) != 0;

        /// <summary>True if the part (zero-based channel) is enabled.</summary>
        public bool IsPartEnabled(int channel) => (Volatile.Read(ref _pubDisabled) & (1 << (channel & 15))) == 0;

        /// <summary>A part's transposition in semitones.</summary>
        public int GetPartTranspose(int channel) => Volatile.Read(ref _partTranspose[channel & 15]);

        /// <summary>A part's program override (−1 = the song's own).</summary>
        public int GetPartProgram(int channel) => Volatile.Read(ref _partProgram[channel & 15]);

        /// <summary>A part's current volume multiplier (from the engine, including fades).</summary>
        public float GetPartVolume(int channel) => _engine?.GetChannelVolume(channel) ?? _volumeMirror[channel & 15];

        /// <summary>Copies the ids of the queued commands into <paramref name="ids"/> (for debugging; racy snapshot).</summary>
        public void GetQueuedCommands(List<MusicCommand> commands)
        {
            commands.Clear();
            for (var i = 0; i < MaxCommands; i++)
            {
                var c = Volatile.Read(ref _commands[i]);
                if (c != null) commands.Add(c);
            }
        }

        // =========================================================================================
        // Internals: posting
        // =========================================================================================

        private void Post(in Cmd c)
        {
            lock (_postLock) _queue.TryEnqueue(c);
            _engine?.Invoke(_drain);
        }

        private void ResolveAction(ref MusicAction a)
        {
            switch (a.Type)
            {
                case MusicActionType.PlayCue:
                case MusicActionType.RequestCue:
                    a.TargetIndex = GetCue(a.Target)?.Id ?? -1;
                    break;
                case MusicActionType.SetHook:
                    a.TargetIndex = Hooks.Register(a.Target);
                    break;
            }
        }

        private void ResolveTargets()
        {
            foreach (var cue in _cueList)
            {
                foreach (var m in cue.Markers)
                {
                    var actions = m.Script.Actions;
                    for (var i = 0; i < actions.Length; i++)
                    {
                        if (actions[i].Type == MusicActionType.PlayCue || actions[i].Type == MusicActionType.RequestCue)
                            actions[i].TargetIndex = GetCue(actions[i].Target)?.Id ?? -1;
                    }
                }
            }
        }

        // =========================================================================================
        // Audio thread
        // =========================================================================================

        private void Drain(MidiSequencer seq)
        {
            while (_queue.TryDequeue(out var c))
            {
                switch (c.Type)
                {
                    case CmdType.Play: DoPlay(seq, c.Cue, c.Tick); break;
                    case CmdType.Request: DoRequest(seq, c.Cue, c.Rule, c.Bridge); break;
                    case CmdType.Action: Run(seq, ref c.Action); break;
                    case CmdType.AddCommand: AddCommand(c.Command); break;
                    case CmdType.CancelCommand:
                        for (var i = 0; i < MaxCommands; i++)
                            if (_commands[i] != null && string.Equals(_commands[i].Id, c.Id, StringComparison.Ordinal)) Volatile.Write(ref _commands[i], null);
                        break;
                    case CmdType.ClearCommands:
                        for (var i = 0; i < MaxCommands; i++) Volatile.Write(ref _commands[i], null);
                        break;
                    case CmdType.CancelTransition:
                        if (_pending.Active && !_pending.InBridge) CancelPending(seq, true);
                        break;
                    case CmdType.Stop:
                        CancelPending(seq, false);
                        seq.Stop();
                        _playing = -1;
                        Emit(seq, InteractiveMusicEventType.Stopped, -1, -1, null, 0);
                        Publish();
                        break;
                    case CmdType.Reapply:
                        ReapplyParts(seq);
                        var cue = Cue(_playing);
                        if (cue != null && cue.Sequence == seq.Sequence) seq.LoopEnabled = cue.Loop && !cue.IsBridge;
                        break;
                }
            }
            for (var i = 0; i < MaxCommands; i++)
            {
                var cmd = _commands[i];
                if (cmd != null && cmd.When == MusicCommandCondition.Now) RunCommand(seq, i, cmd);
            }
        }

        private InteractiveCue Cue(int id)
        {
            var cues = _registry.Cues;
            return id >= 0 && id < cues.Length ? cues[id] : null;
        }

        private int FindCue(MidiSequence s)
        {
            if (s == null) return -1;
            var cues = _registry.Cues;
            if (_pending.Active)
            {
                if (_pending.Target >= 0 && _pending.Target < cues.Length && cues[_pending.Target].Sequence == s) return _pending.Target;
                if (_pending.Bridge >= 0 && _pending.Bridge < cues.Length && cues[_pending.Bridge].Sequence == s) return _pending.Bridge;
            }
            if (_playing >= 0 && _playing < cues.Length && cues[_playing].Sequence == s) return _playing;
            for (var i = 0; i < cues.Length; i++) if (cues[i].Sequence == s) return i;
            return -1;
        }

        private long RefTick(MidiSequencer seq) => _eventTick >= 0 ? _eventTick : seq.PositionTicks;

        private void DoPlay(MidiSequencer seq, int cueId, long entry)
        {
            var cue = Cue(cueId);
            if (cue == null) return;
            CancelPending(seq, false);
            var prev = _playing;
            seq.Load(cue.Sequence);
            _playing = cueId;
            ApplyCueSettings(seq, cue);
            seq.Play();
            if (entry > 0) seq.JumpTo(entry);
            ReapplyParts(seq);
            Emit(seq, InteractiveMusicEventType.CueStarted, cueId, prev, cue.Name, 0);
            Publish();
        }

        private void DoRequest(MidiSequencer seq, int targetId, TransitionRule ruleOverride, int overrideBridge)
        {
            var reg = _registry;
            var target = Cue(targetId);
            if (target == null) return;
            if (_playing < 0 || seq.Sequence == null || seq.State != SequencerState.Playing)
            {
                var rule0 = ruleOverride ?? (targetId < reg.FromNone.Length ? reg.FromNone[targetId] : null);
                DoPlay(seq, targetId, EntryFor(target, rule0));
                return;
            }
            if (_pending.Active)
            {
                if (_pending.Target == targetId) return;
                if (_pending.InBridge)
                {
                    // Re-target: the bridge finishes into the new destination.
                    seq.CancelJump(_pending.SeqId);
                    var r = ruleOverride ?? RuleFor(reg, _playing, targetId);
                    var e = EntryFor(target, r);
                    _pending.Target = targetId;
                    _pending.Entry = e;
                    _pending.SeqId = seq.QueueSequence(target.Sequence, TransitionTiming.SongEnd, e);
                    Emit(seq, InteractiveMusicEventType.TransitionScheduled, _playing, targetId, target.Name, 0, -2);
                    Publish();
                    return;
                }
                CancelPending(seq, true);
            }
            if (targetId == _playing)
            {
                Publish();
                return;
            }
            var rule = ruleOverride ?? RuleFor(reg, _playing, targetId);
            var bridge = ruleOverride != null ? overrideBridge : BridgeFor(reg, _playing, targetId);
            Schedule(seq, targetId, rule, bridge);
        }

        private static TransitionRule RuleFor(Registry reg, int from, int to)
        {
            var n = reg.Cues.Length;
            if (from < 0 || from >= n || to < 0 || to >= n) return reg.FromNone.Length > to && to >= 0 ? reg.FromNone[to] : null;
            return reg.Rules[from * n + to];
        }

        private static int BridgeFor(Registry reg, int from, int to)
        {
            var n = reg.Cues.Length;
            if (from < 0 || from >= n || to < 0 || to >= n) return -1;
            return reg.Bridges[from * n + to];
        }

        private static long EntryFor(InteractiveCue target, TransitionRule rule)
        {
            if (rule != null && !string.IsNullOrEmpty(rule.EntryMarker))
            {
                var t = target.FindLabel(rule.EntryMarker);
                if (t >= 0) return t;
            }
            return target.EntryTick;
        }

        private void Schedule(MidiSequencer seq, int targetId, TransitionRule rule, int bridgeId)
        {
            var cur = Cue(_playing);
            var target = Cue(targetId);
            var bridge = Cue(bridgeId);
            if (cur == null || target == null) return;
            rule = rule ?? new TransitionRule();
            var entry = EntryFor(target, rule);
            var pos = RefTick(seq);
            var map = seq.TempoMap;
            // Inside a callback exactly at a matching boundary (e.g. a "goto:" on a decision marker, or a
            // command run on a bar line) the boundary is "now".
            var atEvent = _eventTick >= 0;
            long at; // ≥0 tick, −1 immediate, −2 song end
            switch (rule.Timing)
            {
                case MusicTiming.Immediate: at = -1; break;
                case MusicTiming.NextBeat: at = atEvent && map.TicksToMusicalPosition(pos).IsOnBeat ? -1 : map.NextBeatTick(pos); break;
                case MusicTiming.NextBar: at = atEvent && map.TicksToMusicalPosition(pos).IsOnBar ? -1 : map.NextBarTick(pos); break;
                case MusicTiming.EndOfCue:
                    at = seq.LoopEnabled && seq.EffectiveLoopEnd < seq.LengthTicks ? seq.EffectiveLoopEnd : -2;
                    break;
                default:
                    if (atEvent && cur.FirstDecisionTick(pos, rule.DecisionGroup) == pos) { at = -1; break; }
                    at = NextDecision(seq, cur, pos, rule.DecisionGroup);
                    if (at < 0) at = map.NextBarTick(pos);
                    break;
            }

            var first = bridge ?? target;
            var switchTick = at >= 0 ? at : at == -1 ? pos : seq.LengthTicks;
            var firstEntry = bridge != null ? bridge.EntryTick : MusicPositionMath.MapTick(cur.Sequence, switchTick, target.Sequence, rule.Mapping, entry, target.Loop);

            _pending = new Pending
            {
                Active = true,
                Target = targetId,
                Bridge = bridge != null ? bridgeId : -1,
                Entry = entry,
                AtTick = at,
                Rule = rule,
                SeqId = -1,
            };
            Emit(seq, InteractiveMusicEventType.TransitionScheduled, _playing, targetId, target.Name, 0, at);
            Publish();

            int id;
            if (at == -1) id = seq.QueueSequence(first.Sequence, TransitionTiming.Immediate, firstEntry);
            else if (at == -2) id = seq.QueueSequence(first.Sequence, TransitionTiming.SongEnd, firstEntry);
            else id = seq.QueueSequence(first.Sequence, TransitionTiming.AtTick, firstEntry, null, at);

            if (_pending.Active && !_pending.InBridge && _pending.Target == targetId && _pending.SeqId == -1)
            {
                if (id < 0) CancelPending(seq, true);
                else _pending.SeqId = id;
            }
            Publish();
        }

        private static long NextDecision(MidiSequencer seq, InteractiveCue cue, long pos, string group)
        {
            var loops = seq.LoopEnabled;
            var loopEnd = loops ? seq.EffectiveLoopEnd : long.MaxValue;
            var t = cue.NextDecisionTick(pos, group);
            if (t >= 0 && t < loopEnd) return t;
            if (!loops) return t;
            // Wrap: the first decision point inside the loop region (the sequencer arms it after the loop).
            t = cue.FirstDecisionTick(seq.EffectiveLoopStart, group);
            return t >= 0 && t < loopEnd ? t : -1;
        }

        private void CancelPending(MidiSequencer seq, bool emit)
        {
            if (!_pending.Active) return;
            if (_pending.SeqId >= 0) seq.CancelJump(_pending.SeqId);
            var target = _pending.Target;
            _pending = default;
            if (emit) Emit(seq, InteractiveMusicEventType.TransitionCancelled, _playing, target, Cue(target)?.Name, 0);
            Publish();
        }

        private void ApplyCueSettings(MidiSequencer seq, InteractiveCue cue)
        {
            seq.LoopEnabled = cue.Loop && !cue.IsBridge;
            if (!cue.Loop && !cue.IsBridge && !string.IsNullOrEmpty(cue.NextCue))
            {
                var next = FindByName(cue.NextCue);
                if (next != null) seq.QueueSequence(next.Sequence, TransitionTiming.SongEnd, next.EntryTick);
            }
        }

        private InteractiveCue FindByName(string name)
        {
            var cues = _registry.Cues;
            for (var i = 0; i < cues.Length; i++) if (string.Equals(cues[i].Name, name, StringComparison.OrdinalIgnoreCase)) return cues[i];
            return null;
        }

        private void HandleSwap(MidiSequencer seq)
        {
            var s = seq.Sequence;
            if (_pending.Active && !_pending.InBridge && _pending.Bridge >= 0)
            {
                var b = Cue(_pending.Bridge);
                if (b != null && b.Sequence == s)
                {
                    var prevCue = _playing;
                    _playing = _pending.Bridge;
                    _pending.InBridge = true;
                    seq.LoopEnabled = false;
                    var target = Cue(_pending.Target);
                    _pending.SeqId = target != null ? seq.QueueSequence(target.Sequence, TransitionTiming.SongEnd, _pending.Entry) : -1;
                    Emit(seq, InteractiveMusicEventType.BridgeStarted, _playing, _pending.Target, b.Name, 0);
                    Emit(seq, InteractiveMusicEventType.CueChanged, _playing, prevCue, b.Name, 0);
                    Publish();
                    return;
                }
            }
            var id = FindCue(s);
            var prev = _playing;
            _playing = id;
            if (_pending.Active)
            {
                var wasTarget = id == _pending.Target;
                var t = _pending.Target;
                _pending = default;
                if (!wasTarget) Emit(seq, InteractiveMusicEventType.TransitionCancelled, id, t, Cue(t)?.Name, 0);
            }
            var cue = Cue(id);
            if (cue != null) ApplyCueSettings(seq, cue);
            Emit(seq, InteractiveMusicEventType.CueChanged, id, prev, cue?.Name, 0);
            Publish();
        }

        private void Reschedule(MidiSequencer seq)
        {
            var p = _pending;
            if (!p.Active || p.InBridge || p.Rule == null || p.Rule.Timing == MusicTiming.Immediate) return;
            if (p.SeqId >= 0) seq.CancelJump(p.SeqId);
            _pending = default;
            Schedule(seq, p.Target, p.Rule, p.Bridge);
        }

        private void AddCommand(MusicCommand cmd)
        {
            if (cmd == null) return;
            for (var i = 0; i < MaxCommands; i++)
            {
                if (_commands[i] != null) continue;
                Volatile.Write(ref _commands[i], cmd);
                return;
            }
        }

        private void RunCommands(MidiSequencer seq, MusicCommandCondition condition, string label, string text, string group)
        {
            for (var i = 0; i < MaxCommands; i++)
            {
                var cmd = _commands[i];
                if (cmd == null || !cmd.Matches(condition, label, text, group)) continue;
                RunCommand(seq, i, cmd);
            }
        }

        private void RunCommand(MidiSequencer seq, int slot, MusicCommand cmd)
        {
            if (!cmd.Repeat) Volatile.Write(ref _commands[slot], null);
            var actions = cmd.Actions;
            for (var a = 0; a < actions.Length; a++) Run(seq, ref actions[a]);
            Emit(seq, InteractiveMusicEventType.CommandExecuted, _playing, -1, cmd.Id, 0);
        }

        private void Run(MidiSequencer seq, ref MusicAction a)
        {
            switch (a.Type)
            {
                case MusicActionType.Jump:
                {
                    var t = a.TargetTick;
                    if (t < 0) t = Cue(_playing)?.FindLabel(a.Target) ?? -1;
                    if (t >= 0 && seq.Sequence != null) seq.JumpTo(t);
                    break;
                }
                case MusicActionType.PlayCue:
                {
                    var cue = Cue(a.TargetIndex);
                    if (cue == null) break;
                    if (_playing < 0 || seq.State != SequencerState.Playing) { DoPlay(seq, cue.Id, cue.EntryTick); break; }
                    CancelPending(seq, true);
                    seq.QueueSequence(cue.Sequence, TransitionTiming.Immediate, cue.EntryTick);
                    break;
                }
                case MusicActionType.RequestCue:
                    if (a.TargetIndex >= 0) DoRequest(seq, a.TargetIndex, null, -1);
                    break;
                case MusicActionType.EnableParts:
                    _disabledMask &= ~a.Parts;
                    Publish();
                    break;
                case MusicActionType.DisableParts:
                {
                    var newly = a.Parts & ~_disabledMask & MusicAction.AllParts;
                    _disabledMask |= a.Parts & MusicAction.AllParts;
                    for (var c = 0; c < 16; c++)
                        if ((newly & (1 << c)) != 0) seq.SendMessage(MidiMessage.ControlChange(c, MidiController.AllNotesOff, 0));
                    Publish();
                    break;
                }
                case MusicActionType.PartVolume:
                    for (var c = 0; c < 16; c++)
                    {
                        if ((a.Parts & (1 << c)) == 0) continue;
                        switch (a.DurationUnit)
                        {
                            case MusicTimeUnit.Beats: seq.FadeChannelBeats(c, a.Amount, a.Duration); break;
                            case MusicTimeUnit.Bars:
                                var quartersPerBar = (double)seq.TempoMap.TicksPerBarAt(seq.PositionTicks) / Math.Max(1, seq.TempoMap.TicksPerQuarterNote);
                                seq.FadeChannelBeats(c, a.Amount, a.Duration * quartersPerBar);
                                break;
                            default: seq.FadeChannel(c, a.Amount, a.Duration); break;
                        }
                    }
                    break;
                case MusicActionType.PartTranspose:
                    for (var c = 0; c < 16; c++) if ((a.Parts & (1 << c)) != 0) Volatile.Write(ref _partTranspose[c], Math.Max(-48, Math.Min(48, a.Value)));
                    break;
                case MusicActionType.PartProgram:
                    for (var c = 0; c < 16; c++)
                    {
                        if ((a.Parts & (1 << c)) == 0) continue;
                        var p = Math.Max(-1, Math.Min(127, a.Value));
                        Volatile.Write(ref _partProgram[c], p);
                        var send = p >= 0 ? p : _songProgram[c];
                        if (send >= 0) seq.SendMessage(MidiMessage.ProgramChange(c, send));
                    }
                    break;
                case MusicActionType.Transpose:
                    seq.Transpose = a.Value;
                    break;
                case MusicActionType.SetHook:
                    if (a.TargetIndex >= 0) Hooks.Set(a.TargetIndex, a.Value);
                    break;
                case MusicActionType.Notify:
                    Emit(seq, InteractiveMusicEventType.Notify, _playing, -1, a.Target, a.Value);
                    break;
                case MusicActionType.Stop:
                    CancelPending(seq, false);
                    seq.Stop();
                    _playing = -1;
                    Emit(seq, InteractiveMusicEventType.Stopped, -1, -1, null, 0);
                    Publish();
                    break;
                case MusicActionType.TempoScale:
                    if (a.Amount > 0f) seq.TempoScale = a.Amount;
                    break;
            }
        }

        private void ReapplyParts(MidiSequencer seq)
        {
            for (var c = 0; c < 16; c++)
            {
                var p = _partProgram[c];
                if (p >= 0) seq.SendMessage(MidiMessage.ProgramChange(c, p));
            }
        }

        private void Publish()
        {
            Volatile.Write(ref _pubPlaying, _playing);
            Volatile.Write(ref _pubPendingTarget, _pending.Active ? _pending.Target : -1);
            Interlocked.Exchange(ref _pubPendingAt, _pending.Active ? _pending.AtTick : -1);
            Volatile.Write(ref _pubInBridge, _pending.Active && _pending.InBridge ? 1 : 0);
            Volatile.Write(ref _pubDisabled, _disabledMask);
        }

        private void Emit(MidiSequencer seq, InteractiveMusicEventType type, int cue, int target, string text, int value, long atTick = -1)
        {
            Events.TryEnqueue(new InteractiveMusicEvent
            {
                Type = type,
                CueId = cue,
                TargetCueId = target,
                Text = text,
                Tick = RefTick(seq),
                AtTick = atTick,
                Value = value,
                Frame = seq.ClockFrames,
            });
        }

        // =========================================================================================
        // ISequencerListener (audio thread)
        // =========================================================================================

        /// <inheritdoc/>
        void ISequencerListener.OnMetaEvent(MidiSequencer seq, in MidiEvent e, string text)
        {
            if (e.MetaType != MetaEventType.Marker && e.MetaType != MetaEventType.CuePoint) return;
            var saved = _eventTick;
            _eventTick = e.Tick;
            try
            {
                var cue = Cue(_playing);
                if (cue == null || cue.Sequence != seq.Sequence)
                {
                    _playing = FindCue(seq.Sequence);
                    cue = Cue(_playing);
                }
                var m = cue?.FindMarker(e.Tick, text);
                string label = null, group = null;
                var isDecision = false;
                if (m != null)
                {
                    var s = m.Script;
                    label = s.Label;
                    group = s.DecisionGroup;
                    isDecision = s.IsDecisionPoint;
                    if (isDecision) Emit(seq, InteractiveMusicEventType.DecisionPoint, _playing, -1, text, 0);
                    if (s.Actions.Length > 0)
                    {
                        if (!s.HasHook) RunAll(seq, s.Actions);
                        else
                        {
                            var before = Hooks.Get(s.HookIndex);
                            if (Hooks.TryFire(s.HookIndex, s.HookValue, s.KeepHook))
                            {
                                Emit(seq, InteractiveMusicEventType.HookFired, _playing, -1, s.HookName, before);
                                RunAll(seq, s.Actions);
                            }
                        }
                    }
                }
                RunCommands(seq, MusicCommandCondition.Marker, label, text, null);
                if (isDecision) RunCommands(seq, MusicCommandCondition.DecisionPoint, label, text, group);
            }
            finally { _eventTick = saved; }
        }

        private void RunAll(MidiSequencer seq, MusicAction[] actions)
        {
            for (var i = 0; i < actions.Length; i++) Run(seq, ref actions[i]);
        }

        /// <inheritdoc/>
        void ISequencerListener.OnBeat(MidiSequencer seq, long tick, int bar, int beat)
        {
            var saved = _eventTick;
            _eventTick = tick;
            try
            {
                RunCommands(seq, MusicCommandCondition.NextBeat, null, null, null);
                if (beat == 0) RunCommands(seq, MusicCommandCondition.NextBar, null, null, null);
            }
            finally { _eventTick = saved; }
        }

        /// <inheritdoc/>
        bool ISequencerListener.OnChannelMessage(MidiSequencer seq, long tick, ref MidiMessage m)
        {
            var ch = m.Channel;
            switch (m.Command)
            {
                case MidiCommand.NoteOn when m.Data2 > 0:
                {
                    var key = (ch << 7) | m.Data1;
                    if ((_disabledMask & (1 << ch)) != 0)
                    {
                        _noteShift[key] = 0;
                        return false;
                    }
                    var shift = _partTranspose[ch];
                    if (shift == 0)
                    {
                        _noteShift[key] = 0;
                        return true;
                    }
                    var n = m.Data1 + shift;
                    if (n < 0 || n > 127) return false;
                    _noteShift[key] = (sbyte)shift;
                    m = new MidiMessage(m.Status, (byte)n, m.Data2);
                    return true;
                }
                case MidiCommand.NoteOn:
                case MidiCommand.NoteOff:
                case MidiCommand.PolyPressure:
                {
                    var key = (ch << 7) | m.Data1;
                    var shift = _noteShift[key];
                    if (m.Command != MidiCommand.PolyPressure) _noteShift[key] = 0;
                    if (shift == 0) return true;
                    var n = m.Data1 + shift;
                    if (n < 0 || n > 127) return false;
                    m = new MidiMessage(m.Status, (byte)n, m.Data2);
                    return true;
                }
                case MidiCommand.ProgramChange:
                {
                    _songProgram[ch] = m.Data1;
                    var p = _partProgram[ch];
                    if (p >= 0) m = MidiMessage.ProgramChange(ch, p);
                    return true;
                }
                default:
                    return true;
            }
        }

        /// <inheritdoc/>
        bool ISequencerListener.OnSysEx(MidiSequencer seq, long tick, ReadOnlySpan<byte> data) => true;

        /// <inheritdoc/>
        void ISequencerListener.OnTransition(MidiSequencer seq, SequencerEventType kind, long fromTick, long toTick)
        {
            var saved = _eventTick;
            _eventTick = toTick;
            try
            {
                if (kind == SequencerEventType.SequenceChanged) HandleSwap(seq);
                else
                {
                    if (kind == SequencerEventType.Looped) RunCommands(seq, MusicCommandCondition.CueEnd, null, null, null);
                    else if (kind == SequencerEventType.Jumped && _pending.Active && !_pending.InBridge) Reschedule(seq);
                }
                ReapplyParts(seq);
            }
            finally { _eventTick = saved; }
        }

        /// <inheritdoc/>
        void ISequencerListener.OnSongEnd(MidiSequencer seq)
        {
            RunCommands(seq, MusicCommandCondition.CueEnd, null, null, null);
        }
    }
}
