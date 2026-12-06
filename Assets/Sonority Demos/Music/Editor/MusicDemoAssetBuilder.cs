// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound.Music;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Sound.Demos
{
    /// <summary>
    /// Creates (or refreshes) the ready-to-use music demo assets from the demo compositions in
    /// Assets/Sonority Demos/Music: the GM synth, the town suite (interactive song), the overworld and dungeon
    /// state profiles, the stem set, the four stingers, a Music bus and prefabs wiring everything to players.
    /// Run from <c>Window/Sonority/Demos/Rebuild Music Demo Assets</c>, or in batch mode with
    /// <c>-executeMethod StefanWebb.Sound.Demos.MusicDemoAssetBuilder.BuildAll</c>.
    /// </summary>
    public static class MusicDemoAssetBuilder
    {
        private const string Root = "Assets/Sonority Demos/Music";
        private static readonly string[] Locations = { "Harbour", "Market", "Tavern", "Lighthouse" };
        private static readonly (string A, string B)[] Neighbours = { ("Harbour", "Market"), ("Market", "Tavern"), ("Harbour", "Lighthouse"), ("Tavern", "Lighthouse") };

        /// <summary>Builds every demo asset.</summary>
        [MenuItem("Window/Sonority/Demos/Rebuild Music Demo Assets")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            var synth = LoadOrCreate<SoundFontSynthesizerAsset>($"{Root}/GM Synth.asset");
            synth.proceduralGmFallback = true;
            EditorUtility.SetDirty(synth);
            var bus = LoadOrCreate<SoundBus>($"{Root}/Music Bus.asset");
            var town = BuildTown();
            var overworld = BuildOverworldProfile();
            var dungeon = BuildDungeonProfile();
            var stems = BuildStems();
            var stingers = BuildStingers(synth);
            AssetDatabase.SaveAssets();
            BuildPrefabs(synth, bus, town, overworld, dungeon, stems, stingers);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Sonority] Music demo assets rebuilt.");
        }

        /// <summary>Checks the demo assets (cues compile, profiles resolve, stems are aligned) and logs the result.</summary>
        [MenuItem("Window/Sonority/Demos/Validate Music Demo Assets")]
        public static void ValidateAll()
        {
            var problems = new List<string>();
            var town = AssetDatabase.LoadAssetAtPath<InteractiveSong>($"{Root}/Town/Town Suite.asset");
            var cues = town.BuildCues(new MusicHookTable(), problems);
            if (cues.Count != town.Cues.Count) problems.Add($"Town: {cues.Count}/{town.Cues.Count} cues compiled.");
            foreach (var c in town.Commands) { town.BuildCommand(c.id, out var err); if (err != null) problems.Add($"Command {c.id}: {err}"); }
            foreach (var path in new[] { "Overworld/Overworld States.asset", "Dungeon/Dungeon States.asset" })
            {
                var p = AssetDatabase.LoadAssetAtPath<MusicStateProfile>($"{Root}/{path}");
                var sm = p.CreateStateMachine();
                if (sm.CurrentStateName != p.InitialState) problems.Add($"{path}: initial state not applied.");
            }
            var stems = AssetDatabase.LoadAssetAtPath<StemMusicSet>($"{Root}/Stems/Overworld Stems.asset");
            foreach (var s in stems.Segments)
            {
                var needed = s.leadInSeconds + s.ToSegment().LengthSeconds;
                foreach (var st in s.stems)
                    if (st.clip == null) problems.Add($"Stems {s.name}/{st.layer}: missing clip.");
                    else if (st.clip.length + 0.01f < needed) problems.Add($"Stems {s.name}/{st.layer}: clip too short.");
            }
            foreach (var n in new[] { "ItemGet", "SecretFound", "Danger", "VictoryFanfare" })
            {
                var s = AssetDatabase.LoadAssetAtPath<MusicStinger>($"{Root}/Stingers/{n}.asset");
                if (s == null || s.Midi == null || s.Midi.Sequence == null) problems.Add($"Stinger {n}: no MIDI.");
            }
            if (problems.Count == 0) Debug.Log("[Sonority] Music demo assets OK.");
            else Debug.LogError("[Sonority] Music demo asset problems:\n" + string.Join("\n", problems));
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
        }

        private static MidiFileAsset Midi(string relative)
        {
            var path = $"{Root}/{relative}";
            var m = AssetDatabase.LoadAssetAtPath<MidiFileAsset>(path);
            if (m == null) Debug.LogWarning("[Sonority] Missing demo MIDI file " + path);
            return m;
        }

        private static AudioClip Clip(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Stems/{file}");

        // ---- Town suite (iMUSE-style) ---------------------------------------------------------

        private static InteractiveSong BuildTown()
        {
            var song = LoadOrCreate<InteractiveSong>($"{Root}/Town/Town Suite.asset");
            song.Cues.Clear();
            foreach (var loc in Locations) song.Cues.Add(new InteractiveCueDefinition { name = loc, song = Midi($"Town/{loc}.mid"), loop = true });
            foreach (var (a, b) in Neighbours)
            {
                foreach (var (x, y) in new[] { (a, b), (b, a) })
                    song.Cues.Add(new InteractiveCueDefinition { name = $"{x}_To_{y}", song = Midi($"Town/Bridges/{x}_To_{y}.mid"), loop = false, isBridge = true });
            }
            song.InitialCue = "Harbour";
            song.Parts.Clear();
            song.Parts.Add(new MusicPartDefinition { name = "bass", channels = new List<int> { 0 } });
            song.Parts.Add(new MusicPartDefinition { name = "chords", channels = new List<int> { 1 } });
            song.Parts.Add(new MusicPartDefinition { name = "melody", channels = new List<int> { 2 } });
            song.Parts.Add(new MusicPartDefinition { name = "harp", channels = new List<int> { 3 } });
            song.Parts.Add(new MusicPartDefinition { name = "beam", channels = new List<int> { 4 } });
            song.Parts.Add(new MusicPartDefinition { name = "bard", channels = new List<int> { 5 } });
            song.Parts.Add(new MusicPartDefinition { name = "drums", channels = new List<int> { 9 } });
            song.Hooks.Clear();
            song.Hooks.Add(new MusicHookDefinition { name = "fog", description = "Harbour: 1 = fog rolls in, the accordion melody recedes (part-volume hook, at bars 1 and 5)." });
            song.Hooks.Add(new MusicHookDefinition { name = "lift", description = "Harbour: 1 = the last phrase is lifted a whole tone (transpose hook, at bar 7)." });
            song.Hooks.Add(new MusicHookDefinition { name = "suspicious", description = "Market: 1 = switch to the sneaky variation at the next phrase (jump hook); 0 = back to normal." });
            song.Hooks.Add(new MusicHookDefinition { name = "bard", description = "Tavern: 1 = the bard is on screen; the recorder part plays from the next phrase (part-enable hook)." });
            song.Hooks.Add(new MusicHookDefinition { name = "beam", description = "Lighthouse: 1 = the beacon is lit; the glockenspiel beam motif plays (part-enable hook)." });
            song.Transitions.Clear();
            foreach (var (a, b) in Neighbours)
            {
                song.Transitions.Add(new TransitionDefinition { from = a, to = b, timing = MusicTiming.NextDecisionPoint, bridge = $"{a}_To_{b}" });
                song.Transitions.Add(new TransitionDefinition { from = b, to = a, timing = MusicTiming.NextDecisionPoint, bridge = $"{b}_To_{a}" });
            }
            song.DefaultTransition = new TransitionDefinition { timing = MusicTiming.NextDecisionPoint };
            song.Commands.Clear();
            song.Commands.Add(new MusicCommandDefinition { id = "QuietMelody", when = MusicCommandCondition.NextBar, actions = "volume:melody=0.3/2" });
            song.Commands.Add(new MusicCommandDefinition { id = "FullMelody", when = MusicCommandCondition.NextBar, actions = "volume:melody=1/2" });
            song.Commands.Add(new MusicCommandDefinition { id = "MarketBellTone", when = MusicCommandCondition.DecisionPoint, actions = "program:melody=14" });
            song.Commands.Add(new MusicCommandDefinition { id = "RestoreInstruments", when = MusicCommandCondition.NextBeat, actions = "program:melody=-1" });
            song.Commands.Add(new MusicCommandDefinition { id = "HomeAfterPhrase", when = MusicCommandCondition.Marker, marker = "m6", actions = "goto:Harbour" });
            EditorUtility.SetDirty(song);
            return song;
        }

        // ---- State profiles ---------------------------------------------------------------------

        private static MusicStateDefinition State(string name, int priority, float fade, MusicTimeUnit unit, params (string Layer, float Volume)[] layers)
        {
            var s = new MusicStateDefinition { name = name, priority = priority, fadeTime = fade, fadeUnit = unit };
            foreach (var (l, v) in layers) s.layers.Add(new LayerVolumeDefinition { layer = l, volume = v });
            return s;
        }

        private static MusicStateProfile BuildOverworldProfile()
        {
            var p = LoadOrCreate<MusicStateProfile>($"{Root}/Overworld/Overworld States.asset");
            p.Layers.Clear();
            foreach (var l in new[] { "base", "melody", "riding", "danger", "night" }) p.Layers.Add(new MusicLayerDefinition { name = l, volume = 1f });
            p.States.Clear();
            p.States.Add(State("Explore", 0, 2f, MusicTimeUnit.Seconds, ("base", 1), ("melody", 1)));
            p.States.Add(State("Riding", 1, 1f, MusicTimeUnit.Seconds, ("base", 1), ("melody", 1), ("riding", 1)));
            p.States.Add(State("EnemyNear", 5, 2f, MusicTimeUnit.Beats, ("base", 1), ("melody", 0.5f), ("riding", 0.6f), ("danger", 1)));
            var battle = State("Battle", 10, 0.25f, MusicTimeUnit.Seconds, ("base", 1), ("melody", 1), ("riding", 1), ("danger", 1));
            battle.song = "battle";
            battle.songTiming = MusicTiming.NextBar;
            battle.songMapping = PositionMapping.SameBar;
            p.States.Add(battle);
            var night = State("Night", 3, 4f, MusicTimeUnit.Seconds, ("night", 1), ("melody", 0.35f), ("riding", 0f));
            night.additive = true;
            p.States.Add(night);
            p.InitialState = "Explore";
            p.DefaultSong = "overworld";
            p.Parameters.Clear();
            p.Parameters.Add(new MusicParameterDefinition { name = "danger", min = 0, max = 1 });
            p.Parameters.Add(new MusicParameterDefinition { name = "speed", min = 0, max = 10 });
            p.Mappings.Clear();
            p.Mappings.Add(new MusicParameterMappingDefinition { parameter = "danger", layer = "danger", blend = ParameterBlend.Max, curve = new AnimationCurve(new Keyframe(0.2f, 0f, 0f, 0f), new Keyframe(0.8f, 1f, 0f, 0f)) });
            p.Mappings.Add(new MusicParameterMappingDefinition { parameter = "speed", layer = "riding", blend = ParameterBlend.Max, curve = new AnimationCurve(new Keyframe(2f, 0f, 0f, 0f), new Keyframe(6f, 1f, 0f, 0f)) });
            EditorUtility.SetDirty(p);
            return p;
        }

        private static MusicStateProfile BuildDungeonProfile()
        {
            var p = LoadOrCreate<MusicStateProfile>($"{Root}/Dungeon/Dungeon States.asset");
            p.Layers.Clear();
            foreach (var l in new[] { "base", "melody", "tension" }) p.Layers.Add(new MusicLayerDefinition { name = l, volume = 1f });
            p.States.Clear();
            p.States.Add(State("Calm", 0, 3f, MusicTimeUnit.Seconds, ("base", 1), ("melody", 1)));
            p.States.Add(State("Alert", 5, 2f, MusicTimeUnit.Beats, ("base", 1), ("melody", 0.5f), ("tension", 0.7f)));
            p.InitialState = "Calm";
            p.DefaultSong = "dungeon";
            p.Parameters.Clear();
            p.Parameters.Add(new MusicParameterDefinition { name = "tension", min = 0, max = 1 });
            p.Mappings.Clear();
            p.Mappings.Add(new MusicParameterMappingDefinition { parameter = "tension", layer = "tension", blend = ParameterBlend.Max, curve = new AnimationCurve(new Keyframe(0.1f, 0f, 0f, 0f), new Keyframe(0.9f, 1f, 0f, 0f)) });
            p.Mappings.Add(new MusicParameterMappingDefinition { parameter = "tension", layer = "melody", blend = ParameterBlend.Multiply, curve = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(1f, 0.4f, 0f, 0f)) });
            EditorUtility.SetDirty(p);
            return p;
        }

        // ---- Stems -------------------------------------------------------------------------------

        private static StemMusicSet BuildStems()
        {
            var set = LoadOrCreate<StemMusicSet>($"{Root}/Stems/Overworld Stems.asset");
            set.Segments.Clear();
            const float tail = 2.5f;
            var over = new StemSegmentDefinition { name = "Overworld", bpm = 120, lengthBars = 16, tailSeconds = tail, loop = true, decisionEveryBars = 4 };
            foreach (var l in new[] { "base", "melody", "riding", "danger", "night" }) over.stems.Add(new StemClipDefinition { layer = l, clip = Clip($"Overworld_{l}.wav") });
            set.Segments.Add(over);
            var toBattle = new StemSegmentDefinition { name = "ToBattle", bpm = 120, lengthBars = 1, tailSeconds = tail, loop = false, next = "Battle" };
            toBattle.stems.Add(new StemClipDefinition { layer = "base", clip = Clip("Overworld_To_Battle.wav") });
            set.Segments.Add(toBattle);
            var battle = new StemSegmentDefinition { name = "Battle", bpm = 120, lengthBars = 8, tailSeconds = tail, loop = true, decisionEveryBars = 2 };
            foreach (var l in new[] { "base", "riding", "danger" }) battle.stems.Add(new StemClipDefinition { layer = l, clip = Clip($"Battle_{l}.wav") });
            set.Segments.Add(battle);
            var toOver = new StemSegmentDefinition { name = "ToOverworld", bpm = 120, lengthBars = 2, tailSeconds = tail, loop = false, next = "Overworld" };
            toOver.stems.Add(new StemClipDefinition { layer = "base", clip = Clip("Battle_To_Overworld.wav") });
            set.Segments.Add(toOver);
            set.InitialSegment = "Overworld";
            set.Transitions.Clear();
            set.Transitions.Add(new TransitionDefinition { from = "Overworld", to = "Battle", timing = MusicTiming.NextBar, bridge = "ToBattle" });
            set.Transitions.Add(new TransitionDefinition { from = "Battle", to = "Overworld", timing = MusicTiming.NextDecisionPoint, bridge = "ToOverworld" });
            set.DefaultTransition = new TransitionDefinition { timing = MusicTiming.NextBar, crossfadeSeconds = 0.5f };
            EditorUtility.SetDirty(set);
            return set;
        }

        // ---- Stingers ------------------------------------------------------------------------------

        private static List<MusicStinger> BuildStingers(SynthesizerAsset synth)
        {
            var list = new List<MusicStinger>();
            foreach (var (n, q, duck) in new[] { ("ItemGet", MusicTiming.NextBeat, -10f), ("SecretFound", MusicTiming.NextBar, -8f), ("Danger", MusicTiming.Immediate, -6f), ("VictoryFanfare", MusicTiming.NextBar, -18f) })
            {
                var s = LoadOrCreate<MusicStinger>($"{Root}/Stingers/{n}.asset");
                s.Midi = Midi($"Stingers/{n}.mid");
                s.Synthesizer = synth;
                s.Quantize = q;
                s.DuckDb = duck;
                EditorUtility.SetDirty(s);
                list.Add(s);
            }
            return list;
        }

        // ---- Prefabs -------------------------------------------------------------------------------

        private static void BuildPrefabs(SoundFontSynthesizerAsset synth, SoundBus bus, InteractiveSong town, MusicStateProfile overworld,
            MusicStateProfile dungeon, StemMusicSet stems, List<MusicStinger> stingers)
        {
            EnsureFolder($"{Root}/Prefabs");
            var holder = new GameObject("Builder (inactive)");
            holder.SetActive(false);
            try
            {
                // Town (interactive MIDI).
                var townGo = MidiHost(holder, "Town Interactive Music", synth);
                townGo.AddComponent<InteractiveMusicPlayer>().Song = town;
                Save(townGo, "Town Interactive Music");

                // Overworld (layered MIDI).
                var owGo = MidiHost(holder, "Overworld Layered Music", synth);
                var ow = owGo.AddComponent<LayeredMusicPlayer>();
                ow.Profile = overworld;
                ow.Songs.Add(new LayeredSongEntry { id = "overworld", song = Midi("Overworld/Overworld.mid") });
                ow.Songs.Add(new LayeredSongEntry { id = "battle", song = Midi("Overworld/Battle.mid") });
                AddLayer(ow, "base", 0, 1, 3);
                AddLayer(ow, "melody", 2);
                AddLayer(ow, "riding", 4, 9);
                AddLayer(ow, "danger", 5, 6);
                AddLayer(ow, "night", 7, 8);
                Save(owGo, "Overworld Layered Music");

                // Dungeon (layered MIDI with a tension parameter).
                var dgGo = MidiHost(holder, "Dungeon Layered Music", synth);
                var dg = dgGo.AddComponent<LayeredMusicPlayer>();
                dg.Profile = dungeon;
                dg.Songs.Add(new LayeredSongEntry { id = "dungeon", song = Midi("Dungeon/Dungeon.mid") });
                AddLayer(dg, "base", 0, 1, 3);
                AddLayer(dg, "melody", 2);
                AddLayer(dg, "tension", 5, 6, 9);
                Save(dgGo, "Dungeon Layered Music");

                // Overworld (audio stems).
                var stGo = new GameObject("Overworld Stem Music");
                stGo.transform.SetParent(holder.transform, false);
                var st = stGo.AddComponent<StemMusicPlayer>();
                st.Music = stems;
                st.Profile = overworld;
                Save(stGo, "Overworld Stem Music");

                // A complete music system: director + the three overworld/town players + stingers.
                var sys = new GameObject("Music System");
                sys.transform.SetParent(holder.transform, false);
                var director = sys.AddComponent<MusicDirector>();
                var sp = sys.AddComponent<StingerPlayer>();
                sys.AddComponent<MusicClock>();
                var players = new List<MonoBehaviour>();
                foreach (var (prefabName, type) in new[] { ("Overworld Layered Music", typeof(LayeredMusicPlayer)), ("Overworld Stem Music", typeof(StemMusicPlayer)), ("Town Interactive Music", typeof(InteractiveMusicPlayer)), ("Dungeon Layered Music", typeof(LayeredMusicPlayer)) })
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/{prefabName}.prefab");
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, sys.transform);
                    var player = inst.GetComponent(type) as MonoBehaviour;
                    // Only the active player starts by itself.
                    var so = new SerializedObject(player);
                    var pos = so.FindProperty("playOnStart");
                    if (pos != null) pos.boolValue = players.Count == 0;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    players.Add(player);
                }
                var dso = new SerializedObject(director);
                dso.FindProperty("musicBus").objectReferenceValue = bus;
                dso.FindProperty("stingerPlayer").objectReferenceValue = sp;
                var pl = dso.FindProperty("players");
                pl.arraySize = players.Count;
                for (var i = 0; i < players.Count; i++) pl.GetArrayElementAtIndex(i).objectReferenceValue = players[i];
                var sl = dso.FindProperty("stingers");
                sl.arraySize = stingers.Count;
                for (var i = 0; i < stingers.Count; i++) sl.GetArrayElementAtIndex(i).objectReferenceValue = stingers[i];
                dso.ApplyModifiedPropertiesWithoutUndo();
                var spo = new SerializedObject(sp);
                spo.FindProperty("duckBus").objectReferenceValue = bus;
                spo.FindProperty("clockSource").objectReferenceValue = director;
                var pw = spo.FindProperty("prewarm");
                pw.arraySize = stingers.Count;
                for (var i = 0; i < stingers.Count; i++) pw.GetArrayElementAtIndex(i).objectReferenceValue = stingers[i];
                spo.ApplyModifiedPropertiesWithoutUndo();
                Save(sys, "Music System");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        private static GameObject MidiHost(GameObject holder, string name, SynthesizerAsset synth)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder.transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            var mp = go.AddComponent<MidiPlayer>();
            mp.PlayOnAwake = false;
            mp.Loop = true;
            mp.Synthesizer = synth;
            return go;
        }

        private static void AddLayer(LayeredMusicPlayer p, string layer, params int[] channels) =>
            p.LayerChannels.Add(new LayerChannelsDefinition { layer = layer, channels = new List<int>(channels) });

        private static void Save(GameObject go, string name)
        {
            PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Prefabs/{name}.prefab");
        }
    }
}
