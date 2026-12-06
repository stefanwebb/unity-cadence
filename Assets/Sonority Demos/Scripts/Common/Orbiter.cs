// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>Moves the object on a circle (with a gentle bob) around a centre point.</summary>
    public sealed class Orbiter : MonoBehaviour
    {
        [SerializeField] private Vector3 center;
        [SerializeField] private float radius = 6f;
        [SerializeField] private float degreesPerSecond = 40f;
        [SerializeField] private float phase;
        [SerializeField] private float bob = 0.4f;

        /// <summary>Speed multiplier (UI can change it).</summary>
        public float SpeedScale { get; set; } = 1f;

        private float _angle;

        private void Start() => _angle = phase;

        private void Update()
        {
            _angle += degreesPerSecond * SpeedScale * Time.deltaTime;
            var a = _angle * Mathf.Deg2Rad;
            transform.position = center + new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a * 2.3f) * bob, Mathf.Sin(a) * radius);
            transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
        }
    }
}
