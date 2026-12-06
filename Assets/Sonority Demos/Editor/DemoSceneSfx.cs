// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound;
using StefanWebb.Sound.Sfxr;
using UnityEditor;
using UnityEngine;
using static Sonority.Demos.Editor.DemoAssetUtil;
using static Sonority.Demos.Editor.DemoGeo;

namespace Sonority.Demos.Editor
{
    /// <summary>Builds the Sound Effects Playground scene and its sounds.</summary>
    internal static class DemoSceneSfx
    {
        public const string SceneName = "Sound Effects Playground";

        private static SoundEvent Footsteps(string surface, DemoAssets a, int seed, System.Action<SfxrParams, int> tweak)
        {
            var clips = new List<Object>();
            for (var i = 0; i < 4; i++)
            {
                var k = i;
                clips.Add(Sfxr("Step " + surface + " " + (i + 1), SfxrPreset.Footstep, seed + i, p => tweak(p, k)));
            }
            return Event("Footstep " + surface, clips, e =>
            {
                e.bus = a.sfx;
                e.pitch = new Vector2(0.92f, 1.08f);
                e.volume = new Vector2(0.7f, 0.9f);
                e.minDistance = 2f;
                e.maxDistance = 25f;
                e.priority = 40;
                e.maxInstances = 4;
            });
        }

