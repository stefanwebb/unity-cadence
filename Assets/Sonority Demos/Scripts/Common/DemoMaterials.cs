// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>
    /// Runtime material helpers: clones the emissive URP Lit template from <see cref="DemoAssets"/> so
    /// scenes can create neon objects in code (the template keeps the shader variant in builds).
    /// </summary>
    public static class DemoMaterials
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        private static readonly int Metallic = Shader.PropertyToID("_Metallic");
        private static readonly Dictionary<long, Material> s_cache = new Dictionary<long, Material>();

        /// <summary>The template (set by <see cref="Init"/>).</summary>
        public static Material Template { get; private set; }

        /// <summary>Sets the template material (an emissive URP Lit material).</summary>
        public static void Init(Material template)
        {
            if (template != null && template != Template)
            {
                Template = template;
                s_cache.Clear();
            }
        }

        /// <summary>A new emissive material (not cached; safe to animate).</summary>
        public static Material Create(Color baseColor, Color emission, float smoothness = 0.6f, float metallic = 0f)
        {
            var m = Template != null ? new Material(Template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor(BaseColor, baseColor);
            m.SetColor(EmissionColor, emission);
            m.SetFloat(Smoothness, smoothness);
            m.SetFloat(Metallic, metallic);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return m;
        }

        /// <summary>A shared neon material: dark base, HDR emission of <paramref name="color"/> × intensity.</summary>
        public static Material Neon(Color color, float intensity = 2f)
        {
            var key = ((long)(color.GetHashCode()) << 16) ^ Mathf.RoundToInt(intensity * 100);
            if (s_cache.TryGetValue(key, out var m) && m != null) return m;
            m = Create(color * 0.25f, color * intensity, 0.7f);
            s_cache[key] = m;
            return m;
        }

        /// <summary>Sets the emission colour of a material.</summary>
        public static void SetEmission(Material m, Color c)
        {
            if (m != null) m.SetColor(EmissionColor, c);
        }

        /// <summary>Creates a primitive with a material, parent and transform.</summary>
        public static GameObject Primitive(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider)
            {
                var c = go.GetComponent<Collider>();
                if (c != null) Object.Destroy(c);
            }
            return go;
        }
    }
}
