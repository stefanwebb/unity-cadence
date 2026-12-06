// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Editor
{
    /// <summary>
    /// Plays audio in the editor (Edit or Play mode) through a hidden AudioSource
    /// (<see cref="HideFlags.HideAndDontSave"/>). Shared by the Sound Event inspector, the SFX Generator and the
    /// Sfxr Clip inspector, so starting one preview stops the previous one.
    /// </summary>
    public static class EditorAudioPreview
    {
        private static GameObject s_go;
        private static AudioSource s_source;
        private static AudioClip s_scratch;
        private static object s_owner;

        static EditorAudioPreview()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            EditorApplication.playModeStateChanged += _ => Stop();
        }

        /// <summary>The hidden preview source (created on demand).</summary>
        public static AudioSource Source
        {
            get
            {
                if (s_source != null) return s_source;
                s_go = EditorUtility.CreateGameObjectWithHideFlags("Sonority Preview", HideFlags.HideAndDontSave, typeof(AudioSource));
                s_source = s_go.GetComponent<AudioSource>();
                s_source.playOnAwake = false;
                s_source.spatialBlend = 0f;
                return s_source;
            }
        }

        /// <summary>True while the preview is playing (or waiting for its delay).</summary>
        public static bool IsPlaying => s_source != null && s_source.isPlaying;

        /// <summary>True while the preview is playing on behalf of <paramref name="owner"/>.</summary>
        public static bool IsPlayingFor(object owner) => IsPlaying && ReferenceEquals(owner, s_owner);

        /// <summary>The clip currently loaded in the preview source.</summary>
        public static AudioClip CurrentClip => s_source != null ? s_source.clip : null;

        /// <summary>Plays a clip.</summary>
        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f, bool loop = false, float delay = 0f, float pan = 0f, object owner = null)
        {
            if (clip == null) return;
            var src = Source;
            src.Stop();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = pitch;
            src.loop = loop;
            src.panStereo = pan;
            s_owner = owner;
            if (delay > 0f) src.PlayDelayed(delay); else src.Play();
        }

        /// <summary>Plays raw mono samples (reusing one scratch clip).</summary>
        public static AudioClip PlaySamples(float[] samples, int sampleRate, float volume = 1f, object owner = null)
        {
            if (samples == null || samples.Length == 0) return null;
            if (s_scratch == null || s_scratch.samples != samples.Length || s_scratch.frequency != sampleRate)
            {
                if (s_source != null) s_source.Stop();
                if (s_scratch != null) Object.DestroyImmediate(s_scratch);
                s_scratch = AudioClip.Create("Sonority Preview", samples.Length, 1, sampleRate, false);
                s_scratch.hideFlags = HideFlags.HideAndDontSave;
            }
            s_scratch.SetData(samples, 0);
            Play(s_scratch, volume, 1f, false, 0f, 0f, owner);
            return s_scratch;
        }

        /// <summary>Stops the preview.</summary>
        public static void Stop()
        {
            if (s_source != null) s_source.Stop();
            s_owner = null;
        }

        /// <summary>Playback position in seconds.</summary>
        public static float Time => s_source != null && s_source.clip != null ? s_source.time : 0f;

        private static void Dispose()
        {
            if (s_go != null) Object.DestroyImmediate(s_go);
            if (s_scratch != null) Object.DestroyImmediate(s_scratch);
            s_go = null;
            s_source = null;
            s_scratch = null;
        }
    }
}