        public static void Build(DemoAssets a)
        {
            // ---------- sounds ----------
            var grass = Footsteps("Grass", a, 10, (p, i) => { p.waveType = SfxrWaveType.Noise; p.lowPassCutoff = 0.62f + i * 0.03f; p.highPassCutoff = 0.25f; p.decayTime = 0.2f; p.sustainPunch = 0.1f; p.volume = 0.42f; });
            var stone = Footsteps("Stone", a, 20, (p, i) => { p.waveType = SfxrWaveType.PinkNoise; p.lowPassCutoff = 0.42f + i * 0.02f; p.decayTime = 0.18f; p.sustainPunch = 0.55f; p.volume = 0.65f; });
            var metal = Footsteps("Metal", a, 30, (p, i) => { p.waveType = SfxrWaveType.Noise; p.lowPassCutoff = 0.5f + i * 0.04f; p.lowPassResonance = 0.9f; p.highPassCutoff = 0.12f; p.decayTime = 0.32f; p.sustainPunch = 0.6f; p.volume = 0.5f; });
            var wood = Footsteps("Wood", a, 40, (p, i) => { p.waveType = SfxrWaveType.PinkNoise; p.lowPassCutoff = 0.3f + i * 0.02f; p.lowPassResonance = 0.6f; p.decayTime = 0.22f; p.sustainPunch = 0.7f; p.volume = 0.7f; });

            var crystalClips = new List<Object>();
            for (var i = 0; i < 6; i++) crystalClips.Add(Sfxr("Crystal " + (i + 1), i % 2 == 0 ? SfxrPreset.Magic : SfxrPreset.PickupCoin, 100 + i * 7));
            var crystal = Event("Crystal (random container)", crystalClips, e =>
            {
                e.bus = a.sfx; e.playbackMode = SoundPlaybackMode.RandomNoRepeat; e.semitones = new Vector2(-2f, 2f);
                e.minDistance = 3f; e.maxDistance = 40f; e.priority = 60;
            });
            var bell = Event("Bell (max 3 instances)", new Object[] { Wav("Bell", DemoClipSynth.Bell(523f, 3f)) }, e =>
            {
                e.bus = a.sfx; e.maxInstances = 3; e.stealPolicy = VoiceStealPolicy.Oldest; e.fadeOut = 0.25f;
                e.pitch = new Vector2(0.98f, 1.02f); e.minDistance = 3f; e.maxDistance = 40f; e.priority = 60;
            });
            var gong = Event("Gong (cooldown)", new Object[] { Wav("Gong", DemoClipSynth.Gong()) }, e =>
            {
                e.bus = a.sfx; e.cooldown = 1.5f; e.minDistance = 4f; e.maxDistance = 50f; e.priority = 65;
            });
            var blipClips = new List<Object>();
            for (var i = 0; i < 6; i++) blipClips.Add(Sfxr("Blip " + (i + 1), SfxrPreset.BlipSelect, 200 + i * 3, p => { p.volume = 0.3f; p.decayTime = 0.25f; }));
            var blip = Event("Blip (priority 10)", blipClips, e =>
            {
                e.bus = a.sfx; e.playbackMode = SoundPlaybackMode.Random; e.semitones = new Vector2(-7f, 7f); e.priority = 10;
                e.minDistance = 2f; e.maxDistance = 30f; e.delay = new Vector2(0f, 0.05f);
            });
            var alarm = Event("Alarm (priority 100)", new Object[] { Sfxr("Alarm", SfxrPreset.PowerUp, 31, p =>
            {
                p.waveType = SfxrWaveType.Square; p.startFrequency = 0.45f; p.slide = 0.12f; p.repeatSpeed = 0.62f;
                p.vibratoDepth = 0.3f; p.vibratoSpeed = 0.55f; p.sustainTime = 0.5f; p.decayTime = 0.35f; p.volume = 0.4f;
            }) }, e => { e.bus = a.sfx; e.priority = 100; e.minDistance = 4f; e.maxDistance = 60f; });
            var babbleClips = new List<Object>();
            for (var i = 0; i < 6; i++)
            {
                var k = i;
                babbleClips.Add(Sfxr("Babble " + (i + 1), SfxrPreset.BlipSelect, 300 + i, p =>
                {
                    p.waveType = k % 2 == 0 ? SfxrWaveType.Square : SfxrWaveType.Triangle; p.startFrequency = 0.36f + k * 0.03f;
                    p.sustainTime = 0.07f; p.decayTime = 0.12f; p.squareDuty = 0.4f; p.slide = (k % 3 - 1) * 0.08f; p.volume = 0.35f;
                }));
            }
            var babble = Event("Babble (Voice bus)", babbleClips, e =>
            {
                e.bus = a.voice; e.spatialMode = SoundSpatialMode.TwoD; e.playbackMode = SoundPlaybackMode.Random;
                e.pitch = new Vector2(0.85f, 1.25f); e.priority = 80; e.maxInstances = 3;
            });
            var crateClips = new List<Object>();
            for (var i = 0; i < 4; i++)
                crateClips.Add(Sfxr("Crate " + (i + 1), SfxrPreset.Footstep, 400 + i, p => { p.lowPassCutoff = 0.5f; p.sustainPunch = 0.8f; p.decayTime = 0.25f; p.volume = 0.8f; p.startFrequency = 0.2f; }));
            var crate = Event("Crate impact", crateClips, e =>
            {
                e.bus = a.sfx; e.pitch = new Vector2(0.85f, 1.15f); e.maxInstances = 8; e.minDistance = 2f; e.maxDistance = 30f; e.priority = 45;
            });
            var droneA = Event("Drone A (loop)", new Object[] { Wav("Drone A", DemoClipSynth.Drone(110f)) }, e =>
            {
                e.bus = a.sfx; e.loop = true; e.fadeIn = 1f; e.minDistance = 1.5f; e.maxDistance = 22f; e.dopplerLevel = 2f; e.priority = 75;
                e.volume = new Vector2(0.8f, 0.8f);
            });
            var droneB = Event("Drone B (loop)", new Object[] { Wav("Drone B", DemoClipSynth.Drone(164.8f)) }, e =>
            {
                e.bus = a.sfx; e.loop = true; e.fadeIn = 1f; e.minDistance = 1.5f; e.maxDistance = 22f; e.dopplerLevel = 1f; e.priority = 75;
                e.volume = new Vector2(0.6f, 0.6f);
            });
            var wind = Event("Wind bed", new Object[] { Wav("Wind Loop", DemoClipSynth.Wind(), true) }, e =>
                { e.bus = a.ambience; e.loop = true; e.spatialMode = SoundSpatialMode.TwoD; e.fadeIn = 1.5f; e.fadeOut = 1.5f; e.priority = 85; });
            var stream = Event("Stream bed", new Object[] { Wav("Stream Loop", DemoClipSynth.Stream(), true) }, e =>
                { e.bus = a.ambience; e.loop = true; e.spatialMode = SoundSpatialMode.TwoD; e.fadeIn = 1.5f; e.fadeOut = 1.5f; e.priority = 85; e.volume = new Vector2(0.6f, 0.6f); });
            var birds = Event("Birds", new Object[] { Wav("Bird 1", DemoClipSynth.Bird(0)), Wav("Bird 2", DemoClipSynth.Bird(1)), Wav("Bird 3", DemoClipSynth.Bird(2)), Wav("Bird 4", DemoClipSynth.Bird(3)) }, e =>
                { e.bus = a.ambience; e.pitch = new Vector2(0.9f, 1.15f); e.minDistance = 3f; e.maxDistance = 40f; e.priority = 30; e.volume = new Vector2(0.5f, 0.8f); });
            var hum = Event("Machine hum bed", new Object[] { Wav("Machine Hum", DemoClipSynth.MachineHum()) }, e =>
                { e.bus = a.ambience; e.loop = true; e.spatialMode = SoundSpatialMode.TwoD; e.fadeIn = 1f; e.fadeOut = 1.5f; e.priority = 85; e.volume = new Vector2(0.7f, 0.7f); });
            var clank = Event("Clanks", new Object[] { Wav("Clank 1", DemoClipSynth.Clank(0)), Wav("Clank 2", DemoClipSynth.Clank(1)), Wav("Clank 3", DemoClipSynth.Clank(2)) }, e =>
                { e.bus = a.ambience; e.pitch = new Vector2(0.8f, 1.2f); e.minDistance = 3f; e.maxDistance = 40f; e.priority = 30; e.volume = new Vector2(0.4f, 0.7f); });

            // Surface map
            var pmGrass = Save(new PhysicsMaterial("Grass"), GenPath("Physics", "Grass.asset"));
            var pmStone = Save(new PhysicsMaterial("Stone"), GenPath("Physics", "Stone.asset"));
            var pmMetal = Save(new PhysicsMaterial("Metal"), GenPath("Physics", "Metal.asset"));
            var pmWood = Save(new PhysicsMaterial("Wood"), GenPath("Physics", "Wood.asset"));
            var map = Save(ScriptableObject.CreateInstance<SurfaceSoundMap>(), GenPath("Sound Events", "Surface Sound Map.asset"));
            map.Surfaces.Clear();
            map.Surfaces.Add(new SurfaceSoundMap.Surface { name = "Grass", physicsMaterial = pmGrass, footstep = grass, landing = grass });
            map.Surfaces.Add(new SurfaceSoundMap.Surface { name = "Stone", physicsMaterial = pmStone, footstep = stone, landing = stone });
            map.Surfaces.Add(new SurfaceSoundMap.Surface { name = "Metal", physicsMaterial = pmMetal, footstep = metal, landing = metal });
            map.Surfaces.Add(new SurfaceSoundMap.Surface { name = "Wood", physicsMaterial = pmWood, footstep = wood, landing = wood });
            map.DefaultFootstep = stone;
            map.DefaultLanding = stone;
            EditorUtility.SetDirty(map);

            // ---------- materials ----------
            var floorMat = DemoAssetFactory.Mat("Arena Floor", new Color(0.09f, 0.075f, 0.16f), Color.black, 0.7f);
            var edgeMat = DemoAssetFactory.Mat("Neon Violet", new Color(0.2f, 0.1f, 0.5f), DemoUI.Violet * 2.2f);
            var amberMat = DemoAssetFactory.Mat("Neon Amber", new Color(0.5f, 0.35f, 0.1f), DemoUI.Amber * 2f);
            var cyanMat = DemoAssetFactory.Mat("Neon Cyan", new Color(0.1f, 0.3f, 0.4f), DemoUI.Cyan * 2f);
            var stoneMat = DemoAssetFactory.Mat("Pedestal", new Color(0.13f, 0.11f, 0.2f), Color.black, 0.4f);
            var wallMat = DemoAssetFactory.Mat("Wall", new Color(0.16f, 0.13f, 0.26f), Color.black, 0.3f);
            var grassMat = DemoAssetFactory.Mat("Tile Grass", new Color(0.12f, 0.35f, 0.15f), new Color(0.05f, 0.25f, 0.08f), 0.2f);
            var stoneTile = DemoAssetFactory.Mat("Tile Stone", new Color(0.35f, 0.33f, 0.4f), new Color(0.06f, 0.06f, 0.08f), 0.3f);
            var metalMat = DemoAssetFactory.Mat("Tile Metal", new Color(0.45f, 0.55f, 0.7f), new Color(0.05f, 0.12f, 0.2f), 0.9f, 0.9f);
            var woodMat = DemoAssetFactory.Mat("Tile Wood", new Color(0.45f, 0.27f, 0.12f), new Color(0.12f, 0.05f, 0.01f), 0.35f);
            var leafMat = DemoAssetFactory.Mat("Leaves", new Color(0.1f, 0.4f, 0.2f), new Color(0.15f, 0.9f, 0.45f) * 0.6f, 0.3f);
            var trunkMat = DemoAssetFactory.Mat("Trunk", new Color(0.25f, 0.15f, 0.1f), Color.black, 0.2f);
            var machineMat = DemoAssetFactory.Mat("Machine", new Color(0.2f, 0.18f, 0.25f), Color.black, 0.7f, 0.6f);
            var emberMat = DemoAssetFactory.Mat("Neon Ember", new Color(0.5f, 0.2f, 0.05f), DemoUI.Ember * 2.5f);
            var crateMat = DemoAssetFactory.Mat("Crate", new Color(0.55f, 0.38f, 0.2f), new Color(0.2f, 0.08f, 0.02f), 0.3f);
            var playerMat = DemoAssetFactory.Mat("Player", new Color(0.9f, 0.7f, 0.3f), DemoUI.Amber * 1.5f, 0.8f);

            // ---------- scene ----------
            var cam = DemoSceneBuilder.Environment(new Color(0.03f, 0.02f, 0.07f), 0.006f, listenerOnCamera: false, keyIntensity: 1.1f, ambient: new Color(0.32f, 0.27f, 0.45f));
            cam.fieldOfView = 50f;
            var shell = DemoSceneBuilder.Shell(a);

            var arena = Group("Arena").transform;
            Cube("Floor", arena, new Vector3(0f, -0.5f, 0f), new Vector3(46f, 1f, 46f), floorMat);
            for (var i = -5; i <= 5; i++)
            {
                Cube("Grid X", arena, new Vector3(i * 4f, 0.005f, 0f), new Vector3(0.04f, 0.01f, 46f), edgeMat, false);
                Cube("Grid Z", arena, new Vector3(0f, 0.005f, i * 4f), new Vector3(46f, 0.01f, 0.04f), edgeMat, false);
            }
            Cube("Edge N", arena, new Vector3(0f, 0.4f, 23f), new Vector3(46f, 0.8f, 0.4f), edgeMat);
            Cube("Edge S", arena, new Vector3(0f, 0.4f, -23f), new Vector3(46f, 0.8f, 0.4f), edgeMat);
            Cube("Edge E", arena, new Vector3(23f, 0.4f, 0f), new Vector3(0.4f, 0.8f, 46f), edgeMat);
            Cube("Edge W", arena, new Vector3(-23f, 0.4f, 0f), new Vector3(0.4f, 0.8f, 46f), edgeMat);

            // Footstep tiles
            var tiles = new List<Transform>();
            var tileDefs = new (string name, Material mat, PhysicsMaterial pm)[] { ("Grass", grassMat, pmGrass), ("Stone", stoneTile, pmStone), ("Metal", metalMat, pmMetal), ("Wood", woodMat, pmWood) };
            for (var i = 0; i < 4; i++)
            {
                var t = Cube("Tile " + tileDefs[i].name, arena, new Vector3(-9f + i * 6f, 0.05f, -15f), new Vector3(5.6f, 0.1f, 5.6f), tileDefs[i].mat);
                t.GetComponent<Collider>().sharedMaterial = tileDefs[i].pm;
                tiles.Add(t.transform);
            }

            // Props
            var props = new List<ClickableProp>();
            ClickableProp Prop(string id, string title, Vector3 pos, Color glow, System.Func<Transform, Renderer> build)
            {
                var root = Group("Prop " + title, arena, pos);
                Cube("Pedestal", root.transform, new Vector3(0f, 0.25f, 0f), new Vector3(2.2f, 0.5f, 2.2f), stoneMat);
                var glowR = build(root.transform);
                var cp = root.AddComponent<ClickableProp>();
                Set(cp, "id", id);
                Set(cp, "title", title);
                Set(cp, "glowRenderer", glowR);
                Set(cp, "glowColor", glow);
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 1.2f, 0f);
                box.size = new Vector3(2.2f, 2.4f, 2.2f);
                PointLight("Glow", root.transform, new Vector3(0f, 2f, 0f), glow, 2.5f, 7f);
                props.Add(cp);
                return cp;
            }
            Prop("crystal", "Crystals", new Vector3(-12f, 0f, 1f), DemoUI.Cyan, r =>
            {
                Cube("Shard B", r, new Vector3(-0.45f, 0.95f, 0.2f), new Vector3(0.35f, 0.9f, 0.35f), cyanMat, false).transform.localRotation = Quaternion.Euler(0, 20, 18);
                Cube("Shard C", r, new Vector3(0.45f, 0.85f, -0.2f), new Vector3(0.3f, 0.7f, 0.3f), cyanMat, false).transform.localRotation = Quaternion.Euler(10, 40, -20);
                var main = Cube("Shard A", r, new Vector3(0f, 1.3f, 0f), new Vector3(0.5f, 1.6f, 0.5f), cyanMat, false);
                main.transform.localRotation = Quaternion.Euler(0, 45, 0);
                return main.GetComponent<Renderer>();
            });
            Prop("bell", "Bell", new Vector3(-6.5f, 0f, 7f), DemoUI.Amber, r =>
            {
                Cube("Post", r, new Vector3(0f, 1.3f, 0f), new Vector3(0.12f, 1.6f, 0.12f), stoneMat, false);
                var b = Prim(PrimitiveType.Sphere, "Bell", r, new Vector3(0f, 1.6f, 0f), new Vector3(1.1f, 1.2f, 1.1f), amberMat, false);
                return b.GetComponent<Renderer>();
            });
            Prop("gong", "Gong", new Vector3(0f, 0f, 9f), DemoUI.Ember, r =>
            {
                Cube("Frame L", r, new Vector3(-1f, 1.4f, 0f), new Vector3(0.15f, 2.3f, 0.15f), stoneMat, false);
                Cube("Frame R", r, new Vector3(1f, 1.4f, 0f), new Vector3(0.15f, 2.3f, 0.15f), stoneMat, false);
                Cube("Frame T", r, new Vector3(0f, 2.5f, 0f), new Vector3(2.15f, 0.15f, 0.15f), stoneMat, false);
                var d = Prim(PrimitiveType.Cylinder, "Disc", r, new Vector3(0f, 1.5f, 0f), new Vector3(1.5f, 0.05f, 1.5f), emberMat, false);
                d.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                return d.GetComponent<Renderer>();
            });
            Prop("swarm", "Blip swarm", new Vector3(6.5f, 0f, 7f), DemoUI.VioletLight, r =>
            {
                for (var i = 0; i < 5; i++)
                    Prim(PrimitiveType.Sphere, "Orb", r, new Vector3(Mathf.Cos(i * 1.256f) * 0.6f, 1f + (i % 2) * 0.4f, Mathf.Sin(i * 1.256f) * 0.6f), Vector3.one * 0.35f, edgeMat, false);
                return Prim(PrimitiveType.Sphere, "Core", r, new Vector3(0f, 1.3f, 0f), Vector3.one * 0.6f, edgeMat, false).GetComponent<Renderer>();
            });
            Prop("alarm", "Alarm beacon", new Vector3(12f, 0f, 1f), DemoUI.Bad, r =>
                Prim(PrimitiveType.Cylinder, "Beacon", r, new Vector3(0f, 1.2f, 0f), new Vector3(0.8f, 0.7f, 0.8f), emberMat, false).GetComponent<Renderer>());
            Prop("crates", "Crate dropper", new Vector3(12f, 0f, -8f), DemoUI.Good, r =>
                Cube("Hatch", r, new Vector3(0f, 0.55f, 0f), new Vector3(1.6f, 0.1f, 1.6f), leafMat, false).GetComponent<Renderer>());
            var crateSpawn = Group("Crate Spawn", arena, new Vector3(12f, 7f, -11f));
            var swarmCenter = Group("Swarm Centre", arena, new Vector3(6.5f, 0f, 7f));

