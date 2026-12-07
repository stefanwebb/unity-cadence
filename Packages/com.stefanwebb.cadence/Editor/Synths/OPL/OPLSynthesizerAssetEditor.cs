// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.OPL;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="OPLSynthesizerAsset"/>: the settings plus audition of a demo phrase or any program.</summary>
    [CustomEditor(typeof(OPLSynthesizerAsset))]
    public sealed class OPLSynthesizerAssetEditor : UnityEditor.Editor
    {
        private int _program;
        private string[] _programNames;
        private OPLBank _namesFrom;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var asset = (OPLSynthesizerAsset)target;

            if (asset.chipMode == OPLChipMode.OPL2 && asset.panMode != OPLPanMode.Mono)
                EditorGUILayout.HelpBox("OPL2 has no stereo output; the pan mode is ignored.", MessageType.None);

            var bank = asset.bank != null ? asset.bank.Bank : OPLBuiltInBank.Instance;
            if (bank != _namesFrom || _programNames == null)
            {
                _namesFrom = bank;
                _programNames = new string[128];
                for (var i = 0; i < 128; i++)
                {
                    var inst = bank?.GetMelodic(i);
                    _programNames[i] = $"{i:000} {(inst != null ? inst.Name : "(empty)")}";
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Audition", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Play demo phrase"))
                    OPLAudition.Play(asset.CreateSynthesizer(), OPLAudition.DemoPhrase(), 4.6, "demo");
                if (GUILayout.Button("Stop", GUILayout.Width(60))) OPLAudition.Stop();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _program = EditorGUILayout.Popup(_program, _programNames);
                if (GUILayout.Button("Play program", GUILayout.Width(100)))
                {
                    var events = new List<OPLAudition.TimedMessage> { new OPLAudition.TimedMessage(0, MidiMessage.ProgramChange(0, _program)) };
                    int[] notes = { 60, 64, 67, 72 };
                    for (var i = 0; i < notes.Length; i++)
                    {
                        events.Add(new OPLAudition.TimedMessage(i * 0.3, MidiMessage.NoteOn(0, notes[i], 100)));
                        events.Add(new OPLAudition.TimedMessage(i * 0.3 + 0.28, MidiMessage.NoteOff(0, notes[i])));
                    }
                    OPLAudition.Play(asset.CreateSynthesizer(), events, 2.4, _programNames[_program]);
                }
            }
        }
    }
}
