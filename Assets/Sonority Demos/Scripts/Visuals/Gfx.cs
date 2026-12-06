// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// Batches solid and gradient quads into one UI Toolkit mesh (much cheaper than Painter2D for
    /// hundreds of rectangles). Usage: <c>Gfx.Begin(); Gfx.Rect(...); ...; Gfx.End(mgc);</c> on the main thread.
    /// </summary>
    public static class Gfx
    {
        private static readonly List<Vertex> s_vertices = new List<Vertex>(4096);
        private static readonly List<ushort> s_indices = new List<ushort>(8192);

        /// <summary>Starts a batch.</summary>
        public static void Begin()
        {
            s_vertices.Clear();
            s_indices.Clear();
        }

        /// <summary>A solid rectangle.</summary>
        public static void Rect(Rect r, Color c) => Quad(r, c, c, c, c);

        /// <summary>A solid rectangle from coordinates.</summary>
        public static void Rect(float x, float y, float w, float h, Color c) => Quad(new Rect(x, y, w, h), c, c, c, c);

        /// <summary>A vertical gradient rectangle.</summary>
        public static void RectV(Rect r, Color top, Color bottom) => Quad(r, top, top, bottom, bottom);

        /// <summary>A horizontal gradient rectangle.</summary>
        public static void RectH(Rect r, Color left, Color right) => Quad(r, left, right, right, left);

        /// <summary>A rectangle outline of the given thickness.</summary>
        public static void Frame(Rect r, float t, Color c)
        {
            Rect(r.x, r.y, r.width, t, c);
            Rect(r.x, r.yMax - t, r.width, t, c);
            Rect(r.x, r.y + t, t, r.height - 2 * t, c);
            Rect(r.xMax - t, r.y + t, t, r.height - 2 * t, c);
        }

        /// <summary>A quad with per-corner colours (top-left, top-right, bottom-right, bottom-left).</summary>
        public static void Quad(Rect r, Color tl, Color tr, Color br, Color bl)
        {
            if (r.width <= 0f || r.height <= 0f) return;
            if (s_vertices.Count > 65000) return;
            var i = (ushort)s_vertices.Count;
            s_vertices.Add(new Vertex { position = new Vector3(r.xMin, r.yMin, Vertex.nearZ), tint = tl });
            s_vertices.Add(new Vertex { position = new Vector3(r.xMax, r.yMin, Vertex.nearZ), tint = tr });
            s_vertices.Add(new Vertex { position = new Vector3(r.xMax, r.yMax, Vertex.nearZ), tint = br });
            s_vertices.Add(new Vertex { position = new Vector3(r.xMin, r.yMax, Vertex.nearZ), tint = bl });
            s_indices.Add(i);
            s_indices.Add((ushort)(i + 1));
            s_indices.Add((ushort)(i + 2));
            s_indices.Add(i);
            s_indices.Add((ushort)(i + 2));
            s_indices.Add((ushort)(i + 3));
        }

        /// <summary>A thick line segment as a quad.</summary>
        public static void Line(Vector2 a, Vector2 b, float width, Color c)
        {
            var d = b - a;
            var len = d.magnitude;
            if (len < 1e-4f || s_vertices.Count > 65000) return;
            var n = new Vector2(-d.y, d.x) / len * (width * 0.5f);
            var i = (ushort)s_vertices.Count;
            s_vertices.Add(new Vertex { position = new Vector3(a.x + n.x, a.y + n.y, Vertex.nearZ), tint = c });
            s_vertices.Add(new Vertex { position = new Vector3(b.x + n.x, b.y + n.y, Vertex.nearZ), tint = c });
            s_vertices.Add(new Vertex { position = new Vector3(b.x - n.x, b.y - n.y, Vertex.nearZ), tint = c });
            s_vertices.Add(new Vertex { position = new Vector3(a.x - n.x, a.y - n.y, Vertex.nearZ), tint = c });
            s_indices.Add(i);
            s_indices.Add((ushort)(i + 1));
            s_indices.Add((ushort)(i + 2));
            s_indices.Add(i);
            s_indices.Add((ushort)(i + 2));
            s_indices.Add((ushort)(i + 3));
        }

        /// <summary>Writes the batch into the mesh generation context.</summary>
        public static void End(MeshGenerationContext mgc)
        {
            if (s_vertices.Count == 0) return;
            var mesh = mgc.Allocate(s_vertices.Count, s_indices.Count);
            for (var i = 0; i < s_vertices.Count; i++) mesh.SetNextVertex(s_vertices[i]);
            for (var i = 0; i < s_indices.Count; i++) mesh.SetNextIndex(s_indices[i]);
            s_vertices.Clear();
            s_indices.Clear();
        }

        /// <summary>Colour with alpha.</summary>
        public static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);
    }
}
