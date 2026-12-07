// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Searchable type picker for <see cref="SerializableTypeReference"/> fields (e.g. the event type of an
    /// event → sound binding). Lists types matching the <see cref="TypeReferenceFilterAttribute"/> (for event
    /// types: every struct implementing <c>StefanWebb.Events.IEvent</c>), grouped by namespace. Found by
    /// reflection, so the editor assembly doesn't need to reference the event bus.
    /// </summary>
    [CustomPropertyDrawer(typeof(SerializableTypeReference), true)]
    [CustomPropertyDrawer(typeof(TypeReferenceFilterAttribute))]
    public sealed class SerializableTypeReferenceDrawer : PropertyDrawer
    {
        private static readonly Dictionary<string, List<Type>> s_cache = new Dictionary<string, List<Type>>();
        private readonly AdvancedDropdownState _state = new AdvancedDropdownState();

        /// <inheritdoc/>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var nameProp = property.propertyType == SerializedPropertyType.String ? property : property.FindPropertyRelative("typeName");
            if (nameProp == null) { EditorGUI.PropertyField(position, property, label, true); return; }

            label = EditorGUI.BeginProperty(position, label, property);
            var r = EditorGUI.PrefixLabel(position, label);
            var stored = nameProp.stringValue ?? "";
            var type = string.IsNullOrEmpty(stored) ? null : Type.GetType(stored, false);
            var filter = GetFilter();

            GUIContent content;
            var missing = !string.IsNullOrEmpty(stored) && type == null;
            if (string.IsNullOrEmpty(stored)) content = new GUIContent("(none)", "Click to choose a type");
            else if (missing) content = new GUIContent(ShortName(stored) + " (missing)", "Type not found: " + stored);
            else content = new GUIContent(type.Name, type.FullName + "\n" + type.Assembly.GetName().Name);

            var c = GUI.color;
            if (missing) GUI.color = new Color(1f, 0.55f, 0.5f);
            if (EditorGUI.DropdownButton(r, content, FocusType.Keyboard))
            {
                var types = FindTypes(filter);
                var so = property.serializedObject;
                var path = nameProp.propertyPath;
                var dd = new TypeDropdown(_state, filter != null ? ShortName(filter.BaseTypeFullName) + " types" : "Types", types, t =>
                {
                    so.Update();
                    var p = so.FindProperty(path);
                    p.stringValue = t == null ? "" : SerializableTypeReference.Format(t);
                    so.ApplyModifiedProperties();
                });
                dd.Show(r);
            }
            GUI.color = c;
            EditorGUI.EndProperty();
        }

        private TypeReferenceFilterAttribute GetFilter()
        {
            if (attribute is TypeReferenceFilterAttribute a) return a;
            if (fieldInfo == null) return null;
            var t = fieldInfo.FieldType;
            if (t.IsArray) t = t.GetElementType();
            else if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) t = t.GetGenericArguments()[0];
            return t?.GetCustomAttribute<TypeReferenceFilterAttribute>(true);
        }

        private static string ShortName(string name)
        {
            var comma = name.IndexOf(',');
            if (comma >= 0) name = name.Substring(0, comma);
            var dot = Math.Max(name.LastIndexOf('.'), name.LastIndexOf('+'));
            return dot >= 0 ? name.Substring(dot + 1) : name;
        }

        /// <summary>Types matching <paramref name="filter"/> (cached until the next domain reload).</summary>
        public static List<Type> FindTypes(TypeReferenceFilterAttribute filter)
        {
            var key = filter == null ? "" : filter.BaseTypeFullName + "|" + filter.StructsOnly + "|" + filter.AllowGenericTypes;
            if (s_cache.TryGetValue(key, out var list)) return list;
            list = new List<Type>();
            Type baseType = null;
            if (filter != null) baseType = ResolveType(filter.BaseTypeFullName);
            if (filter != null && baseType == null) { s_cache[key] = list; return list; }

            IEnumerable<Type> candidates = baseType != null ? (IEnumerable<Type>)TypeCache.GetTypesDerivedFrom(baseType) : Array.Empty<Type>();
            foreach (var t in candidates)
            {
                if (t.Name.IndexOf('<') >= 0) continue;
                if (filter != null && filter.StructsOnly && !t.IsValueType) continue;
                if (!t.IsValueType && t.IsAbstract) continue;
                if ((t.IsGenericTypeDefinition || t.ContainsGenericParameters) && (filter == null || !filter.AllowGenericTypes)) continue;
                list.Add(t);
            }
            list.Sort((a, b) => string.Compare(a.FullName, b.FullName, StringComparison.Ordinal));
            s_cache[key] = list;
            return list;
        }

        /// <summary>
        /// Finds a type by full name in the project's compiled assemblies, without enumerating the AppDomain
        /// (which can return unloaded assemblies in the Editor).
        /// </summary>
        private static Type ResolveType(string fullName)
        {
            var type = Type.GetType(fullName, false);
            if (type != null) return type;
            foreach (var asm in CompilationPipeline.GetAssemblies(AssembliesType.Editor))
            {
                type = Type.GetType(fullName + ", " + asm.name, false);
                if (type != null) return type;
            }
            return null;
        }

        private sealed class TypeItem : AdvancedDropdownItem
        {
            public readonly Type Type;
            public TypeItem(string name, Type type) : base(name) { Type = type; }
        }

        private sealed class TypeDropdown : AdvancedDropdown
        {
            private readonly string _title;
            private readonly List<Type> _types;
            private readonly Action<Type> _onPick;

            public TypeDropdown(AdvancedDropdownState state, string title, List<Type> types, Action<Type> onPick) : base(state)
            {
                _title = title;
                _types = types;
                _onPick = onPick;
                minimumSize = new Vector2(300f, 360f);
            }

            protected override AdvancedDropdownItem BuildRoot()
            {
                var root = new AdvancedDropdownItem(_title);
                root.AddChild(new TypeItem("(None)", null));
                if (_types.Count == 0)
                {
                    root.AddChild(new AdvancedDropdownItem("No matching types found") { enabled = false });
                    return root;
                }
                var groups = new Dictionary<string, AdvancedDropdownItem>();
                foreach (var t in _types)
                {
                    var ns = string.IsNullOrEmpty(t.Namespace) ? "(global namespace)" : t.Namespace;
                    if (!groups.TryGetValue(ns, out var g))
                    {
                        g = new AdvancedDropdownItem(ns);
                        groups[ns] = g;
                        root.AddChild(g);
                    }
                    var display = t.IsNested && t.DeclaringType != null ? t.DeclaringType.Name + "." + t.Name : t.Name;
                    g.AddChild(new TypeItem(display, t));
                }
                return root;
            }

            protected override void ItemSelected(AdvancedDropdownItem item)
            {
                if (item is TypeItem ti) _onPick(ti.Type);
            }
        }
    }
}
