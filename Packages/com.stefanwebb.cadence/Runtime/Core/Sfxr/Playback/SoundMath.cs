// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>Unit conversions used by sound playback (decibels, semitones).</summary>
    public static class SoundMath
    {
        /// <summary>Level treated as silence by <see cref="LinearToDb"/> / <see cref="DbToLinear"/>.</summary>
        public const float MinDb = -80f;

        /// <summary>Linear gain → dB, clamped below at <see cref="MinDb"/>.</summary>
        public static float LinearToDb(float linear) => linear <= 0.0001f ? MinDb : Math.Max(MinDb, 20f * (float)Math.Log10(linear));

        /// <summary>dB → linear gain; <see cref="MinDb"/> or lower is exactly 0.</summary>
        public static float DbToLinear(float db) => db <= MinDb ? 0f : (float)Math.Pow(10.0, db / 20.0);

        /// <summary>Pitch ratio for a transposition in semitones (12 = ×2).</summary>
        public static float SemitonesToRatio(float semitones) => (float)Math.Pow(2.0, semitones / 12.0);

        /// <summary>Transposition in semitones for a pitch ratio.</summary>
        public static float RatioToSemitones(float ratio) => ratio <= 0f ? -120f : 12f * (float)(Math.Log(ratio) / Math.Log(2.0));

        /// <summary>Linear interpolation between <paramref name="min"/> and <paramref name="max"/> at <paramref name="t"/> (0..1).</summary>
        public static float Lerp(float min, float max, float t) => min + (max - min) * t;
    }
}
