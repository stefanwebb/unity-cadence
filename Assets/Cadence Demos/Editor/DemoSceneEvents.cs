// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence;
using StefanWebb.Cadence.Events;
using StefanWebb.Cadence.Sfxr;
using UnityEditor;
using UnityEngine;
using static Cadence.Demos.Editor.DemoAssetUtil;

namespace Cadence.Demos.Editor
{
    /// <summary>Builds the Event Bus Integration scene.</summary>
    internal static class DemoSceneEvents
    {
        public const string SceneName = "Event Bus Integration";

        public static void Build(DemoAssets a)
        {
            System.Action<SoundEvent> sfx3D = e => { e.bus = a.sfx; e.minDistance = 4f; e.maxDistance = 60f; };
            var coin = Event("Coin", new Object[] { Sfxr("Coin", SfxrPreset.PickupCoin, 501, p => { p.arpeggioSpeed = 0f; p.arpeggioMod = 0f; p.startFrequency = 0.5f; p.volume = 0.4f; }) },
                e => { sfx3D(e); e.priority = 55; e.maxInstances = 4; });
            var jump = Event("Jump", new Object[] { Sfxr("Jump", SfxrPreset.Jump, 502, p => p.volume = 0.35f) }, e => { sfx3D(e); e.priority = 50; });
            var light = Event("Light Hit", new Object[] { Sfxr("Light Hit 1", SfxrPreset.HitHurt, 503), Sfxr("Light Hit 2", SfxrPreset.HitHurt, 504) },
                e => { sfx3D(e); e.pitch = new Vector2(0.95f, 1.1f); e.priority = 55; });
            var heavy = Event("Heavy Hit", new Object[]
            {
                Sfxr("Heavy Hit 1", SfxrPreset.Explosion, 505, p => { p.sustainTime = 0.12f; p.decayTime = 0.35f; p.sustainPunch = 0.8f; p.volume = 0.55f; }),
                Sfxr("Heavy Hit 2", SfxrPreset.Explosion, 506, p => { p.sustainTime = 0.1f; p.decayTime = 0.3f; p.sustainPunch = 0.9f; p.volume = 0.55f; }),
            }, e => { sfx3D(e); e.priority = 70; e.pitch = new Vector2(0.9f, 1.05f); });
            var defeat = Event("Enemy Defeated", new Object[] { Sfxr("Enemy Defeated", SfxrPreset.Explosion, 507, p => { p.decayTime = 0.7f; p.volume = 0.5f; }) }, e => { sfx3D(e); e.priority = 75; });
            var doorOpen = Event("Door Open", new Object[] { Sfxr("Door Creak", SfxrPreset.Door, 508, p =>
            {
                p.waveType = SfxrWaveType.Sawtooth; p.startFrequency = 0.14f; p.slide = 0.03f; p.vibratoDepth = 0.28f; p.vibratoSpeed = 0.4f;
                p.attackTime = 0.15f; p.sustainTime = 0.4f; p.decayTime = 0.3f; p.lowPassCutoff = 0.42f; p.lowPassResonance = 0.6f; p.highPassCutoff = 0.08f;
                p.volume = 0.45f;
            }) }, e => { sfx3D(e); e.priority = 60; });
            var doorClose = Event("Door Close", new Object[] { Sfxr("Door Slam", SfxrPreset.Door, 509, p =>
            {
                p.waveType = SfxrWaveType.PinkNoise; p.startFrequency = 0.14f; p.slide = -0.05f; p.vibratoDepth = 0f; p.attackTime = 0f;
                p.sustainTime = 0.08f; p.decayTime = 0.45f; p.sustainPunch = 0.7f; p.lowPassCutoff = 0.38f; p.lowPassSweep = -0.2f; p.lowPassResonance = 0f; p.highPassCutoff = 0f;
                p.volume = 0.55f;
            }) }, e => { sfx3D(e); e.priority = 60; });
            var orbLoop = Event("Power-up Sparkle (loop)", new Object[] { Sfxr("Sparkle", SfxrPreset.Magic, 510, p => p.volume = 0.3f) },
                e => { sfx3D(e); e.loop = true; e.fadeIn = 0.3f; e.priority = 65; });
            var orbCollect = Event("Power-up Collect", new Object[] { Sfxr("Power Up", SfxrPreset.PowerUp, 511, p => p.volume = 0.4f) }, e => { sfx3D(e); e.priority = 80; });
            var whoosh = Event("Section Whoosh", new Object[] { Sfxr("Whoosh", SfxrPreset.Explosion, 512, p =>
            {
                p.waveType = SfxrWaveType.PinkNoise; p.startFrequency = 0.3f; p.slide = 0.1f; p.attackTime = 0.35f; p.sustainTime = 0.15f; p.decayTime = 0.4f;
                p.sustainPunch = 0f; p.lowPassCutoff = 0.25f; p.lowPassSweep = 0.25f; p.lowPassResonance = 0.5f; p.repeatSpeed = 0f; p.phaserOffset = 0.2f; p.phaserSweep = -0.1f;
                p.arpeggioMod = 0f; p.vibratoDepth = 0f; p.volume = 0.45f;
            }) }, e => { e.bus = a.sfx; e.spatialMode = SoundSpatialMode.TwoD; e.priority = 70; });

            var map = Save(ScriptableObject.CreateInstance<EventSoundMap>(), GenPath("Sound Events", "Music Section Sounds.asset"));
            map.bindings.Clear();
            map.bindings.Add(new EventSoundBinding { eventType = EventTypeReference.Of<MidiMarkerReached>(), sound = whoosh, position = SoundPositionMode.NonPositional });
            EditorUtility.SetDirty(map);

            // ---------- scene ----------
            var cam = DemoSceneBuilder.Environment(new Color(0.03f, 0.02f, 0.07f), 0.004f, keyIntensity: 0.9f, ambient: new Color(0.28f, 0.23f, 0.4f));
            cam.transform.position = new Vector3(0f, 17f, -12.5f);
            cam.transform.LookAt(Vector3.zero);
            cam.fieldOfView = 52f;
            var shell = DemoSceneBuilder.Shell(a);

            var floor = DemoAssetFactory.Mat("Arena Floor", new Color(0.09f, 0.075f, 0.16f), Color.black, 0.7f);
            DemoGeo.Cube("Ground", null, new Vector3(0f, -0.6f, 0f), new Vector3(80f, 1f, 80f), floor, false);

            var gameGo = new GameObject("Arena Game");
            var game = gameGo.AddComponent<ArenaGame>();
            Set(game, "doorOpenSound", doorOpen);
            Set(game, "doorCloseSound", doorClose);
            Set(game, "powerUpLoop", orbLoop);
            Set(game, "powerUpCollect", orbCollect);
            Set(game, "musicPlayerId", "Arena Music");

            var bindings = new GameObject("Sound Bindings");
            var coinSound = bindings.AddComponent<CoinSound>();
            Set(coinSound, "sound", coin);
            var jumpSound = bindings.AddComponent<JumpSound>();
            Set(jumpSound, "sound", jump);
            var trigger = bindings.AddComponent<SoundEventTrigger>();
            trigger.Bindings.Clear();
            trigger.Bindings.Add(new EventSoundBinding
            {
                eventType = EventTypeReference.Of<EnemyHit>(), sound = light,
                filters = { new EventFieldFilter { member = "Damage", op = FilterOperator.Less, value = "50" } },
            });
            trigger.Bindings.Add(new EventSoundBinding
            {
                eventType = EventTypeReference.Of<EnemyHit>(), sound = heavy,
                filters = { new EventFieldFilter { member = "Damage", op = FilterOperator.GreaterOrEqual, value = "50" } },
            });
            trigger.Bindings.Add(new EventSoundBinding
            {
                eventType = EventTypeReference.Of<EnemyHit>(), sound = defeat, volume = 0.9f,
                filters = { new EventFieldFilter { member = "Defeated", op = FilterOperator.Equal, value = "true" } },
            });
            trigger.Maps.Clear();
            trigger.Maps.Add(map);
            EditorUtility.SetDirty(trigger);

            var music = DemoSceneBuilder.Music("Arena Music", a, DemoSceneBuilder.Song(a, "Pixel Parade"), DemoSceneBuilder.Synth(a, "Chip"), a.music, 0.75f);
            var bridge = music.gameObject.AddComponent<MidiPlayerEventBridge>();
            Set(bridge, "playerId", "Arena Music");

            var c = shell.gameObject.AddComponent<EventBusController>();
            Set(c, "shell", shell);
            Set(c, "game", game);
            Set(c, "music", music);
            Set(c, "viewCamera", cam);
            Set(c, "coinSound", coin);
            Set(c, "jumpSound", jump);
            Set(c, "lightHit", light);
            Set(c, "heavyHit", heavy);
            Set(c, "defeatSound", defeat);
            Set(c, "doorOpen", doorOpen);
            Set(c, "doorClose", doorClose);
            Set(c, "powerUpLoop", orbLoop);
            Set(c, "powerUpCollect", orbCollect);
            Set(c, "sectionWhoosh", whoosh);
        }
    }
}
