// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using System.IO;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// <b>Window ▸ Cadence ▸ SFX Generator</b>: design procedural sound effects. Preset generators, randomize and
    /// mutate, a slider for every parameter (with physical units), waveform display, history, copy/paste of
    /// compact parameter strings, and export to WAV, <see cref="SfxrClipAsset"/> and <see cref="SoundEvent"/>.
    /// When opened from an Sfxr Clip asset, edits apply to that asset (with Undo).
    /// </summary>
    public sealed class SfxGeneratorWindow : EditorWindow
    {
        private static readonly int[] Rates = { 22050, 32000, 44100, 48000 };
        private static readonly string[] RateNames = { "22050 Hz", "32000 Hz", "44100 Hz", "48000 Hz" };
        private static readonly string[] WaveNames = { "Square", "Saw", "Sine", "Noise", "Triangle", "Pink" };
        private static readonly string[] LeftGroups = { "Envelope", "Frequency", "Vibrato", "Arpeggio", "Duty" };
        private static readonly string[] RightGroups = { "Repeat", "Phaser", "Filter", "Output" };

        private static readonly Color[] PresetColors =
        {
            new Color(1f, 0.83f, 0.3f), new Color(1f, 0.45f, 0.4f), new Color(0.95f, 0.55f, 0.25f), new Color(0.55f, 0.85f, 0.4f),
            new Color(0.9f, 0.35f, 0.5f), new Color(0.45f, 0.75f, 1f), new Color(0.7f, 0.7f, 0.95f), new Color(0.7f, 0.6f, 0.45f),
            new Color(0.6f, 0.9f, 0.9f), new Color(0.65f, 0.5f, 0.35f), new Color(0.8f, 0.55f, 1f), new Color(0.8f, 0.8f, 0.8f),
            new Color(1f, 1f, 1f),
        };

        [SerializeField] private SfxrParams _params = new SfxrParams();
        [SerializeField] private SfxrClipAsset _asset;
        [SerializeField] private int _sampleRate = 44100;
        [SerializeField] private bool _autoPlay = true;
        [SerializeField] private List<string> _history = new List<string>();
        [SerializeField] private int _historyIndex = -1;
        [SerializeField] private SfxrPreset _lastPreset = SfxrPreset.PickupCoin;

        private float[] _samples;
        private int _samplesHash;
        private Vector2 _scroll;
        private bool _pendingPlay;
        private string _code = "";
        private GUIStyle _header, _tile, _groupTitle, _bigButton, _valueLabel;

        /// <summary>Opens the window (optionally editing <paramref name="asset"/>).</summary>
        [MenuItem("Window/Cadence/SFX Generator", priority = 2100)]
        public static void OpenMenu() => Open(null);

        /// <summary>Opens the window, editing <paramref name="asset"/> if given.</summary>
        public static SfxGeneratorWindow Open(SfxrClipAsset asset)
        {
            var w = GetWindow<SfxGeneratorWindow>();
            w.titleContent = new GUIContent("SFX Generator", EditorGUIUtility.IconContent("AudioSource Icon").image);
            w.minSize = new Vector2(560f, 520f);
            if (asset != null) w.Bind(asset);
            w.Show();
            return w;
        }

        private void OnEnable()
        {
            if (_params == null) _params = new SfxrParams();
            if (_history.Count == 0) PushHistory();
            _code = _params.ToCompactString();
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += Tick;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= Tick;
            if (EditorAudioPreview.IsPlayingFor(this)) EditorAudioPreview.Stop();
        }

        private void Tick()
        {
            if (EditorAudioPreview.IsPlayingFor(this)) Repaint();
        }

        private void OnUndoRedo()
        {
            if (_asset != null && _asset.parameters != null && !_asset.parameters.ContentEquals(_params))
            {
                _params.CopyFrom(_asset.parameters);
                _code = _params.ToCompactString();
                Repaint();
            }
        }

        private void Bind(SfxrClipAsset asset)
        {
            _asset = asset;
            if (asset.parameters == null) asset.parameters = new SfxrParams();
            _params.CopyFrom(asset.parameters);
            _sampleRate = asset.sampleRate;
            _history.Clear();
            _historyIndex = -1;
            PushHistory();
            _code = _params.ToCompactString();
        }

        // ---- Model ----------------------------------------------------------------------------------

        private float[] Samples
        {
            get
            {
                var h = _params.GetContentHash() * 31 + _sampleRate;
                if (_samples == null || h != _samplesHash)
                {
                    _samples = SfxrGenerator.Render(_params, _sampleRate);
                    _samplesHash = h;
                }
                return _samples;
            }
        }

        private void Commit(bool play)
        {
            _code = _params.ToCompactString();
            PushHistory();
            if (_asset != null)
            {
                Undo.RecordObject(_asset, "Edit Sfxr Clip");
                _asset.parameters.CopyFrom(_params);
                _asset.sampleRate = _sampleRate;
                _asset.Invalidate();
                EditorUtility.SetDirty(_asset);
            }
            if (play && _autoPlay) Play();
        }

        private void PushHistory()
        {
            var s = _params.ToCompactString();
            if (_historyIndex >= 0 && _historyIndex < _history.Count && _history[_historyIndex] == s) return;
            if (_historyIndex < _history.Count - 1) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            _history.Add(s);
            if (_history.Count > 200) _history.RemoveAt(0);
            _historyIndex = _history.Count - 1;
        }

        private void LoadHistory(int index)
        {
            if (index < 0 || index >= _history.Count) return;
            _historyIndex = index;
            if (SfxrParams.TryParse(_history[index], out var p))
            {
                _params.CopyFrom(p);
                _code = _history[index];
                if (_asset != null)
                {
                    Undo.RecordObject(_asset, "Edit Sfxr Clip");
                    _asset.parameters.CopyFrom(_params);
                    _asset.Invalidate();
                    EditorUtility.SetDirty(_asset);
                }
                if (_autoPlay) Play();
            }
        }

        private void Play() => EditorAudioPreview.PlaySamples(Samples, _sampleRate, 1f, this);

        // ---- GUI ------------------------------------------------------------------------------------

        private void InitStyles()
        {
            if (_header != null) return;
            _header = new GUIStyle(EditorStyles.boldLabel) { fontSize = 11, normal = { textColor = new Color(0.75f, 0.75f, 0.78f) } };
            _groupTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 11 };
            _tile = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, fixedHeight = 24f, padding = new RectOffset(10, 6, 2, 2) };
            _bigButton = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, fixedHeight = 32f };
            _valueLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
        }

        private void OnGUI()
        {
            InitStyles();
            HandleKeys();
            DrawToolbar();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawSidebar();
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawWaveformPanel();
                    _scroll = EditorGUILayout.BeginScrollView(_scroll);
                    DrawParameters();
                    EditorGUILayout.EndScrollView();
                }
            }
            DrawCodeBar();

            if (_pendingPlay && GUIUtility.hotControl == 0)
            {
                _pendingPlay = false;
                Commit(true);
            }
        }

        private void HandleKeys()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || EditorGUIUtility.editingTextField) return;
            if (e.keyCode == KeyCode.Space) { Play(); e.Use(); }
            else if (e.keyCode == KeyCode.M) { Mutate(); e.Use(); }
            else if (e.keyCode == KeyCode.R) { Randomize(); e.Use(); }
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("New", EditorStyles.toolbarButton, GUILayout.Width(40f)))
                {
                    _asset = null;
                    _params.Reset();
                    Commit(false);
                }
                if (GUILayout.Button("Open…", EditorStyles.toolbarButton, GUILayout.Width(50f)))
                {
                    var path = EditorUtility.OpenFilePanel("Open Sfxr Clip", Application.dataPath, "asset");
                    if (!string.IsNullOrEmpty(path))
                    {
                        path = ToProjectPath(path);
                        var a = AssetDatabase.LoadAssetAtPath<SfxrClipAsset>(path);
                        if (a != null) Bind(a);
                        else ShowNotification(new GUIContent("Not an Sfxr Clip asset"));
                    }
                }
                GUILayout.Space(8f);
                var newAsset = (SfxrClipAsset)EditorGUILayout.ObjectField(_asset, typeof(SfxrClipAsset), false, GUILayout.Width(190f));
                if (newAsset != _asset)
                {
                    if (newAsset != null) Bind(newAsset); else _asset = null;
                }
                GUILayout.Label(_asset != null ? "editing asset" : "unsaved", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();

                var ri = System.Array.IndexOf(Rates, _sampleRate);
                var nri = EditorGUILayout.Popup(ri < 0 ? 2 : ri, RateNames, EditorStyles.toolbarPopup, GUILayout.Width(80f));
                if (Rates[nri] != _sampleRate) { _sampleRate = Rates[nri]; Commit(false); }
                _autoPlay = GUILayout.Toggle(_autoPlay, "Auto-play", EditorStyles.toolbarButton, GUILayout.Width(70f));
                if (GUILayout.Button("Export ▾", EditorStyles.toolbarDropDown, GUILayout.Width(70f))) ShowExportMenu();
            }
        }

        private void DrawSidebar()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(160f)))
            {
                GUILayout.Space(6f);
                GUILayout.Label("GENERATE", _header);
                var bg = GUI.backgroundColor;
                for (var i = 0; i < SfxrPresets.Count; i++)
                {
                    var preset = (SfxrPreset)i;
                    GUI.backgroundColor = Color.Lerp(PresetColors[i % PresetColors.Length], Color.white, EditorGUIUtility.isProSkin ? 0f : 0.3f);
                    if (GUILayout.Button(SfxrPresets.DisplayName(preset), _tile))
                    {
                        _lastPreset = preset;
                        SfxrPresets.Apply(_params, preset, Random.Range(0, int.MaxValue));
                        Commit(true);
                    }
                }
                GUI.backgroundColor = bg;

                GUILayout.Space(8f);
                GUILayout.Label("VARY", _header);
                if (GUILayout.Button(new GUIContent("Mutate  (M)", "Nudge parameters slightly"))) Mutate();
                if (GUILayout.Button(new GUIContent("Randomize  (R)", "Completely random sound"))) Randomize();
                if (GUILayout.Button(new GUIContent("Again: " + SfxrPresets.DisplayName(_lastPreset), "Another variation of the last preset")))
                {
                    SfxrPresets.Apply(_params, _lastPreset, Random.Range(0, int.MaxValue));
                    Commit(true);
                }
                if (GUILayout.Button(new GUIContent("New Noise Seed"))) { _params.seed = Random.Range(0, int.MaxValue); Commit(true); }

                GUILayout.Space(8f);
                GUILayout.Label("HISTORY", _header);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(_historyIndex <= 0))
                        if (GUILayout.Button("◀ Back", EditorStyles.miniButtonLeft)) LoadHistory(_historyIndex - 1);
                    using (new EditorGUI.DisabledScope(_historyIndex >= _history.Count - 1))
                        if (GUILayout.Button("Fwd ▶", EditorStyles.miniButtonRight)) LoadHistory(_historyIndex + 1);
                }
                GUILayout.Label($"{_historyIndex + 1} / {_history.Count}", EditorStyles.centeredGreyMiniLabel);
                GUILayout.FlexibleSpace();
            }
        }

        private void Mutate()
        {
            _params.Mutate(Random.Range(0, int.MaxValue));
            Commit(true);
        }

        private void Randomize()
        {
            _params.Randomize(Random.Range(0, int.MaxValue));
            Commit(true);
        }

        private void DrawWaveformPanel()
        {
            GUILayout.Space(6f);
            var samples = Samples;
            var rect = GUILayoutUtility.GetRect(10f, 130f, GUILayout.ExpandWidth(true));
            rect.xMax -= 6f;
            var playing = EditorAudioPreview.IsPlayingFor(this) && EditorAudioPreview.CurrentClip != null;
            var playhead = playing && samples.Length > 0 ? EditorAudioPreview.Time * _sampleRate / samples.Length : -1f;
            WaveformView.Draw(rect, samples, playhead);
            if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition)) { Play(); Event.current.Use(); }

            var peak = 0f;
            double sum = 0;
            foreach (var s in samples) { var a = Mathf.Abs(s); if (a > peak) peak = a; sum += s * s; }
            var rms = samples.Length > 0 ? Mathf.Sqrt((float)(sum / samples.Length)) : 0f;

            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                var bg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.45f, 0.9f, 0.65f);
                if (GUILayout.Button("▶  Play  (Space)", _bigButton, GUILayout.Width(150f))) Play();
                GUI.backgroundColor = bg;
                GUILayout.Space(8f);
                using (new EditorGUILayout.VerticalScope())
                {
                    GUILayout.Label($"{samples.Length / (float)_sampleRate:0.000} s    peak {SoundBusEditor.DbText(peak)}    rms {SoundBusEditor.DbText(rms)}", EditorStyles.miniBoldLabel);
                    var wave = GUILayout.Toolbar((int)_params.waveType, WaveNames, EditorStyles.miniButton);
                    if (wave != (int)_params.waveType) { _params.waveType = (SfxrWaveType)wave; Commit(true); }
                }
                GUILayout.Space(6f);
            }
            GUILayout.Space(4f);
        }

        private void DrawParameters()
        {
            var twoColumns = position.width > 760f;
            if (twoColumns)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope()) foreach (var g in LeftGroups) DrawGroup(g);
                    using (new EditorGUILayout.VerticalScope()) foreach (var g in RightGroups) DrawGroup(g);
                }
            }
            else
            {
                foreach (var g in LeftGroups) DrawGroup(g);
                foreach (var g in RightGroups) DrawGroup(g);
            }
        }

        private void DrawGroup(string group)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label(group, _groupTitle);
                for (var i = 0; i < SfxrParams.ParamCount; i++)
                {
                    var id = (SfxrParamId)i;
                    var info = SfxrParams.GetInfo(id);
                    if (info.Group != group) continue;
                    DrawSlider(id, info);
                }
                if (group == "Output")
                {
                    var seed = EditorGUILayout.IntField(new GUIContent("Noise Seed", "Seed for noise waveforms"), _params.seed);
                    if (seed != _params.seed) { _params.seed = seed; _pendingPlay = true; }
                }
            }
        }

        private void DrawSlider(SfxrParamId id, SfxrParamInfo info)
        {
            var r = EditorGUILayout.GetControlRect();
            var labelW = 104f;
            var valueW = 78f;
            var resetW = 18f;
            var labelRect = new Rect(r.x, r.y, labelW, r.height);
            var sliderRect = new Rect(r.x + labelW, r.y, r.width - labelW - valueW - resetW - 4f, r.height);
            var valueRect = new Rect(sliderRect.xMax, r.y, valueW, r.height);
            var resetRect = new Rect(valueRect.xMax + 2f, r.y, resetW, r.height);

            var value = _params[id];
            var def = SfxrParams.GetDefault(id);
            EditorGUI.LabelField(labelRect, new GUIContent(info.Label, info.Tooltip));
            if (info.Bipolar && Event.current.type == EventType.Repaint)
            {
                var sliderOnly = new Rect(sliderRect.x, sliderRect.y, sliderRect.width - 54f, sliderRect.height);
                EditorGUI.DrawRect(new Rect(sliderOnly.center.x, sliderOnly.y + 3f, 1f, sliderOnly.height - 6f), new Color(1f, 1f, 1f, 0.25f));
            }
            EditorGUI.BeginChangeCheck();
            var nv = EditorGUI.Slider(sliderRect, value, info.Min, info.Max);
            if (EditorGUI.EndChangeCheck())
            {
                _params[id] = nv;
                _pendingPlay = true;
            }
            var active = value != def;
            var c = GUI.contentColor;
            if (!active) GUI.contentColor = new Color(1f, 1f, 1f, 0.45f);
            EditorGUI.LabelField(valueRect, SfxrParams.FormatValue(id, value), _valueLabel);
            GUI.contentColor = c;
            if (active && GUI.Button(resetRect, new GUIContent("↺", "Reset to default"), EditorStyles.miniLabel))
            {
                _params[id] = def;
                Commit(true);
            }
        }

        private void DrawCodeBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Code", EditorStyles.miniLabel, GUILayout.Width(34f));
                EditorGUI.BeginChangeCheck();
                _code = EditorGUILayout.TextField(_code, EditorStyles.toolbarTextField);
                if (EditorGUI.EndChangeCheck() && SfxrParams.TryParse(_code, out var parsed))
                {
                    _params.CopyFrom(parsed);
                    Commit(true);
                }
                if (GUILayout.Button("Copy", EditorStyles.toolbarButton, GUILayout.Width(44f)))
                {
                    EditorGUIUtility.systemCopyBuffer = _params.ToCompactString();
                    ShowNotification(new GUIContent("Copied"));
                }
                if (GUILayout.Button("Paste", EditorStyles.toolbarButton, GUILayout.Width(44f)))
                {
                    if (SfxrParams.TryParse(EditorGUIUtility.systemCopyBuffer, out var p)) { _params.CopyFrom(p); Commit(true); }
                    else ShowNotification(new GUIContent("Clipboard has no sfxr code"));
                }
            }
        }

        // ---- Export ---------------------------------------------------------------------------------

        private void ShowExportMenu()
        {
            var m = new GenericMenu();
            m.AddItem(new GUIContent("WAV File…"), false, () => ExportWav(false));
            m.AddItem(new GUIContent("WAV File + Sound Event…"), false, () => ExportWav(true));
            m.AddSeparator("");
            m.AddItem(new GUIContent("Sfxr Clip Asset…"), false, () => ExportSfxrAsset(false));
            m.AddItem(new GUIContent("Sfxr Clip Asset + Sound Event…"), false, () => ExportSfxrAsset(true));
            m.ShowAsContext();
        }

        private string DefaultName() => _asset != null ? _asset.name : SfxrPresets.DisplayName(_lastPreset).Replace(" / ", "_").Replace(" ", "_");

        private void ExportWav(bool withEvent)
        {
            var path = EditorUtility.SaveFilePanelInProject("Export WAV", DefaultName(), "wav", "Save the sound as a WAV file in the project.");
            if (string.IsNullOrEmpty(path)) return;
            WavFile.Write(Path.GetFullPath(path), Samples, 1, _sampleRate);
            AssetDatabase.ImportAsset(path);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            Object select = clip;
            if (withEvent && clip != null) select = CreateSoundEvent(Path.ChangeExtension(path, null) + " Event.asset", clip, null);
            Selection.activeObject = select;
            EditorGUIUtility.PingObject(select);
        }

        private void ExportSfxrAsset(bool withEvent)
        {
            var path = EditorUtility.SaveFilePanelInProject("Save Sfxr Clip", DefaultName(), "asset", "Save the parameters as an Sfxr Clip asset (generated at load).");
            if (string.IsNullOrEmpty(path)) return;
            var asset = CreateInstance<SfxrClipAsset>();
            asset.parameters = _params.Clone();
            asset.sampleRate = _sampleRate;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            Object select = asset;
            if (withEvent) select = CreateSoundEvent(Path.ChangeExtension(path, null) + " Event.asset", null, asset);
            Bind(asset);
            Selection.activeObject = select;
            EditorGUIUtility.PingObject(select);
        }

        internal static SoundEvent CreateSoundEvent(string path, AudioClip clip, SfxrClipAsset sfxr)
        {
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            var evt = CreateInstance<SoundEvent>();
            evt.entries.Add(new SoundEventEntry { clip = clip, sfxr = sfxr, weight = 1f });
            evt.spatialMode = SoundSpatialMode.TwoD;
            evt.pitch = new Vector2(0.97f, 1.03f);
            AssetDatabase.CreateAsset(evt, path);
            AssetDatabase.SaveAssets();
            return evt;
        }

        private static string ToProjectPath(string absolute)
        {
            absolute = absolute.Replace('\\', '/');
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).Replace('\\', '/');
            return absolute.StartsWith(root) ? absolute.Substring(root.Length + 1) : absolute;
        }
    }
}
