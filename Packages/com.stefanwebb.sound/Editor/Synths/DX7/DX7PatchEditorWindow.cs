// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Sound.Synths.DX7;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>
    /// <c>Window/Sonority/DX7 Patch Editor</c>: browse a DX7 bank (built-in or a .syx
    /// <see cref="SysExAsset"/>), edit every voice parameter, see the algorithm and envelopes,
    /// audition notes without entering Play Mode and save the bank as a .syx file. Edits support Undo.
    /// </summary>
    public sealed class DX7PatchEditorWindow : EditorWindow
    {
        private const string Title = "DX7 Patch Editor";
        private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        private static readonly string[] CurveNames = { "-LIN", "-EXP", "+EXP", "+LIN" };
        private static readonly string[] WaveNames = { "Triangle", "Saw Down", "Saw Up", "Square", "Sine", "S&H" };
        private static readonly string[] ModeNames = { "Ratio", "Fixed" };

        [SerializeField] private SysExAsset _asset;
        [SerializeField] private int _builtIn;            // index of the built-in bank, or -1 for asset / file
        [SerializeField] private string _bankName = "";
        [SerializeField] private byte[] _bankBytes;       // working copy (bulk dump); serialized for Undo
        [SerializeField] private int _voice;
        [SerializeField] private bool _dirty;
        [SerializeField] private int _operatorMask = 63;
        [SerializeField] private int _auditionNote = 60;
        [SerializeField] private int _velocity = 100;
        [SerializeField] private float _hold = 1.2f;
        [SerializeField] private bool _vintage;
        [SerializeField] private bool _chord;
        [SerializeField] private bool _auditionOnEdit = true;
        [SerializeField] private int _modWheel;
        [SerializeField] private int _pianoOctave = 2;

        private DX7Bank _bank;
        private Vector2 _scroll, _listScroll;
        private bool _auditionPending;
        private double _auditionAt;
        private int _highlightNote = -1;
        private static DX7Patch _clipboard;
        private GUIStyle _header, _listItem, _listItemSelected, _opHeader;

        /// <summary>Opens the window.</summary>
        [MenuItem("Window/Sonority/DX7 Patch Editor")]
        public static DX7PatchEditorWindow ShowWindow()
        {
            var w = GetWindow<DX7PatchEditorWindow>();
            w.titleContent = new GUIContent(Title);
            w.minSize = new Vector2(1180, 720);
            w.Show();
            return w;
        }

        /// <summary>Opens the window on a voice of a .syx asset.</summary>
        public static void Open(SysExAsset asset, int voice)
        {
            var w = ShowWindow();
            w.LoadAsset(asset);
            w._voice = Mathf.Clamp(voice, 0, 31);
        }

        /// <summary>Opens the window on a voice of a built-in bank (0 = Sonority FM 1, 1 = Sonority FM 2).</summary>
        public static void OpenBuiltIn(int bank, int voice)
        {
            var w = ShowWindow();
            w.LoadBuiltIn(bank);
            w._voice = Mathf.Clamp(voice, 0, 31);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent(Title);
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += OnEditorUpdate;
            if (_bankBytes == null || _bankBytes.Length == 0) LoadBuiltIn(0);
            else Decode();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= OnEditorUpdate;
            DX7Audition.Stop();
        }

        private void OnUndoRedo()
        {
            Decode();
            Repaint();
        }

        private void OnEditorUpdate()
        {
            if (_auditionPending && EditorApplication.timeSinceStartup >= _auditionAt && GUIUtility.hotControl == 0)
            {
                _auditionPending = false;
                Audition(_auditionNote);
            }
        }

        // ---- Bank loading / saving -----------------------------------------------------------

        private void Decode()
        {
            _bank = (_bankBytes != null ? DX7Bank.FromSysEx(_bankBytes, _bankName) : null) ?? new DX7Bank(_bankName);
        }

        private bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            return EditorUtility.DisplayDialog(Title, $"Discard unsaved changes to '{_bankName}'?", "Discard", "Cancel");
        }

        private void LoadBuiltIn(int index)
        {
            _asset = null;
            _builtIn = Mathf.Clamp(index, 0, DX7BuiltInBanks.Count - 1);
            _bankName = DX7BuiltInBanks.Names[_builtIn];
            _bankBytes = DX7BuiltInBanks.GetSysEx(_builtIn);
            _dirty = false;
            Decode();
        }

        private void LoadAsset(SysExAsset asset)
        {
            if (asset == null) return;
            var banks = DX7Bank.LoadAll(asset.Bytes, asset.name);
            if (banks.Count == 0)
            {
                EditorUtility.DisplayDialog(Title, $"'{asset.name}' does not contain a DX7 voice bank.", "OK");
                return;
            }
            if (banks.Count > 1) Debug.Log($"[Sonority] '{asset.name}' holds {banks.Count} banks; editing the first.", asset);
            if (!banks[0].ChecksumValid) Debug.LogWarning($"[Sonority] '{asset.name}': missing or wrong checksum (loaded anyway).", asset);
            _asset = asset;
            _builtIn = -1;
            _bankName = asset.name;
            _bankBytes = banks[0].ToSysEx();
            _dirty = false;
            Decode();
        }

        private void LoadFile()
        {
            var path = EditorUtility.OpenFilePanel("Import DX7 .syx", "", "syx");
            if (string.IsNullOrEmpty(path)) return;
            var banks = DX7Bank.LoadAll(File.ReadAllBytes(path), Path.GetFileNameWithoutExtension(path));
            if (banks.Count == 0) { EditorUtility.DisplayDialog(Title, "No DX7 voice data found in that file.", "OK"); return; }
            Undo.RecordObject(this, "Import DX7 Bank");
            _asset = null;
            _builtIn = -1;
            _bankName = banks[0].Name;
            _bankBytes = banks[0].ToSysEx();
            _dirty = true;
            Decode();
        }

        private string AssetPath => _asset != null ? AssetDatabase.GetAssetPath(_asset) : null;

        private bool CanSaveInPlace
        {
            get
            {
                var p = AssetPath;
                return !string.IsNullOrEmpty(p) && p.EndsWith(".syx", StringComparison.OrdinalIgnoreCase) && p.StartsWith("Assets/", StringComparison.Ordinal);
            }
        }

        private void Save()
        {
            if (!CanSaveInPlace) { SaveAs(); return; }
            WriteBank(AssetPath);
        }

        private void SaveAs()
        {
            var path = EditorUtility.SaveFilePanelInProject("Save DX7 Bank", string.IsNullOrEmpty(_bankName) ? "DX7 Bank" : _bankName, "syx",
                "Save the bank as a DX7 32-voice bulk dump (.syx)");
            if (string.IsNullOrEmpty(path)) return;
            WriteBank(path);
            _asset = AssetDatabase.LoadAssetAtPath<SysExAsset>(path);
            _builtIn = -1;
            _bankName = Path.GetFileNameWithoutExtension(path);
        }

        private void WriteBank(string path)
        {
            File.WriteAllBytes(path, _bank.ToSysEx());
            AssetDatabase.ImportAsset(path);
            _dirty = false;
            Debug.Log($"[Sonority] Saved DX7 bank '{path}'.");
        }

        private void ExportVoice()
        {
            var p = CurrentPatch;
            var path = EditorUtility.SaveFilePanelInProject("Export DX7 Voice", p.Name.Length > 0 ? p.Name : "Voice", "syx",
                "Save the voice as a DX7 single-voice dump (.syx)");
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllBytes(path, DX7SysEx.CreateSingleVoiceDump(p));
            AssetDatabase.ImportAsset(path);
        }

        private DX7Patch CurrentPatch => _bank.Voices[Mathf.Clamp(_voice, 0, 31)];

        /// <summary>Records Undo, applies an edit to the current patch and re-encodes the bank.</summary>
        private void Edit(string what, Action<DX7Patch> change)
        {
            Undo.RecordObject(this, "DX7 " + what);
            change(CurrentPatch);
            _bankBytes = _bank.ToSysEx();
            _dirty = true;
            if (_auditionOnEdit)
            {
                _auditionPending = true;
                _auditionAt = EditorApplication.timeSinceStartup + 0.3;
            }
        }

        private void Audition(int note)
        {
            _highlightNote = note;
            var notes = _chord ? new[] { note, note + 4, note + 7 } : new[] { note };
            DX7Audition.Play(CurrentPatch, notes, _velocity, _hold, _vintage, _operatorMask, _modWheel);
        }

        // ---- GUI -----------------------------------------------------------------------------

        private void InitStyles()
        {
            if (_header != null) return;
            _header = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            _opHeader = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft };
            _listItem = new GUIStyle(EditorStyles.label) { padding = new RectOffset(6, 4, 2, 2), font = EditorStyles.miniFont };
            _listItemSelected = new GUIStyle(_listItem);
            _listItemSelected.normal.textColor = Color.white;
            _listItemSelected.fontStyle = FontStyle.Bold;
        }

        private void OnGUI()
        {
            InitStyles();
            if (_bank == null) Decode();
            DrawToolbar();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawVoiceList();
                using (var sv = new EditorGUILayout.ScrollViewScope(_scroll))
                {
                    _scroll = sv.scrollPosition;
                    DrawVoice();
                }
            }
            DrawKeyboard();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var options = new List<string>();
                for (var i = 0; i < DX7BuiltInBanks.Count; i++) options.Add(DX7BuiltInBanks.Names[i] + " (built-in)");
                options.Add(_builtIn < 0 ? (_asset != null ? "Asset: " + _asset.name : "File: " + _bankName) : "SysEx asset…");
                var current = _builtIn >= 0 ? _builtIn : options.Count - 1;
                var choice = EditorGUILayout.Popup(current, options.ToArray(), EditorStyles.toolbarPopup, GUILayout.Width(220));
                if (choice != current && choice < DX7BuiltInBanks.Count)
                {
                    if (ConfirmDiscard()) LoadBuiltIn(choice);
                    GUIUtility.ExitGUI();
                }

                EditorGUI.BeginChangeCheck();
                var asset = (SysExAsset)EditorGUILayout.ObjectField(_asset, typeof(SysExAsset), false, GUILayout.Width(200));
                if (EditorGUI.EndChangeCheck() && asset != null && asset != _asset)
                {
                    if (ConfirmDiscard()) LoadAsset(asset);
                    GUIUtility.ExitGUI();
                }

                if (GUILayout.Button(new GUIContent("Import…", "Load a .syx file from anywhere on disk"), EditorStyles.toolbarButton, GUILayout.Width(60)))
                {
                    if (ConfirmDiscard()) LoadFile();
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("New Bank", "Start a bank of 32 INIT VOICEs"), EditorStyles.toolbarButton, GUILayout.Width(70)))
                {
                    if (ConfirmDiscard())
                    {
                        Undo.RecordObject(this, "New DX7 Bank");
                        _asset = null; _builtIn = -1; _bankName = "New Bank";
                        _bankBytes = new DX7Bank(_bankName).ToSysEx();
                        _dirty = true;
                        Decode();
                    }
                    GUIUtility.ExitGUI();
                }

                GUILayout.Space(8);
                using (new EditorGUI.DisabledScope(!_dirty && CanSaveInPlace))
                    if (GUILayout.Button(new GUIContent(CanSaveInPlace ? "Save" : "Save…", CanSaveInPlace ? AssetPath : "Built-in and imported banks are saved as a new .syx in Assets"), EditorStyles.toolbarButton, GUILayout.Width(55)))
                    {
                        Save();
                        GUIUtility.ExitGUI();
                    }
                if (GUILayout.Button("Save As…", EditorStyles.toolbarButton, GUILayout.Width(70))) { SaveAs(); GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("Export Voice…", "Save the current voice as a single-voice dump"), EditorStyles.toolbarButton, GUILayout.Width(95))) { ExportVoice(); GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(!_dirty))
                    if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(55)))
                    {
                        if (_asset != null) LoadAsset(_asset);
                        else if (_builtIn >= 0) LoadBuiltIn(_builtIn);
                        GUIUtility.ExitGUI();
                    }
                GUILayout.FlexibleSpace();
                if (_dirty) GUILayout.Label("● modified", EditorStyles.miniLabel, GUILayout.Width(64));
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("▶ Play", EditorStyles.toolbarButton, GUILayout.Width(55))) Audition(_auditionNote);
                if (GUILayout.Button("■ Stop", EditorStyles.toolbarButton, GUILayout.Width(50))) DX7Audition.Stop();
                GUILayout.Space(6);
                _vintage = GUILayout.Toggle(_vintage, new GUIContent("Vintage", "Audition through the lo-fi DX7 output stage"), EditorStyles.toolbarButton, GUILayout.Width(60));
                _chord = GUILayout.Toggle(_chord, new GUIContent("Chord", "Audition a major triad"), EditorStyles.toolbarButton, GUILayout.Width(50));
                _auditionOnEdit = GUILayout.Toggle(_auditionOnEdit, new GUIContent("Play on edit", "Re-audition after each change"), EditorStyles.toolbarButton, GUILayout.Width(80));
                GUILayout.Space(10);
                GUILayout.Label("Velocity", EditorStyles.miniLabel, GUILayout.Width(46));
                _velocity = EditorGUILayout.IntSlider(_velocity, 1, 127, GUILayout.Width(150));
                GUILayout.Label("Hold (s)", EditorStyles.miniLabel, GUILayout.Width(46));
                _hold = EditorGUILayout.Slider(_hold, 0.1f, 6f, GUILayout.Width(150));
                GUILayout.Label("Mod wheel", EditorStyles.miniLabel, GUILayout.Width(58));
                _modWheel = EditorGUILayout.IntSlider(_modWheel, 0, 127, GUILayout.Width(150));
                GUILayout.FlexibleSpace();
            }
        }

        private void DrawVoiceList()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(170)))
            {
                GUILayout.Label(_bankName, _header);
                using (var sv = new EditorGUILayout.ScrollViewScope(_listScroll, GUILayout.ExpandHeight(true)))
                {
                    _listScroll = sv.scrollPosition;
                    for (var i = 0; i < 32; i++)
                    {
                        var r = GUILayoutUtility.GetRect(150, 18, GUILayout.ExpandWidth(true));
                        var selected = i == _voice;
                        if (selected) EditorGUI.DrawRect(r, new Color(0.24f, 0.48f, 0.9f, 0.85f));
                        else if (i % 2 == 0) EditorGUI.DrawRect(r, new Color(1, 1, 1, 0.03f));
                        GUI.Label(r, $"{i + 1:00}  {_bank.Voices[i].Name}", selected ? _listItemSelected : _listItem);
                        var e = Event.current;
                        if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
                        {
                            if (e.button == 1) ShowVoiceMenu(i);
                            else { _voice = i; GUI.FocusControl(null); if (e.clickCount == 2) Audition(_auditionNote); }
                            e.Use();
                            Repaint();
                        }
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Copy", EditorStyles.miniButtonLeft)) _clipboard = CurrentPatch.Clone();
                    using (new EditorGUI.DisabledScope(_clipboard == null))
                        if (GUILayout.Button("Paste", EditorStyles.miniButtonMid)) Edit("Paste Voice", p => p.CopyFrom(_clipboard));
                    if (GUILayout.Button("Init", EditorStyles.miniButtonRight)) Edit("Init Voice", p => p.CopyFrom(new DX7Patch()));
                }
                GUILayout.Space(4);
            }
        }

        private void ShowVoiceMenu(int index)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Copy"), false, () => _clipboard = _bank.Voices[index].Clone());
            if (_clipboard != null) menu.AddItem(new GUIContent("Paste"), false, () => { _voice = index; Edit("Paste Voice", p => p.CopyFrom(_clipboard)); });
            else menu.AddDisabledItem(new GUIContent("Paste"));
            menu.AddItem(new GUIContent("Init Voice"), false, () => { _voice = index; Edit("Init Voice", p => p.CopyFrom(new DX7Patch())); });
            menu.AddItem(new GUIContent("Audition"), false, () => { _voice = index; Audition(_auditionNote); });
            menu.ShowAsContext();
        }

        // ---- Voice (global parameters) -------------------------------------------------------

        private void DrawVoice()
        {
            var p = CurrentPatch;
            GUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(300)))
                {
                    GUILayout.Label($"Voice {_voice + 1}", _header);
                    EditorGUI.BeginChangeCheck();
                    var name = EditorGUILayout.DelayedTextField(new GUIContent("Name", "Up to 10 characters; press Enter to apply"), p.Name);
                    if (EditorGUI.EndChangeCheck()) Edit("Rename Voice", x => x.Name = name);
                    Param("Algorithm", DX7Parameters.Algorithm, 1);
                    Param("Feedback", DX7Parameters.Feedback);
                    Toggle("Osc Key Sync", DX7Parameters.OscillatorSync);
                    EditorGUI.BeginChangeCheck();
                    var tr = EditorGUILayout.IntSlider(new GUIContent("Transpose", "Semitones relative to C3 (24 = none)"), p.Transpose - 24, -24, 24);
                    if (EditorGUI.EndChangeCheck()) Edit("Transpose", x => x.Transpose = tr + 24);

                    GUILayout.Space(6);
                    GUILayout.Label("LFO", EditorStyles.boldLabel);
                    Popup("Wave", DX7Parameters.LfoWave, WaveNames);
                    Param("Speed", DX7Parameters.LfoSpeed, 0, $"{DX7Tables.LfoSpeedHz(p.LfoSpeed):0.00} Hz");
                    Param("Delay", DX7Parameters.LfoDelay, 0, $"{DX7Tables.LfoDelaySeconds(p.LfoDelay):0.00} s");
                    Param("Pitch Mod Depth", DX7Parameters.LfoPitchModDepth);
                    Param("Amp Mod Depth", DX7Parameters.LfoAmpModDepth);
                    Toggle("Key Sync", DX7Parameters.LfoSync);
                    Param("Pitch Mod Sens", DX7Parameters.PitchModSensitivity);
                }

                GUILayout.Space(10);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(280)))
                {
                    GUILayout.Label($"Algorithm {p.AlgorithmNumber}", _header);
                    var r = GUILayoutUtility.GetRect(280, 200);
                    DX7EditorGui.DrawAlgorithm(r, p.Algorithm, p.Feedback, _operatorMask);
                    var legend = new GUIStyle(EditorStyles.miniLabel);
                    GUILayout.Label("Blue = carrier, orange = modulator, red = feedback loop", legend);
                }

                GUILayout.Space(10);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(380)))
                {
                    GUILayout.Label("Pitch EG", _header);
                    var r = GUILayoutUtility.GetRect(370, 90);
                    var pitch = DX7EnvelopeShape.Pitch(p, out var rel);
                    var range = 1f;
                    foreach (var pt in pitch) range = Mathf.Max(range, Mathf.Abs(pt.Value));
                    DX7EditorGui.DrawEnvelope(r, pitch, rel, new Color(0.6f, 0.9f, 0.5f), range, $"±{range:0.#} semitones");
                    var old = EditorGUIUtility.labelWidth;
                    EditorGUIUtility.labelWidth = 60;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUILayout.VerticalScope())
                            for (var i = 0; i < 4; i++) Param("Rate " + (i + 1), DX7Parameters.PitchRate1 + i);
                        using (new EditorGUILayout.VerticalScope())
                            for (var i = 0; i < 4; i++) Param("Level " + (i + 1), DX7Parameters.PitchLevel1 + i, 0, $"{DX7Tables.PitchEgSemitones(p.PitchLevels[i]):+0.0;-0.0;0}", 36);
                    }
                    EditorGUIUtility.labelWidth = old;
                }
            }

            GUILayout.Space(8);
            DrawOperators(p);
        }

        // ---- Operators -----------------------------------------------------------------------

        private void DrawOperators(DX7Patch p)
        {
            GUILayout.Label("Operators", _header);
            using (new EditorGUILayout.HorizontalScope())
            {
                for (var op = 0; op < 6; op++)
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(158)))
                        DrawOperator(p, op);
                }
            }
        }

        private void DrawOperator(DX7Patch p, int op)
        {
            var o = p.Operators[op];
            var carrier = DX7Algorithms.IsCarrier(p.Algorithm, op);
            var bit = 1 << (5 - op);
            using (new EditorGUILayout.HorizontalScope())
            {
                var c = GUI.color;
                GUI.color = carrier ? DX7EditorGui.CarrierColor : DX7EditorGui.ModulatorColor;
                GUILayout.Label("■", _opHeader, GUILayout.Width(12));
                GUI.color = c;
                GUILayout.Label($"OP{op + 1} {(carrier ? "carrier" : "mod")}", _opHeader);
                var on = GUILayout.Toggle((_operatorMask & bit) != 0, new GUIContent("", "Operator on/off (audition only)"), GUILayout.Width(16));
                if (on != ((_operatorMask & bit) != 0)) _operatorMask = on ? _operatorMask | bit : _operatorMask & ~bit;
            }
            GUILayout.Label(o.FrequencyLabel + $"   OL {o.OutputLevel}", EditorStyles.miniLabel);

            var r = GUILayoutUtility.GetRect(150, 56);
            var shape = OperatorShape(o, out var rel);
            DX7EditorGui.DrawEnvelope(r, shape, rel, carrier ? DX7EditorGui.CarrierColor : DX7EditorGui.ModulatorColor);

            var old = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 52;
            int P(DX7OperatorParam prm) => DX7Parameters.OperatorParameter(op, prm);

            Popup("Mode", P(DX7OperatorParam.OscillatorMode), ModeNames);
            Param("Coarse", P(DX7OperatorParam.FrequencyCoarse));
            Param("Fine", P(DX7OperatorParam.FrequencyFine));
            Param("Detune", P(DX7OperatorParam.Detune), -7);
            Param("Level", P(DX7OperatorParam.OutputLevel));
            GUILayout.Space(3);
            for (var i = 0; i < 4; i++) Param("Rate " + (i + 1), P(DX7OperatorParam.Rate1) + i);
            for (var i = 0; i < 4; i++) Param("Level " + (i + 1), P(DX7OperatorParam.Level1) + i);
            GUILayout.Space(3);
            Param("Vel Sens", P(DX7OperatorParam.VelocitySensitivity));
            Param("AMS", P(DX7OperatorParam.AmpModSensitivity));
            Param("Rate Scl", P(DX7OperatorParam.RateScaling));
            GUILayout.Space(3);
            Param("Break Pt", P(DX7OperatorParam.BreakPoint), 0, DX7Parameters.BreakPointName(o.BreakPoint), 28);
            Param("L Depth", P(DX7OperatorParam.LeftDepth));
            Param("R Depth", P(DX7OperatorParam.RightDepth));
            Popup("L Curve", P(DX7OperatorParam.LeftCurve), CurveNames);
            Popup("R Curve", P(DX7OperatorParam.RightCurve), CurveNames);
            EditorGUIUtility.labelWidth = old;
        }

        private readonly Dictionary<(long, int), KeyValuePair<List<DX7EnvelopeShape.Point>, float>> _shapeCache =
            new Dictionary<(long, int), KeyValuePair<List<DX7EnvelopeShape.Point>, float>>();

        /// <summary>Envelope shape of an operator for the audition note, cached by its EG parameters.</summary>
        private List<DX7EnvelopeShape.Point> OperatorShape(DX7Operator o, out float release)
        {
            long key = 0;
            for (var i = 0; i < 4; i++) key = (key << 7) | (long)o.Rates[i];
            for (var i = 0; i < 4; i++) key = (key << 7) | (long)o.Levels[i];
            var key2 = (_auditionNote << 3) | o.RateScaling;
            if (_shapeCache.TryGetValue((key, key2), out var hit)) { release = hit.Value; return hit.Key; }
            if (_shapeCache.Count > 512) _shapeCache.Clear();
            var shape = DX7EnvelopeShape.Operator(o, _auditionNote, out release);
            _shapeCache[(key, key2)] = new KeyValuePair<List<DX7EnvelopeShape.Point>, float>(shape, release);
            return shape;
        }

        // ---- Parameter controls --------------------------------------------------------------

        /// <summary>An integer slider for VCED parameter <paramref name="number"/>; <paramref name="offset"/> shifts the displayed value.</summary>
        private void Param(string label, int number, int offset = 0, string suffix = null, float suffixWidth = 52f)
        {
            var p = CurrentPatch;
            var max = DX7Parameters.MaxValue(number);
            var value = p.GetParameter(number);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                var shown = EditorGUILayout.IntSlider(new GUIContent(label, DX7Parameters.GetName(number)), value + offset, offset, max + offset);
                if (EditorGUI.EndChangeCheck())
                {
                    var v = shown - offset;
                    Edit(DX7Parameters.GetName(number), x => x.SetParameter(number, v));
                }
                if (suffix != null) GUILayout.Label(suffix, EditorStyles.miniLabel, GUILayout.Width(suffixWidth));
            }
        }

        private void Popup(string label, int number, string[] names)
        {
            var p = CurrentPatch;
            EditorGUI.BeginChangeCheck();
            var v = EditorGUILayout.Popup(label, Mathf.Clamp(p.GetParameter(number), 0, names.Length - 1), names);
            if (EditorGUI.EndChangeCheck()) Edit(DX7Parameters.GetName(number), x => x.SetParameter(number, v));
        }

        private void Toggle(string label, int number)
        {
            var p = CurrentPatch;
            EditorGUI.BeginChangeCheck();
            var v = EditorGUILayout.Toggle(label, p.GetParameter(number) != 0);
            if (EditorGUI.EndChangeCheck()) Edit(DX7Parameters.GetName(number), x => x.SetParameter(number, v ? 1 : 0));
        }

        // ---- Keyboard ------------------------------------------------------------------------

        private void DrawKeyboard()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Keyboard", EditorStyles.miniBoldLabel, GUILayout.Width(60));
                if (GUILayout.Button("◀", EditorStyles.toolbarButton, GUILayout.Width(22))) _pianoOctave = Mathf.Max(0, _pianoOctave - 1);
                GUILayout.Label($"C{_pianoOctave}–C{_pianoOctave + 4}", EditorStyles.miniLabel, GUILayout.Width(56));
                if (GUILayout.Button("▶", EditorStyles.toolbarButton, GUILayout.Width(22))) _pianoOctave = Mathf.Min(6, _pianoOctave + 1);
                GUILayout.Space(10);
                GUILayout.Label($"Audition note: {NoteNames[_auditionNote % 12]}{_auditionNote / 12 - 1} ({_auditionNote})", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label("Click a key to play; envelopes are drawn for the audition note.", EditorStyles.miniLabel);
            }
            var r = GUILayoutUtility.GetRect(position.width, 64, GUILayout.ExpandWidth(true));
            r = new Rect(r.x + 4, r.y + 2, r.width - 8, r.height - 4);
            var clicked = DX7EditorGui.Piano(r, (_pianoOctave + 1) * 12, 4, _highlightNote);
            if (clicked >= 0)
            {
                _auditionNote = clicked;
                Audition(clicked);
                Repaint();
            }
        }
    }
}
