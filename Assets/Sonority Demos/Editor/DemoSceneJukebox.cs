// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using static Sonority.Demos.Editor.DemoAssetUtil;

namespace Sonority.Demos.Editor
{
    /// <summary>Builds the MIDI Jukebox scene.</summary>
    internal static class DemoSceneJukebox
    {
        public const string SceneName = "MIDI Jukebox";

        public static void Build(DemoAssets a)
        {
            var cam = DemoSceneBuilder.Environment(new Color(0.03f, 0.02f, 0.07f), 0.02f);
            var shell = DemoSceneBuilder.Shell(a);
            var player = DemoSceneBuilder.Music("Jukebox Player", a, DemoSceneBuilder.Song(a, "Velvet Circuit"), DemoSceneBuilder.Synth(a, "DX7"), a.music, 1f, playOnAwake: false);
            var vis = new GameObject("Visualizer").AddComponent<HubVisualizer>();
            Set(vis, "viewCamera", cam);
            Set(vis, "orbitSpeed", 2f);
            var c = shell.gameObject.AddComponent<JukeboxController>();
            Set(c, "shell", shell);
            Set(c, "player", player);
        }
    }
}
