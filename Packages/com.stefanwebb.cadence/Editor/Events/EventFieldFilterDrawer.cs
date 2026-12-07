// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// One-line editor for <see cref="EventFieldFilter"/>: a member dropdown listing the supported public fields
    /// and properties of the binding's event type (found through the sibling <c>eventType</c> property), an
    /// operator, and a value field matching the member's type.
    /// </summary>
    [CustomPropertyDrawer(typeof(EventFieldFilter))]
    public sealed class EventFieldFilterDrawer : PropertyDrawer
    {
        private static readonly string[] OpNames = { "==", "!=", "<", "<=", ">", ">=" };
        private static readonly string[] EqOpNames = { "==", "!=" };

        /// <inheritdoc/>
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;

        /// <inheritdoc/>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var memberProp = property.FindPropertyRelative("member");
            var opProp = property.FindPropertyRelative("op");
            var valueProp = property.FindPropertyRelative("value");
            var objProp = property.FindPropertyRelative("objectValue");
            EditorGUI.BeginProperty(position, label, property);
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var eventType = FindEventType(property);
            var members = eventType != null ? GetMembers(eventType) : null;
            var w = position.width;
            var memberRect = new Rect(position.x, position.y, w * 0.4f - 2f, position.height);
            var opRect = new Rect(memberRect.xMax + 4f, position.y, 44f, position.height);
            var valueRect = new Rect(opRect.xMax + 4f, position.y, position.xMax - opRect.xMax - 4f, position.height);

            Type memberType = null;
            if (members != null && members.Count > 0)
            {
                var names = new string[members.Count + 1];
                names[0] = "(choose member)";
                var current = 0;
                for (var i = 0; i < members.Count; i++)
                {
                    names[i + 1] = members[i].Name + " : " + Pretty(members[i].Type);
                    if (members[i].Name == memberProp.stringValue) { current = i + 1; memberType = members[i].Type; }
                }
                if (current == 0 && !string.IsNullOrEmpty(memberProp.stringValue)) names[0] = memberProp.stringValue + " (missing)";
                var picked = EditorGUI.Popup(memberRect, current, names);
                if (picked != current && picked > 0) { memberProp.stringValue = members[picked - 1].Name; memberType = members[picked - 1].Type; }
            }
            else
            {
                memberProp.stringValue = EditorGUI.TextField(memberRect, memberProp.stringValue);
                if (string.IsNullOrEmpty(memberProp.stringValue))
                    EditorGUI.LabelField(memberRect, eventType == null ? " member (choose event type)" : " member", EditorStyles.centeredGreyMiniLabel);
            }

            var numeric = memberType == null || IsNumeric(memberType);
            if (numeric) opProp.enumValueIndex = EditorGUI.Popup(opRect, opProp.enumValueIndex, OpNames);
            else opProp.enumValueIndex = Mathf.Min(1, EditorGUI.Popup(opRect, Mathf.Min(1, opProp.enumValueIndex), EqOpNames));

            if (memberType != null && typeof(UnityEngine.Object).IsAssignableFrom(memberType))
            {
                var allowScene = property.serializedObject.targetObject is Component;
                objProp.objectReferenceValue = EditorGUI.ObjectField(valueRect, objProp.objectReferenceValue, memberType == typeof(GameObject) || typeof(Component).IsAssignableFrom(memberType) ? typeof(UnityEngine.Object) : memberType, allowScene);
            }
            else if (memberType == typeof(bool))
            {
                bool.TryParse(valueProp.stringValue, out var b);
                var nb = EditorGUI.ToggleLeft(valueRect, b ? "true" : "false", b);
                if (nb != b || string.IsNullOrEmpty(valueProp.stringValue)) valueProp.stringValue = nb ? "true" : "false";
            }
            else if (memberType != null && memberType.IsEnum)
            {
                var names = Enum.GetNames(memberType);
                var idx = Math.Max(0, Array.FindIndex(names, n => string.Equals(n, valueProp.stringValue, StringComparison.OrdinalIgnoreCase)));
                var ni = EditorGUI.Popup(valueRect, idx, names);
                if (names.Length > 0 && (ni != idx || valueProp.stringValue != names[ni])) valueProp.stringValue = names[ni];
            }
            else
            {
                valueProp.stringValue = EditorGUI.TextField(valueRect, valueProp.stringValue);
            }

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }

        private static bool IsNumeric(Type t) =>
            t == typeof(int) || t == typeof(float) || t == typeof(double) || t == typeof(long) || t == typeof(short) || t == typeof(byte) || t == typeof(uint) || t.IsEnum;

        private static bool IsSupported(Type t) =>
            IsNumeric(t) || t == typeof(bool) || t == typeof(string) || typeof(UnityEngine.Object).IsAssignableFrom(t);

        private static string Pretty(Type t)
        {
            if (t == typeof(int)) return "int";
            if (t == typeof(float)) return "float";
            if (t == typeof(bool)) return "bool";
            if (t == typeof(string)) return "string";
            if (t == typeof(double)) return "double";
            return t.Name;
        }

        private struct MemberEntry
        {
            public string Name;
            public Type Type;
        }

        private static readonly Dictionary<Type, List<MemberEntry>> s_members = new Dictionary<Type, List<MemberEntry>>();

        private static List<MemberEntry> GetMembers(Type t)
        {
            if (s_members.TryGetValue(t, out var list)) return list;
            list = new List<MemberEntry>();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            foreach (var f in t.GetFields(flags)) if (IsSupported(f.FieldType)) list.Add(new MemberEntry { Name = f.Name, Type = f.FieldType });
            foreach (var p in t.GetProperties(flags))
                if (p.CanRead && p.GetGetMethod(false) != null && p.GetIndexParameters().Length == 0 && IsSupported(p.PropertyType))
                    list.Add(new MemberEntry { Name = p.Name, Type = p.PropertyType });
            s_members[t] = list;
            return list;
        }

        // The filter lives in a list inside a binding that also has an "eventType" (SerializableTypeReference).
        private static Type FindEventType(SerializedProperty property)
        {
            var path = property.propertyPath;
            var idx = path.LastIndexOf(".Array.data[", StringComparison.Ordinal);
            if (idx < 0) return null;
            var listPath = path.Substring(0, idx);
            var dot = listPath.LastIndexOf('.');
            var parentPath = dot >= 0 ? listPath.Substring(0, dot + 1) : "";
            var typeProp = property.serializedObject.FindProperty(parentPath + "eventType.typeName");
            if (typeProp == null || string.IsNullOrEmpty(typeProp.stringValue)) return null;
            return Type.GetType(typeProp.stringValue, false);
        }
    }
}
