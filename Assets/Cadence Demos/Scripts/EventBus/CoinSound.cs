// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence;
using StefanWebb.Cadence.Events;
using UnityEngine;

namespace Cadence.Demos
{
    /// <summary>
    /// Binding #1 (typed, code): plays the coin sound on <see cref="CoinCollected"/>, climbing a major
    /// pentatonic scale with the combo counter and playing gems louder.
    /// </summary>
    [AddComponentMenu("Cadence/Demos/Coin Sound")]
    public sealed class CoinSound : SoundOnEvent<CoinCollected>
    {
        private static readonly int[] Steps = { 0, 2, 4, 7, 9, 12, 14, 16, 19, 21, 24 };

        /// <inheritdoc />
        protected override float GetVolume(ref CoinCollected e) => e.Value >= 50 ? 1f : 0.75f;

        /// <inheritdoc />
        protected override SoundHandle PlaySound(SoundEvent evt, ref CoinCollected e)
        {
            var semis = Steps[Mathf.Clamp(e.Combo, 0, Steps.Length - 1)] + (e.Value >= 50 ? 12 : 0);
            return SoundManager.Instance.Play(evt, e.Position, GetVolume(ref e), Mathf.Pow(2f, semis / 12f));
        }
    }
}
