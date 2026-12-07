// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Cadence.Sfxr;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// "While anything plays on the owning bus, turn <see cref="target"/> down by <see cref="duckDb"/>."
    /// Lives in <see cref="SoundBus"/>'s ducking list; e.g. on a Voice bus, target Music with −10 dB so
    /// dialogue ducks the music.
    /// </summary>
    [Serializable]
    public sealed class DuckingRule
    {
        /// <summary>The bus to turn down.</summary>
        [Tooltip("The bus to turn down while the owning bus is playing.")]
        public SoundBus target;

        /// <summary>Attenuation in dB when fully ducked (negative).</summary>
        [Tooltip("Attenuation in dB when fully ducked.")]
        [Range(-60f, 0f)] public float duckDb = -10f;

        /// <summary>Seconds to reach full ducking.</summary>
        [Tooltip("Seconds to reach full ducking.")]
        [Min(0f)] public float attack = 0.1f;

        /// <summary>Seconds to stay ducked after the owning bus goes quiet.</summary>
        [Tooltip("Seconds to stay ducked after the owning bus goes quiet.")]
        [Min(0f)] public float hold = 0.25f;

        /// <summary>Seconds to return to full volume.</summary>
        [Tooltip("Seconds to return to full volume.")]
        [Min(0f)] public float release = 0.8f;

        [NonSerialized] internal DuckingEnvelope Envelope;

        /// <summary>Current ducking amount 0..1 (runtime).</summary>
        public float CurrentAmount => Envelope.Amount;
    }
}
