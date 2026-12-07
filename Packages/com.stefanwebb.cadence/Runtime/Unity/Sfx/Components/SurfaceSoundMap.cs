// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>Kind of surface sound requested from a <see cref="SurfaceSoundMap"/>.</summary>
    public enum SurfaceSoundType
    {
        /// <summary>A footstep.</summary>
        Footstep,
        /// <summary>Landing after a fall or jump.</summary>
        Landing,
        /// <summary>A physics impact (falls back to the footstep sound if none is set).</summary>
        Impact,
    }

    /// <summary>
    /// Maps surfaces to sounds: by physics material, by tag, or by terrain layer (the dominant painted layer
    /// under the point). Used by <see cref="FootstepPlayer"/>; usable by any code via <see cref="Resolve"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Surface Sound Map", fileName = "New Surface Sound Map", order = 1110)]
    public sealed class SurfaceSoundMap : ScriptableObject
    {
        /// <summary>One surface type and its sounds.</summary>
        [Serializable]
        public sealed class Surface
        {
            /// <summary>Display name (e.g. "Gravel").</summary>
            public string name = "Surface";
            /// <summary>Matches colliders using this physics material.</summary>
            [Tooltip("Matches colliders with this physics material.")]
            public PhysicsMaterial physicsMaterial;
            /// <summary>Matches colliders with this tag.</summary>
            [Tooltip("Matches colliders with this tag (empty = not used).")]
            public string tag = "";
            /// <summary>Matches terrain where this layer is dominant.</summary>
            [Tooltip("Matches terrain where this layer is the dominant painted layer.")]
            public TerrainLayer terrainLayer;
            /// <summary>Footstep sound.</summary>
            public SoundEvent footstep;
            /// <summary>Landing sound (falls back to the footstep).</summary>
            public SoundEvent landing;
            /// <summary>Impact sound (falls back to the footstep).</summary>
            public SoundEvent impact;
        }

        [Tooltip("Surfaces, checked in order: physics material, then tag, then terrain layer.")]
        [SerializeField] private List<Surface> surfaces = new List<Surface>();

        [Tooltip("Footstep sound when no surface matches.")]
        [SerializeField] private SoundEvent defaultFootstep;

        [Tooltip("Landing sound when no surface matches (falls back to the default footstep).")]
        [SerializeField] private SoundEvent defaultLanding;

        private static readonly Dictionary<TerrainData, TerrainCache> s_terrainCache = new Dictionary<TerrainData, TerrainCache>();

        /// <summary>The surfaces.</summary>
        public List<Surface> Surfaces => surfaces;

        /// <summary>Default footstep.</summary>
        public SoundEvent DefaultFootstep { get => defaultFootstep; set => defaultFootstep = value; }

        /// <summary>Default landing.</summary>
        public SoundEvent DefaultLanding { get => defaultLanding; set => defaultLanding = value; }

        /// <summary>Finds the surface for a collider at a world point, or null.</summary>
        public Surface FindSurface(Collider collider, Vector3 point)
        {
            if (collider == null) return null;
            var mat = collider.sharedMaterial;
            if (mat != null)
                for (var i = 0; i < surfaces.Count; i++)
                    if (surfaces[i] != null && surfaces[i].physicsMaterial == mat) return surfaces[i];
            for (var i = 0; i < surfaces.Count; i++)
            {
                var s = surfaces[i];
                if (s != null && !string.IsNullOrEmpty(s.tag) && collider.CompareTag(s.tag)) return s;
            }
            if (collider is TerrainCollider tc && tc.terrainData != null)
            {
                var layer = GetDominantTerrainLayer(tc.terrainData, collider.transform.position, point);
                if (layer != null)
                    for (var i = 0; i < surfaces.Count; i++)
                        if (surfaces[i] != null && surfaces[i].terrainLayer == layer) return surfaces[i];
            }
            return null;
        }

        /// <summary>The sound for a surface hit (or the defaults), or null.</summary>
        public SoundEvent Resolve(Collider collider, Vector3 point, SurfaceSoundType type = SurfaceSoundType.Footstep)
        {
            var s = FindSurface(collider, point);
            switch (type)
            {
                case SurfaceSoundType.Landing:
                    if (s != null) return s.landing != null ? s.landing : s.footstep;
                    return defaultLanding != null ? defaultLanding : defaultFootstep;
                case SurfaceSoundType.Impact:
                    if (s != null) return s.impact != null ? s.impact : s.footstep;
                    return defaultFootstep;
                default:
                    return s != null && s.footstep != null ? s.footstep : defaultFootstep;
            }
        }

        /// <summary>
        /// The terrain layer with the highest weight at a world point. The per-terrain dominant-layer map is
        /// computed once and cached (call <see cref="ClearTerrainCache"/> after painting terrain at runtime).
        /// </summary>
        public static TerrainLayer GetDominantTerrainLayer(TerrainData data, Vector3 terrainPosition, Vector3 point)
        {
            if (data == null) return null;
            if (!s_terrainCache.TryGetValue(data, out var cache))
            {
                cache = new TerrainCache { Layers = data.terrainLayers, Width = data.alphamapWidth, Height = data.alphamapHeight };
                if (cache.Layers != null && cache.Layers.Length > 1)
                {
                    var alpha = data.GetAlphamaps(0, 0, cache.Width, cache.Height);
                    var n = alpha.GetLength(2);
                    cache.Map = new byte[cache.Width * cache.Height];
                    for (var y = 0; y < cache.Height; y++)
                    for (var x = 0; x < cache.Width; x++)
                    {
                        var best = 0;
                        for (var l = 1; l < n; l++) if (alpha[y, x, l] > alpha[y, x, best]) best = l;
                        cache.Map[y * cache.Width + x] = (byte)Mathf.Min(best, 255);
                    }
                }
                s_terrainCache[data] = cache;
            }
            var layers = cache.Layers;
            if (layers == null || layers.Length == 0) return null;
            if (cache.Map == null) return layers[0];
            var size = data.size;
            var u = Mathf.Clamp01((point.x - terrainPosition.x) / size.x);
            var v = Mathf.Clamp01((point.z - terrainPosition.z) / size.z);
            var ix = Mathf.Min(cache.Width - 1, (int)(u * cache.Width));
            var iy = Mathf.Min(cache.Height - 1, (int)(v * cache.Height));
            var index = cache.Map[iy * cache.Width + ix];
            return index < layers.Length ? layers[index] : null;
        }

        private sealed class TerrainCache
        {
            public TerrainLayer[] Layers;
            public byte[] Map;
            public int Width, Height;
        }

        /// <summary>Forgets cached terrain layer maps.</summary>
        public static void ClearTerrainCache() => s_terrainCache.Clear();
    }
}
