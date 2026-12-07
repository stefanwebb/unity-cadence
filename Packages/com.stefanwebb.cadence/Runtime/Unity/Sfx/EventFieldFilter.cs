// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>Comparison used by an <see cref="EventFieldFilter"/>.</summary>
    public enum FilterOperator
    {
        /// <summary>member == value</summary>
        Equal,
        /// <summary>member != value</summary>
        NotEqual,
        /// <summary>member &lt; value (numbers only)</summary>
        Less,
        /// <summary>member &lt;= value (numbers only)</summary>
        LessOrEqual,
        /// <summary>member &gt; value (numbers only)</summary>
        Greater,
        /// <summary>member &gt;= value (numbers only)</summary>
        GreaterOrEqual,
    }

    /// <summary>
    /// A condition on a public field or property of a game event, e.g. <c>PlayerId == 1</c> or
    /// <c>Damage &gt;= 50</c>, used by the designer-facing event → sound bindings. Supported member types:
    /// int, float, double, bool, enums, string and UnityEngine.Object references (compared with
    /// <see cref="objectValue"/>).
    /// </summary>
    [Serializable]
    public sealed class EventFieldFilter
    {
        /// <summary>Name of the public field or property of the event struct.</summary>
        [Tooltip("Name of a public field or property of the event.")]
        public string member = "";

        /// <summary>The comparison.</summary>
        [Tooltip("The comparison.")]
        public FilterOperator op = FilterOperator.Equal;

        /// <summary>Value to compare with (numbers, true/false, enum names, text).</summary>
        [Tooltip("Value to compare with (number, true/false, enum name, or text).")]
        public string value = "";

        /// <summary>Object to compare with when the member is a UnityEngine.Object reference.</summary>
        [Tooltip("Object to compare with when the member is an object reference (empty = null).")]
        public UnityEngine.Object objectValue;
    }
}