            // Drones
            var drones = new List<Orbiter>();
            for (var i = 0; i < 2; i++)
            {
                var d = Prim(PrimitiveType.Sphere, i == 0 ? "Drone A" : "Drone B", null, new Vector3(0f, 1.6f, 0f), Vector3.one * 0.7f, i == 0 ? amberMat : cyanMat, false);
                var orb = d.AddComponent<Orbiter>();
                Set(orb, "center", new Vector3(0f, 1.8f, -1f));
                Set(orb, "radius", i == 0 ? 5.5f : 8.5f);
                Set(orb, "degreesPerSecond", i == 0 ? 55f : -32f);
                Set(orb, "phase", i * 180f);
                PointLight("Light", d.transform, Vector3.zero, i == 0 ? DemoUI.Amber : DemoUI.Cyan, 3f, 6f);
                var em = d.AddComponent<SoundEmitter>();
                em.SoundEvent = i == 0 ? droneA : droneB;
                em.Triggers = SoundEmitterTrigger.Start;
                drones.Add(orb);
            }

            // Wall + radio
            Cube("Occluding Wall", arena, new Vector3(0f, 2f, 14f), new Vector3(16f, 4f, 0.6f), wallMat);
            Cube("Wall Trim", arena, new Vector3(0f, 4.02f, 14f), new Vector3(16f, 0.08f, 0.7f), cyanMat, false);
            var radioGo = Cube("Radio", null, new Vector3(0f, 0.6f, 17f), new Vector3(1.6f, 1f, 0.7f), cyanMat);
            var src = radioGo.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = 35f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0f;
            var radio = radioGo.AddComponent<MidiPlayer>();
            Set(radio, "song", DemoSceneBuilder.Song(a, "Overdrive Alley"));
            Set(radio, "synthesizer", DemoSceneBuilder.Synth(a, "OPL2"));
            Set(radio, "playOnAwake", true);
            Set(radio, "spatialize", true);
            Set(radio, "volume", 1.2f);
            var routing = radioGo.AddComponent<SoundBusRouting>();
            Set(routing, "bus", a.sfx);
            var occ = radioGo.AddComponent<AudioOcclusion>();
            Set(occ, "occludedVolumeDb", -14f);
            Set(occ, "occludedCutoff", 700f);
            Set(occ, "rayCount", 3);
            PointLight("Radio Light", radioGo.transform, new Vector3(0f, 1.5f, 0f), DemoUI.Cyan, 2f, 6f);

