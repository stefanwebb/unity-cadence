// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.IO;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.OPL;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Inspector for <see cref="OPLBankAsset"/>: lists melodic and percussion instruments with search,
    /// operator details, per-instrument audition, export of the bank to .op2/.wopl/.ibk and of the expanded
    /// instrument to .sbi. Imported banks are shown read-only, with a button (also in the component's context
    /// menu) that makes an editable copy; banks created from the Create menu are editable.
    /// </summary>
    [CustomEditor(typeof(OPLBankAsset))]
    public sealed class OPLBankAssetEditor : UnityEditor.Editor
    {
        private static readonly string[] Tabs = { "Melodic (128)", "Percussion (keys 35–81+)" };
        private static readonly string[] WaveNames = { "Sine", "Half", "Abs", "Quarter", "Alt", "Camel", "Square", "LogSaw" };
        private int _tab;
        private string _search = "";
        private int _expanded = -1;
        private int _auditionNote = 60;
        private OPLChipMode _auditionChip = OPLChipMode.OPL3;
        private OPLRenderMode _auditionMode = OPLRenderMode.Authentic;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var asset = (OPLBankAsset)target;
            var bank = asset.Bank;
            if (bank == null) { EditorGUILayout.HelpBox("This bank has no data.", MessageType.Warning); return; }
            serializedObject.Update();

            var path = AssetDatabase.GetAssetPath(asset);
            var imported = AssetImporter.GetAtPath(path) is OPLBankImporter;
            bank.Count(out var mel, out var perc);

            EditorGUILayout.LabelField(string.IsNullOrEmpty(bank.Name) ? asset.name : bank.Name, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Source", imported ? $"{asset.SourceFormat} file (read-only)" : "Editable asset");
            EditorGUILayout.LabelField("Instruments", $"{mel} melodic, {perc} percussion");
            EditorGUILayout.LabelField("LFO depth", $"Tremolo {(bank.DeepTremolo ? "4.8 dB" : "1 dB")}, vibrato {(bank.DeepVibrato ? "14" : "7")} cents");
            if (imported && GUILayout.Button(new GUIContent("Make Editable Copy", "Create an editable OPL Bank asset with a copy of these instruments next to the imported file.")))
            {
                CreateEditableCopy(asset);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Audition", GUILayout.Width(60));
                _auditionChip = (OPLChipMode)EditorGUILayout.EnumPopup(_auditionChip, GUILayout.Width(60));
                _auditionMode = (OPLRenderMode)EditorGUILayout.EnumPopup(_auditionMode, GUILayout.Width(80));
                EditorGUILayout.LabelField("Note", GUILayout.Width(34));
                _auditionNote = EditorGUILayout.IntSlider(_auditionNote, 24, 96);
                EditorGUILayout.LabelField(MidiNote.ToName(_auditionNote), GUILayout.Width(32));
                if (GUILayout.Button("Stop", GUILayout.Width(44))) OPLAudition.Stop();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Export", GUILayout.Width(60));
                if (GUILayout.Button(".op2")) Export(bank, OPLBankFormat.Op2, "op2");
                if (GUILayout.Button(".wopl")) Export(bank, OPLBankFormat.Wopl, "wopl");
                if (GUILayout.Button(".ibk")) Export(bank, OPLBankFormat.Ibk, "ibk");
            }

            EditorGUILayout.Space();
            var newTab = GUILayout.Toolbar(_tab, Tabs);
            if (newTab != _tab) { _tab = newTab; _expanded = -1; }
            _search = EditorGUILayout.TextField("Search", _search);

            var percussion = _tab == 1;
            var list = percussion ? bank.Percussion : bank.Melodic;
            var listProp = serializedObject.FindProperty(percussion ? "bank.Percussion" : "bank.Melodic");
            for (var i = 0; i < list.Length; i++)
            {
                var inst = list[i];
                if (inst == null || inst.Empty) { if (!percussion && string.IsNullOrEmpty(_search)) EmptyRow(i); continue; }
                if (!string.IsNullOrEmpty(_search) && (inst.Name ?? "").IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                DrawRow(i, inst, percussion, imported, listProp);
            }

            if (!imported) serializedObject.ApplyModifiedProperties();
        }

        private static void EmptyRow(int i)
        {
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.LabelField($"{i:000}", "(empty)");
        }

        private void DrawRow(int index, OPLInstrument inst, bool percussion, bool imported, SerializedProperty listProp)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var label = percussion ? $"{index:000} {MidiNote.ToName(index)}" : $"{index:000}";
                var open = _expanded == index;
                var nowOpen = EditorGUILayout.Foldout(open, $"{label}  {inst.Name}", true);
                if (nowOpen != open) _expanded = nowOpen ? index : -1;
                GUILayout.FlexibleSpace();
                EditorGUILayout.LabelField(KindLabel(inst), EditorStyles.miniLabel, GUILayout.Width(110));
                if (GUILayout.Button("▶", GUILayout.Width(26)))
                {
                    var settings = new OPLSynthesizerSettings { ChipMode = _auditionChip, RenderMode = _auditionMode };
                    OPLAudition.PlayInstrument(inst, percussion, percussion ? index : _auditionNote, settings);
                }
            }
            if (_expanded != index) return;

            EditorGUI.indentLevel++;
            DrawSummary(inst);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                var tip = inst.Kind == OPLInstrumentKind.TwoOp
                    ? "Save this instrument as a .sbi file."
                    : "Save this instrument as a .sbi file (.sbi holds one operator pair: only the first pair is exported).";
                if (GUILayout.Button(new GUIContent("Export instrument as .sbi", tip), GUILayout.Width(170)))
                {
                    ExportSbi(inst);
                    GUIUtility.ExitGUI();
                }
            }
            if (listProp != null && index < listProp.arraySize)
            {
                using (new EditorGUI.DisabledScope(imported))
                {
                    var element = listProp.GetArrayElementAtIndex(index);
                    var it = element.Copy();
                    var end = element.GetEndProperty();
                    var enter = true;
                    while (it.NextVisible(enter) && !SerializedProperty.EqualContents(it, end))
                    {
                        EditorGUILayout.PropertyField(it, true);
                        enter = false;
                    }
                }
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.Space();
        }

        private static string KindLabel(OPLInstrument inst)
        {
            switch (inst.Kind)
            {
                case OPLInstrumentKind.FourOp: return $"4-op mode {inst.FourOpMode}";
                case OPLInstrumentKind.DoubleVoice: return "double voice";
                default: return inst.Connection1 == 1 ? "2-op additive" : "2-op FM";
            }
        }

        private static void DrawSummary(OPLInstrument inst)
        {
            var ops = inst.Kind == OPLInstrumentKind.TwoOp ? 2 : 4;
            var text = $"FB {inst.Feedback1}  CON {inst.Connection1}";
            if (inst.Kind == OPLInstrumentKind.DoubleVoice) text += $"  |  voice 2: FB {inst.Feedback2} CON {inst.Connection2} detune {inst.SecondVoiceDetune:+0.00;-0.00} st";
            if (inst.Kind == OPLInstrumentKind.FourOp) text += $"  CON2 {inst.Connection2}";
            if (inst.FixedPitch) text += $"  |  fixed note {MidiNote.ToName(inst.FixedNote)}";
            if (inst.NoteOffset1 != 0) text += $"  |  offset {inst.NoteOffset1:+0;-0}";
            EditorGUILayout.LabelField(text, EditorStyles.miniLabel);
            EditorGUILayout.LabelField("Op   AR DR SL RR  MUL  TL KSL  Wave     Flags", EditorStyles.miniBoldLabel);
            for (var k = 0; k < ops; k++)
            {
                var o = inst.GetOperator(k);
                var flags = (o.Sustaining ? "EG " : "") + (o.Vibrato ? "VIB " : "") + (o.Tremolo ? "AM " : "") + (o.KeyScaleRate ? "KSR" : "");
                EditorGUILayout.LabelField(
                    $"{k + 1}    {o.Attack,2} {o.Decay,2} {o.SustainLevel,2} {o.Release,2}  {o.Multiplier,3}  {o.TotalLevel,2}  {o.KeyScaleLevel}   {WaveNames[o.Waveform & 7],-8} {flags}",
                    EditorStyles.miniLabel);
            }
        }

        private static void ExportSbi(OPLInstrument inst)
        {
            var fileName = string.IsNullOrEmpty(inst.Name) ? "Instrument" : string.Join("_", inst.Name.Split(Path.GetInvalidFileNameChars()));
            var file = EditorUtility.SaveFilePanel("Export OPL instrument as .sbi", "", fileName + ".sbi", "sbi");
            if (string.IsNullOrEmpty(file)) return;
            File.WriteAllBytes(file, OPLBankFile.WriteSbi(inst));
            if (file.Replace('\\', '/').StartsWith(Application.dataPath)) AssetDatabase.Refresh();
        }

        /// <summary>Creates an editable <see cref="OPLBankAsset"/> holding a deep copy of <paramref name="source"/>'s bank, next to it, and selects it.</summary>
        internal static OPLBankAsset CreateEditableCopy(OPLBankAsset source)
        {
            if (source == null || source.Bank == null) return null;
            var srcPath = AssetDatabase.GetAssetPath(source);
            var folder = string.IsNullOrEmpty(srcPath) ? "Assets" : Path.GetDirectoryName(srcPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder)) folder = "Assets";
            var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{source.name} (Editable).asset");
            var copy = CreateInstance<OPLBankAsset>();
            copy.SetBank(source.Bank.Clone(), OPLBankFormat.Unknown);
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssets();
            Selection.activeObject = copy;
            EditorGUIUtility.PingObject(copy);
            return copy;
        }

        [MenuItem("CONTEXT/OPLBankAsset/Make Editable Copy")]
        private static void MakeEditableCopyMenu(MenuCommand command) => CreateEditableCopy(command.context as OPLBankAsset);

        private static void Export(OPLBank bank, OPLBankFormat format, string extension)
        {
            var file = EditorUtility.SaveFilePanel($"Export OPL bank as .{extension}", "", (string.IsNullOrEmpty(bank.Name) ? "Bank" : bank.Name) + "." + extension, extension);
            if (string.IsNullOrEmpty(file)) return;
            File.WriteAllBytes(file, OPLBankFile.Save(bank, format));
            if (file.Replace('\\', '/').StartsWith(Application.dataPath)) AssetDatabase.Refresh();
        }
    }
}
