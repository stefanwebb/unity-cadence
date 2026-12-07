// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// <b>Window ▸ Cadence ▸ Voice Monitor</b>: live view of the SoundManager in Play mode — every active voice
    /// (event, clip, bus, state, priority, volume with level meter, pitch, progress), and every bus with live
    /// volume, mute/solo, effective level, ducking and an output meter.
    /// </summary>
    public sealed class VoiceMonitorWindow : EditorWindow
    {
        private readonly List<SoundVoiceInfo> _voices = new List<SoundVoiceInfo>();
        private readonly List<SoundBus> _busOrder = new List<SoundBus>();
        private readonly List<int> _busDepth = new List<int>();
        private readonly Dictionary<SoundBus, float> _busMeter = new Dictionary<SoundBus, float>();
        private readonly Dictionary<int, float> _voiceMeter = new Dictionary<int, float>();
        private readonly float[] _scratch = new float[256];
        private Vector2 _scroll;
        private bool _meters = true;
        private double _nextRepaint;
        private bool _paused;

        private static readonly Color Bar = new Color(0.36f, 0.85f, 0.72f);
        private static readonly Color BarBg = new Color(0f, 0f, 0f, 0.25f);
        private static readonly Color DuckColor = new Color(1f, 0.6f, 0.25f);

        /// <summary>Opens the window.</summary>
        [MenuItem("Window/Cadence/Voice Monitor", priority = 2101)]
        public static void Open()
        {
            var w = GetWindow<VoiceMonitorWindow>();
            w.titleContent = new GUIContent("Voice Monitor", EditorGUIUtility.IconContent("AudioMixerController Icon").image);
            w.minSize = new Vector2(620f, 300f);
            w.Show();
        }

        private void OnEnable() => EditorApplication.update += Tick;
        private void OnDisable() => EditorApplication.update -= Tick;

        private void Tick()
        {
            if (!Application.isPlaying) return;
            var now = EditorApplication.timeSinceStartup;
            if (now < _nextRepaint) return;
            _nextRepaint = now + 0.066;
            Repaint();
        }

        private void OnGUI()
        {
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play mode to see active voices, bus levels and ducking.", MessageType.Info);
                DrawBusList(null);
                return;
            }
            var mgr = SoundManager.HasInstance ? SoundManager.Instance : null;
            DrawToolbar(mgr);
            if (mgr != null) mgr.GetActiveVoices(_voices); else _voices.Clear();
            ComputeMeters();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawVoices();
            EditorGUILayout.Space(10f);
            DrawBusList(mgr);
            EditorGUILayout.EndScrollView();
        }

        private void DrawToolbar(SoundManager mgr)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (mgr == null) GUILayout.Label("No SoundManager yet (created on first play).", EditorStyles.miniLabel);
                else
                {
                    var r = GUILayoutUtility.GetRect(180f, 16f, GUILayout.Width(180f));
                    r.y += 1f;
                    EditorGUI.ProgressBar(r, mgr.ActiveVoiceCount / (float)Mathf.Max(1, mgr.MaxVoices), $"Voices {mgr.ActiveVoiceCount} / {mgr.MaxVoices}");
                    GUILayout.Space(8f);
                    if (GUILayout.Button("Stop All", EditorStyles.toolbarButton, GUILayout.Width(60f))) mgr.StopAll(0.1f);
                    var p = GUILayout.Toggle(_paused, "Pause All", EditorStyles.toolbarButton, GUILayout.Width(66f));
                    if (p != _paused) { _paused = p; if (p) mgr.PauseAll(false); else mgr.ResumeAll(); }
                }
                GUILayout.FlexibleSpace();
                _meters = GUILayout.Toggle(_meters, "Meters", EditorStyles.toolbarButton, GUILayout.Width(56f));
            }
        }

        private void ComputeMeters()
        {
            _busMeter.Clear();
            _voiceMeter.Clear();
            if (!_meters) return;
            foreach (var v in _voices)
            {
                if (v.Source == null || v.State == SoundVoiceState.Delayed || v.State == SoundVoiceState.Paused) continue;
                v.Source.GetOutputData(_scratch, 0);
                double s = 0;
                foreach (var x in _scratch) s += x * x;
                var rms = Mathf.Sqrt((float)(s / _scratch.Length));
                _voiceMeter[v.Handle.Id] = rms;
                for (var b = v.Bus; b != null; b = b.Parent)
                {
                    _busMeter.TryGetValue(b, out var acc);
                    _busMeter[b] = Mathf.Sqrt(acc * acc + rms * rms);
                }
            }
        }

        private static readonly float[] Cols = { 150f, 120f, 80f, 64f, 36f, 110f, 44f, 120f, 28f, 24f };
        private static readonly string[] Heads = { "Event", "Clip", "Bus", "State", "Prio", "Volume", "Pitch", "Time", "3D", "" };

        private void DrawVoices()
        {
            EditorGUILayout.LabelField($"Active voices ({_voices.Count})", EditorStyles.boldLabel);
            var head = EditorGUILayout.GetControlRect();
            var x = head.x;
            for (var i = 0; i < Heads.Length; i++) { GUI.Label(new Rect(x, head.y, Cols[i], head.height), Heads[i], EditorStyles.miniBoldLabel); x += Cols[i] + 4f; }

            if (_voices.Count == 0) { EditorGUILayout.LabelField("  (silence)", EditorStyles.centeredGreyMiniLabel); return; }
            for (var row = 0; row < _voices.Count; row++)
            {
                var v = _voices[row];
                var r = EditorGUILayout.GetControlRect();
                if (row % 2 == 1) EditorGUI.DrawRect(new Rect(r.x - 2f, r.y, r.width + 4f, r.height), new Color(0f, 0f, 0f, 0.08f));
                x = r.x;
                Rect Cell(int c) { var cr = new Rect(x, r.y, Cols[c], r.height); x += Cols[c] + 4f; return cr; }

                var evtRect = Cell(0);
                if (v.Event != null) { if (GUI.Button(evtRect, v.Event.name, EditorStyles.label)) EditorGUIUtility.PingObject(v.Event); }
                else GUI.Label(evtRect, "(clip)", EditorStyles.miniLabel);
                GUI.Label(Cell(1), v.Clip != null ? v.Clip.name : "-", EditorStyles.miniLabel);
                GUI.Label(Cell(2), v.Bus != null ? v.Bus.name : "-", EditorStyles.miniLabel);
                var stateColor = v.State == SoundVoiceState.Playing ? new Color(0.45f, 0.9f, 0.6f) : v.State == SoundVoiceState.Stopping ? new Color(1f, 0.6f, 0.4f) : new Color(0.8f, 0.8f, 0.5f);
                var c = GUI.contentColor; GUI.contentColor = stateColor;
                GUI.Label(Cell(3), v.State.ToString(), EditorStyles.miniLabel);
                GUI.contentColor = c;
                GUI.Label(Cell(4), v.Priority.ToString(), EditorStyles.miniLabel);
                var volRect = Cell(5);
                _voiceMeter.TryGetValue(v.Handle.Id, out var level);
                DrawLevel(volRect, v.Volume, _meters ? level * 1.41f : -1f, SoundBusEditor.DbText(v.Volume));
                GUI.Label(Cell(6), v.Pitch.ToString("0.00"), EditorStyles.miniLabel);
                var tRect = Cell(7);
                var frac = v.Length > 0f ? Mathf.Clamp01(v.Time / v.Length) : 0f;
                EditorGUI.ProgressBar(tRect, frac, v.Loop ? $"{v.Time:0.0}s ⟳" : $"{v.Time:0.0} / {v.Length:0.0}s");
                GUI.Label(Cell(8), v.Is3D ? "3D" : "2D", EditorStyles.miniLabel);
                if (GUI.Button(Cell(9), "■", EditorStyles.miniButton)) v.Handle.Stop();
            }
        }

        private void DrawBusList(SoundManager mgr)
        {
            EditorGUILayout.LabelField("Buses", EditorStyles.boldLabel);
            BuildBusOrder();
            if (_busOrder.Count == 0)
            {
                EditorGUILayout.LabelField("  No SoundBus assets loaded. Create them with Assets ▸ Create ▸ Cadence ▸ Bus Hierarchy.", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            for (var i = 0; i < _busOrder.Count; i++)
            {
                var bus = _busOrder[i];
                var r = EditorGUILayout.GetControlRect(false, 20f);
                var indent = _busDepth[i] * 14f;
                var nameRect = new Rect(r.x + indent, r.y, 120f - Mathf.Min(indent, 60f), r.height);
                if (GUI.Button(nameRect, bus.name, EditorStyles.boldLabel)) EditorGUIUtility.PingObject(bus);
                var x = r.x + 124f;

                if (Application.isPlaying)
                {
                    var vol = GUI.HorizontalSlider(new Rect(x, r.y + 2f, 110f, r.height), bus.Volume, 0f, 1f);
                    if (!Mathf.Approximately(vol, bus.Volume)) bus.Volume = vol;
                    x += 114f;
                    GUI.Label(new Rect(x, r.y, 56f, r.height), SoundBusEditor.DbText(bus.Volume), EditorStyles.miniLabel);
                    x += 58f;
                    var mute = GUI.Toggle(new Rect(x, r.y + 1f, 24f, 18f), bus.Mute, "M", EditorStyles.miniButtonLeft);
                    if (mute != bus.Mute) bus.Mute = mute;
                    var solo = GUI.Toggle(new Rect(x + 24f, r.y + 1f, 24f, 18f), bus.Solo, "S", EditorStyles.miniButtonRight);
                    if (solo != bus.Solo) bus.Solo = solo;
                    x += 54f;
                    _busMeter.TryGetValue(bus, out var level);
                    DrawLevel(new Rect(x, r.y + 2f, 120f, 16f), bus.EffectiveVolume, _meters ? level * 1.41f : -1f, "eff " + SoundBusEditor.DbText(bus.EffectiveVolume));
                    x += 124f;
                    var duck = bus.CurrentDuckDb;
                    var dr = new Rect(x, r.y + 2f, 80f, 16f);
                    EditorGUI.DrawRect(dr, BarBg);
                    if (duck < -0.05f) EditorGUI.DrawRect(new Rect(dr.x, dr.y, dr.width * Mathf.Clamp01(-duck / 30f), dr.height), DuckColor);
                    GUI.Label(dr, duck < -0.05f ? $" duck {duck:0.0} dB" : " no duck", EditorStyles.miniLabel);
                    x += 84f;
                    GUI.Label(new Rect(x, r.y, 80f, r.height), $"{bus.ActiveVoiceCount} voice{(bus.ActiveVoiceCount == 1 ? "" : "s")}{(bus.IsSoloSilenced ? " (solo-muted)" : "")}", EditorStyles.miniLabel);
                }
                else
                {
                    GUI.Label(new Rect(x, r.y, 200f, r.height), "default " + SoundBusEditor.DbText(bus.DefaultVolume), EditorStyles.miniLabel);
                }
            }
        }

        private void BuildBusOrder()
        {
            _busOrder.Clear();
            _busDepth.Clear();
            var all = SoundBus.All;
            for (var i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (b == null) continue;
                var p = b.Parent;
                var parentLoaded = false;
                for (var j = 0; j < all.Count; j++) if (all[j] == p) parentLoaded = true;
                if (p == null || !parentLoaded) AddBusRecursive(b, 0, all);
            }
        }

        private void AddBusRecursive(SoundBus b, int depth, IReadOnlyList<SoundBus> all)
        {
            if (depth > 16 || _busOrder.Contains(b)) return;
            _busOrder.Add(b);
            _busDepth.Add(depth);
            for (var i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].Parent == b) AddBusRecursive(all[i], depth + 1, all);
        }

        private static void DrawLevel(Rect r, float volume, float meter, string label)
        {
            EditorGUI.DrawRect(r, BarBg);
            EditorGUI.DrawRect(new Rect(r.x, r.y + r.height - 3f, r.width * Mathf.Clamp01(volume), 3f), new Color(1f, 1f, 1f, 0.35f));
            if (meter >= 0f)
            {
                var db = SoundMath.LinearToDb(meter);
                var t = Mathf.Clamp01((db + 60f) / 60f);
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width * t, r.height - 3f), t > 0.95f ? new Color(1f, 0.4f, 0.35f) : Bar);
            }
            GUI.Label(r, " " + label, EditorStyles.miniLabel);
        }
    }
}
