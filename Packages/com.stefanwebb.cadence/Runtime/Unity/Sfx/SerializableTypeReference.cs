// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A serializable reference to a <see cref="System.Type"/>, stored as "Namespace.Type, AssemblyName".
    /// Subclass it and add a <see cref="TypeReferenceFilterAttribute"/> to get an Inspector dropdown with
    /// search that lists only matching types (e.g. <c>EventTypeReference</c> lists all event structs).
    /// </summary>
    [Serializable]
    public class SerializableTypeReference
    {
        [SerializeField] private string typeName = "";

        [NonSerialized] private Type _type;
        [NonSerialized] private string _resolvedName;

        /// <summary>The stored type name ("Namespace.Type, AssemblyName"); empty if none.</summary>
        public string TypeName
        {
            get => typeName ?? "";
            set { typeName = value ?? ""; _resolvedName = null; _type = null; }
        }

        /// <summary>The referenced type, or null if none is set or it can no longer be found (e.g. renamed).</summary>
        public Type Type
        {
            get
            {
                var n = TypeName;
                if (!ReferenceEquals(_resolvedName, n))
                {
                    _resolvedName = n;
                    _type = string.IsNullOrEmpty(n) ? null : Type.GetType(n, false);
                }
                return _type;
            }
            set => TypeName = value == null ? "" : Format(value);
        }

        /// <summary>True if a type name is set.</summary>
        public bool HasValue => !string.IsNullOrEmpty(typeName);

        /// <summary>The short type name for display ("PlayerDied"), or "(none)".</summary>
        public string DisplayName
        {
            get
            {
                if (string.IsNullOrEmpty(typeName)) return "(none)";
                var t = Type;
                if (t != null) return t.Name;
                var comma = typeName.IndexOf(',');
                var full = comma >= 0 ? typeName.Substring(0, comma) : typeName;
                var dot = Math.Max(full.LastIndexOf('.'), full.LastIndexOf('+'));
                return (dot >= 0 ? full.Substring(dot + 1) : full) + " (missing)";
            }
        }

        /// <summary>The storage format for a type: "Namespace.Type, AssemblyName".</summary>
        public static string Format(Type type) => type.FullName + ", " + type.Assembly.GetName().Name;

        /// <inheritdoc/>
        public override string ToString() => DisplayName;
    }

    /// <summary>
    /// Restricts the types offered by the Inspector dropdown of a <see cref="SerializableTypeReference"/>
    /// (put it on the subclass or on the field). The base type is given by full name, so the filter can name
    /// types from assemblies the declaring assembly doesn't reference.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Field, Inherited = true)]
    public sealed class TypeReferenceFilterAttribute : PropertyAttribute
    {
        /// <summary>Full name of the required base class or interface, e.g. "StefanWebb.Events.IEvent".</summary>
        public readonly string BaseTypeFullName;

        /// <summary>Offer only value types (structs).</summary>
        public bool StructsOnly { get; set; }

        /// <summary>Offer open generic types too (off by default).</summary>
        public bool AllowGenericTypes { get; set; }

        /// <summary>Creates the filter.</summary>
        public TypeReferenceFilterAttribute(string baseTypeFullName) { BaseTypeFullName = baseTypeFullName; }
    }
}
