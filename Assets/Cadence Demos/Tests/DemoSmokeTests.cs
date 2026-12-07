// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Cadence.Demos.Tests
{
    /// <summary>
    /// Play-mode smoke test: loads every demo scene in the build, lets it run, drives its auto-pilot
    /// (if any) and captures a screenshot (3D view + UI Toolkit overlay) to Logs/DemoScreenshots.
    /// Any exception or error logged by a scene fails the test.
    /// Run: Unity -batchmode -runTests -testPlatform PlayMode -testFilter Cadence.Demos.Tests (without -nographics for images).
    /// </summary>
    public sealed class DemoSmokeTests
    {
        private const int Width = 1920, Height = 1080;

        private static IEnumerable Scenes()
        {
            yield return DemoCatalog.HubScene;
            // Every demo, unconditionally: a scene missing from the build settings must fail, not be skipped.
            // (Application.CanStreamedLevelBeLoaded is false during test discovery in an open Editor.)
            foreach (var d in DemoCatalog.All) yield return d.Scene;
        }

        /// <summary>Loads a scene, runs it for a few seconds and captures it.</summary>
        [UnityTest]
        public IEnumerator SceneRunsAndRenders([ValueSource(nameof(Scenes))] string scene)
        {
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;
            var pilot = Object.FindAnyObjectByType<DemoAutoPilot>();
            var t = 0f;
            var step = 0;
            while (t < 6f)
            {
                if (pilot != null && t >= step * 0.5f) pilot.Step(step++);
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Debug.Log("[Cadence] Smoke test ran " + scene + " for " + t.ToString("0.0") + " s, voices: " + (StefanWebb.Cadence.SoundManager.HasInstance ? StefanWebb.Cadence.SoundManager.Instance.ActiveVoiceCount : -1));
            Assert.IsNotNull(DemoShell.Current, "Scene has no DemoShell");
            yield return Capture(scene);
            var variants = pilot != null ? pilot.Variants : null;
            if (variants == null) yield break;
            for (var v = 0; v < variants.Length; v++)
            {
                pilot.ShowVariant(v);
                for (var w = 0f; w < 2.5f; w += Time.unscaledDeltaTime) yield return null;
                yield return Capture(scene + " - " + variants[v]);
            }
        }

        private static IEnumerator Capture(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var cam = Camera.main;
            var doc = Object.FindAnyObjectByType<UIDocument>();
            var camRt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var uiRt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var ps = doc != null ? doc.panelSettings : null;
            if (cam != null) cam.targetTexture = camRt;
            if (ps != null)
            {
                ps.targetTexture = uiRt;
                ps.clearColor = true;
                ps.colorClearValue = Color.clear;
            }
            for (var i = 0; i < 4; i++) yield return null;
            var camTex = Read(camRt);
            var uiTex = Read(uiRt);
            if (cam != null) cam.targetTexture = null;
            if (ps != null)
            {
                ps.targetTexture = null;
                ps.clearColor = false;
            }
            var a = camTex.GetPixels32();
            var u = uiTex.GetPixels32();
            for (var i = 0; i < a.Length; i++)
            {
                var ua = u[i].a / 255f;
                a[i] = new Color32(
                    (byte)Mathf.Min(255, u[i].r + a[i].r * (1f - ua)),
                    (byte)Mathf.Min(255, u[i].g + a[i].g * (1f - ua)),
                    (byte)Mathf.Min(255, u[i].b + a[i].b * (1f - ua)), 255);
            }
            camTex.SetPixels32(a);
            camTex.Apply();
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/DemoScreenshots"));
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(file, camTex.EncodeToPNG());
            Debug.Log("[Cadence] Screenshot " + file);
            Object.Destroy(camTex);
            Object.Destroy(uiTex);
            camRt.Release();
            uiRt.Release();
        }

        private static Texture2D Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }
    }
}
