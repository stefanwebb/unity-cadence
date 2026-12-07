// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Finds and caches the active <see cref="AudioListener"/>. Searches again only when the cached listener
    /// is destroyed or disabled (at most a few times per second), so it is cheap to query every frame.
    /// </summary>
    public static class SoundListenerTracker
    {
        private static AudioListener s_listener;
        private static float s_nextSearch;

        /// <summary>Overrides automatic discovery (null = automatic).</summary>
        public static AudioListener Override { get; set; }

        /// <summary>The active listener, or null if there is none.</summary>
        public static AudioListener Listener
        {
            get
            {
                if (Override != null && Override.isActiveAndEnabled) return Override;
                if (s_listener != null && s_listener.isActiveAndEnabled) return s_listener;
                var now = Time.unscaledTime;
                if (now < s_nextSearch) return null;
                s_nextSearch = now + 0.25f;
                s_listener = Object.FindAnyObjectByType<AudioListener>();
                return s_listener;
            }
        }

        /// <summary>The listener's transform, or null.</summary>
        public static Transform Transform
        {
            get
            {
                var l = Listener;
                return l != null ? l.transform : null;
            }
        }

        /// <summary>The listener position (or the main camera's, or the origin).</summary>
        public static Vector3 Position
        {
            get
            {
                var t = Transform;
                if (t != null) return t.position;
                var cam = Camera.main;
                return cam != null ? cam.transform.position : Vector3.zero;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            s_listener = null;
            s_nextSearch = 0f;
            Override = null;
        }
    }
}
