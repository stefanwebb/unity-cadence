// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace Sonority.Demos.Editor
{
    /// <summary>Registers the per-scene builders with <see cref="DemoSceneBuilder"/> in hub order.</summary>
    internal static class DemoSceneBuilderScenes
    {
        public static void RegisterAll()
        {
            DemoSceneBuilder.Register(DemoSceneSfx.SceneName, DemoSceneSfx.Build);
            DemoSceneBuilder.Register(DemoSceneEvents.SceneName, DemoSceneEvents.Build);
            DemoSceneBuilder.Register(DemoSceneJukebox.SceneName, DemoSceneJukebox.Build);
            DemoSceneBuilder.Register(DemoSceneSynth.SceneName, DemoSceneSynth.Build);
        }
    }
}
