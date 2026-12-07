// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Events;
using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;
using static Cadence.Demos.Editor.DemoAssetUtil;

namespace Cadence.Demos.Editor
{
    /// <summary>Builds the three adaptive-music scenes from the ready-made assets in Assets/Cadence Demos/Music.</summary>
    internal static class DemoSceneMusic
    {
        private const string MusicRoot = Root + "/Music";
        public const string OverworldScene = "Adaptive Overworld";
        public const string TownScene = "Harbour Town";
        public const string StemScene = "Stem Music";

        /// <summary>True if the music assets exist (the scenes are skipped otherwise).</summary>
        public static bool Available => AssetDatabase.LoadAssetAtPath<GameObject>(MusicRoot + "/Prefabs/Town Interactive Music.prefab") != null;

        private static MusicStinger Stinger(string name) => AssetDatabase.LoadAssetAtPath<MusicStinger>(MusicRoot + "/Stingers/" + name + ".asset");

        private static MusicStinger[] AllStingers() => new[] { Stinger("ItemGet"), Stinger("SecretFound"), Stinger("Danger"), Stinger("VictoryFanfare") };

        /// <summary>A MusicDirector with one player (from a prefab), a stinger player, a clock and an event-bus bridge.</summary>
        private static MusicDirector MusicSystem(DemoAssets a, string prefabName, out MonoBehaviour player, out MusicClock clock)
        {
            var go = new GameObject("Music System");
            var director = go.AddComponent<MusicDirector>();
            var sp = go.AddComponent<StingerPlayer>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MusicRoot + "/Prefabs/" + prefabName + ".prefab");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, go.transform);
            player = inst.GetComponent<IMusicPlayer>() as MonoBehaviour;
            Set(director, "musicBus", a.music);
            Set(director, "players", new List<object> { player });
            Set(director, "playOnStart", false);
            Set(director, "stingerPlayer", sp);
            Set(director, "stingers", new List<object>(AllStingers()));
            Set(sp, "clockSource", director);
            Set(sp, "duckBus", a.music);
            Set(sp, "outputBus", a.music);
            Set(sp, "prewarm", new List<object>(AllStingers()));
            clock = go.AddComponent<MusicClock>();
            Set(clock, "source", director);
            go.AddComponent<MusicEventBridge>();
            return director;
        }

        private static PlayerMover Player(DemoAssets a, Camera cam, Vector3 start, Color color)
        {
            var playerGo = DemoGeo.Group("Player", null, start);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.6f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.8f, 0f);
            var visual = DemoGeo.Group("Visual", playerGo.transform);
            var mat = DemoAssetFactory.Mat("Hero", color * 0.8f, color * 0.9f, 0.7f);
            DemoGeo.Prim(PrimitiveType.Capsule, "Body", visual.transform, new Vector3(0f, 0.8f, 0f), new Vector3(0.8f, 0.8f, 0.8f), mat, false);
            DemoGeo.Cube("Hat", visual.transform, new Vector3(0f, 1.75f, -0.1f), new Vector3(0.5f, 0.35f, 0.5f), DemoAssetFactory.Mat("Hero Hat", new Color(0.1f, 0.5f, 0.2f), new Color(0.05f, 0.3f, 0.1f), 0.4f), false);
            DemoGeo.PointLight("Hero Light", playerGo.transform, new Vector3(0f, 2.2f, 0f), color, 1.2f, 5f);
            var ears = DemoGeo.Group("Ears (AudioListener)", playerGo.transform, Vector3.up);
            ears.AddComponent<AudioListener>();
            var mover = playerGo.AddComponent<PlayerMover>();
            Set(mover, "followCamera", cam);
            Set(mover, "ears", ears.transform);
            Set(mover, "visual", visual.transform);
            return mover;
        }

        // ---- Overworld ---------------------------------------------------------------------------

        public static void BuildOverworld(DemoAssets a)
        {
            var sky = new Color(0.3f, 0.42f, 0.62f);
            var cam = DemoSceneBuilder.Environment(sky, 0.009f, listenerOnCamera: false, keyIntensity: 1.3f, ambient: new Color(0.55f, 0.55f, 0.65f));
            var sun = Object.FindAnyObjectByType<Light>();
            var shell = DemoSceneBuilder.Shell(a);
            var director = MusicSystem(a, "Overworld Layered Music", out var player, out var clock);

            var swing = Event("Sword Swing", new Object[] { Sfxr("Sword Swing", SfxrPreset.LaserShoot, 601, p => { p.waveType = SfxrWaveType.Noise; p.startFrequency = 0.6f; p.slide = -0.3f; p.sustainTime = 0.05f; p.decayTime = 0.15f; p.volume = 0.3f; }) },
                e => { e.bus = a.sfx; e.pitch = new Vector2(0.9f, 1.15f); e.priority = 60; });
            var hit = Event("Sword Hit", new Object[] { Sfxr("Sword Hit", SfxrPreset.HitHurt, 602, p => p.volume = 0.45f) }, e => { e.bus = a.sfx; e.priority = 70; });

            var rules = new GameObject("Music Rules (MusicEventMap)");
            var map = rules.AddComponent<MusicEventMap>();
            map.Director = director;
            map.Bindings.Clear();
            map.Bindings.Add(new EventMusicBinding { eventType = EventTypeReference.Of<EnemyEngaged>(), action = MusicEventAction.SetState, target = "Battle" });
            map.Bindings.Add(new EventMusicBinding { eventType = EventTypeReference.Of<EnemyEngaged>(), action = MusicEventAction.PlayStinger, stinger = Stinger("Danger") });
            map.Bindings.Add(new EventMusicBinding { eventType = EventTypeReference.Of<BattleEnded>(), action = MusicEventAction.SetState, target = "Explore" });
            map.Bindings.Add(new EventMusicBinding
            {
                eventType = EventTypeReference.Of<BattleEnded>(), action = MusicEventAction.PlayStinger, stinger = Stinger("VictoryFanfare"),
                filters = { new EventFieldFilter { member = "Victory", op = FilterOperator.Equal, value = "true" } },
            });
            map.Bindings.Add(new EventMusicBinding
            {
                eventType = EventTypeReference.Of<ItemFound>(), action = MusicEventAction.PlayStinger, stinger = Stinger("ItemGet"),
                filters = { new EventFieldFilter { member = "Secret", op = FilterOperator.Equal, value = "false" } },
            });
            map.Bindings.Add(new EventMusicBinding
            {
                eventType = EventTypeReference.Of<ItemFound>(), action = MusicEventAction.PlayStinger, stinger = Stinger("SecretFound"),
                filters = { new EventFieldFilter { member = "Secret", op = FilterOperator.Equal, value = "true" } },
            });
            EditorUtility.SetDirty(map);

            var mover = Player(a, cam, new Vector3(0f, 0.05f, -4f), DemoUI.Amber);
            var c = shell.gameObject.AddComponent<OverworldController>();
            Set(c, "shell", shell);
            Set(c, "player", mover);
            Set(c, "viewCamera", cam);
            Set(c, "sun", sun);
            Set(c, "director", director);
            Set(c, "music", player);
            Set(c, "clock", clock);
            Set(c, "hitSound", hit);
            Set(c, "swingSound", swing);
        }

        // ---- Town --------------------------------------------------------------------------------

        public static void BuildTown(DemoAssets a)
        {
            var cam = DemoSceneBuilder.Environment(new Color(0.06f, 0.05f, 0.12f), 0.006f, listenerOnCamera: false, keyIntensity: 0.9f, ambient: new Color(0.35f, 0.32f, 0.45f));
            var shell = DemoSceneBuilder.Shell(a);
            var director = MusicSystem(a, "Town Interactive Music", out var player, out _);
            var mover = Player(a, cam, new Vector3(-18f, 0.05f, -11f), DemoUI.Amber);
            Set(mover, "cameraOffset", new Vector3(0f, 30f, -21f));
            var c = shell.gameObject.AddComponent<TownController>();
            Set(c, "shell", shell);
            Set(c, "player", mover);
            Set(c, "viewCamera", cam);
            Set(c, "town", player);
            Set(c, "soundFont", DemoSceneBuilder.Synth(a, "SoundFont"));
            Set(c, "la", DemoSceneBuilder.Synth(a, "LA-like"));
            Set(director, "switchFade", 0.5f);
        }

        // ---- Stems -------------------------------------------------------------------------------

        public static void BuildStems(DemoAssets a)
        {
            var cam = DemoSceneBuilder.Environment(new Color(0.03f, 0.02f, 0.07f), 0.015f, keyIntensity: 0.5f);
            cam.transform.position = new Vector3(0f, 8f, -21f);
            cam.transform.LookAt(new Vector3(0f, 1.2f, 0f));
            var shell = DemoSceneBuilder.Shell(a);
            var director = MusicSystem(a, "Overworld Stem Music", out var player, out _);
            var c = shell.gameObject.AddComponent<StemController>();
            Set(c, "shell", shell);
            Set(c, "director", director);
            Set(c, "stems", player);
            Set(c, "stingers", new List<object>(AllStingers()));
        }
    }
}
