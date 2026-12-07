// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Music
{
    /// <summary>A named group of instruments that fades as one (MIDI channels or audio stems).</summary>
    public sealed class MusicLayer
    {
        /// <summary>Creates a layer.</summary>
        public MusicLayer(string name, float baseVolume = 1f)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            BaseVolume = baseVolume;
        }

        /// <summary>Layer name (case-insensitive).</summary>
        public string Name { get; }

        /// <summary>Volume multiplier applied after states and parameters (mix balance).</summary>
        public float BaseVolume { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// A music state ("Explore", "EnemyNear", "Battle", "Night"...): target volumes for the layers, how fast to
    /// get there, and optionally a tempo, a transposition and a different song.
    /// <para>
    /// States stack by <see cref="Priority"/>. A full state (default) defines the whole mix: layers it does not
    /// list get <see cref="DefaultLayerVolume"/>. An <see cref="Additive"/> state only overrides the layers it
    /// lists; the others come from the next state below it (e.g. a "Night" overlay that only adds the night layer
    /// and quiets the melody, whatever the base state is).
    /// </para>
    /// </summary>
    public sealed class MusicState
    {
        private readonly List<KeyValuePair<string, float>> _layers = new List<KeyValuePair<string, float>>();

        /// <summary>Creates a state.</summary>
        public MusicState(string name, int priority = 0)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Priority = priority;
        }

        /// <summary>State name (case-insensitive).</summary>
        public string Name { get; }

        /// <summary>Higher-priority active states override lower ones.</summary>
        public int Priority { get; set; }

        /// <summary>Only override the listed layers (see class docs).</summary>
        public bool Additive { get; set; }

        /// <summary>Volume of layers a full state does not list. Default 0.</summary>
        public float DefaultLayerVolume { get; set; }

        /// <summary>Fade length when this state starts or stops applying. Default 2.</summary>
        public double FadeTime { get; set; } = 2.0;

        /// <summary>Unit of <see cref="FadeTime"/>.</summary>
        public MusicTimeUnit FadeUnit { get; set; } = MusicTimeUnit.Seconds;

        /// <summary>Tempo multiplier while this state applies (0 = inherit from the state below; 1 = as written).</summary>
        public double TempoScale { get; set; }

        /// <summary>Whether <see cref="Transpose"/> applies (otherwise inherited).</summary>
        public bool OverrideTranspose { get; set; }

        /// <summary>Transposition in semitones while this state applies.</summary>
        public int Transpose { get; set; }

        /// <summary>Song (or segment) to switch to while this state applies; null = inherit.</summary>
        public string Song { get; set; }

        /// <summary>When the song switch happens. Default next bar.</summary>
        public MusicTiming SongTiming { get; set; } = MusicTiming.NextBar;

        /// <summary>Where the new song starts. Default: keep the musical position.</summary>
        public PositionMapping SongMapping { get; set; } = PositionMapping.KeepPosition;

        /// <summary>Entry marker for <see cref="PositionMapping.Start"/> (MIDI) .</summary>
        public string EntryMarker { get; set; }

        /// <summary>The layer volumes this state lists.</summary>
        public IReadOnlyList<KeyValuePair<string, float>> Layers => _layers;

        /// <summary>Sets a layer's target volume (chainable).</summary>
        public MusicState SetLayer(string layer, float volume)
        {
            for (var i = 0; i < _layers.Count; i++)
            {
                if (!string.Equals(_layers[i].Key, layer, StringComparison.OrdinalIgnoreCase)) continue;
                _layers[i] = new KeyValuePair<string, float>(layer, volume);
                return this;
            }
            _layers.Add(new KeyValuePair<string, float>(layer, volume));
            return this;
        }

        /// <summary>True if this state lists <paramref name="layer"/>; returns its volume.</summary>
        public bool TryGetLayer(string layer, out float volume)
        {
            for (var i = 0; i < _layers.Count; i++)
            {
                if (!string.Equals(_layers[i].Key, layer, StringComparison.OrdinalIgnoreCase)) continue;
                volume = _layers[i].Value;
                return true;
            }
            volume = 0f;
            return false;
        }

        /// <inheritdoc/>
        public override string ToString() => $"{Name} (priority {Priority}{(Additive ? ", additive" : "")})";
    }

    /// <summary>Maps a continuous game parameter onto a layer's volume through a curve.</summary>
    public sealed class MusicParameterMapping
    {
        /// <summary>Creates a mapping.</summary>
        public MusicParameterMapping(string parameter, string layer, MusicCurve curve, ParameterBlend blend = ParameterBlend.Multiply)
        {
            Parameter = parameter;
            Layer = layer;
            Curve = curve ?? MusicCurve.Linear01;
            Blend = blend;
        }

        /// <summary>Parameter name.</summary>
        public string Parameter { get; }

        /// <summary>Layer name.</summary>
        public string Layer { get; }

        /// <summary>Parameter value → volume.</summary>
        public MusicCurve Curve { get; }

        /// <summary>How the curve value combines with the state's layer volume.</summary>
        public ParameterBlend Blend { get; }
    }

    /// <summary>
    /// Zelda-64-style adaptive mixing, engine-free: layers, stacked states and continuous parameters resolve
    /// to per-layer volumes that glide to their targets over each state's fade time. Players (MIDI layers,
    /// audio stems) call <see cref="Update"/> every frame and apply <see cref="GetLayerVolume(int)"/>,
    /// <see cref="TempoScale"/>, <see cref="Transpose"/> and song changes (<see cref="TryConsumeSongChange"/>).
    /// <para>Not thread-safe: use it from one thread (the main thread).</para>
    /// <example>
    /// <code>
    /// var sm = new MusicStateMachine(
    ///     new[] { new MusicLayer("base"), new MusicLayer("melody"), new MusicLayer("drums"), new MusicLayer("danger") },
    ///     new[] {
    ///         new MusicState("Explore").SetLayer("base", 1).SetLayer("melody", 1),
    ///         new MusicState("Riding", 1).SetLayer("base", 1).SetLayer("melody", 1).SetLayer("drums", 1),
    ///         new MusicState("Battle", 10) { Song = "battle", FadeTime = 0.5 },
    ///     },
    ///     new[] { new MusicParameterMapping("danger", "danger", MusicCurve.FadeIn(0.2f, 0.8f), ParameterBlend.Max) });
    /// sm.SetState("Explore");
    /// sm.SetStateActive("Battle", true);    // stacks on top; Explore returns when Battle is deactivated
    /// sm.SetParameter("danger", 0.6f);
    /// sm.Update(Time.deltaTime, secondsPerBeat: 0.5);
    /// </code>
    /// </example>
    /// </summary>
    public sealed class MusicStateMachine
    {
        private readonly MusicLayer[] _layers;
        private readonly MusicState[] _states;
        private readonly MusicParameterMapping[] _mappings;
        private readonly int[] _mappingLayer;
        private readonly Dictionary<string, float> _params = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly List<MusicState> _active = new List<MusicState>();
        private readonly List<int> _activeOrder = new List<int>();
        private readonly float[] _current, _target, _fadeLeft;
        private int _order;
        private MusicState _base;
        private MusicState _resolved;
        private bool _dirty = true;
        private double _pendingFade = -1;
        private MusicTimeUnit _pendingFadeUnit;
        private bool _paramDirty;
        private double _tempoCurrent = 1, _tempoTarget = 1, _tempoFadeLeft;
        private string _song;
        private bool _songChanged;
        private MusicState _songState;
        private bool _first = true;

        /// <summary>Creates a state machine.</summary>
        public MusicStateMachine(IEnumerable<MusicLayer> layers, IEnumerable<MusicState> states, IEnumerable<MusicParameterMapping> mappings = null)
        {
            _layers = new List<MusicLayer>(layers ?? Array.Empty<MusicLayer>()).ToArray();
            _states = new List<MusicState>(states ?? Array.Empty<MusicState>()).ToArray();
            _mappings = new List<MusicParameterMapping>(mappings ?? Array.Empty<MusicParameterMapping>()).ToArray();
            _mappingLayer = new int[_mappings.Length];
            for (var i = 0; i < _mappings.Length; i++) _mappingLayer[i] = IndexOfLayer(_mappings[i].Layer);
            _current = new float[_layers.Length];
            _target = new float[_layers.Length];
            _fadeLeft = new float[_layers.Length];
        }

        /// <summary>The layers.</summary>
        public IReadOnlyList<MusicLayer> Layers => _layers;

        /// <summary>The states.</summary>
        public IReadOnlyList<MusicState> States => _states;

        /// <summary>The parameter mappings.</summary>
        public IReadOnlyList<MusicParameterMapping> Mappings => _mappings;

        /// <summary>Fade time for target changes caused only by parameters (seconds). Default 0.25.</summary>
        public double ParameterSmoothing { get; set; } = 0.25;

        /// <summary>Song used when no active state names one.</summary>
        public string DefaultSong { get; set; }

        /// <summary>Raised when the resolved (top) state changes: (previous, current); names may be null.</summary>
        public event Action<string, string> StateChanged;

        /// <summary>The base state's name.</summary>
        public string BaseState => _base?.Name;

        /// <summary>The state currently on top of the stack (base or highest-priority overlay), or null.</summary>
        public MusicState CurrentState
        {
            get
            {
                Resolve();
                return _resolved;
            }
        }

        /// <summary>The current state's name, or null.</summary>
        public string CurrentStateName => CurrentState?.Name;

        /// <summary>Current tempo multiplier (gliding over state fades).</summary>
        public double TempoScale => _tempoCurrent;

        /// <summary>Current transposition.</summary>
        public int Transpose { get; private set; }

        /// <summary>The song the state stack asks for (or <see cref="DefaultSong"/>).</summary>
        public string Song => _song ?? DefaultSong;

        /// <summary>The state that asked for the current song (for its timing and mapping), or null.</summary>
        public MusicState SongState => _songState;

        /// <summary>Index of a layer by name, or −1.</summary>
        public int IndexOfLayer(string name)
        {
            for (var i = 0; i < _layers.Length; i++) if (string.Equals(_layers[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>A state by name, or null.</summary>
        public MusicState GetState(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (var i = 0; i < _states.Length; i++) if (string.Equals(_states[i].Name, name, StringComparison.OrdinalIgnoreCase)) return _states[i];
            return null;
        }

        /// <summary>Sets the base state (the bottom of the stack). Returns false if unknown.</summary>
        public bool SetState(string name)
        {
            var s = GetState(name);
            if (s == null) return false;
            if (s == _base) return true;
            _base = s;
            MarkChanged(s);
            return true;
        }

        /// <summary>Activates or deactivates an overlay state (stacked by priority). Returns false if unknown.</summary>
        public bool SetStateActive(string name, bool active)
        {
            var s = GetState(name);
            if (s == null) return false;
            var i = _active.IndexOf(s);
            if (active)
            {
                if (i >= 0) return true;
                _active.Add(s);
                _activeOrder.Add(++_order);
            }
            else
            {
                if (i < 0) return true;
                _active.RemoveAt(i);
                _activeOrder.RemoveAt(i);
            }
            MarkChanged(s);
            return true;
        }

        /// <summary>True if the state is the base state or an active overlay.</summary>
        public bool IsStateActive(string name)
        {
            var s = GetState(name);
            return s != null && (s == _base || _active.Contains(s));
        }

        /// <summary>Deactivates every overlay.</summary>
        public void ClearOverlays()
        {
            if (_active.Count == 0) return;
            var top = _active[0];
            for (var i = 1; i < _active.Count; i++) if (Higher(i, 0)) top = _active[i];
            _active.Clear();
            _activeOrder.Clear();
            MarkChanged(top);
        }

        /// <summary>Copies the active overlays (highest first) into <paramref name="result"/>.</summary>
        public void GetActiveOverlays(List<MusicState> result)
        {
            result.Clear();
            result.AddRange(_active);
            result.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        }

        /// <summary>Sets a parameter.</summary>
        public void SetParameter(string name, float value)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (_params.TryGetValue(name, out var old) && Math.Abs(old - value) < 1e-6f) return;
            _params[name] = value;
            _paramDirty = true;
        }

        /// <summary>A parameter's value (0 if never set).</summary>
        public float GetParameter(string name) => name != null && _params.TryGetValue(name, out var v) ? v : 0f;

        /// <summary>The names of every parameter used by a mapping or set so far.</summary>
        public void GetParameterNames(List<string> names)
        {
            names.Clear();
            foreach (var m in _mappings) if (m.Parameter != null && !names.Contains(m.Parameter)) names.Add(m.Parameter);
            foreach (var k in _params.Keys) if (!names.Contains(k)) names.Add(k);
        }

        /// <summary>A layer's current (gliding) volume.</summary>
        public float GetLayerVolume(int layer) => layer >= 0 && layer < _current.Length ? _current[layer] : 0f;

        /// <summary>A layer's current volume by name (0 if unknown).</summary>
        public float GetLayerVolume(string layer) => GetLayerVolume(IndexOfLayer(layer));

        /// <summary>A layer's target volume.</summary>
        public float GetLayerTarget(int layer) => layer >= 0 && layer < _target.Length ? _target[layer] : 0f;

        /// <summary>True while any layer or the tempo is still gliding.</summary>
        public bool IsFading
        {
            get
            {
                for (var i = 0; i < _fadeLeft.Length; i++) if (_fadeLeft[i] > 0f) return true;
                return _tempoFadeLeft > 0;
            }
        }

        /// <summary>
        /// Returns true once after the song asked for by the state stack changed, with the new song and the
        /// state that asked for it (null when returning to <see cref="DefaultSong"/>).
        /// </summary>
        public bool TryConsumeSongChange(out string song, out MusicState requestedBy)
        {
            Resolve();
            song = Song;
            requestedBy = _songState;
            if (!_songChanged) return false;
            _songChanged = false;
            return true;
        }

        /// <summary>
        /// Advances fades by <paramref name="deltaSeconds"/>. Beat/bar fade units use
        /// <paramref name="secondsPerBeat"/> and <paramref name="beatsPerBar"/> (the music's current tempo).
        /// The first call after construction snaps to the targets.
        /// </summary>
        public void Update(double deltaSeconds, double secondsPerBeat = 0.5, double beatsPerBar = 4)
        {
            Resolve();
            var stateFade = -1.0;
            if (_pendingFade >= 0)
            {
                stateFade = MusicTimingUtility.ToSeconds(_pendingFade, _pendingFadeUnit, secondsPerBeat, beatsPerBar);
                _pendingFade = -1;
            }
            if (stateFade >= 0 || _paramDirty || _first) ComputeTargets(_first ? 0 : stateFade);
            _paramDirty = false;
            if (_first)
            {
                for (var i = 0; i < _current.Length; i++) { _current[i] = _target[i]; _fadeLeft[i] = 0f; }
                _tempoCurrent = _tempoTarget;
                _tempoFadeLeft = 0;
                _first = false;
                return;
            }

            var dt = (float)Math.Max(0, deltaSeconds);
            for (var i = 0; i < _current.Length; i++)
            {
                if (_fadeLeft[i] <= dt)
                {
                    _current[i] = _target[i];
                    _fadeLeft[i] = 0f;
                    continue;
                }
                _current[i] += (_target[i] - _current[i]) * (dt / _fadeLeft[i]);
                _fadeLeft[i] -= dt;
            }
            if (_tempoFadeLeft <= deltaSeconds)
            {
                _tempoCurrent = _tempoTarget;
                _tempoFadeLeft = 0;
            }
            else
            {
                _tempoCurrent += (_tempoTarget - _tempoCurrent) * (deltaSeconds / _tempoFadeLeft);
                _tempoFadeLeft -= deltaSeconds;
            }
        }

        /// <summary>Jumps every layer and the tempo to their targets (no fade).</summary>
        public void SnapToTargets()
        {
            Resolve();
            ComputeTargets(0);
            for (var i = 0; i < _current.Length; i++) { _current[i] = _target[i]; _fadeLeft[i] = 0f; }
            _tempoCurrent = _tempoTarget;
            _tempoFadeLeft = 0;
            _first = false;
        }

        /// <summary>The target volume of each layer for the current stack and parameters (without fading).</summary>
        public float EvaluateLayerTarget(int layer)
        {
            Resolve();
            if (layer < 0 || layer >= _layers.Length) return 0f;
            var v = StateVolume(layer);
            for (var m = 0; m < _mappings.Length; m++)
            {
                if (_mappingLayer[m] != layer) continue;
                var c = _mappings[m].Curve.Evaluate(GetParameter(_mappings[m].Parameter));
                switch (_mappings[m].Blend)
                {
                    case ParameterBlend.Max: v = Math.Max(v, c); break;
                    case ParameterBlend.Min: v = Math.Min(v, c); break;
                    case ParameterBlend.Add: v += c; break;
                    case ParameterBlend.Override: v = c; break;
                    default: v *= c; break;
                }
            }
            v *= _layers[layer].BaseVolume;
            return v < 0f ? 0f : v > 1f ? 1f : v;
        }

        // ---- Internals --------------------------------------------------------------------------

        private void MarkChanged(MusicState changed)
        {
            _dirty = true;
            _pendingFade = changed.FadeTime;
            _pendingFadeUnit = changed.FadeUnit;
        }

        private bool Higher(int a, int b)
        {
            var pa = _active[a].Priority;
            var pb = _active[b].Priority;
            return pa > pb || (pa == pb && _activeOrder[a] > _activeOrder[b]);
        }

        // Fills `stack` with the active states, highest first; the base state is always last.
        private readonly List<MusicState> _stack = new List<MusicState>();

        private void BuildStack()
        {
            _stack.Clear();
            var idx = new List<int>(_active.Count);
            for (var i = 0; i < _active.Count; i++) idx.Add(i);
            idx.Sort((a, b) => Higher(a, b) ? -1 : Higher(b, a) ? 1 : 0);
            foreach (var i in idx) if (_active[i] != _base) _stack.Add(_active[i]);
            if (_base != null) _stack.Add(_base);
        }

        private void Resolve()
        {
            if (!_dirty) return;
            _dirty = false;
            BuildStack();
            var prev = _resolved;
            _resolved = _stack.Count > 0 ? _stack[0] : null;

            // Tempo, transpose and song come from the highest state that sets them.
            double tempo = 1;
            foreach (var s in _stack) if (s.TempoScale > 0) { tempo = s.TempoScale; break; }
            var transpose = 0;
            foreach (var s in _stack) if (s.OverrideTranspose) { transpose = s.Transpose; break; }
            string song = null;
            MusicState songState = null;
            foreach (var s in _stack) if (!string.IsNullOrEmpty(s.Song)) { song = s.Song; songState = s; break; }

            if (Math.Abs(tempo - _tempoTarget) > 1e-9)
            {
                _tempoTarget = tempo;
                _tempoFadeLeft = -1; // set in ComputeTargets with the fade time
            }
            Transpose = transpose;
            if (!string.Equals(song, _song, StringComparison.OrdinalIgnoreCase))
            {
                _songChanged = !_first || song != null;
                _song = song;
                _songState = songState;
            }
            if (prev != _resolved) StateChanged?.Invoke(prev?.Name, _resolved?.Name);
        }

        private float StateVolume(int layer)
        {
            var name = _layers[layer].Name;
            foreach (var s in _stack)
            {
                if (s.TryGetLayer(name, out var v)) return v;
                if (!s.Additive) return s.DefaultLayerVolume;
            }
            return 0f;
        }

        private void ComputeTargets(double stateFadeSeconds)
        {
            var paramFade = (float)Math.Max(0, ParameterSmoothing);
            for (var i = 0; i < _layers.Length; i++)
            {
                var t = EvaluateLayerTarget(i);
                if (Math.Abs(t - _target[i]) < 1e-6f && stateFadeSeconds < 0) continue;
                _target[i] = t;
                var fade = stateFadeSeconds >= 0 ? (float)stateFadeSeconds : paramFade;
                _fadeLeft[i] = stateFadeSeconds >= 0 ? fade : Math.Max(_fadeLeft[i], fade);
                if (Math.Abs(_current[i] - t) < 1e-6f) _fadeLeft[i] = 0f;
            }
            if (_tempoFadeLeft < 0) _tempoFadeLeft = Math.Max(0, stateFadeSeconds);
        }
    }
}
