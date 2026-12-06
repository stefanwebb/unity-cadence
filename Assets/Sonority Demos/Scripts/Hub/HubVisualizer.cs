// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>
    /// The hub's 3D backdrop: a ring of neon bars driven by the spectrum of the mix, a pulsing core,
    /// a glowing floor grid, drifting motes and a slowly orbiting camera.
    /// </summary>
    public sealed class HubVisualizer : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private float radius = 11f;
        [SerializeField] private float orbitSpeed = 4f;

        private Transform[] _bars;
        private Material[] _barMats;
        private Transform _core;
        private Material _coreMat;
        private Transform _ring;
        private Transform[] _motes;
        private Vector3[] _moteVel;
        private float _angle;

        private void Start()
        {
            var n = AudioAnalyzer.BandCount;
            _bars = new Transform[n * 2];
            _barMats = new Material[n * 2];
            for (var i = 0; i < n * 2; i++)
            {
                var band = i < n ? i : n * 2 - 1 - i;
                var a = i / (float)(n * 2) * Mathf.PI * 2f;
                var color = DemoUI.Gradient(band / (float)(n - 1));
                _barMats[i] = DemoMaterials.Create(color * 0.35f, color * 0.8f, 0.8f);
                var bar = DemoMaterials.Primitive(PrimitiveType.Cube, transform, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius),
                    new Vector3(0.32f, 0.3f, 0.32f), _barMats[i], false);
                bar.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                bar.name = "Bar " + i;
                _bars[i] = bar.transform;
            }

            _coreMat = DemoMaterials.Create(new Color(0.1f, 0.05f, 0.25f), DemoUI.Violet * 2f, 0.9f);
            _core = DemoMaterials.Primitive(PrimitiveType.Sphere, transform, new Vector3(0f, 2.2f, 0f), Vector3.one * 2.2f, _coreMat, false).transform;
            _core.name = "Core";

            _ring = new GameObject("Ring").transform;
            _ring.SetParent(transform, false);
            _ring.localPosition = new Vector3(0f, 2.2f, 0f);
            var ringMat = DemoMaterials.Neon(DemoUI.Amber, 3f);
            for (var i = 0; i < 36; i++)
            {
                var a = i / 36f * Mathf.PI * 2f;
                var seg = DemoMaterials.Primitive(PrimitiveType.Cube, _ring, new Vector3(Mathf.Cos(a) * 3.2f, 0f, Mathf.Sin(a) * 3.2f), new Vector3(0.45f, 0.05f, 0.05f), ringMat, false);
                seg.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 90f, 0f);
            }

            var floor = DemoMaterials.Create(new Color(0.02f, 0.015f, 0.05f), Color.black, 0.92f, 0.2f);
            DemoMaterials.Primitive(PrimitiveType.Plane, transform, new Vector3(0f, -0.01f, 0f), new Vector3(12f, 1f, 12f), floor, false).name = "Floor";
            var gridMat = DemoMaterials.Neon(DemoUI.Violet, 0.9f);
            for (var i = -12; i <= 12; i++)
            {
                DemoMaterials.Primitive(PrimitiveType.Cube, transform, new Vector3(i * 4f, 0f, 0f), new Vector3(0.03f, 0.01f, 100f), gridMat, false);
                DemoMaterials.Primitive(PrimitiveType.Cube, transform, new Vector3(0f, 0f, i * 4f), new Vector3(100f, 0.01f, 0.03f), gridMat, false);
            }

            _motes = new Transform[70];
            _moteVel = new Vector3[_motes.Length];
            var moteMats = new[] { DemoMaterials.Neon(DemoUI.Amber, 4f), DemoMaterials.Neon(DemoUI.VioletLight, 4f) };
            for (var i = 0; i < _motes.Length; i++)
            {
                var p = new Vector3(Random.Range(-22f, 22f), Random.Range(0.2f, 9f), Random.Range(-22f, 22f));
                _motes[i] = DemoMaterials.Primitive(PrimitiveType.Cube, transform, p, Vector3.one * Random.Range(0.04f, 0.1f), moteMats[i & 1], false).transform;
                _moteVel[i] = new Vector3(Random.Range(-0.1f, 0.1f), Random.Range(0.1f, 0.45f), Random.Range(-0.1f, 0.1f));
            }
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            var n = AudioAnalyzer.BandCount;
            for (var i = 0; i < _bars.Length; i++)
            {
                var band = i < n ? i : n * 2 - 1 - i;
                var v = AudioAnalyzer.Bands[band];
                var h = 0.15f + v * v * 7f;
                var t = _bars[i];
                var s = t.localScale;
                s.y = Mathf.Lerp(s.y, h, 1f - Mathf.Exp(-dt * 18f));
                t.localScale = s;
                var p = t.localPosition;
                p.y = s.y * 0.5f;
                t.localPosition = p;
                var c = DemoUI.Gradient(band / (float)(n - 1));
                DemoMaterials.SetEmission(_barMats[i], c * (0.25f + v * 1.6f));
            }

            var bass = AudioAnalyzer.Bass;
            var level = AudioAnalyzer.Level;
            _core.localScale = Vector3.one * (2f + bass * 1.2f);
            DemoMaterials.SetEmission(_coreMat, Color.Lerp(DemoUI.Violet, DemoUI.Ember, bass) * (0.6f + level * 5f));
            _ring.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 0.3f) * 18f, Time.time * 25f, Mathf.Cos(Time.time * 0.23f) * 12f);
            _ring.localScale = Vector3.one * (1f + bass * 0.35f);

            for (var i = 0; i < _motes.Length; i++)
            {
                var m = _motes[i];
                var p = m.localPosition + _moteVel[i] * dt * (1f + level * 6f);
                if (p.y > 10f) p.y = 0.2f;
                m.localPosition = p;
                m.Rotate(30f * dt, 50f * dt, 0f);
            }

            if (viewCamera != null)
            {
                _angle += orbitSpeed * dt;
                var a = _angle * Mathf.Deg2Rad;
                var dist = 21f;
                viewCamera.transform.position = new Vector3(Mathf.Sin(a) * dist, 6.5f + Mathf.Sin(Time.time * 0.2f) * 0.8f, -Mathf.Cos(a) * dist);
                viewCamera.transform.LookAt(new Vector3(0f, 2.4f, 0f));
            }
        }
    }
}
