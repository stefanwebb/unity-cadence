// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Synths.DX7;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="DX7SynthesizerAsset"/>: the settings, the initial program of each
    /// channel with its patch name, and every patch of the loaded banks by number and name
    /// (click a patch to audition it, double-click to open it in the DX7 Patch Editor).
    /// </summary>
    [CustomEditor(typeof(DX7SynthesizerAsset))]
    public sealed class DX7SynthesizerAssetEditor : UnityEditor.Editor
    {
        private SerializedProperty _banks, _gm, _programs, _poly, _max, _vintage, _volume;
        private List<DX7Bank> _decoded;
        private List<SysExAsset> _decodedFrom;
        private readonly Dictionary<int, bool> _foldouts = new Dictionary<int, bool>();
        private bool _channelsFoldout = true;
        private static GUIStyle _cell;
        private static DX7Bank[] _builtIn;

        private void OnEnable()
        {
            _banks = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.banks));
            _gm = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.generalMidiMapping));
            _programs = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.initialPrograms));
            _poly = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.polyphonyPerChannel));
            _max = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.maxVoices));
            _vintage = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.vintageMode));
            _volume = serializedObject.FindProperty(nameof(DX7SynthesizerAsset.masterVolume));
        }

        private List<DX7Bank> Banks
        {
            get
            {
                var asset = (DX7SynthesizerAsset)target;
                var same = _decodedFrom != null && asset.banks != null && _decodedFrom.Count == asset.banks.Count;
                if (same)
                    for (var i = 0; i < _decodedFrom.Count; i++)
                        if (_decodedFrom[i] != asset.banks[i]) { same = false; break; }
                if (!same || _decoded == null)
                {
                    _decoded = asset.LoadBanks();
                    _decodedFrom = asset.banks != null ? new List<SysExAsset>(asset.banks) : new List<SysExAsset>();
                }
                return _decoded;
            }
        }

        private bool UsingBuiltIn
        {
            get
            {
                var asset = (DX7SynthesizerAsset)target;
                if (asset.banks == null) return true;
                foreach (var b in asset.banks) if (b != null) return false;
                return true;
            }
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            if (_cell == null) _cell = new GUIStyle(EditorStyles.miniButton) { alignment = TextAnchor.MiddleLeft, fontSize = 10 };
            serializedObject.Update();

            EditorGUILayout.LabelField("DX7-compatible 6-operator FM synthesizer, 16-part multitimbral.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.PropertyField(_banks, new GUIContent("Voice Banks (.syx)"), true);
            if (UsingBuiltIn) EditorGUILayout.HelpBox("No banks assigned: using the built-in Cadence FM 1 and Cadence FM 2 banks.", MessageType.None);
            EditorGUILayout.PropertyField(_gm, new GUIContent("General MIDI Mapping"));
            if (_gm.boolValue && !UsingBuiltIn)
                EditorGUILayout.HelpBox("Your banks are assigned, so programs select from them by number (0-31 first bank, 32-63 second...); " +
                                        "GM mapping only makes channel 10 an FM drum kit.", MessageType.Info);
            EditorGUILayout.PropertyField(_poly, new GUIContent("Polyphony / Channel"));
            EditorGUILayout.PropertyField(_max, new GUIContent("Total Voices"));
            EditorGUILayout.PropertyField(_vintage, new GUIContent("Vintage Mode"));
            EditorGUILayout.PropertyField(_volume, new GUIContent("Master Volume"));

            EditorGUILayout.Space();
            _channelsFoldout = EditorGUILayout.Foldout(_channelsFoldout, "Initial Programs", true);
            if (_channelsFoldout) DrawPrograms();

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Patches", EditorStyles.boldLabel);
                if (GUILayout.Button("Open Patch Editor", GUILayout.Width(130))) OpenEditor(0, 0);
            }
            var banks = Banks;
            for (var b = 0; b < banks.Count; b++) DrawBank(b, banks[b]);
        }

        private string ProgramName(int channel, int program)
        {
            if (_gm.boolValue && channel == 9) return "GM drum kit";
            if (_gm.boolValue && UsingBuiltIn)
            {
                DX7GmMap.GetMelodic(program, out var gb, out var gv);
                if (_builtIn == null) _builtIn = DX7BuiltInBanks.CreateAll();
                return _builtIn[gb].Voices[gv].Name;
            }
            var banks = Banks;
            if (banks.Count == 0) return "";
            var bank = (program / 32) % banks.Count;
            return $"{banks[bank].Name} / {program % 32 + 1:00} {banks[bank].Voices[program % 32].Name}";
        }

        private void DrawPrograms()
        {
            if (_programs.arraySize != 16) _programs.arraySize = 16;
            EditorGUI.indentLevel++;
            for (var ch = 0; ch < 16; ch++)
            {
                var prop = _programs.GetArrayElementAtIndex(ch);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(prop, new GUIContent($"Channel {ch + 1}"), GUILayout.Width(220));
                    prop.intValue = Mathf.Clamp(prop.intValue, 0, 127);
                    GUILayout.Label(ProgramName(ch, prop.intValue), EditorStyles.miniLabel);
                }
            }
            EditorGUI.indentLevel--;
        }

        private void DrawBank(int index, DX7Bank bank)
        {
            if (!_foldouts.TryGetValue(index, out var open)) open = index == 0;
            var title = $"Bank {index + 1}: {bank.Name}  (programs {index * 32}–{index * 32 + 31})";
            open = EditorGUILayout.Foldout(open, title, true);
            _foldouts[index] = open;
            if (!open) return;
            if (!bank.ChecksumValid) EditorGUILayout.HelpBox("Checksum missing or wrong; voices were loaded with values clamped into range.", MessageType.Warning);

            const int columns = 4;
            for (var row = 0; row < 32 / columns; row++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (var c = 0; c < columns; c++)
                    {
                        var v = row + c * (32 / columns);
                        var label = new GUIContent($"{v + 1:00} {bank.Voices[v].Name}", $"Algorithm {bank.Voices[v].AlgorithmNumber}. Click to audition, double-click to edit.");
                        var r = GUILayoutUtility.GetRect(label, _cell, GUILayout.MinWidth(60));
                        var e = Event.current;
                        if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
                        {
                            if (e.clickCount == 2) OpenEditor(index, v);
                            else DX7Audition.Play(bank.Voices[v], new[] { 60 }, 100, 1.0f, ((DX7SynthesizerAsset)target).vintageMode);
                            e.Use();
                        }
                        GUI.Label(r, label, _cell);
                    }
                }
            }
        }

        private void OpenEditor(int bankIndex, int voice)
        {
            var asset = (DX7SynthesizerAsset)target;
            if (UsingBuiltIn)
            {
                DX7PatchEditorWindow.OpenBuiltIn(Mathf.Min(bankIndex, DX7BuiltInBanks.Count - 1), voice);
                return;
            }
            // Map the decoded bank index back to its SysEx asset (assets may hold several banks).
            var count = 0;
            foreach (var a in asset.banks)
            {
                if (a == null) continue;
                var n = DX7Bank.LoadAll(a.Bytes, a.name).Count;
                if (bankIndex < count + n) { DX7PatchEditorWindow.Open(a, voice); return; }
                count += n;
            }
            DX7PatchEditorWindow.ShowWindow();
        }
    }
}
