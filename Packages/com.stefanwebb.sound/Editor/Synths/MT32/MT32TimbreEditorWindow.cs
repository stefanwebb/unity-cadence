// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound.Midi;
using StefanWebb.Sound.Synths.MT32;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>
    /// Window/Sonority/MT-32 Timbre Editor: edit LA timbres parameter by parameter, audition them on
    /// a running MT-32 synthesizer (uploaded to a part's timbre temp area, as games do), and collect
    /// timbre memory, patch and display messages into a setup .syx file.
    /// </summary>
    public sealed class MT32TimbreEditorWindow : EditorWindow
    {
        [SerializeField] private MT32SynthesizerAsset target;
        [SerializeField] private byte[] timbreBytes;
        [SerializeField] private int partialTab;
        [SerializeField] private int sourcePreset;
        [SerializeField] private int sourceRhythm;
        [SerializeField] private int auditionPart;
        [SerializeField] private int auditionKey = 60;
        [SerializeField] private int memorySlot;
        [SerializeField] private int patchNumber;
        [SerializeField] private bool alsoMapPatch = true;
        [SerializeField] private string setupMessage = "Setup loaded";
        [SerializeField] private bool liveAudition = true;

        private readonly List<byte[]> _setup = new List<byte[]>();
        private readonly List<string> _setupLog = new List<string>();
        private MT32Timbre _timbre;
        private Vector2 _scroll;
        private string[] _presetNames;
        private string[] _rhythmNames;
        private string[] _structureNames;
        private string[] _pcmNames;

        /// <summary>Opens the window.</summary>
        [MenuItem("Window/Sonority/MT-32 Timbre Editor")]
        public static void Open() => Open(null);

        /// <summary>Opens the window targeting an asset.</summary>
        public static void Open(MT32SynthesizerAsset asset)
        {
            var w = GetWindow<MT32TimbreEditorWindow>("MT-32 Timbres");
            if (asset != null) w.target = asset;
            w.minSize = new Vector2(420, 480);
            w.Show();
        }

        private void OnEnable()
        {
            _timbre = timbreBytes != null && timbreBytes.Length == MT32Timbre.Size ? MT32Timbre.FromBytes(timbreBytes) : MT32Presets.GetPreset(0);
            _presetNames = new string[128];
            for (var i = 0; i < 128; i++) _presetNames[i] = $"{i + 1:000} {MT32Presets.Names[i]}";
            _rhythmNames = new string[MT32RhythmBank.Count];
            for (var i = 0; i < _rhythmNames.Length; i++) _rhythmNames[i] = $"R-{i + 1:00} {MT32RhythmBank.GetName(i)}";
            _structureNames = new string[MT32Structure.Count];
            for (var i = 0; i < _structureNames.Length; i++) _structureNames[i] = $"{i + 1}: {MT32Structure.GetName(i)}";
            _pcmNames = null; // built lazily (generates the PCM bank)
        }

        private void OnGUI()
        {
            MT32Synthesizer running = null;
            if (target != null && Application.isPlaying) target.TryGetRunningInstance(out running);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            target = (MT32SynthesizerAsset)EditorGUILayout.ObjectField("Synthesizer Asset", target, typeof(MT32SynthesizerAsset), false);
            EditorGUILayout.LabelField(running != null ? "Auditioning on the running synthesizer." : "Enter Play mode with this asset playing to audition.", EditorStyles.miniLabel);

            DrawSource(running);
            EditorGUI.BeginChangeCheck();
            DrawCommon();
            DrawPartial();
            if (EditorGUI.EndChangeCheck())
            {
                timbreBytes = _timbre.ToBytes();
                if (liveAudition && running != null) Upload(running);
            }
            DrawAudition(running);
            DrawSetup(running);
            EditorGUILayout.EndScrollView();
        }

        private void DrawSource(MT32Synthesizer running)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Load", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                sourcePreset = EditorGUILayout.Popup("Preset", sourcePreset, _presetNames);
                if (GUILayout.Button("Load", GUILayout.Width(60))) SetTimbre(MT32Presets.GetPreset(sourcePreset));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                sourceRhythm = EditorGUILayout.Popup("Rhythm Timbre", sourceRhythm, _rhythmNames);
                if (GUILayout.Button("Load", GUILayout.Width(60))) SetTimbre(MT32RhythmBank.GetTimbre(sourceRhythm));
            }
            using (new EditorGUI.DisabledScope(running == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                auditionPart = EditorGUILayout.IntSlider("Running Part", auditionPart + 1, 1, 8) - 1;
                if (GUILayout.Button("Load", GUILayout.Width(60)) && running != null)
                    SetTimbre(MT32Timbre.FromBytes(running.Memory.GetTimbreTemp(auditionPart)));
            }
        }

        private void SetTimbre(MT32Timbre t)
        {
            _timbre = t;
            timbreBytes = t.ToBytes();
            GUI.FocusControl(null);
        }

        private void DrawCommon()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Common", EditorStyles.boldLabel);
            var name = EditorGUILayout.TextField("Name", _timbre.Name);
            _timbre.Name = name.Length > MT32Timbre.NameLength ? name.Substring(0, MT32Timbre.NameLength) : name;
            _timbre.Structure12 = EditorGUILayout.Popup("Structure 1 & 2", _timbre.Structure12, _structureNames);
            _timbre.Structure34 = EditorGUILayout.Popup("Structure 3 & 4", _timbre.Structure34, _structureNames);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Partials On");
                for (var i = 0; i < 4; i++)
                {
                    var on = (_timbre.PartialMask & (1 << i)) != 0;
                    var next = GUILayout.Toggle(on, (i + 1).ToString(), "Button", GUILayout.Width(32));
                    if (next != on) _timbre.PartialMask ^= 1 << i;
                }
            }
            _timbre.NoSustain = EditorGUILayout.Toggle(new GUIContent("No Sustain", "Envelopes run through while the key is held; rhythm notes ignore Note Off."), _timbre.NoSustain);
        }

        private void DrawPartial()
        {
            EditorGUILayout.Space(4);
            partialTab = GUILayout.Toolbar(partialTab, new[] { "Partial 1", "Partial 2", "Partial 3", "Partial 4" });
            var structure = partialTab < 2 ? _timbre.Structure12 : _timbre.Structure34;
            var pcm = (partialTab & 1) == 0 ? MT32Structure.IsTopPcm(structure) : MT32Structure.IsBottomPcm(structure);
            EditorGUILayout.HelpBox(pcm ? "PCM partial (the structure makes it play a PCM wave; TVF is bypassed)." : "Synth partial (square/sawtooth through the TVF).", MessageType.None);
            var p = _timbre.Partials[partialTab];
            string group = null;
            foreach (var info in MT32Parameters.Partial)
            {
                if (info.Group != group)
                {
                    group = info.Group;
                    EditorGUILayout.LabelField(group, EditorStyles.miniBoldLabel);
                }
                var raw = p[info.Offset];
                int next;
                if (info.Offset == MT32PartialOffset.PcmWave && pcm)
                {
                    if (_pcmNames == null)
                    {
                        var bank = MT32PcmBank.Shared;
                        _pcmNames = new string[MT32PcmBank.Count];
                        for (var i = 0; i < _pcmNames.Length; i++) _pcmNames[i] = $"{i + 1:000} {bank[i].Name}{(bank[i].Looped ? " (loop)" : "")}";
                    }
                    next = EditorGUILayout.Popup(info.Name, raw, _pcmNames);
                }
                else if (info.Offset == MT32PartialOffset.PitchKeyFollow)
                    next = EditorGUILayout.Popup(info.Name, raw, MT32Parameters.PitchKeyFollowNames);
                else if (info.Offset == MT32PartialOffset.TvfKeyFollow)
                    next = EditorGUILayout.Popup(info.Name, raw, MT32Parameters.FilterKeyFollowNames);
                else
                {
                    var label = info.Name;
                    if (info.Offset == MT32PartialOffset.TvfBiasPoint || info.Offset == MT32PartialOffset.TvaBiasPoint1 || info.Offset == MT32PartialOffset.TvaBiasPoint2)
                        label += " (" + MT32Parameters.FormatBiasPoint(raw) + ")";
                    next = EditorGUILayout.IntSlider(label, raw + info.DisplayOffset, info.DisplayOffset, info.Max + info.DisplayOffset) - info.DisplayOffset;
                }
                if (next != raw) p[info.Offset] = (byte)Mathf.Clamp(next, 0, info.Max);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                for (var i = 0; i < 4; i++)
                {
                    if (i == partialTab) continue;
                    if (GUILayout.Button($"Copy to {i + 1}")) { p.Data.CopyTo(_timbre.Partials[i].Data, 0); timbreBytes = _timbre.ToBytes(); }
                }
            }
        }

        private void Upload(MT32Synthesizer s) =>
            s.EnqueueSysEx(MT32SysEx.TimbreTemp(auditionPart, _timbre, s.DeviceId));

        private void DrawAudition(MT32Synthesizer running)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Audition", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(running == null))
            {
                liveAudition = EditorGUILayout.Toggle(new GUIContent("Live Upload", "Upload to the running part on every edit."), liveAudition);
                auditionKey = EditorGUILayout.IntSlider("Test Key", auditionKey, 24, 108);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Upload to Part " + (auditionPart + 1)) && running != null) Upload(running);
                    if (GUILayout.Button("Play Note") && running != null)
                    {
                        var ch = running.GetPartChannel(auditionPart);
                        if (ch >= 0)
                        {
                            running.EnqueueMidi(MidiMessage.NoteOn(ch, auditionKey, 100));
                            var key = auditionKey;
                            var start = EditorApplication.timeSinceStartup;
                            EditorApplication.CallbackFunction off = null;
                            off = () =>
                            {
                                if (EditorApplication.timeSinceStartup - start < 1.2) return;
                                running.EnqueueMidi(MidiMessage.NoteOff(ch, key));
                                EditorApplication.update -= off;
                            };
                            EditorApplication.update += off;
                        }
                    }
                }
            }
        }

        private void DrawSetup(MT32Synthesizer running)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Build a setup file", EditorStyles.boldLabel);
            memorySlot = EditorGUILayout.IntSlider("Timbre Memory Slot (I-)", memorySlot + 1, 1, 64) - 1;
            alsoMapPatch = EditorGUILayout.Toggle("Map a Patch to It", alsoMapPatch);
            using (new EditorGUI.DisabledScope(!alsoMapPatch))
                patchNumber = EditorGUILayout.IntSlider("Patch (Program) Number", patchNumber + 1, 1, 128) - 1;
            var dev = target != null ? (byte)target.deviceId : MT32Address.DefaultDeviceId;
            if (GUILayout.Button("Add Timbre to Setup"))
            {
                _setup.Add(MT32SysEx.TimbreMemory(memorySlot, _timbre, dev));
                _setupLog.Add($"Timbre '{_timbre.Name}' -> memory I-{memorySlot + 1}");
                if (alsoMapPatch)
                {
                    _setup.Add(MT32SysEx.PatchMemory(patchNumber, new MT32Patch(MT32TimbreGroup.Memory, memorySlot), dev));
                    _setupLog.Add($"Patch {patchNumber + 1} -> I-{memorySlot + 1}");
                }
                if (running != null) for (var i = _setup.Count - (alsoMapPatch ? 2 : 1); i < _setup.Count; i++) running.EnqueueSysEx(_setup[i]);
            }
            foreach (var line in _setupLog) EditorGUILayout.LabelField("  • " + line, EditorStyles.miniLabel);
            setupMessage = EditorGUILayout.TextField("Display Message", setupMessage);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_setup.Count == 0))
                {
                    if (GUILayout.Button("Save Setup .syx…"))
                    {
                        var all = new List<byte[]>(_setup);
                        if (!string.IsNullOrEmpty(setupMessage)) all.Add(MT32SysEx.DisplayMessage(setupMessage, dev));
                        var asset = MT32SyxFiles.SaveToProject(all, "Save MT-32 setup", "MT32 Custom Timbres");
                        if (asset != null && target != null && EditorUtility.DisplayDialog("MT-32 setup saved",
                                $"Add {asset.name} to {target.name}'s Startup SysEx?", "Add", "No"))
                        {
                            Undo.RecordObject(target, "Add Startup SysEx");
                            target.startupSysEx.Add(asset);
                            EditorUtility.SetDirty(target);
                        }
                    }
                    if (GUILayout.Button("Clear")) { _setup.Clear(); _setupLog.Clear(); }
                }
            }
        }
    }
}
