// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>
    /// A world object the mouse can click: identified by <see cref="Id"/> (the scene controller decides what
    /// happens) and given a squash-and-glow pulse on <see cref="Pulse"/>.
    /// </summary>
    public sealed class ClickableProp : MonoBehaviour
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField] private Renderer glowRenderer;
        [SerializeField] private Color glowColor = Color.white;

        private Vector3 _baseScale;
        private float _pulse;
        private Material _mat;
        private Color _flashColor;

        /// <summary>Identifier used by the controller.</summary>
        public string Id => id;
        /// <summary>Display title.</summary>
        public string Title => title;
        /// <summary>The base glow colour.</summary>
        public Color GlowColor => glowColor;

        private void Awake()
        {
            _baseScale = transform.localScale;
            if (glowRenderer != null)
            {
                _mat = DemoMaterials.Create(glowColor * 0.25f, glowColor * 1.2f, 0.8f);
                glowRenderer.sharedMaterial = _mat;
            }
        }

        /// <summary>Plays the click pulse (optionally flashing a different colour).</summary>
        public void Pulse(float amount = 1f, Color? flash = null)
        {
            _pulse = Mathf.Max(_pulse, amount);
            _flashColor = flash ?? Color.white;
        }

        private void Update()
        {
            if (_pulse <= 0f) return;
            _pulse = Mathf.Max(0f, _pulse - Time.deltaTime * 3f);
            var p = _pulse * _pulse;
            transform.localScale = new Vector3(_baseScale.x * (1f + 0.18f * p), _baseScale.y * (1f - 0.12f * p), _baseScale.z * (1f + 0.18f * p));
            if (_mat != null) DemoMaterials.SetEmission(_mat, Color.Lerp(glowColor * 1.2f, _flashColor * 5f, p));
        }
    }
}