            // Forest zone
            var forestGo = Group("Forest Zone", null, new Vector3(-15f, 0f, 14f));
            var rnd = new System.Random(5);
            for (var i = 0; i < 9; i++)
            {
                var ang = i / 9f * Mathf.PI * 2f;
                var rad = 1.5f + (float)rnd.NextDouble() * 4f;
                var p = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                var h = 1.8f + (float)rnd.NextDouble() * 1.6f;
                Prim(PrimitiveType.Cylinder, "Trunk", forestGo.transform, p + Vector3.up * h * 0.5f, new Vector3(0.25f, h * 0.5f, 0.25f), trunkMat);
                Prim(PrimitiveType.Sphere, "Leaves", forestGo.transform, p + Vector3.up * (h + 0.6f), new Vector3(1.8f, 2.2f, 1.8f), leafMat, false);
            }
            var forest = forestGo.AddComponent<AmbientZone>();
            Set(forest, "shape", (int)AmbientZone.ZoneShape.Sphere);
            Set(forest, "radius", 6.5f);
            Set(forest, "blendDistance", 5f);
            forest.Beds.Clear();
            forest.Beds.Add(new AmbientZone.Bed { sound = wind, volume = 0.8f });
            forest.Beds.Add(new AmbientZone.Bed { sound = stream, volume = 0.7f });
            forest.OneShots.Clear();
            forest.OneShots.Add(new AmbientZone.OneShot { sound = birds, interval = new Vector2(0.8f, 3f), distance = new Vector2(3f, 12f), height = new Vector2(1f, 6f) });
            EditorUtility.SetDirty(forest);

