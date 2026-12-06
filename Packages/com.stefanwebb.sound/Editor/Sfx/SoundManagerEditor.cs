// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>Inspector for <see cref="SoundManager"/>: hides the event-bus options when Zero-Alloc Events isn't installed and shows live stats.</summary>
    [CustomEditor(typeof(SoundManager))]
    public sealed class SoundManagerEditor : UnityEditor.Editor
    {
        private static bool? s_eventsInstalled;

        /// <summary>True if the StefanWebb.Sound.Events assembly (Zero-Alloc Events integration) is compiled.</summary>
        internal static bool EventsInstalled
        {
            get
            {
                if (!s_eventsInstalled.HasValue)
                {
                    s_eventsInstalled = false;
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                        if (a.GetName().Name == "StefanWebb.Sound.Events") { s_eventsInstalled = true; break; }
                }
                return s_eventsInstalled.Value;
            }
        }

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var it = serializedObject.GetIterator();
            it.NextVisible(true);
            while (it.NextVisible(false))
            {
                if ((it.name == "raiseSoundNotifications" || it.name == "globalEventSoundMaps") && !EventsInstalled) continue;
                if (it.name == "raiseSoundNotifications") EditorGUILayout.LabelField("Zero-Alloc Events", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(Application.isPlaying && it.name == "maxVoices"))
                    EditorGUILayout.PropertyField(it, true);
            }
            serializedObject.ApplyModifiedProperties();

            if (!EventsInstalled)
                EditorGUILayout.HelpBox("Install Zero-Alloc Events (com.stefanwebb.events) to trigger sounds from game events.", MessageType.None);

            if (Application.isPlaying)
            {
                var m = (SoundManager)target;
                EditorGUILayout.Space();
                var r = EditorGUILayout.GetControlRect();
                EditorGUI.ProgressBar(r, m.MaxVoices > 0 ? m.ActiveVoiceCount / (float)m.MaxVoices : 0f, $"Voices {m.ActiveVoiceCount} / {m.MaxVoices}");
                if (GUILayout.Button("Open Voice Monitor")) VoiceMonitorWindow.Open();
                Repaint();
            }
        }
    }
}
