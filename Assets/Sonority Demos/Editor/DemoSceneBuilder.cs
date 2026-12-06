// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Sound;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using static Sonority.Demos.Editor.DemoAssetUtil;

namespace Sonority.Demos.Editor
{
    /// <summary>
    /// Builds every demo scene programmatically (Tools > Sonority > Rebuild Demo Scenes), creates the shared
    /// assets in Generated/, and puts the scenes in the build list with the hub first. Batch mode:
    /// <c>-executeMethod Sonority.Demos.Editor.DemoSceneBuilder.BuildAllBatch</c>.
    /// </summary>
    public static class DemoSceneBuilder
    {
        private const string ScenesDir = Root + "/Scenes";

        /// <summary>Scene builders in build order (hub first).</summary>
        private static readonly List<(string name, Action<DemoAssets> build)> Builders = new List<(string, Action<DemoAssets>)>
        {
            (DemoCatalog.HubScene, BuildHub),
        };

        /// <summary>Registers an additional scene builder (used by the per-scene builder files).</summary>
        internal static void Register(string name, Action<DemoAssets> build)
        {
            Builders.RemoveAll(b => b.name == name);
            Builders.Add((name, build));
        }

        /// <summary>Rebuilds all assets and scenes.</summary>
        [MenuItem("Tools/Sonority/Rebuild Demo Scenes")]
        public static void BuildAll()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            DemoSceneBuilderScenes.RegisterAll();
            EnsureFolder(ScenesDir);
            Debug.Log("[Sonority] Building demo assets...");
            var assets = DemoAssetFactory.Build();
            var paths = new List<string>();
            foreach (var (name, build) in Builders)
            {
                Debug.Log("[Sonority] Building scene " + name);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                build(assets);
                var path = ScenesDir + "/" + name + ".unity";
                EditorSceneManager.SaveScene(scene, path);
                paths.Add(path);
            }
            UpdateBuildSettings(paths);
            AssetDatabase.SaveAssets();
            Debug.Log("[Sonority] Demo scenes built: " + paths.Count);
            if (!Application.isBatchMode && paths.Count > 0) EditorSceneManager.OpenScene(paths[0]);
        }

        /// <summary>Batch-mode entry point: builds, logs and exits (code 1 on failure).</summary>
        public static void BuildAllBatch()
        {
            try
            {
                BuildAll();
                Debug.Log("[Sonority] BuildAllBatch finished OK");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.Log("[Sonority] BuildAllBatch FAILED: " + e.Message);
                EditorApplication.Exit(1);
            }
        }

        private static void UpdateBuildSettings(List<string> demoScenes)
        {
            var list = new List<EditorBuildSettingsScene>();
            foreach (var p in demoScenes) list.Add(new EditorBuildSettingsScene(p, true));
            // Keep any other demo scenes (e.g. added by other tools) after ours.
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path.StartsWith(Root) && !demoScenes.Contains(s.path) && File.Exists(s.path)) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
        }

        // ---- shared scaffolding ------------------------------------------------------------------

        /// <summary>Camera, post-processing volume, ambient light, fog and the dim key light.</summary>
        internal static Camera Environment(Color fogColor, float fogDensity = 0.012f, bool listenerOnCamera = true, float keyIntensity = 0.6f, Color? ambient = null)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient ?? new Color(0.16f, 0.12f, 0.26f);
            RenderSettings.fog = fogDensity > 0f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = fogColor;
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            if (listenerOnCamera) camGo.AddComponent<AudioListener>();

            var vol = new GameObject("Post Processing").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = DemoAssetFactory.Profile;

            var light = new GameObject("Key Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.75f, 0.7f, 1f);
            light.intensity = keyIntensity;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            return cam;
        }

        /// <summary>The "Demo" object: UIDocument + DemoShell.</summary>
        internal static DemoShell Shell(DemoAssets a, bool hub = false, string title = null)
        {
            var go = new GameObject("Demo");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = a.panelSettings;
            var shell = go.AddComponent<DemoShell>();
            Set(shell, "assets", a);
            Set(shell, "isHub", hub);
            if (title != null) Set(shell, "titleOverride", title);
            return shell;
        }

        /// <summary>A MidiPlayer routed to a bus (2D, bus volume applies).</summary>
        internal static MidiPlayer Music(string name, DemoAssets a, MidiFileAsset song, SynthesizerAsset synth, SoundBus bus, float volume = 0.9f, bool playOnAwake = true)
        {
            var go = new GameObject(name);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            var player = go.AddComponent<MidiPlayer>();
            Set(player, "song", song);
            Set(player, "synthesizer", synth);
            Set(player, "playOnAwake", playOnAwake);
            Set(player, "loop", true);
            Set(player, "volume", volume);
            Set(player, "spatialize", true);
            if (bus != null)
            {
                var routing = go.AddComponent<SoundBusRouting>();
                Set(routing, "bus", bus);
            }
            return player;
        }

        /// <summary>Song asset by title.</summary>
        internal static MidiFileAsset Song(DemoAssets a, string title) => a.FindSong(title)?.midi;

        /// <summary>Synth asset (GM) by label.</summary>
        internal static SynthesizerAsset Synth(DemoAssets a, string label) => a.synths[a.FindSynth(label)].gmAsset;

        // ---- hub ----------------------------------------------------------------------------------

        private static void BuildHub(DemoAssets a)
        {
            var cam = Environment(new Color(0.03f, 0.02f, 0.07f), 0.018f);
            var shell = Shell(a, hub: true);
            var music = Music("Ambient Music", a, Song(a, "Nebula Drift"), Synth(a, "SoundFont"), a.music, 1.0f);
            var vis = new GameObject("Visualizer").AddComponent<HubVisualizer>();
            Set(vis, "viewCamera", cam);
            var hub = shell.gameObject.AddComponent<HubController>();
            Set(hub, "shell", shell);
            Set(hub, "music", music);
        }
    }
}