            // Machine zone
            var machineGo = Group("Machine Zone", null, new Vector3(15f, 0f, 14f));
            for (var i = 0; i < 6; i++)
            {
                var p = new Vector3(-3f + (i % 3) * 3f, 0f, -2f + (i / 3) * 4f);
                var h = 1.5f + (i % 2) * 1.2f;
                Cube("Machine", machineGo.transform, p + Vector3.up * h * 0.5f, new Vector3(1.6f, h, 1.6f), machineMat);
                Cube("Light Strip", machineGo.transform, p + new Vector3(0f, h * 0.7f, -0.81f), new Vector3(1.2f, 0.12f, 0.02f), i % 2 == 0 ? emberMat : amberMat, false);
            }
            var machines = machineGo.AddComponent<AmbientZone>();
            Set(machines, "shape", (int)AmbientZone.ZoneShape.Box);
            Set(machines, "boxSize", new Vector3(10f, 8f, 10f));
            Set(machines, "blendDistance", 4f);
            machines.Beds.Clear();
            machines.Beds.Add(new AmbientZone.Bed { sound = hum, volume = 0.8f });
            machines.OneShots.Clear();
            machines.OneShots.Add(new AmbientZone.OneShot { sound = clank, interval = new Vector2(0.6f, 2.5f), distance = new Vector2(2f, 7f), height = new Vector2(0f, 2f) });
            EditorUtility.SetDirty(machines);

