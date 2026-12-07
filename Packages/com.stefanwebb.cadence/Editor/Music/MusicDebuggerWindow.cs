// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Play-mode Music Debugger: pick a music player (interactive MIDI, layered MIDI or stems) and see its
    /// current cue/state, the pending transition, the bar:beat position, layer volumes as bars, parameters with
    /// live sliders, states and cues to poke, hooks to arm, commands to trigger, MIDI parts and a log of recent
    /// markers.
    /// </summary>
    public sealed class MusicDebuggerWindow : EditorWindow
    {
        private const int MaxLog = 40;

        private readonly MusicDebugInfo _info = new MusicDebugInfo();
        private readonly List<MonoBehaviour> _players = new List<MonoBehaviour>();
        private readonly List<string> _log = new List<string>();
        private int _selected;
        private IMusicPlayer _subscribed;
        private Vector2 _scroll;
        private double _nextRefresh;
        private string _newHook = "hook";
        private MusicStinger _stinger;

        /// <summary>Opens the window.</summary>
        [MenuItem("Window/Cadence/Music Debugger")]
        public static void Open() => GetWindow<MusicDebuggerWindow>("Music Debugger");

        /// <summary>Opens the window with a player selected.</summary>
        public static void Open(MonoBehaviour player)
        {
            var w = GetWindow<MusicDebuggerWindow>("Music Debugger");
            w.RefreshPlayers();
            var i = w._players.IndexOf(player);
            if (i >= 0) w._selected = i;
        }

        private void OnEnable() => EditorApplication.update += Tick;

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Subscribe(null);
        }

        private void Tick()
        {
            if (!Application.isPlaying) return;
            if (EditorApplication.timeSinceStartup < _nextRefresh) return;
            _nextRefresh = EditorApplication.timeSinceStartup + 0.08;
            Repaint();
        }

        private void RefreshPlayers()
        {
            _players.Clear();
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
                if (mb is IMusicPlayer) _players.Add(mb);
            _players.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (_selected >= _players.Count) _selected = 0;
        }

        private void Subscribe(IMusicPlayer player)
        {
            if (_subscribed == player) return;
            if (_subscribed != null)
            {
                _subscribed.MusicMarker -= OnMarker;
                _subscribed.CueChanged -= OnCue;
                _subscribed.StateChanged -= OnState;
            }
            _subscribed = player;
            if (player != null)
            {
                player.MusicMarker += OnMarker;
                player.CueChanged += OnCue;
                player.StateChanged += OnState;
            }
        }

        private void AddLog(string text)
        {
            _log.Insert(0, $"{Time.time,8:0.00}  {text}");
            if (_log.Count > MaxLog) _log.RemoveAt(_log.Count - 1);
        }

        private void OnMarker(string m) => AddLog("marker  " + m);

        private void OnCue(string a, string b) => AddLog($"cue     {a ?? "-"} → {b ?? "-"}");

        private void OnState(string a, string b) => AddLog($"state   {a ?? "-"} → {b ?? "-"}");

        private void OnGUI()
        {
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to inspect music players.", MessageType.Info);
                return;
            }
            if (Event.current.type == EventType.Layout) RefreshPlayers();
            if (_players.Count == 0)
            {
                EditorGUILayout.HelpBox("No music player in the scene (InteractiveMusicPlayer, LayeredMusicPlayer or StemMusicPlayer).", MessageType.Info);
                return;
            }
            var names = new string[_players.Count];
            for (var i = 0; i < names.Length; i++) names[i] = $"{_players[i].name} ({_players[i].GetType().Name})";
            _selected = EditorGUILayout.Popup("Player", Mathf.Clamp(_selected, 0, names.Length - 1), names);
            var mb = _players[_selected];
            var player = mb as IMusicPlayer;
            if (player == null) return;
            Subscribe(player);
            player.GetDebugInfo(_info);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawHeader(player, mb);
            DrawStates(player);
            DrawLayers();
            DrawParameters(player);
            DrawHooks(player);
            DrawCommands(player);
            DrawParts(mb);
            DrawStinger();
            DrawLog();
            EditorGUILayout.EndScrollView();
        }

        private void DrawHeader(IMusicPlayer player, MonoBehaviour mb)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(_info.Kind ?? "", EditorStyles.boldLabel, GUILayout.Width(130));
                    if (GUILayout.Button(player.IsPlaying ? "Stop" : "Play", GUILayout.Width(60)))
                    {
                        if (player.IsPlaying) player.Stop(1f); else player.Play();
                    }
                    if (GUILayout.Button("Select", GUILayout.Width(60))) Selection.activeObject = mb;
                }
                EditorGUILayout.LabelField("Cue / segment", _info.Cue ?? "—");
                EditorGUILayout.LabelField("State", _info.State ?? "—");
                if (_info.PendingCue != null) EditorGUILayout.LabelField("Pending", $"→ {_info.PendingCue}  ({_info.PendingWhen})", EditorStyles.boldLabel);
                if (player.TryGetMusicPosition(out var p))
                {
                    EditorGUILayout.LabelField("Position", $"bar {p.Bar + 1}  beat {p.Beat + 1}  ({p.BeatsPerBar}/{p.BeatUnit}, {p.Bpm:0.#} BPM)");
                    var r = GUILayoutUtility.GetRect(10, 14, GUILayout.ExpandWidth(true));
                    var w = r.width / p.BeatsPerBar;
                    for (var b = 0; b < p.BeatsPerBar; b++)
                    {
                        var cell = new Rect(r.x + b * w + 1, r.y, w - 2, r.height);
                        var c = b == p.Beat ? Color.Lerp(new Color(0.3f, 0.3f, 0.3f), new Color(1f, 0.8f, 0.2f), (float)(1 - p.BeatFraction)) : new Color(0.25f, 0.25f, 0.25f);
                        EditorGUI.DrawRect(cell, c);
                    }
                }
                else EditorGUILayout.LabelField("Position", "not playing");
            }
        }

        private void DrawStates(IMusicPlayer player)
        {
            if (_info.States.Count == 0 && _info.Cues.Count == 0) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (_info.States.Count > 0)
                {
                    EditorGUILayout.LabelField("States  (click: base • toggle: overlay)", EditorStyles.boldLabel);
                    if (_info.ActiveStates.Count > 0) EditorGUILayout.LabelField("Active", string.Join("  >  ", _info.ActiveStates));
                    foreach (var s in _info.States)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            var isCurrent = s == _info.State;
                            if (GUILayout.Button((isCurrent ? "● " : "") + s, GUILayout.MinWidth(120))) player.SetState(s);
                            var active = _info.ActiveStates.Contains(s);
                            var now = GUILayout.Toggle(active, "overlay", GUILayout.Width(70));
                            if (now != active) player.SetStateActive(s, now);
                        }
                    }
                }
                if (_info.Cues.Count > 0)
                {
                    EditorGUILayout.LabelField("Cues / segments  (click: request)", EditorStyles.boldLabel);
                    var perRow = Mathf.Max(1, (int)((position.width - 40) / 140));
                    for (var i = 0; i < _info.Cues.Count; i += perRow)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            for (var k = i; k < Math.Min(_info.Cues.Count, i + perRow); k++)
                            {
                                var label = _info.Cues[k];
                                var cueName = label.EndsWith(" (bridge)") ? label.Substring(0, label.Length - 9) : label;
                                GUI.enabled = !label.EndsWith(" (bridge)");
                                if (GUILayout.Button((cueName == _info.Cue ? "● " : "") + label, GUILayout.Width(135))) player.RequestCue(cueName);
                                GUI.enabled = true;
                            }
                        }
                    }
                }
            }
        }

        private void DrawLayers()
        {
            if (_info.Layers.Count == 0) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Layers", EditorStyles.boldLabel);
                foreach (var l in _info.Layers)
                {
                    var r = EditorGUILayout.GetControlRect();
                    var label = new Rect(r.x, r.y, 100, r.height);
                    var bar = new Rect(r.x + 104, r.y + 2, r.width - 150, r.height - 4);
                    EditorGUI.LabelField(label, l.Name);
                    EditorGUI.DrawRect(bar, new Color(0.15f, 0.15f, 0.15f));
                    EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(l.Volume), bar.height), new Color(0.3f, 0.75f, 0.45f));
                    EditorGUI.DrawRect(new Rect(bar.x + bar.width * Mathf.Clamp01(l.Target) - 1, bar.y - 2, 2, bar.height + 4), Color.white);
                    EditorGUI.LabelField(new Rect(bar.xMax + 4, r.y, 44, r.height), $"{l.Volume:0.00}");
                }
            }
        }

        private void DrawParameters(IMusicPlayer player)
        {
            if (_info.Parameters.Count == 0) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Parameters", EditorStyles.boldLabel);
                foreach (var p in _info.Parameters)
                {
                    var max = p.Max > p.Min ? p.Max : p.Min + 1f;
                    var v = EditorGUILayout.Slider(p.Name, p.Value, p.Min, max);
                    if (!Mathf.Approximately(v, p.Value)) player.SetParameter(p.Name, v);
                }
            }
        }

        private void DrawHooks(IMusicPlayer player)
        {
            if (!(player is InteractiveMusicPlayer) && _info.Hooks.Count == 0) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Hooks  (non-zero = armed)", EditorStyles.boldLabel);
                foreach (var kv in _info.Hooks)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var style = kv.Value != 0 ? EditorStyles.boldLabel : EditorStyles.label;
                        EditorGUILayout.LabelField((kv.Value != 0 ? "● " : "○ ") + kv.Key, style, GUILayout.Width(160));
                        var v = EditorGUILayout.IntField(kv.Value, GUILayout.Width(50));
                        if (v != kv.Value) player.SetHook(kv.Key, v);
                        if (GUILayout.Button("Arm", GUILayout.Width(45))) player.SetHook(kv.Key, 1);
                        if (GUILayout.Button("Clear", GUILayout.Width(45))) player.SetHook(kv.Key, 0);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    _newHook = EditorGUILayout.TextField(_newHook, GUILayout.Width(160));
                    if (GUILayout.Button("Arm new", GUILayout.Width(80)) && !string.IsNullOrEmpty(_newHook)) player.SetHook(_newHook, 1);
                }
            }
        }

        private void DrawCommands(IMusicPlayer player)
        {
            if (_info.CommandIds.Count == 0 && _info.Commands.Count == 0) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Commands", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    foreach (var id in _info.CommandIds)
                        if (GUILayout.Button(id, GUILayout.ExpandWidth(false))) player.Trigger(id);
                }
                foreach (var c in _info.Commands) EditorGUILayout.LabelField("queued: " + c, EditorStyles.miniLabel);
            }
        }

        private void DrawParts(MonoBehaviour mb)
        {
            if (_info.Parts.Count == 0) return;
            var interactive = mb as InteractiveMusicPlayer;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Parts (channels)", EditorStyles.boldLabel);
                for (var ch = 0; ch < _info.Parts.Count; ch++)
                {
                    var p = _info.Parts[ch];
                    var r = EditorGUILayout.GetControlRect();
                    var x = r.x;
                    EditorGUI.LabelField(new Rect(x, r.y, 28, r.height), (ch + 1).ToString());
                    x += 28;
                    var on = EditorGUI.Toggle(new Rect(x, r.y, 18, r.height), p.Enabled);
                    if (interactive != null && on != p.Enabled) interactive.SetPartEnabled(ch, on);
                    x += 20;
                    EditorGUI.LabelField(new Rect(x, r.y, 90, r.height), p.Name ?? "", EditorStyles.miniLabel);
                    x += 92;
                    var meter = new Rect(x, r.y + 3, 50, r.height - 6);
                    EditorGUI.DrawRect(meter, new Color(0.15f, 0.15f, 0.15f));
                    EditorGUI.DrawRect(new Rect(meter.x, meter.y, meter.width * Mathf.Clamp01(p.Level), meter.height), new Color(0.9f, 0.6f, 0.2f));
                    x += 56;
                    var volRect = new Rect(x, r.y, Mathf.Max(60, r.xMax - x - 120), r.height);
                    var vol = EditorGUI.Slider(volRect, p.Volume, 0f, 1f);
                    if (interactive != null && Mathf.Abs(vol - p.Volume) > 0.001f) interactive.SetPartVolume(ch, vol);
                    x = volRect.xMax + 4;
                    if (interactive != null)
                    {
                        var tr = EditorGUI.IntField(new Rect(x, r.y, 36, r.height), p.Transpose);
                        if (tr != p.Transpose) interactive.SetPartTranspose(ch, tr);
                        var prg = p.Program >= 0 ? GeneralMidi.GetProgramName(p.Program) : "song";
                        EditorGUI.LabelField(new Rect(x + 40, r.y, 80, r.height), prg, EditorStyles.miniLabel);
                    }
                }
            }
        }

        private void DrawStinger()
        {
            var director = MusicDirector.Instance;
            if (director == null) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Stingers (MusicDirector)", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    foreach (var s in director.StingerLibrary)
                        if (s != null && GUILayout.Button(s.name, GUILayout.ExpandWidth(false))) director.PlayStinger(s);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    _stinger = (MusicStinger)EditorGUILayout.ObjectField(_stinger, typeof(MusicStinger), false);
                    if (GUILayout.Button("Play", GUILayout.Width(50)) && _stinger != null) director.PlayStinger(_stinger);
                }
            }
        }

        private void DrawLog()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Recent markers and changes", EditorStyles.boldLabel);
                    if (GUILayout.Button("Clear", GUILayout.Width(50))) _log.Clear();
                }
                foreach (var l in _log) EditorGUILayout.LabelField(l, EditorStyles.miniLabel);
            }
        }
    }
}
