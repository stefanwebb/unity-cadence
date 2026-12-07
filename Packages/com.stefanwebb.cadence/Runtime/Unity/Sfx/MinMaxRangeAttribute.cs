// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Draws a <see cref="Vector2"/> field as a min/max range slider (x = min, y = max) in the Inspector.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class MinMaxRangeAttribute : PropertyAttribute
    {
        /// <summary>Slider lower limit.</summary>
        public readonly float Min;
        /// <summary>Slider upper limit.</summary>
        public readonly float Max;
        /// <summary>Optional unit suffix shown next to the values, e.g. "st" or "s".</summary>
        public readonly string Unit;

        /// <summary>Creates the attribute.</summary>
        public MinMaxRangeAttribute(float min, float max, string unit = null)
        {
            Min = min;
            Max = max;
            Unit = unit;
        }
    }
}