            // Background music on the Music bus (ducked by dialogue).
            DemoSceneBuilder.Music("Background Music", a, DemoSceneBuilder.Song(a, "Nebula Drift"), DemoSceneBuilder.Synth(a, "SoundFont"), a.music, 0.7f);

            // Player
            var playerGo = Group("Player", null, new Vector3(0f, 0.05f, -6f));
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.6f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.8f, 0f);
            var visual = Group("Visual", playerGo.transform);
            Prim(PrimitiveType.Capsule, "Body", visual.transform, new Vector3(0f, 0.8f, 0f), new Vector3(0.8f, 0.8f, 0.8f), playerMat, false);
            Cube("Visor", visual.transform, new Vector3(0f, 1.2f, 0.35f), new Vector3(0.5f, 0.15f, 0.1f), cyanMat, false);
            PointLight("Player Light", playerGo.transform, new Vector3(0f, 2f, 0f), DemoUI.Amber, 1.5f, 6f);
            var ears = Group("Ears (AudioListener)", playerGo.transform, Vector3.up);
            ears.AddComponent<AudioListener>();
            var mover = playerGo.AddComponent<PlayerMover>();
            Set(mover, "followCamera", cam);
            Set(mover, "ears", ears.transform);
            Set(mover, "visual", visual.transform);
            var steps = playerGo.AddComponent<FootstepPlayer>();
            steps.Surfaces = map;
            Set(steps, "fallbackFootstep", stone);
            Set(steps, "strideLength", 1.5f);

            // Controller
            var c = shell.gameObject.AddComponent<SfxPlaygroundController>();
            Set(c, "shell", shell);
            Set(c, "player", mover);
            Set(c, "viewCamera", cam);
            Set(c, "props", props.ConvertAll(p => (object)p));
            Set(c, "swarmCenter", swarmCenter.transform);
            Set(c, "crateSpawn", crateSpawn.transform);
            Set(c, "crateMaterial", crateMat);
            Set(c, "radio", radio);
            Set(c, "radioOcclusion", occ);
            Set(c, "forest", forest);
            Set(c, "machines", machines);
            Set(c, "drones", drones.ConvertAll(d => (object)d));
            Set(c, "surfaceTiles", tiles.ConvertAll(t => (object)t));
            Set(c, "surfaceNames", new List<object> { "Grass", "Stone", "Metal", "Wood" });
            Set(c, "crystal", crystal);
            Set(c, "bell", bell);
            Set(c, "gong", gong);
            Set(c, "blip", blip);
            Set(c, "alarm", alarm);
            Set(c, "babble", babble);
            Set(c, "crateImpact", crate);
        }
    }
}
