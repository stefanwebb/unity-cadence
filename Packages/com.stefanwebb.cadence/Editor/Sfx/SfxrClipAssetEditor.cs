// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Inspector for <see cref="SfxrClipAsset"/>: waveform, play, preset quick-picks and a link to the SFX Generator.</summary>
    [CustomEditor(typeof(SfxrClipAsset))]
    public sealed class SfxrClipAssetEditor : UnityEditor.Editor
    {
        private float[] _samples;
        private int _hash;

        private SfxrClipAsset Asset => (SfxrClipAsset)target;

        private void OnEnable() => EditorApplication.update += Tick;
        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            if (EditorAudioPreview.IsPlayingFor(target)) EditorAudioPreview.Stop();
        }

        private void Tick() { if (EditorAudioPreview.IsPlayingFor(target)) Repaint(); }

        private float[] Samples
        {
            get
            {
                var a = Asset;
                if (a.parameters == null) a.parameters = new SfxrParams();
                var h = a.parameters.GetContentHash() * 31 + a.sampleRate;
                if (_samples == null || h != _hash)
                {
                    _samples = SfxrGenerator.Render(a.parameters, Mathf.Clamp(a.sampleRate, 8000, 96000));
                    _hash = h;
                }
                return _samples;
            }
        }

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            var a = Asset;
            var samples = Samples;
            var rect = GUILayoutUtility.GetRect(10f, 90f, GUILayout.ExpandWidth(true));
            var playhead = EditorAudioPreview.IsPlayingFor(target) && samples.Length > 0
                ? EditorAudioPreview.Time * a.sampleRate / samples.Length : -1f;
            WaveformView.Draw(rect, samples, playhead, null,
                $"{a.parameters.waveType}   {samples.Length / (float)a.sampleRate:0.000} s   {a.sampleRate} Hz");

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent(" Play", EditorGUIUtility.IconContent("PlayButton").image), GUILayout.Height(24f)))
                    EditorAudioPreview.PlaySamples(samples, a.sampleRate, 1f, target);
                if (GUILayout.Button("Open in SFX Generator", GUILayout.Height(24f)))
                    SfxGeneratorWindow.Open(a);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Mutate", EditorStyles.miniButtonLeft)) Change(p => p.Mutate(Random.Range(0, int.MaxValue)));
                if (GUILayout.Button("Randomize", EditorStyles.miniButtonMid)) Change(p => p.Randomize(Random.Range(0, int.MaxValue)));
                if (GUILayout.Button("New Seed", EditorStyles.miniButtonRight)) Change(p => p.seed = Random.Range(0, int.MaxValue));
            }

            EditorGUILayout.Space();
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("sampleRate"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("generateOnLoad"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("parameters"), true);
            if (serializedObject.ApplyModifiedProperties()) a.Invalidate();
        }

        private void Change(System.Action<SfxrParams> change)
        {
            Undo.RecordObject(target, "Edit Sfxr Clip");
            change(Asset.parameters);
            Asset.Invalidate();
            EditorUtility.SetDirty(target);
            EditorAudioPreview.PlaySamples(Samples, Asset.sampleRate, 1f, target);
        }
    }
}
