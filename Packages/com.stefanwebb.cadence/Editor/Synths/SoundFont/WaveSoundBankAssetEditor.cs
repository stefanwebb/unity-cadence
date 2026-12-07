// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using System.Text.RegularExpressions;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="WaveSoundBankAsset"/>: instruments with a keyboard map of their zones, readable
    /// key/velocity ranges, one-click key-range assignment from root keys, zones from selected clips (root keys
    /// guessed from names such as "Piano_C4" or "Flute 72"), a drum kit editor, a test build and auditioning.
    /// </summary>
    [CustomEditor(typeof(WaveSoundBankAsset))]
    public sealed class WaveSoundBankAssetEditor : UnityEditor.Editor
    {
        private static readonly Color[] ZoneColors =
        {
            new Color(0.30f, 0.60f, 0.95f), new Color(0.95f, 0.55f, 0.25f), new Color(0.40f, 0.80f, 0.45f),
            new Color(0.85f, 0.40f, 0.75f), new Color(0.95f, 0.85f, 0.30f), new Color(0.45f, 0.85f, 0.85f),
        };

        private readonly Dictionary<string, bool> _foldouts = new Dictionary<string, bool>();
        private List<string> _buildReport;

        private SerializedProperty _instruments, _drumKit, _drumKitProgram;

        private void OnEnable()
        {
            _instruments = serializedObject.FindProperty(nameof(WaveSoundBankAsset.instruments));
            _drumKit = serializedObject.FindProperty(nameof(WaveSoundBankAsset.drumKit));
            _drumKitProgram = serializedObject.FindProperty(nameof(WaveSoundBankAsset.drumKitProgram));
        }

        private void OnDisable() => SoundFontPreviewPlayer.Stop();

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var bank = (WaveSoundBankAsset)target;

            EditorGUILayout.HelpBox("AudioClips are read when a synthesizer is created. Set each clip's Load Type to " +
                                    "'Decompress On Load' (streamed or compressed-in-memory clips cannot be read).", MessageType.Info);

            DrawInstruments(bank);
            EditorGUILayout.Space(8);
            DrawDrumKit(bank);
            EditorGUILayout.Space(8);

            EditorGUILayout.LabelField("Fallback & Playback", EditorStyles.boldLabel);
            DrawPropertiesExcluding(serializedObject, "m_Script", nameof(WaveSoundBankAsset.instruments),
                nameof(WaveSoundBankAsset.drumKit), nameof(WaveSoundBankAsset.drumKitProgram));

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Test Build")) TestBuild(bank);
                if (GUILayout.Button("■ Stop Preview", GUILayout.Width(110))) SoundFontPreviewPlayer.Stop();
            }
            if (_buildReport != null)
                EditorGUILayout.HelpBox(string.Join("\n", _buildReport), _buildReport.Count > 1 ? MessageType.Warning : MessageType.Info);
        }

        // ---- instruments -------------------------------------------------------------------------------

        private void DrawInstruments(WaveSoundBankAsset bank)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Instruments ({_instruments.arraySize})", EditorStyles.boldLabel);
                if (GUILayout.Button("+ Add Instrument", GUILayout.Width(130)))
                {
                    _instruments.arraySize++;
                    var p = _instruments.GetArrayElementAtIndex(_instruments.arraySize - 1);
                    p.FindPropertyRelative("name").stringValue = "New Instrument";
                    p.FindPropertyRelative("zones").arraySize = 0;
                }
            }

            for (var i = 0; i < _instruments.arraySize; i++)
            {
                var inst = _instruments.GetArrayElementAtIndex(i);
                var name = inst.FindPropertyRelative("name");
                var bankNum = inst.FindPropertyRelative("bank");
                var program = inst.FindPropertyRelative("program");
                var zones = inst.FindPropertyRelative("zones");
                var key = "inst" + i;
                _foldouts.TryGetValue(key, out var open);

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var title = $"{bankNum.intValue:D3}:{program.intValue:D3}  {name.stringValue}   ({zones.arraySize} zone{(zones.arraySize == 1 ? "" : "s")})";
                        open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
                        _foldouts[key] = open;
                        if (GUILayout.Button("▶", GUILayout.Width(26))) Preview(bank, i);
                        if (GUILayout.Button("✕", GUILayout.Width(24)))
                        {
                            _instruments.DeleteArrayElementAtIndex(i);
                            break;
                        }
                    }
                    if (!open)
                    {
                        DrawKeyboard(zones, 22);
                        continue;
                    }

                    EditorGUILayout.PropertyField(name);
                    EditorGUILayout.PropertyField(bankNum);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.PropertyField(program);
                        if (bankNum.intValue == 0) GUILayout.Label(StefanWebb.Cadence.Midi.GeneralMidi.GetProgramName(program.intValue), EditorStyles.miniLabel, GUILayout.Width(150));
                    }

                    DrawKeyboard(zones, 40);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("Auto-assign key ranges", "Give every key to the zone with the nearest root key.")))
                        {
                            serializedObject.ApplyModifiedProperties();
                            Undo.RecordObject(bank, "Auto-assign Key Ranges");
                            WaveSoundBankAsset.AutoAssignKeyRanges(bank.instruments[i]);
                            EditorUtility.SetDirty(bank);
                            serializedObject.Update();
                        }
                        if (GUILayout.Button("Sort zones by root"))
                        {
                            serializedObject.ApplyModifiedProperties();
                            Undo.RecordObject(bank, "Sort Zones");
                            bank.instruments[i].zones.Sort((a, b) => (a?.rootKey ?? 0).CompareTo(b?.rootKey ?? 0));
                            EditorUtility.SetDirty(bank);
                            serializedObject.Update();
                        }
                    }

                    for (var z = 0; z < zones.arraySize; z++)
                    {
                        if (!DrawZone(zones, z, key)) break;
                    }

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("+ Add Zone"))
                        {
                            zones.arraySize++;
                            InitZone(zones.GetArrayElementAtIndex(zones.arraySize - 1), null, 60);
                        }
                        var clips = Selection.GetFiltered<AudioClip>(SelectionMode.Assets);
                        using (new EditorGUI.DisabledScope(clips.Length == 0))
                        {
                            if (GUILayout.Button(new GUIContent($"+ Zones from {clips.Length} selected clip(s)",
                                    "Adds a zone per AudioClip selected in the Project window; root keys are read from names like 'Piano_C4' or 'Flute 72', then key ranges are auto-assigned.")))
                            {
                                foreach (var clip in clips)
                                {
                                    zones.arraySize++;
                                    InitZone(zones.GetArrayElementAtIndex(zones.arraySize - 1), clip, GuessRootKey(clip.name, 60));
                                }
                                serializedObject.ApplyModifiedProperties();
                                Undo.RecordObject(bank, "Auto-assign Key Ranges");
                                WaveSoundBankAsset.AutoAssignKeyRanges(bank.instruments[i]);
                                EditorUtility.SetDirty(bank);
                                serializedObject.Update();
                            }
                        }
                    }
                }
            }
        }

        private static void InitZone(SerializedProperty zone, AudioClip clip, int root)
        {
            zone.FindPropertyRelative("clip").objectReferenceValue = clip;
            zone.FindPropertyRelative("rootKey").intValue = root;
            zone.FindPropertyRelative("keyLow").intValue = 0;
            zone.FindPropertyRelative("keyHigh").intValue = 127;
            zone.FindPropertyRelative("velocityLow").intValue = 0;
            zone.FindPropertyRelative("velocityHigh").intValue = 127;
            zone.FindPropertyRelative("loop").boolValue = false;
            zone.FindPropertyRelative("loopStart").intValue = 0;
            zone.FindPropertyRelative("loopEnd").intValue = 0;
            zone.FindPropertyRelative("tuneSemitones").intValue = 0;
            zone.FindPropertyRelative("tuneCents").intValue = 0;
            zone.FindPropertyRelative("volumeDb").floatValue = 0f;
            zone.FindPropertyRelative("pan").floatValue = 0f;
            var env = zone.FindPropertyRelative("envelope");
            env.FindPropertyRelative("attack").floatValue = 0.005f;
            env.FindPropertyRelative("decay").floatValue = 0f;
            env.FindPropertyRelative("sustain").floatValue = 1f;
            env.FindPropertyRelative("release").floatValue = 0.3f;
        }

        /// <summary>Draws one zone; returns false if it was removed (stop iterating).</summary>
        private bool DrawZone(SerializedProperty zones, int index, string parentKey)
        {
            var zone = zones.GetArrayElementAtIndex(index);
            var clip = zone.FindPropertyRelative("clip");
            var root = zone.FindPropertyRelative("rootKey");
            var keyLow = zone.FindPropertyRelative("keyLow");
            var keyHigh = zone.FindPropertyRelative("keyHigh");
            var velLow = zone.FindPropertyRelative("velocityLow");
            var velHigh = zone.FindPropertyRelative("velocityHigh");
            var key = parentKey + "z" + index;
            _foldouts.TryGetValue(key, out var open);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var color = ZoneColors[index % ZoneColors.Length];
                    var swatch = GUILayoutUtility.GetRect(10, 16, GUILayout.Width(10));
                    EditorGUI.DrawRect(new Rect(swatch.x, swatch.y + 3, 8, 10), color);
                    var clipName = clip.objectReferenceValue != null ? clip.objectReferenceValue.name : "(no clip)";
                    var summary = $"{clipName}   root {NoteLabel(root.intValue)}   keys {NoteLabel(keyLow.intValue)} – {NoteLabel(keyHigh.intValue)}";
                    if (velLow.intValue > 0 || velHigh.intValue < 127) summary += $"   vel {velLow.intValue}–{velHigh.intValue}";
                    open = EditorGUILayout.Foldout(open, summary, true);
                    _foldouts[key] = open;
                    if (GUILayout.Button("✕", GUILayout.Width(24)))
                    {
                        zones.DeleteArrayElementAtIndex(index);
                        return false;
                    }
                }
                if (!open) return true;

                EditorGUILayout.PropertyField(clip);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(root, new GUIContent("Root Key"));
                    GUILayout.Label(MidiNote.ToName(root.intValue), GUILayout.Width(40));
                }
                RangeSlider("Key Range", keyLow, keyHigh, true);
                RangeSlider("Velocity Range", velLow, velHigh, false);

                var loop = zone.FindPropertyRelative("loop");
                EditorGUILayout.PropertyField(loop);
                if (loop.boolValue)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        EditorGUILayout.PropertyField(zone.FindPropertyRelative("loopStart"), new GUIContent("Loop Start (frames)"));
                        EditorGUILayout.PropertyField(zone.FindPropertyRelative("loopEnd"), new GUIContent("Loop End (frames, 0 = end)"));
                        if (clip.objectReferenceValue is AudioClip ac)
                            EditorGUILayout.LabelField(" ", $"Clip length: {ac.samples:N0} frames @ {ac.frequency} Hz", EditorStyles.miniLabel);
                    }
                }
                EditorGUILayout.PropertyField(zone.FindPropertyRelative("tuneSemitones"), new GUIContent("Tune (semitones)"));
                EditorGUILayout.PropertyField(zone.FindPropertyRelative("tuneCents"), new GUIContent("Tune (cents)"));
                EditorGUILayout.PropertyField(zone.FindPropertyRelative("volumeDb"), new GUIContent("Volume (dB)"));
                EditorGUILayout.PropertyField(zone.FindPropertyRelative("pan"));
                EditorGUILayout.PropertyField(zone.FindPropertyRelative("envelope"), true);
            }
            return true;
        }

        private static void RangeSlider(string label, SerializedProperty lo, SerializedProperty hi, bool notes)
        {
            float a = lo.intValue, b = hi.intValue;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.MinMaxSlider(label, ref a, ref b, 0, 127);
                if (EditorGUI.EndChangeCheck())
                {
                    lo.intValue = Mathf.RoundToInt(a);
                    hi.intValue = Mathf.Max(lo.intValue, Mathf.RoundToInt(b));
                }
                lo.intValue = EditorGUILayout.IntField(lo.intValue, GUILayout.Width(36));
                hi.intValue = EditorGUILayout.IntField(hi.intValue, GUILayout.Width(36));
                lo.intValue = Mathf.Clamp(lo.intValue, 0, 127);
                hi.intValue = Mathf.Clamp(hi.intValue, lo.intValue, 127);
            }
            if (notes)
            {
                var r = EditorGUILayout.GetControlRect(false, 14);
                EditorGUI.LabelField(new Rect(r.x + EditorGUIUtility.labelWidth, r.y, r.width - EditorGUIUtility.labelWidth, r.height),
                    $"{MidiNote.ToName(lo.intValue)} ({lo.intValue})  –  {MidiNote.ToName(hi.intValue)} ({hi.intValue})", EditorStyles.miniLabel);
            }
        }

        /// <summary>A 128-key strip with one coloured bar per zone (root marked) so overlaps and gaps are obvious.</summary>
        private static void DrawKeyboard(SerializedProperty zones, float height)
        {
            var rows = Mathf.Max(1, zones.arraySize);
            var rect = GUILayoutUtility.GetRect(100, height + 12, GUILayout.ExpandWidth(true));
            var keys = new Rect(rect.x, rect.y, rect.width, height);
            var keyW = keys.width / 128f;
            EditorGUI.DrawRect(keys, new Color(0.92f, 0.92f, 0.92f));
            for (var k = 0; k < 128; k++)
            {
                var pc = k % 12;
                if (pc == 1 || pc == 3 || pc == 6 || pc == 8 || pc == 10)
                    EditorGUI.DrawRect(new Rect(keys.x + k * keyW, keys.y, keyW, keys.height), new Color(0.75f, 0.75f, 0.75f));
                if (pc == 0)
                {
                    EditorGUI.DrawRect(new Rect(keys.x + k * keyW, keys.y, 1, keys.height), new Color(0.5f, 0.5f, 0.5f));
                    GUI.Label(new Rect(keys.x + k * keyW, keys.yMax, 30, 12), "C" + (k / 12 - 1), EditorStyles.miniLabel);
                }
            }
            var barH = Mathf.Max(3f, (height - 4) / rows);
            for (var z = 0; z < zones.arraySize; z++)
            {
                var zone = zones.GetArrayElementAtIndex(z);
                var lo = zone.FindPropertyRelative("keyLow").intValue;
                var hi = zone.FindPropertyRelative("keyHigh").intValue;
                var root = zone.FindPropertyRelative("rootKey").intValue;
                var color = ZoneColors[z % ZoneColors.Length];
                var y = keys.y + 2 + z * barH;
                EditorGUI.DrawRect(new Rect(keys.x + lo * keyW, y, (hi - lo + 1) * keyW, barH - 1), new Color(color.r, color.g, color.b, 0.85f));
                EditorGUI.DrawRect(new Rect(keys.x + root * keyW, y, Mathf.Max(2, keyW), barH - 1), Color.white);
            }
        }

        // ---- drums -----------------------------------------------------------------------------------------

        private void DrawDrumKit(WaveSoundBankAsset bank)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Drum Kit ({_drumKit.arraySize} sounds)", EditorStyles.boldLabel);
                if (GUILayout.Button("▶", GUILayout.Width(26))) Preview(bank, -2);
            }
            EditorGUILayout.PropertyField(_drumKitProgram, new GUIContent("Kit Program", "Program number of this kit on bank 128 (0 = standard kit)."));

            for (var i = 0; i < _drumKit.arraySize; i++)
            {
                var d = _drumKit.GetArrayElementAtIndex(i);
                var keyProp = d.FindPropertyRelative("key");
                var clip = d.FindPropertyRelative("clip");
                var fkey = "drum" + i;
                _foldouts.TryGetValue(fkey, out var open);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var drumName = StefanWebb.Cadence.Midi.GeneralMidi.GetDrumName(keyProp.intValue) ?? "(non-GM key)";
                        var clipName = clip.objectReferenceValue != null ? clip.objectReferenceValue.name : "(no clip)";
                        open = EditorGUILayout.Foldout(open, $"{keyProp.intValue}  {drumName}  —  {clipName}", true);
                        _foldouts[fkey] = open;
                        if (GUILayout.Button("✕", GUILayout.Width(24)))
                        {
                            _drumKit.DeleteArrayElementAtIndex(i);
                            break;
                        }
                    }
                    if (!open) continue;
                    EditorGUILayout.PropertyField(keyProp, new GUIContent("Key"));
                    EditorGUILayout.PropertyField(clip);
                    EditorGUILayout.PropertyField(d.FindPropertyRelative("tuneSemitones"), new GUIContent("Tune (semitones)"));
                    EditorGUILayout.PropertyField(d.FindPropertyRelative("volumeDb"), new GUIContent("Volume (dB)"));
                    EditorGUILayout.PropertyField(d.FindPropertyRelative("pan"));
                    EditorGUILayout.PropertyField(d.FindPropertyRelative("chokeGroup"), new GUIContent("Choke Group", "Sounds sharing a non-zero group cut each other off, like open/closed hi-hats."));
                    EditorGUILayout.PropertyField(d.FindPropertyRelative("release"), new GUIContent("Release (s)"));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("+ Add Drum Sound"))
                {
                    _drumKit.arraySize++;
                    var d = _drumKit.GetArrayElementAtIndex(_drumKit.arraySize - 1);
                    d.FindPropertyRelative("key").intValue = NextFreeDrumKey();
                    d.FindPropertyRelative("clip").objectReferenceValue = null;
                    d.FindPropertyRelative("release").floatValue = 2f;
                }
                var clips = Selection.GetFiltered<AudioClip>(SelectionMode.Assets);
                using (new EditorGUI.DisabledScope(clips.Length == 0))
                {
                    if (GUILayout.Button(new GUIContent($"+ Drums from {clips.Length} selected clip(s)",
                            "Adds a drum per selected AudioClip. Keys are guessed from names (e.g. 'kick', 'snare', 'hat', or a number), otherwise the next free key.")))
                    {
                        foreach (var c in clips)
                        {
                            _drumKit.arraySize++;
                            var d = _drumKit.GetArrayElementAtIndex(_drumKit.arraySize - 1);
                            var guessed = GuessDrumKey(c.name);
                            d.FindPropertyRelative("key").intValue = guessed >= 0 ? guessed : NextFreeDrumKey();
                            d.FindPropertyRelative("clip").objectReferenceValue = c;
                            d.FindPropertyRelative("release").floatValue = 2f;
                            d.FindPropertyRelative("chokeGroup").intValue = guessed == 42 || guessed == 44 || guessed == 46 ? 1 : 0;
                        }
                    }
                }
            }
        }

        private int NextFreeDrumKey()
        {
            var used = new HashSet<int>();
            for (var i = 0; i < _drumKit.arraySize; i++) used.Add(_drumKit.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue);
            for (var k = StefanWebb.Cadence.Midi.GeneralMidi.FirstDrumKey; k <= StefanWebb.Cadence.Midi.GeneralMidi.LastDrumKey; k++) if (!used.Contains(k)) return k;
            return 60;
        }

        // ---- helpers ----------------------------------------------------------------------------------------

        private static string NoteLabel(int note) => $"{MidiNote.ToName(note)}({note})";

        private static readonly Regex NoteRegex = new Regex(@"(?<![A-Za-z])([A-Ga-g])([#sb]?)(-?\d)(?!\d)", RegexOptions.Compiled);
        private static readonly Regex NumberRegex = new Regex(@"(?<!\d)(\d{2,3})(?!\d)", RegexOptions.Compiled);

        /// <summary>Guesses a MIDI root key from a clip name ("Piano_C4", "flute-f#5", "strings 72"); returns the default if none.</summary>
        public static int GuessRootKey(string clipName, int fallback)
        {
            var m = NoteRegex.Match(clipName);
            if (m.Success)
            {
                int[] pcs = { 9, 11, 0, 2, 4, 5, 7 }; // A B C D E F G
                var pc = pcs[char.ToUpperInvariant(m.Groups[1].Value[0]) - 'A'];
                var acc = m.Groups[2].Value;
                if (acc == "#" || acc == "s") pc++;
                else if (acc == "b") pc--;
                var octave = int.Parse(m.Groups[3].Value);
                var note = (octave + 1) * 12 + pc;
                if (note >= 0 && note <= 127) return note;
            }
            var n = NumberRegex.Match(clipName);
            if (n.Success && int.TryParse(n.Groups[1].Value, out var v) && v <= 127) return v;
            return fallback;
        }

        /// <summary>Guesses a GM percussion key from a clip name; −1 if unknown.</summary>
        public static int GuessDrumKey(string clipName)
        {
            var s = clipName.ToLowerInvariant();
            if (s.Contains("kick") || s.Contains("bass drum") || s.Contains("bd")) return 36;
            if (s.Contains("rim") || s.Contains("stick")) return 37;
            if (s.Contains("snare") || s.Contains("sd")) return 38;
            if (s.Contains("clap")) return 39;
            if (s.Contains("open") && s.Contains("hat")) return 46;
            if (s.Contains("pedal") && s.Contains("hat")) return 44;
            if (s.Contains("hat") || s.Contains("hh")) return 42;
            if (s.Contains("crash")) return 49;
            if (s.Contains("ride")) return 51;
            if (s.Contains("splash")) return 55;
            if (s.Contains("china")) return 52;
            if (s.Contains("tamb")) return 54;
            if (s.Contains("cowbell")) return 56;
            if (s.Contains("tom")) return s.Contains("low") || s.Contains("floor") ? 41 : s.Contains("high") || s.Contains("hi") ? 50 : 45;
            if (s.Contains("shaker") || s.Contains("maraca")) return 70;
            if (s.Contains("conga")) return 63;
            if (s.Contains("bongo")) return 60;
            var n = NumberRegex.Match(s);
            if (n.Success && int.TryParse(n.Groups[1].Value, out var v) && v <= 127) return v;
            return -1;
        }

        private void TestBuild(WaveSoundBankAsset bank)
        {
            var warnings = new List<string>();
            var sf = bank.BuildSoundFont(warnings);
            _buildReport = new List<string>
            {
                $"Built {sf.Presets.Count} preset(s), {sf.Samples.Count} sample(s), {EditorUtility.FormatBytes(sf.SampleMemoryBytes)} of sample memory.",
            };
            _buildReport.AddRange(warnings);
            bank.InvalidateCache();
        }

        private void Preview(WaveSoundBankAsset bank, int instrumentIndex)
        {
            serializedObject.ApplyModifiedProperties();
            bank.InvalidateCache();
            var synth = bank.CreateSynthesizer();
            if (instrumentIndex == -2) SoundFontPreviewPlayer.Play(synth, 128, bank.drumKitProgram, true);
            else
            {
                var inst = bank.instruments[instrumentIndex];
                SoundFontPreviewPlayer.Play(synth, inst.bank, inst.program, false);
            }
        }
    }
}
