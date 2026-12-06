// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// UI Toolkit labels that follow 3D objects on screen (title + live detail line), drawn under the panels.
    /// Call <see cref="Update"/> from LateUpdate.
    /// </summary>
    public sealed class WorldLabels
    {
        /// <summary>One label.</summary>
        public sealed class Item
        {
            /// <summary>Followed transform.</summary>
            public Transform Target;
            /// <summary>World offset from the target.</summary>
            public Vector3 Offset;
            /// <summary>The container element.</summary>
            public VisualElement Element;
            /// <summary>Title label.</summary>
            public Label Title;
            /// <summary>Detail label.</summary>
            public Label Detail;
            /// <summary>Hide beyond this distance from the camera.</summary>
            public float MaxDistance = 60f;
        }

        private readonly VisualElement _layer;
        private readonly List<Item> _items = new List<Item>();

        /// <summary>Creates the layer as the first child of <paramref name="root"/> (behind panels).</summary>
        public WorldLabels(VisualElement root)
        {
            _layer = DemoUI.NoPick(new VisualElement());
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0;
            _layer.style.top = 0;
            _layer.style.right = 0;
            _layer.style.bottom = 0;
            root.Insert(0, _layer);
        }

        /// <summary>Adds a label following <paramref name="target"/>.</summary>
        public Item Add(Transform target, string title, Vector3 offset, Color? accent = null)
        {
            var e = DemoUI.NoPick(new VisualElement());
            e.style.position = Position.Absolute;
            e.style.alignItems = Align.Center;
            e.style.backgroundColor = new Color(0.05f, 0.03f, 0.12f, 0.72f);
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = 6;
            e.style.paddingLeft = e.style.paddingRight = 8;
            e.style.paddingTop = e.style.paddingBottom = 3;
            e.style.borderBottomWidth = 2;
            e.style.borderBottomColor = accent ?? DemoUI.Amber;
            var t = DemoUI.NoPick(DemoUI.Text(title));
            t.style.fontSize = 13;
            t.style.unityFontStyleAndWeight = FontStyle.Bold;
            t.style.color = Color.white;
            var d = DemoUI.NoPick(DemoUI.Text(""));
            d.style.fontSize = 11;
            d.style.color = accent ?? DemoUI.Amber;
            d.style.display = DisplayStyle.None;
            e.Add(t);
            e.Add(d);
            _layer.Add(e);
            var item = new Item { Target = target, Offset = offset, Element = e, Title = t, Detail = d };
            _items.Add(item);
            return item;
        }

        /// <summary>Sets the detail line of an item (empty hides it).</summary>
        public static void SetDetail(Item item, string text, Color? color = null)
        {
            if (item == null) return;
            item.Detail.text = text;
            item.Detail.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            if (color.HasValue) item.Detail.style.color = color.Value;
        }

        /// <summary>Repositions every label for <paramref name="cam"/>.</summary>
        public void Update(Camera cam)
        {
            if (cam == null || _layer.panel == null) return;
            foreach (var it in _items)
            {
                if (it.Target == null || !it.Target.gameObject.activeInHierarchy)
                {
                    it.Element.style.display = DisplayStyle.None;
                    continue;
                }
                var world = it.Target.position + it.Offset;
                var view = cam.WorldToViewportPoint(world);
                if (view.z <= 0.1f || view.z > it.MaxDistance)
                {
                    it.Element.style.display = DisplayStyle.None;
                    continue;
                }
                it.Element.style.display = DisplayStyle.Flex;
                // Viewport → panel coordinates (the camera covers the whole panel).
                var size = _layer.layout.size;
                var p = new Vector2(view.x * size.x, (1f - view.y) * size.y);
                var w = it.Element.resolvedStyle.width;
                var h = it.Element.resolvedStyle.height;
                it.Element.style.left = p.x - (float.IsNaN(w) ? 0 : w * 0.5f);
                it.Element.style.top = p.y - (float.IsNaN(h) ? 0 : h);
            }
        }
    }
}
