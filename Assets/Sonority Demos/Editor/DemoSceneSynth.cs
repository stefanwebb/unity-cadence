// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Sound;
using UnityEditor;
using UnityEngine;
using static Sonority.Demos.Editor.DemoAssetUtil;

namespace Sonority.Demos.Editor
{
    /// <summary>Builds the Synth Playground scene.</summary>
    internal static class DemoSceneSynth
    {
        public const string SceneName = "Synth Playground";

        public static void Build(DemoAssets a)
        {
            var cam = DemoSceneBuilder.Environment(new Color(0.03f, 0.02f, 0.07f), 0.02f);
            var shell = DemoSceneBuilder.Shell(a);
            var go = new GameObject("Synthesizer");
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            var synth = go.AddComponent<SynthesizerSource>();
            SynthesizerAsset Play(string label) => a.synths[a.FindSynth(label)].playAsset;
            Set(synth, "synthesizer", Play("DX7"));
            Set(synth, "bus", a.music);
            var vis = new GameObject("Visualizer").AddComponent<HubVisualizer>();
            Set(vis, "viewCamera", cam);
            Set(vis, "orbitSpeed", 1.5f);
            var c = shell.gameObject.AddComponent<SynthPlaygroundController>();
            Set(c, "shell", shell);
            Set(c, "source", synth);
            Set(c, "dx7Asset", Play("DX7"));
            Set(c, "mt32Asset", Play("MT-32"));
            Set(c, "oplAsset", Play("OPL3"));
            Set(c, "chipAsset", Play("Chip"));
            Set(c, "soundFontAsset", Play("SoundFont"));
            Set(c, "sineAsset", Play("Sine"));
            Set(c, "mt32Setup", AssetDatabase.LoadAssetAtPath<SysExAsset>(DemoAssetFactory.MT32SetupPath));
            Set(c, "mt32Reset", AssetDatabase.LoadAssetAtPath<SysExAsset>("Packages/com.stefanwebb.sound/SoundBanks/MT32/MT32 All Parameters Reset.syx"));
        }
    }
}
