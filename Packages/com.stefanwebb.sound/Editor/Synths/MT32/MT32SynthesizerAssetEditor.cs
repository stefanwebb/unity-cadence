// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>
    /// Inspector for <see cref="MT32SynthesizerAsset"/>: a retro LCD showing the running instance's
    /// display in Play mode, the settings, the 128 preset timbres, the rhythm key map, and SysEx tools
    /// (display messages and setup dumps).
    /// </summary>
    [CustomEditor(typeof(MT32SynthesizerAsset))]
    public sealed class MT32SynthesizerAssetEditor : UnityEditor.Editor
    {
        private MT32LcdRenderer _lcd;
        private static bool _showPresets, _showRhythm, _showSysEx = true, _showParts = true;
        private string _presetFilter = "";
        private string _message = "Insert disk 2";
        private MT32DumpContent _dumpContent = MT32DumpContent.Setup;
        private bool _addToStartup = true;
        private Vector2 _presetScroll, _rhythmScroll;
        private static string[] _presetInfo;

        private void OnEnable() { _lcd = new MT32LcdRenderer(); }

        private void OnDisable()
        {
            _lcd?.Dispose();
            _lcd = null;
        }

        /// <inheritdoc />
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        private MT32SynthesizerAsset Asset => (MT32SynthesizerAsset)target;

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            MT32Synthesizer running = null;
            if (Application.isPlaying) Asset.TryGetRunningInstance(out running);

            DrawLcd(running);
            EditorGUILayout.Space(4);

            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script");
            serializedObject.ApplyModifiedProperties();

            if (running != null) DrawRunningParts(running);
            DrawPresets();
            DrawRhythm(running);
            DrawSysExTools(running);
        }

        // ---- LCD -------------------------------------------------------------------------------------

        private void DrawLcd(MT32Synthesizer running)
        {
            var width = EditorGUIUtility.currentViewWidth - 40f;
            var height = Mathf.Max(40f, width / MT32LcdRenderer.Aspect + 8f);
            var rect = GUILayoutUtility.GetRect(width, height, GUILayout.ExpandWidth(true));
            string text;
            if (running != null) text = running.DisplayText;
            else text = (string.IsNullOrEmpty(Asset.powerUpMessage) ? MT32Lcd.DefaultPowerUpMessage : Asset.powerUpMessage).PadRight(MT32Lcd.Width);
            _lcd.Draw(rect, text);

            var row = GUILayoutUtility.GetRect(width, 18f, GUILayout.ExpandWidth(true));
            if (running != null) MT32LcdRenderer.DrawActivity(row, running.GetPartActivity);
            else MT32LcdRenderer.DrawActivity(row, p => 0f);

            using (new EditorGUILayout.HorizontalScope())
            {
                var status = running != null
                    ? $"Running: {running.ActivePartialCount}/{running.PartialLimit} partials, {running.DroppedNoteCount} dropped, {running.SysExCount} SysEx"
                    : Application.isPlaying ? "No running instance (start playback with this asset)" : "Shows the live display in Play mode";
                EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
                var theme = MT32LcdRenderer.CurrentTheme;
                var next = (MT32LcdRenderer.Theme)EditorGUILayout.EnumPopup(theme, GUILayout.Width(70));
                if (next != theme) MT32LcdRenderer.CurrentTheme = next;
            }
        }

        // ---- Parts -------------------------------------------------------------------------------------

        private static void DrawRunningParts(MT32Synthesizer s)
        {
            _showParts = EditorGUILayout.BeginFoldoutHeaderGroup(_showParts, "Parts (live)");
            if (_showParts)
            {
                for (var p = 0; p < MT32Synthesizer.PartCount; p++)
                {
                    var pt = s.Memory.GetPatchTemp(p);
                    var ch = s.GetPartChannel(p);
                    var name = p == MT32Synthesizer.RhythmPart ? "Rhythm" : s.GetPartTimbreName(p);
                    var prog = s.GetPartProgram(p);
                    EditorGUILayout.LabelField(
                        p < 8 ? $"Part {p + 1}" : "Rhythm",
                        $"ch {(ch >= 0 ? (ch + 1).ToString() : "off"),-3}  {name,-10}  {(prog >= 0 ? "#" + (prog + 1) : "")}  " +
                        $"lvl {pt[MT32PatchOffset.OutputLevel]}  pan {MT32Parameters.FormatPan(pt[MT32PatchOffset.Panpot])}  " +
                        $"partials {s.GetPartPartialCount(p)}/{s.Memory.System[MT32SystemOffset.PartialReserve + p]}",
                        EditorStyles.miniLabel);
                }
                EditorGUILayout.LabelField("Reverb", $"{s.ReverbMode}  time {s.ReverbTime}  level {s.ReverbLevel}   master volume {s.MasterLevel}", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        // ---- Presets -----------------------------------------------------------------------------------

        private void DrawPresets()
        {
            _showPresets = EditorGUILayout.BeginFoldoutHeaderGroup(_showPresets, "Preset Timbres (128)");
            if (_showPresets)
            {
                if (_presetInfo == null)
                {
                    _presetInfo = new string[128];
                    for (var i = 0; i < 128; i++)
                    {
                        var t = MT32Presets.GetPreset(i);
                        _presetInfo[i] = $"{MT32Structure.GetName(t.Structure12)} / {MT32Structure.GetName(t.Structure34)}, {t.PartialCount} partial(s)";
                    }
                }
                _presetFilter = EditorGUILayout.TextField("Filter", _presetFilter);
                EditorGUILayout.LabelField("Program change n selects patch n, which by default plays preset n (A = 1–64, B = 65–128).", EditorStyles.wordWrappedMiniLabel);
                _presetScroll = EditorGUILayout.BeginScrollView(_presetScroll, GUILayout.Height(260));
                for (var i = 0; i < 64; i++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        PresetCell(i);
                        PresetCell(i + 64);
                    }
                }
                EditorGUILayout.EndScrollView();
                if (GUILayout.Button("Open Timbre Editor…")) MT32TimbreEditorWindow.Open(Asset);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void PresetCell(int i)
        {
            var name = MT32Presets.Names[i];
            var visible = string.IsNullOrEmpty(_presetFilter) || name.ToLowerInvariant().Contains(_presetFilter.ToLowerInvariant());
            var label = visible ? $"{(i < 64 ? "A" : "B")}{(i & 63) + 1:00}  {i + 1,3}  {name}" : "";
            EditorGUILayout.LabelField(new GUIContent(label, visible ? _presetInfo[i] : null), EditorStyles.miniLabel, GUILayout.MinWidth(120));
        }

        // ---- Rhythm ------------------------------------------------------------------------------------

        private void DrawRhythm(MT32Synthesizer running)
        {
            _showRhythm = EditorGUILayout.BeginFoldoutHeaderGroup(_showRhythm, running != null ? "Rhythm Key Map (live)" : "Rhythm Key Map (default kit)");
            if (_showRhythm)
            {
                _rhythmScroll = EditorGUILayout.BeginScrollView(_rhythmScroll, GUILayout.Height(240));
                for (var key = MT32Address.RhythmFirstKey; key < MT32Address.RhythmFirstKey + MT32Address.RhythmKeyCount; key++)
                {
                    var k = running != null ? MT32RhythmKey.FromBytes(running.Memory.GetRhythmKey(key)) : MT32RhythmBank.DefaultKey(key);
                    if (k.Level == 0) continue;
                    EditorGUILayout.LabelField($"{key,3} {MidiNote.ToName(key),-4}",
                        $"{MT32RhythmBank.DescribeKeyTimbre(k.Timbre),-14} lvl {k.Level,3}  pan {MT32Parameters.FormatPan(k.Pan),-3} {(k.Reverb ? "rev" : "")}",
                        EditorStyles.miniLabel);
                }
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        // ---- SysEx tools -------------------------------------------------------------------------------

        private void DrawSysExTools(MT32Synthesizer running)
        {
            _showSysEx = EditorGUILayout.BeginFoldoutHeaderGroup(_showSysEx, "SysEx Tools");
            if (_showSysEx)
            {
                EditorGUILayout.LabelField("Display message", EditorStyles.boldLabel);
                _message = EditorGUILayout.TextField("Text (20 chars)", _message ?? "");
                if (_message.Length > MT32Lcd.Width) _message = _message.Substring(0, MT32Lcd.Width);
                var msg = MT32SysEx.DisplayMessage(_message, (byte)Asset.deviceId);
                EditorGUILayout.SelectableLabel(SysEx.ToHex(msg), EditorStyles.miniTextField, GUILayout.Height(18));
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(running == null))
                        if (GUILayout.Button(new GUIContent("Send to Running Synth", "Available in Play mode while this asset's synthesizer is playing."))) running.EnqueueSysEx(msg);
                    if (GUILayout.Button("Copy Hex")) EditorGUIUtility.systemCopyBuffer = SysEx.ToHex(msg);
                    if (GUILayout.Button("Save .syx…"))
                    {
                        var a = MT32SyxFiles.SaveToProject(new[] { msg }, "Save MT-32 display message", "MT32 Message");
                        if (a != null && _addToStartup) AddStartup(a);
                    }
                }

                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Setup dump", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(running != null
                        ? "Exports the running synthesizer's current memory (including timbres a MIDI file uploaded)."
                        : "Exports this asset's state after reset and Startup SysEx (enter Play mode to export a running synth's memory).",
                    EditorStyles.wordWrappedMiniLabel);
                _dumpContent = (MT32DumpContent)EditorGUILayout.EnumFlagsField("Include", _dumpContent);
                _addToStartup = EditorGUILayout.Toggle(new GUIContent("Add saved files to Startup", "Append saved .syx files to this asset's Startup SysEx list."), _addToStartup);
                if (GUILayout.Button("Export Setup Dump (.syx)…"))
                {
                    var s = MT32SyxFiles.GetOrCreateInstance(Asset, out _);
                    var dump = MT32SysEx.CreateDump(s.Memory, _dumpContent, (byte)Asset.deviceId);
                    var a = MT32SyxFiles.SaveToProject(dump, "Export MT-32 setup dump", "MT32 Setup");
                    if (a != null && _addToStartup && !Asset.startupSysEx.Contains(a)) AddStartup(a);
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void AddStartup(SysExAsset a)
        {
            Undo.RecordObject(Asset, "Add Startup SysEx");
            Asset.startupSysEx.Add(a);
            EditorUtility.SetDirty(Asset);
        }
    }
}
