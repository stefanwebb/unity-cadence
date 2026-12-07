// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// Designer component mapping game events to music: a list of <see cref="EventMusicBinding"/>s such as
    /// "when <c>EnemySpotted</c> is raised → activate state Battle", "when <c>EnemiesCleared</c> → deactivate
    /// Battle", "when <c>ItemCollected</c> with <c>Rare == true</c> → play stinger ItemGet". Acts on
    /// <see cref="director"/> (or <see cref="MusicDirector.Instance"/>). Subscribes while enabled.
    /// </summary>
    [AddComponentMenu("Cadence/Events/Music Event Map")]
    public sealed class MusicEventMap : MonoBehaviour
    {
        [Tooltip("The director to control (empty = MusicDirector.Instance).")]
        [SerializeField] private MusicDirector director;

        [Tooltip("Game event → music rules.")]
        [SerializeField] private List<EventMusicBinding> bindings = new List<EventMusicBinding>();

        private readonly List<IDisposable> _subs = new List<IDisposable>();
        private Func<MusicDirector> _resolve;

        /// <summary>The rules. Re-enable the component after editing them at runtime.</summary>
        public List<EventMusicBinding> Bindings => bindings;

        /// <summary>The controlled director (null = Instance).</summary>
        public MusicDirector Director { get => director; set => director = value; }

        private void OnEnable()
        {
            if (_resolve == null) _resolve = () => director != null ? director : MusicDirector.Instance;
            foreach (var b in bindings)
            {
                if (b == null) continue;
                var s = b.Subscribe(_resolve, this);
                if (s != null) _subs.Add(s);
            }
        }

        private void OnDisable()
        {
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
        }
    }
}
