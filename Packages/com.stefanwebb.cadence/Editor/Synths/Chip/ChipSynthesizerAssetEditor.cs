// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.Chip;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="ChipSynthesizerAsset"/>: output settings, an instrument editor with
    /// click-and-drag macro bar graphs, waveform and duty pickers, a wavetable editor, the drum kit key map,
    /// the GM program map, and audition buttons that render a short phrase offline and play it.
    /// </summary>
    [CustomEditor(typeof(ChipSynthesizerAsset))]
    public sealed class ChipSynthesizerAssetEditor : UnityEditor.Editor
    {
        private static readonly string[] Tabs = { "Instruments", "Drum Kit", "Program Map" };
        private static readonly string[] WaveLabels = { "Pulse", "Triangle", "Noise", "Wave" };
        private static readonly string[] DutyLabels = { "12.5%", "25%", "50%", "75%" };
        private static readonly string[] PitchRangeLabels = { "±100c", "±400c", "±1200c", "±2400c" };
        private static readonly int[] PitchRanges = { 100, 400, 1200, 2400 };
        private static readonly Color VolumeColor = new Color(0.35f, 0.85f, 0.45f);
        private static readonly Color ArpColor = new Color(0.35f, 0.8f, 0.95f);
        private static readonly Color PitchColor = new Color(0.85f, 0.5f, 0.95f);
        private static readonly Color DutyColor = new Color(0.95f, 0.7f, 0.3f);
        private static readonly Color WaveColor = new Color(0.45f, 0.75f, 1f);
        private static readonly Color SelectionColor = new Color(0.24f, 0.48f, 0.9f, 0.45f);

        private static int _tab;
        private static int _octave = 4;
        private static readonly bool[] FamilyFoldouts = new bool[16];
        private static readonly Dictionary<string, int> PitchRangeChoice = new Dictionary<string, int>();

        private SerializedProperty _mode, _filter, _nonLinear, _quantize, _limit, _limits, _maxVoices, _tick, _useMap, _modVib, _volume;
        private SerializedProperty _instruments, _programMap, _drumKit;
        private int _selInstrument, _selSound;
        private Vector2 _instrumentScroll, _soundScroll, _keyScroll;

        private ChipSynthesizerAsset Asset => (ChipSynthesizerAsset)target;

        private void OnEnable()
        {
            _mode = serializedObject.FindProperty("mode");
            _filter = serializedObject.FindProperty("outputFilter");
            _nonLinear = serializedObject.FindProperty("nonLinearMixer");
            _quantize = serializedObject.FindProperty("quantizePitch");
            _limit = serializedObject.FindProperty("limitVoices");
            _limits = serializedObject.FindProperty("voiceLimits");
            _maxVoices = serializedObject.FindProperty("maxVoices");
            _tick = serializedObject.FindProperty("macroTickRate");
            _useMap = serializedObject.FindProperty("useGmProgramMap");
            _modVib = serializedObject.FindProperty("modWheelVibratoCents");
            _volume = serializedObject.FindProperty("masterVolume");
            _instruments = serializedObject.FindProperty("instruments");
            _programMap = serializedObject.FindProperty("programMap");
            _drumKit = serializedObject.FindProperty("drumKit");
        }

        private void OnDisable() => ChipAudition.Stop();

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawSettings();
            EditorGUILayout.Space(6);
            _tab = GUILayout.Toolbar(_tab, Tabs);
            EditorGUILayout.Space(4);
            switch (_tab)
            {
                case 0: DrawInstrumentsTab(); break;
                case 1: DrawDrumTab(); break;
                default: DrawProgramMapTab(); break;
            }
            serializedObject.ApplyModifiedProperties();
        }

        // ---- Settings -------------------------------------------------------------------------

        private void DrawSettings()
        {
            EditorGUILayout.LabelField("Output", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_mode);
            EditorGUILayout.PropertyField(_filter);
            var authentic = _mode.enumValueIndex == (int)ChipOutputMode.Authentic;
            using (new EditorGUI.DisabledScope(!authentic))
            {
                EditorGUILayout.PropertyField(_nonLinear);
                EditorGUILayout.PropertyField(_quantize);
                EditorGUILayout.PropertyField(_limit);
                if (_limit.boolValue)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.BeginHorizontal();
                    LimitField("Pulse", "Pulse");
                    LimitField("Triangle", "Tri");
                    LimitField("Noise", "Noise");
                    LimitField("Wavetable", "Wave");
                    EditorGUILayout.EndHorizontal();
                    EditorGUI.indentLevel--;
                }
            }
            EditorGUILayout.PropertyField(_maxVoices);
            EditorGUILayout.PropertyField(_tick);
            EditorGUILayout.PropertyField(_useMap);
            EditorGUILayout.PropertyField(_modVib);
            EditorGUILayout.PropertyField(_volume);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset to Built-in Set") &&
                EditorUtility.DisplayDialog("Reset instruments", "Replace all instruments, the program map and the drum kit with the built-in Cadence Chip set?", "Reset", "Cancel"))
            {
                serializedObject.ApplyModifiedProperties();
                Undo.RecordObject(Asset, "Reset Chip Instruments");
                Asset.ResetToBuiltIn();
                EditorUtility.SetDirty(Asset);
                serializedObject.Update();
                _selInstrument = 0;
                _selSound = 0;
            }
            using (new EditorGUI.DisabledScope(!ChipAudition.IsPlaying))
                if (GUILayout.Button("■ Stop Audio", GUILayout.Width(100))) ChipAudition.Stop();
            EditorGUILayout.EndHorizontal();
        }

        private void LimitField(string field, string label)
        {
            var p = _limits.FindPropertyRelative(field);
            var old = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 44;
            p.intValue = Mathf.Clamp(EditorGUILayout.IntField(label, p.intValue, GUILayout.MinWidth(70)), 0, 64);
            EditorGUIUtility.labelWidth = old;
        }

        // ---- Instrument list helpers -----------------------------------------------------------

        private static string[] Names(SerializedProperty list, bool numbered)
        {
            var names = new string[list.arraySize];
            for (var i = 0; i < names.Length; i++)
            {
                var n = list.GetArrayElementAtIndex(i).FindPropertyRelative("Name").stringValue;
                names[i] = numbered ? $"{i:00}  {n}" : n;
            }
            return names;
        }

        private static string Glyph(int waveform)
        {
            switch (waveform)
            {
                case 0: return "▭";
                case 1: return "△";
                case 2: return "░";
                default: return "∿";
            }
        }

        /// <summary>
        /// Draws a selectable list with add/duplicate/delete/move buttons. Returns the action taken for index fix-ups:
        /// 1 = an element was inserted at <paramref name="insertedAt"/> (old indices ≥ it moved up by one),
        /// 2 = <paramref name="removedIndex"/> was deleted, 3 = <paramref name="movedFrom"/> and <paramref name="movedTo"/>
        /// swapped places.
        /// </summary>
        private static int DrawList(SerializedProperty list, ref int selected, ref Vector2 scroll, float height, out int removedIndex, out int movedFrom, out int movedTo, out int insertedAt)
        {
            removedIndex = -1; movedFrom = -1; movedTo = -1; insertedAt = -1;
            var action = 0;
            scroll = EditorGUILayout.BeginScrollView(scroll, EditorStyles.helpBox, GUILayout.Height(height));
            for (var i = 0; i < list.arraySize; i++)
            {
                var el = list.GetArrayElementAtIndex(i);
                var wave = el.FindPropertyRelative("Waveform").enumValueIndex;
                var label = new GUIContent($"{Glyph(wave)}  {i:00}  {el.FindPropertyRelative("Name").stringValue}");
                var row = GUILayoutUtility.GetRect(label, EditorStyles.label, GUILayout.ExpandWidth(true));
                if (i == selected) EditorGUI.DrawRect(row, SelectionColor);
                GUI.Label(row, label);
                var e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
                {
                    selected = i;
                    GUI.FocusControl(null);
                    e.Use();
                }
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ New", EditorStyles.miniButtonLeft))
            {
                list.InsertArrayElementAtIndex(list.arraySize);
                selected = list.arraySize - 1;
                ResetInstrument(list.GetArrayElementAtIndex(selected));
                insertedAt = selected;
                action = 1;
            }
            using (new EditorGUI.DisabledScope(list.arraySize == 0))
            {
                if (GUILayout.Button("Duplicate", EditorStyles.miniButtonMid))
                {
                    list.InsertArrayElementAtIndex(selected);
                    selected++;
                    var name = list.GetArrayElementAtIndex(selected).FindPropertyRelative("Name");
                    name.stringValue += " Copy";
                    insertedAt = selected; // the copy sits right after the original
                    action = 1;
                }
                if (GUILayout.Button("Delete", EditorStyles.miniButtonMid))
                {
                    removedIndex = selected;
                    list.DeleteArrayElementAtIndex(selected);
                    selected = Mathf.Clamp(selected, 0, list.arraySize - 1);
                    action = 2;
                }
                using (new EditorGUI.DisabledScope(selected <= 0))
                    if (GUILayout.Button("▲", EditorStyles.miniButtonMid, GUILayout.Width(26)))
                    {
                        list.MoveArrayElement(selected, selected - 1);
                        movedFrom = selected; movedTo = selected - 1; selected--; action = 3;
                    }
                using (new EditorGUI.DisabledScope(selected >= list.arraySize - 1))
                    if (GUILayout.Button("▼", EditorStyles.miniButtonRight, GUILayout.Width(26)))
                    {
                        list.MoveArrayElement(selected, selected + 1);
                        movedFrom = selected; movedTo = selected + 1; selected++; action = 3;
                    }
            }
            EditorGUILayout.EndHorizontal();
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, list.arraySize - 1));
            return action;
        }

        private static void ResetInstrument(SerializedProperty inst)
        {
            inst.FindPropertyRelative("Name").stringValue = "New Instrument";
            inst.FindPropertyRelative("Waveform").enumValueIndex = (int)ChipWaveform.Pulse;
            inst.FindPropertyRelative("Duty").enumValueIndex = (int)ChipDuty.Half;
            inst.FindPropertyRelative("NoiseShortMode").boolValue = false;
            inst.FindPropertyRelative("Gain").floatValue = 1f;
            inst.FindPropertyRelative("Transpose").intValue = 0;
            inst.FindPropertyRelative("FineTune").floatValue = 0f;
            inst.FindPropertyRelative("Pan").floatValue = 0f;
            inst.FindPropertyRelative("PitchMacroRelative").boolValue = false;
            inst.FindPropertyRelative("VibratoDepth").floatValue = 0f;
            inst.FindPropertyRelative("VibratoRate").floatValue = 5.5f;
            inst.FindPropertyRelative("VibratoDelay").intValue = 0;
            inst.FindPropertyRelative("ReleaseTicks").intValue = 6;
            SetIntArray(inst.FindPropertyRelative("Wavetable"), ChipWavetables.Sine());
            SetMacro(inst.FindPropertyRelative("VolumeMacro"), new[] { 15, 14, 13, 12 }, -1, -1, 1);
            SetMacro(inst.FindPropertyRelative("ArpeggioMacro"), new int[0], -1, -1, 1);
            SetMacro(inst.FindPropertyRelative("PitchMacro"), new int[0], -1, -1, 1);
            SetMacro(inst.FindPropertyRelative("DutyMacro"), new int[0], -1, -1, 1);
        }

        private static void SetIntArray(SerializedProperty array, int[] values)
        {
            array.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).intValue = values[i];
        }

        private static void SetMacro(SerializedProperty macro, int[] steps, int loop, int release, int speed)
        {
            SetIntArray(macro.FindPropertyRelative("Steps"), steps);
            macro.FindPropertyRelative("Loop").intValue = loop;
            macro.FindPropertyRelative("Release").intValue = release;
            macro.FindPropertyRelative("Speed").intValue = speed;
        }

        // ---- Instruments tab -------------------------------------------------------------------

        private void DrawInstrumentsTab()
        {
            EditorGUILayout.LabelField($"Melodic instruments ({_instruments.arraySize})", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Bank 0 programs use the GM program map (Program Map tab). Bank select MSB ≥ 1 (CC 0) picks instrument N directly.", MessageType.None);
            var action = DrawList(_instruments, ref _selInstrument, ref _instrumentScroll, 170f, out var removed, out var from, out var to, out var inserted);
            // The program map stores instrument indices: keep every program on the same instrument.
            if (action != 0) RemapIndices(_programMap, action, removed, from, to, inserted, _instruments.arraySize, 0);
            if (_instruments.arraySize == 0)
            {
                EditorGUILayout.HelpBox("No instruments: the built-in Cadence Chip instruments will be used (this asset's program map and drum kit still apply).", MessageType.Info);
                return;
            }
            EditorGUILayout.Space(4);
            var inst = _instruments.GetArrayElementAtIndex(_selInstrument);
            var index = _selInstrument;
            DrawInstrument(inst, () => AuditionMelodic(index));
        }

        private void DrawInstrument(SerializedProperty inst, Action audition)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.PropertyField(inst.FindPropertyRelative("Name"));

            // Audition row
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("▶ Audition", GUILayout.Height(22)))
            {
                serializedObject.ApplyModifiedProperties();
                audition();
            }
            var old = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 50;
            _octave = EditorGUILayout.IntSlider("Octave", _octave, 0, 7);
            EditorGUIUtility.labelWidth = old;
            EditorGUILayout.EndHorizontal();

            // Waveform picker + preview
            var waveProp = inst.FindPropertyRelative("Waveform");
            EditorGUILayout.Space(2);
            waveProp.enumValueIndex = GUILayout.Toolbar(waveProp.enumValueIndex, WaveLabels);
            var wave = (ChipWaveform)waveProp.enumValueIndex;
            var dutyProp = inst.FindPropertyRelative("Duty");
            var shortProp = inst.FindPropertyRelative("NoiseShortMode");
            var table = inst.FindPropertyRelative("Wavetable");
            var preview = GUILayoutUtility.GetRect(10, 46, GUILayout.ExpandWidth(true));
            ChipMacroGraph.DrawWavePreview(preview, wave, dutyProp.enumValueIndex, table, shortProp.boolValue);

            switch (wave)
            {
                case ChipWaveform.Pulse:
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.PrefixLabel("Duty");
                    dutyProp.enumValueIndex = GUILayout.Toolbar(dutyProp.enumValueIndex, DutyLabels);
                    EditorGUILayout.EndHorizontal();
                    break;
                case ChipWaveform.Noise:
                    EditorGUILayout.PropertyField(shortProp, new GUIContent("Metallic (Short) Mode", "93-step LFSR sequence instead of 32767 steps: a pitched, metallic buzz."));
                    EditorGUILayout.HelpBox("The note picks one of 16 noise periods (4 semitones each, C2 = lowest, C7 = highest).", MessageType.None);
                    break;
                case ChipWaveform.Wavetable:
                    DrawWavetable(table);
                    break;
                case ChipWaveform.Triangle:
                    EditorGUILayout.HelpBox("Authentic mode: the triangle has no volume control (on/off only), like the NES.", MessageType.None);
                    break;
            }

            // Tone
            var gain = inst.FindPropertyRelative("Gain");
            gain.isExpanded = EditorGUILayout.Foldout(gain.isExpanded, "Tone & Release", true);
            if (gain.isExpanded)
            {
                EditorGUI.indentLevel++;
                gain.floatValue = EditorGUILayout.Slider("Gain", gain.floatValue, 0f, 2f);
                var tr = inst.FindPropertyRelative("Transpose");
                tr.intValue = EditorGUILayout.IntSlider("Transpose", tr.intValue, -36, 36);
                var ft = inst.FindPropertyRelative("FineTune");
                ft.floatValue = EditorGUILayout.Slider("Fine Tune (cents)", ft.floatValue, -100f, 100f);
                var pan = inst.FindPropertyRelative("Pan");
                pan.floatValue = EditorGUILayout.Slider("Pan", pan.floatValue, -1f, 1f);
                var rel = inst.FindPropertyRelative("ReleaseTicks");
                rel.intValue = EditorGUILayout.IntSlider(new GUIContent("Release Ticks", "Fade-out on key release when the volume macro has no release point."), rel.intValue, 0, 120);
                EditorGUI.indentLevel--;
            }

            var depth = inst.FindPropertyRelative("VibratoDepth");
            depth.isExpanded = EditorGUILayout.Foldout(depth.isExpanded, "Vibrato", true);
            if (depth.isExpanded)
            {
                EditorGUI.indentLevel++;
                depth.floatValue = EditorGUILayout.Slider("Depth (cents)", depth.floatValue, 0f, 400f);
                var rate = inst.FindPropertyRelative("VibratoRate");
                rate.floatValue = EditorGUILayout.Slider("Rate (Hz)", rate.floatValue, 0.1f, 20f);
                var delay = inst.FindPropertyRelative("VibratoDelay");
                delay.intValue = EditorGUILayout.IntSlider("Delay (ticks)", delay.intValue, 0, 240);
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Macros", EditorStyles.boldLabel);
            DrawMacro(inst.FindPropertyRelative("VolumeMacro"), "Volume", 0, 15, VolumeColor, VolumePresets, null);
            DrawMacro(inst.FindPropertyRelative("ArpeggioMacro"), "Arpeggio (semitones)", -24, 24, ArpColor, ArpPresets, null);
            var pitch = inst.FindPropertyRelative("PitchMacro");
            var range = PitchRanges[PitchRangeIndex(pitch)];
            DrawMacro(pitch, "Pitch (cents)", -range, range, PitchColor, PitchPresets, inst.FindPropertyRelative("PitchMacroRelative"));
            DrawMacro(inst.FindPropertyRelative("DutyMacro"), wave == ChipWaveform.Noise ? "Noise Mode (odd = metallic)" : "Duty (0 = 12.5% … 3 = 75%)", 0, 3, DutyColor, DutyPresets, null);
            EditorGUILayout.EndVertical();
        }

        private int PitchRangeIndex(SerializedProperty pitch)
        {
            if (PitchRangeChoice.TryGetValue(pitch.propertyPath, out var idx)) return idx;
            var steps = pitch.FindPropertyRelative("Steps");
            var maxAbs = 0;
            for (var i = 0; i < steps.arraySize; i++) maxAbs = Math.Max(maxAbs, Math.Abs(steps.GetArrayElementAtIndex(i).intValue));
            idx = 0;
            while (idx < PitchRanges.Length - 1 && PitchRanges[idx] < maxAbs) idx++;
            return idx;
        }

        private void DrawWavetable(SerializedProperty table)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Wavetable (32 × 4-bit)", EditorStyles.miniBoldLabel);
            if (GUILayout.Button("Presets ▾", EditorStyles.miniPullDown, GUILayout.Width(80)))
            {
                var path = table.propertyPath;
                var menu = new GenericMenu();
                void Add(string label, Func<int[]> make) => menu.AddItem(new GUIContent(label), false, () => ApplyArray(path, make()));
                Add("Sine", ChipWavetables.Sine);
                Add("Triangle", ChipWavetables.Triangle);
                Add("Saw", ChipWavetables.Saw);
                Add("Square", ChipWavetables.Square);
                Add("Organ", ChipWavetables.Organ);
                Add("Soft", ChipWavetables.Soft);
                Add("Bass", ChipWavetables.Bass);
                Add("Bell", ChipWavetables.Bell);
                Add("Buzz", ChipWavetables.Buzz);
                menu.ShowAsContext();
            }
            EditorGUILayout.EndHorizontal();
            if (table.arraySize != ChipInstrument.WavetableLength) table.arraySize = ChipInstrument.WavetableLength;
            var rect = GUILayoutUtility.GetRect(10, 80, GUILayout.ExpandWidth(true));
            ChipMacroGraph.Draw(rect, table, 0, 15, WaveColor);
        }

        private void ApplyArray(string path, int[] values)
        {
            serializedObject.Update();
            var p = serializedObject.FindProperty(path);
            if (p == null) return;
            SetIntArray(p, values);
            serializedObject.ApplyModifiedProperties();
        }

        private struct MacroPreset
        {
            public string Name;
            public int[] Steps;
            public int Loop, Release, Speed;
            public MacroPreset(string name, int[] steps, int loop = -1, int release = -1, int speed = 1)
            {
                Name = name; Steps = steps; Loop = loop; Release = release; Speed = speed;
            }
        }

        private static readonly MacroPreset[] VolumePresets =
        {
            new MacroPreset("Sustain", new[] { 15, 14, 13, 12 }),
            new MacroPreset("Pluck", new[] { 15, 13, 11, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }),
            new MacroPreset("Slow Swell (release tail)", new[] { 2, 4, 6, 8, 10, 12, 12, 10, 8, 6, 4, 2, 0 }, -1, 6, 2),
            new MacroPreset("Tremolo (release tail)", new[] { 15, 12, 15, 12, 9, 6, 3, 0 }, 0, 3),
            new MacroPreset("Echo", new[] { 15, 12, 9, 6, 3, 0, 0, 8, 6, 4, 2, 0, 0, 4, 3, 2, 1, 0 }),
            new MacroPreset("Drum Hit", new[] { 15, 12, 8, 5, 3, 1, 0 }),
        };

        private static readonly MacroPreset[] ArpPresets =
        {
            new MacroPreset("Major (0 4 7)", new[] { 0, 4, 7 }, 0),
            new MacroPreset("Minor (0 3 7)", new[] { 0, 3, 7 }, 0),
            new MacroPreset("Octave (0 12)", new[] { 0, 12 }, 0),
            new MacroPreset("Power (0 7 12)", new[] { 0, 7, 12 }, 0),
            new MacroPreset("Major 7th (0 4 7 11)", new[] { 0, 4, 7, 11 }, 0),
            new MacroPreset("Octave Blip (12 then 0)", new[] { 12, 0 }),
        };

        private static readonly MacroPreset[] PitchPresets =
        {
            new MacroPreset("Scoop Up", new[] { -150, -90, -50, -20, -5, 0 }),
            new MacroPreset("Fall Off (relative)", new[] { 0, -60 }, 1),
            new MacroPreset("Kick Drop", new[] { 0, -500, -900, -1300, -1700, -2000, -2200, -2400 }),
            new MacroPreset("Fast Vibrato", new[] { 0, 15, 25, 15, 0, -15, -25, -15 }, 0),
            new MacroPreset("Siren", new[] { 0, 200, 400, 600, 800, 1000, 1200, 1000, 800, 600, 400, 200 }, 0),
        };

        private static readonly MacroPreset[] DutyPresets =
        {
            new MacroPreset("PWM Sweep", new[] { 0, 1, 2, 1 }, 0, -1, 4),
            new MacroPreset("Bright Attack (50% → 25%)", new[] { 2, 2, 1 }),
            new MacroPreset("Thin Attack (12.5% → 50%)", new[] { 0, 1, 2 }),
            new MacroPreset("Flutter", new[] { 1, 2 }, 0),
        };

        private void DrawMacro(SerializedProperty macro, string label, int min, int max, Color color, MacroPreset[] presets, SerializedProperty relative)
        {
            var steps = macro.FindPropertyRelative("Steps");
            var loop = macro.FindPropertyRelative("Loop");
            var release = macro.FindPropertyRelative("Release");
            var speed = macro.FindPropertyRelative("Speed");
            var n = steps.arraySize;
            var summary = n == 0 ? "off" : $"{n} steps" + (loop.intValue >= 0 ? $", loop {loop.intValue}" : "") + (release.intValue >= 0 ? $", release {release.intValue}" : "");
            macro.isExpanded = EditorGUILayout.Foldout(macro.isExpanded, $"{label}   ({summary})", true);
            if (!macro.isExpanded) return;

            EditorGUI.indentLevel++;
            var oldLabel = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 52;
            EditorGUILayout.BeginHorizontal();
            var len = Mathf.Clamp(EditorGUILayout.IntField(new GUIContent("Length", "Number of steps (0 = macro off)."), n, GUILayout.MinWidth(90)), 0, 256);
            if (len != n)
            {
                var last = n > 0 ? steps.GetArrayElementAtIndex(n - 1).intValue : (min >= 0 ? max : 0);
                steps.arraySize = len;
                for (var i = n; i < len; i++) steps.GetArrayElementAtIndex(i).intValue = last;
                n = len;
            }
            loop.intValue = Mathf.Clamp(EditorGUILayout.IntField(new GUIContent("Loop", "Step to loop back to (-1 = none)."), loop.intValue, GUILayout.MinWidth(80)), -1, Math.Max(-1, n - 1));
            release.intValue = Mathf.Clamp(EditorGUILayout.IntField(new GUIContent("Release", "Step held while the key is down (-1 = none)."), release.intValue, GUILayout.MinWidth(90)), -1, Math.Max(-1, n - 1));
            speed.intValue = Mathf.Clamp(EditorGUILayout.IntField(new GUIContent("Speed", "Ticks per step."), Math.Max(1, speed.intValue), GUILayout.MinWidth(80)), 1, 64);
            EditorGUILayout.EndHorizontal();
            EditorGUIUtility.labelWidth = oldLabel;

            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(EditorGUI.indentLevel * 15f);
            if (GUILayout.Button("Presets ▾", EditorStyles.miniPullDown, GUILayout.Width(80)))
            {
                var path = macro.propertyPath;
                var menu = new GenericMenu();
                foreach (var p in presets)
                {
                    var preset = p;
                    menu.AddItem(new GUIContent(preset.Name), false, () =>
                    {
                        serializedObject.Update();
                        var m = serializedObject.FindProperty(path);
                        if (m == null) return;
                        SetMacro(m, preset.Steps, preset.Loop, preset.Release, preset.Speed);
                        m.isExpanded = true;
                        serializedObject.ApplyModifiedProperties();
                    });
                }
                menu.ShowAsContext();
            }
            if (GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.Width(50)))
            {
                steps.arraySize = 0;
                loop.intValue = -1;
                release.intValue = -1;
            }
            if (relative != null)
            {
                var pitchIdx = PitchRangeIndex(macro);
                var newIdx = EditorGUILayout.Popup(pitchIdx, PitchRangeLabels, EditorStyles.miniPullDown, GUILayout.Width(70));
                if (newIdx != pitchIdx) PitchRangeChoice[macro.propertyPath] = newIdx;
                relative.boolValue = GUILayout.Toggle(relative.boolValue, new GUIContent("Relative (slide)", "Accumulate steps tick by tick instead of using them as absolute offsets."), EditorStyles.miniButton, GUILayout.Width(100));
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            if (n > 0)
            {
                var rect = GUILayoutUtility.GetRect(10, max - min <= 4 ? 44 : 72, GUILayout.ExpandWidth(true));
                rect.xMin += EditorGUI.indentLevel * 15f;
                ChipMacroGraph.Draw(rect, steps, min, max, color, loop.intValue, release.intValue);
            }
            else EditorGUILayout.HelpBox("Off: the instrument's static value is used. Set a length or pick a preset.", MessageType.None);
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(2);
        }

        // ---- Drum tab --------------------------------------------------------------------------

        private void DrawDrumTab()
        {
            var sounds = _drumKit.FindPropertyRelative("Sounds");
            var keys = _drumKit.FindPropertyRelative("Keys");
            EditorGUILayout.PropertyField(_drumKit.FindPropertyRelative("Name"), new GUIContent("Kit Name"));

            if (GUILayout.Button("▶ Play Groove", GUILayout.Height(22)))
            {
                serializedObject.ApplyModifiedProperties();
                PlayGroove();
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField($"Drum sounds ({sounds.arraySize})", EditorStyles.boldLabel);
            var action = DrawList(sounds, ref _selSound, ref _soundScroll, 130f, out var removed, out var from, out var to, out var inserted);
            // Key map entries store drum sound indices (Sound; Layer with -1 = none).
            if (action != 0)
                for (var i = 0; i < keys.arraySize; i++)
                {
                    var k = keys.GetArrayElementAtIndex(i);
                    RemapIndex(k.FindPropertyRelative("Sound"), action, removed, from, to, inserted, sounds.arraySize, 0);
                    RemapIndex(k.FindPropertyRelative("Layer"), action, removed, from, to, inserted, sounds.arraySize, -1);
                }
            if (sounds.arraySize > 0)
            {
                var index = _selSound;
                DrawInstrument(sounds.GetArrayElementAtIndex(_selSound), () => AuditionDrumSound(index));
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField($"Key map ({keys.arraySize} keys)", EditorStyles.boldLabel);
            var soundNames = Names(sounds, true);
            var layerNames = new string[soundNames.Length + 1];
            layerNames[0] = "None";
            Array.Copy(soundNames, 0, layerNames, 1, soundNames.Length);

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("", GUILayout.Width(22));
            GUILayout.Label("Key", EditorStyles.miniLabel, GUILayout.Width(150));
            GUILayout.Label("Sound", EditorStyles.miniLabel, GUILayout.MinWidth(80));
            GUILayout.Label("Note", EditorStyles.miniLabel, GUILayout.Width(36));
            GUILayout.Label("Layer", EditorStyles.miniLabel, GUILayout.MinWidth(70));
            GUILayout.Label("Note", EditorStyles.miniLabel, GUILayout.Width(36));
            GUILayout.Label("Pan", EditorStyles.miniLabel, GUILayout.Width(40));
            GUILayout.Label("Gain", EditorStyles.miniLabel, GUILayout.Width(40));
            GUILayout.Label("", GUILayout.Width(20));
            EditorGUILayout.EndHorizontal();

            _keyScroll = EditorGUILayout.BeginScrollView(_keyScroll, GUILayout.Height(320));
            var removeAt = -1;
            for (var i = 0; i < keys.arraySize; i++)
            {
                var k = keys.GetArrayElementAtIndex(i);
                var key = k.FindPropertyRelative("Key");
                var sound = k.FindPropertyRelative("Sound");
                var note = k.FindPropertyRelative("Note");
                var layer = k.FindPropertyRelative("Layer");
                var layerNote = k.FindPropertyRelative("LayerNote");
                var pan = k.FindPropertyRelative("Pan");
                var gainP = k.FindPropertyRelative("Gain");
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("▶", EditorStyles.miniButton, GUILayout.Width(22)))
                {
                    serializedObject.ApplyModifiedProperties();
                    AuditionDrumKey(key.intValue);
                }
                key.intValue = Mathf.Clamp(EditorGUILayout.IntField(key.intValue, GUILayout.Width(30)), 0, 127);
                GUILayout.Label(ChipGmNames.DrumName(key.intValue), EditorStyles.miniLabel, GUILayout.Width(116));
                sound.intValue = EditorGUILayout.Popup(Mathf.Clamp(sound.intValue, 0, Math.Max(0, soundNames.Length - 1)), soundNames, GUILayout.MinWidth(80));
                note.intValue = Mathf.Clamp(EditorGUILayout.IntField(note.intValue, GUILayout.Width(36)), 0, 127);
                layer.intValue = EditorGUILayout.Popup(Mathf.Clamp(layer.intValue + 1, 0, layerNames.Length - 1), layerNames, GUILayout.MinWidth(70)) - 1;
                using (new EditorGUI.DisabledScope(layer.intValue < 0))
                    layerNote.intValue = Mathf.Clamp(EditorGUILayout.IntField(layerNote.intValue, GUILayout.Width(36)), 0, 127);
                pan.floatValue = Mathf.Clamp(EditorGUILayout.FloatField(pan.floatValue, GUILayout.Width(40)), -1f, 1f);
                gainP.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField(gainP.floatValue, GUILayout.Width(40)));
                if (GUILayout.Button("×", EditorStyles.miniButton, GUILayout.Width(20))) removeAt = i;
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
            if (removeAt >= 0) keys.DeleteArrayElementAtIndex(removeAt);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Add Key"))
            {
                var used = new HashSet<int>();
                for (var i = 0; i < keys.arraySize; i++) used.Add(keys.GetArrayElementAtIndex(i).FindPropertyRelative("Key").intValue);
                var next = 35;
                while (used.Contains(next) && next < 127) next++;
                keys.InsertArrayElementAtIndex(keys.arraySize);
                var k = keys.GetArrayElementAtIndex(keys.arraySize - 1);
                k.FindPropertyRelative("Key").intValue = next;
                k.FindPropertyRelative("Sound").intValue = Mathf.Clamp(_selSound, 0, Math.Max(0, sounds.arraySize - 1));
                k.FindPropertyRelative("Note").intValue = 60;
                k.FindPropertyRelative("Layer").intValue = -1;
                k.FindPropertyRelative("LayerNote").intValue = 60;
                k.FindPropertyRelative("Pan").floatValue = 0f;
                k.FindPropertyRelative("Gain").floatValue = 1f;
            }
            if (GUILayout.Button("Sort by Key"))
            {
                // Simple insertion sort on the serialized array.
                for (var i = 1; i < keys.arraySize; i++)
                    for (var j = i; j > 0 && KeyAt(keys, j - 1) > KeyAt(keys, j); j--)
                        keys.MoveArrayElement(j, j - 1);
            }
            EditorGUILayout.EndHorizontal();
        }

        private static int KeyAt(SerializedProperty keys, int i) => keys.GetArrayElementAtIndex(i).FindPropertyRelative("Key").intValue;

        /// <summary>Applies a <see cref="DrawList"/> edit to every int element of <paramref name="indices"/>.</summary>
        private static void RemapIndices(SerializedProperty indices, int action, int removed, int from, int to, int inserted, int newCount, int fallback)
        {
            for (var i = 0; i < indices.arraySize; i++)
                RemapIndex(indices.GetArrayElementAtIndex(i), action, removed, from, to, inserted, newCount, fallback);
        }

        /// <summary>
        /// Keeps a stored list index pointing at the same element after a <see cref="DrawList"/> edit. An index to a
        /// deleted element becomes <paramref name="fallback"/> (−1 = none) or, for fallback 0, the element that took
        /// its place (clamped to the new list). Negative indices (none) are left alone.
        /// </summary>
        private static void RemapIndex(SerializedProperty p, int action, int removed, int from, int to, int inserted, int newCount, int fallback)
        {
            var v = p.intValue;
            if (v < 0) return;
            switch (action)
            {
                case 1:
                    if (inserted >= 0 && v >= inserted) v++;
                    break;
                case 2:
                    if (removed < 0) return;
                    if (v == removed) v = fallback < 0 ? -1 : Mathf.Clamp(removed, 0, Mathf.Max(0, newCount - 1));
                    else if (v > removed) v--;
                    break;
                case 3:
                    if (v == from) v = to;
                    else if (v == to) v = from;
                    break;
                default: return;
            }
            if (v != p.intValue) p.intValue = v;
        }

        // ---- Program map tab -------------------------------------------------------------------

        private void DrawProgramMapTab()
        {
            EditorGUILayout.HelpBox("Which instrument each General MIDI program plays (bank 0, when 'Use Gm Program Map' is on).", MessageType.None);
            if (_programMap.arraySize != 128) _programMap.arraySize = 128;
            var names = Names(_instruments, true);
            if (names.Length == 0)
            {
                // The synth then uses the built-in instruments, but this map still applies to them.
                EditorGUILayout.HelpBox("No instruments of your own: the map picks from the built-in Cadence Chip instruments.", MessageType.Info);
                var builtIn = ChipBuiltInBank.CreateInstruments();
                names = new string[builtIn.Count];
                for (var i = 0; i < names.Length; i++) names[i] = $"{i:00}  {builtIn[i].Name}";
            }
            for (var f = 0; f < 16; f++)
            {
                FamilyFoldouts[f] = EditorGUILayout.Foldout(FamilyFoldouts[f], $"{f * 8:000}–{f * 8 + 7:000}  {ChipGmNames.Families[f]}", true);
                if (!FamilyFoldouts[f]) continue;
                EditorGUI.indentLevel++;
                for (var p = f * 8; p < f * 8 + 8; p++)
                {
                    var el = _programMap.GetArrayElementAtIndex(p);
                    EditorGUILayout.BeginHorizontal();
                    el.intValue = EditorGUILayout.Popup($"{p:000} {ChipGmNames.Programs[p]}", Mathf.Clamp(el.intValue, 0, names.Length - 1), names);
                    if (GUILayout.Button("▶", EditorStyles.miniButton, GUILayout.Width(22)))
                    {
                        serializedObject.ApplyModifiedProperties();
                        AuditionMelodic(Mathf.Clamp(el.intValue, 0, names.Length - 1));
                    }
                    EditorGUILayout.EndHorizontal();
                }
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.Space(4);
            if (GUILayout.Button("Reset Map to Built-in GM Map"))
            {
                var map = ChipBuiltInBank.CreateGmProgramMap();
                for (var i = 0; i < 128; i++) _programMap.GetArrayElementAtIndex(i).intValue = Mathf.Min(map[i], names.Length - 1);
            }
        }

        // ---- Audition --------------------------------------------------------------------------

        private ChipSynthesizer CreateSynth(ChipInstrumentSet set = null)
        {
            ChipSynthesizer synth;
            if (set == null) synth = Asset.CreateChipSynthesizer();
            else
            {
                synth = new ChipSynthesizer(set, Asset.maxVoices);
                Asset.ApplySettings(synth);
            }
            synth.Initialize(ChipAudition.SampleRate);
            return synth;
        }

        private void AuditionMelodic(int instrument)
        {
            var synth = CreateSynth();
            var ev = new List<ChipAudition.TimedMessage>
            {
                new ChipAudition.TimedMessage(0, MidiMessage.ControlChange(0, MidiController.BankSelectMsb, 1)),
                new ChipAudition.TimedMessage(0, MidiMessage.ProgramChange(0, instrument)),
            };
            var c = 12 * (_octave + 1);
            int[] run = { 0, 4, 7, 12, 7, 4 };
            for (var i = 0; i < run.Length; i++) ChipAudition.Note(ev, 0, 0.01 + i * 0.18, 0.16, c + run[i]);
            const double chordAt = 0.01 + 6 * 0.18 + 0.1;
            foreach (var n in new[] { 0, 4, 7 }) ChipAudition.Note(ev, 0, chordAt, 1.1, c + n, 100);
            ChipAudition.Note(ev, 0, chordAt + 1.4, 0.9, c + 12, 120);
            ChipAudition.RenderAndPlay(synth, ev, chordAt + 3.2, "Chip Audition");
        }

        private void AuditionDrumSound(int sound)
        {
            var set = Asset.BuildInstrumentSet();
            var note = 60;
            foreach (var k in set.DrumKit.Keys)
            {
                if (k.Sound == sound) { note = k.Note; break; }
                if (k.Layer == sound) { note = k.LayerNote; break; }
            }
            set.DrumKit.Keys.Clear();
            set.DrumKit.Keys.Add(new ChipDrumKey(60, sound, note));
            var synth = CreateSynth(set);
            var ev = new List<ChipAudition.TimedMessage>();
            ChipAudition.Note(ev, 9, 0.01, 0.1, 60, 127);
            ChipAudition.Note(ev, 9, 0.4, 0.1, 60, 100);
            ChipAudition.Note(ev, 9, 0.7, 0.1, 60, 80);
            ChipAudition.RenderAndPlay(synth, ev, 2.2, "Chip Drum Audition");
        }

        private void AuditionDrumKey(int key)
        {
            var synth = CreateSynth();
            var ev = new List<ChipAudition.TimedMessage>();
            ChipAudition.Note(ev, 9, 0.01, 0.1, key, 120);
            ChipAudition.Note(ev, 9, 0.45, 0.1, key, 95);
            ChipAudition.RenderAndPlay(synth, ev, 2.0, "Chip Drum Audition");
        }

        private void PlayGroove()
        {
            var synth = CreateSynth();
            var ev = new List<ChipAudition.TimedMessage>();
            const double e8 = 60.0 / 128.0 / 2.0;
            for (var bar = 0; bar < 2; bar++)
            {
                var b = bar * 8;
                foreach (var s in new[] { 0, 3, 4 }) ChipAudition.Note(ev, 9, (b + s) * e8, e8, 36, s == 3 ? 95 : 120);
                foreach (var s in new[] { 2, 6 }) ChipAudition.Note(ev, 9, (b + s) * e8, e8, 38, 115);
                for (var s = 0; s < 8; s++)
                {
                    if (bar == 1 && s >= 4) continue;
                    ChipAudition.Note(ev, 9, (b + s) * e8, e8, s == 7 ? 46 : 42, s % 2 == 0 ? 105 : 75);
                }
            }
            ChipAudition.Note(ev, 9, 0, e8, 49, 110);
            int[] fill = { 50, 48, 47, 45 };
            for (var i = 0; i < 4; i++) ChipAudition.Note(ev, 9, (12 + i) * e8, e8, fill[i], 115);
            ChipAudition.Note(ev, 9, 16 * e8, e8, 36, 127);
            ChipAudition.Note(ev, 9, 16 * e8, e8, 49, 120);
            ChipAudition.RenderAndPlay(synth, ev, 16 * e8 + 2.0, "Chip Groove");
        }
    }
}
