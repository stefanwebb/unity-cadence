// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Events;
using UnityEngine;

namespace Cadence.Demos
{
    /// <summary>
    /// Binding #1 (typed, code): plays the jump sound on <see cref="PlayerJumped"/>, louder for higher
    /// jumps and skipping tiny hops.
    /// </summary>
    [AddComponentMenu("Cadence/Demos/Jump Sound")]
    public sealed class JumpSound : SoundOnEvent<PlayerJumped>
    {
        /// <inheritdoc />
        protected override bool ShouldPlay(ref PlayerJumped e) => e.Height > 0.3f;

        /// <inheritdoc />
        protected override float GetVolume(ref PlayerJumped e) => Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(0.5f, 2.5f, e.Height));
    }
}
