// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>Draws <see cref="MinMaxRangeAttribute"/> Vector2 fields as a min/max slider with numeric fields.</summary>
    [CustomPropertyDrawer(typeof(MinMaxRangeAttribute))]
    public sealed class MinMaxRangeDrawer : PropertyDrawer
    {
        /// <inheritdoc/>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var range = (MinMaxRangeAttribute)attribute;
            if (property.propertyType != SerializedPropertyType.Vector2)
            {
                EditorGUI.LabelField(position, label.text, "Use MinMaxRange with Vector2.");
                return;
            }
            label = EditorGUI.BeginProperty(position, label, property);
            var r = EditorGUI.PrefixLabel(position, label);
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var v = property.vector2Value;
            float min = v.x, max = v.y;
            const float field = 48f;
            var unitW = string.IsNullOrEmpty(range.Unit) ? 0f : 18f;
            var minRect = new Rect(r.x, r.y, field, r.height);
            var sliderRect = new Rect(r.x + field + 4f, r.y, Mathf.Max(10f, r.width - 2f * field - 8f - unitW), r.height);
            var maxRect = new Rect(sliderRect.xMax + 4f, r.y, field, r.height);

            EditorGUI.BeginChangeCheck();
            min = EditorGUI.DelayedFloatField(minRect, (float)System.Math.Round(min, 3));
            EditorGUI.MinMaxSlider(sliderRect, ref min, ref max, range.Min, range.Max);
            max = EditorGUI.DelayedFloatField(maxRect, (float)System.Math.Round(max, 3));
            if (unitW > 0f) EditorGUI.LabelField(new Rect(maxRect.xMax + 2f, r.y, unitW, r.height), range.Unit, EditorStyles.miniLabel);
            if (EditorGUI.EndChangeCheck())
            {
                min = Mathf.Clamp(min, range.Min, range.Max);
                max = Mathf.Clamp(max, range.Min, range.Max);
                if (max < min) max = min;
                property.vector2Value = new Vector2(min, max);
            }

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }
    }
}
