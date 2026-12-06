// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Sound;
using StefanWebb.Sound.Sfxr;
using StefanWebb.Sound.Synths.MT32;
using StefanWebb.Sound.Synths.OPL;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using static Sonority.Demos.Editor.DemoAssetUtil;

namespace Sonority.Demos.Editor
{
    /// <summary>Creates the shared demo assets in Assets/Sonority Demos/Generated.</summary>
    internal static class DemoAssetFactory
    {
        public const string SoundFontPath = "Packages/com.stefanwebb.sound/SoundBanks/SoundFont/Sonority GM.sf2";
        public const string MT32SetupPath = "Packages/com.stefanwebb.sound/SoundBanks/MT32/MT32 Example Setup.syx";

        public static VolumeProfile Profile;
        public static DemoAssets Assets;

        /// <summary>Builds everything shared and returns the DemoAssets object.</summary>
        public static DemoAssets Build()
        {
            var a = AssetDatabase.LoadAssetAtPath<DemoAssets>(GenPath("", "Demo Assets.asset"));
            if (a == null)
            {
                a = ScriptableObject.CreateInstance<DemoAssets>();
                AssetDatabase.CreateAsset(a, GenPath("", "Demo Assets.asset"));
            }
            a.panelSettings = BuildPanelSettings();
            a.litTemplate = BuildLitTemplate();
            BuildBuses(a);
            BuildUiSounds(a);
            a.soundManagerPrefab = BuildSoundManagerPrefab(a);
            BuildSynths(a);
            BuildSongs(a);
            Profile = BuildVolumeProfile();
            EditorUtility.SetDirty(a);
            AssetDatabase.SaveAssets();
            Assets = a;
            return a;
        }

        private static PanelSettings BuildPanelSettings()
        {
            var tss = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "/UI/SonorityTheme.tss");
            if (tss == null) Debug.LogError("[Sonority] Theme style sheet not found");
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = tss;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            ps.sortingOrder = 10;
            return Save(ps, GenPath("", "Demo Panel Settings.asset"));
        }

        private static Material BuildLitTemplate()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader);
            m.SetColor("_BaseColor", new Color(0.1f, 0.08f, 0.2f));
            m.SetColor("_EmissionColor", Color.black);
            m.SetFloat("_Smoothness", 0.6f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var saved = Save(m, GenPath("Materials", "Lit Emissive Template.mat"));
            saved.EnableKeyword("_EMISSION");
            return saved;
        }

        /// <summary>A saved URP Lit material.</summary>
        public static Material Mat(string name, Color baseColor, Color emission, float smoothness = 0.5f, float metallic = 0f)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (emission.maxColorComponent > 0f)
            {
                m.SetColor("_EmissionColor", emission);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            var saved = Save(m, GenPath("Materials", name + ".mat"));
            if (emission.maxColorComponent > 0f) saved.EnableKeyword("_EMISSION");
            return saved;
        }

        private static SoundBus Bus(string name, SoundBus parent, float volume)
        {
            var b = ScriptableObject.CreateInstance<SoundBus>();
            var saved = Save(b, GenPath("Buses", name + ".asset"));
            Set(saved, "parent", parent);
            Set(saved, "volume", volume);
            return saved;
        }

        private static void BuildBuses(DemoAssets a)
        {
            a.master = Bus("Master", null, 1f);
            a.music = Bus("Music", a.master, 0.8f);
            a.sfx = Bus("SFX", a.master, 1f);
            a.ui = Bus("UI", a.master, 0.7f);
            a.ambience = Bus("Ambience", a.master, 0.8f);
            a.voice = Bus("Voice", a.master, 1f);
            a.voice.DuckingRules.Clear();
            a.voice.DuckingRules.Add(new DuckingRule { target = a.music, duckDb = -15f, attack = 0.12f, hold = 0.35f, release = 0.9f });
            a.voice.DuckingRules.Add(new DuckingRule { target = a.ambience, duckDb = -8f, attack = 0.12f, hold = 0.35f, release = 0.9f });
            EditorUtility.SetDirty(a.voice);
        }

        private static void BuildUiSounds(DemoAssets a)
        {
            var hover = Sfxr("UI Hover", SfxrPreset.UiClick, 3, p => { p.volume = 0.18f; p.startFrequency = 0.7f; p.decayTime = 0.08f; });
            var click = Sfxr("UI Click", SfxrPreset.UiClick, 7, p => { p.volume = 0.35f; });
            var confirm = Sfxr("UI Confirm", SfxrPreset.PickupCoin, 12, p => { p.volume = 0.3f; });
            a.uiHover = Event("UI Hover", new Object[] { hover }, e => { e.spatialMode = SoundSpatialMode.TwoD; e.bus = a.ui; e.maxInstances = 2; e.cooldown = 0.04f; e.priority = 30; });
            a.uiClick = Event("UI Click", new Object[] { click }, e => { e.spatialMode = SoundSpatialMode.TwoD; e.bus = a.ui; e.maxInstances = 3; e.priority = 60; e.pitch = new Vector2(0.97f, 1.03f); });
            a.uiConfirm = Event("UI Confirm", new Object[] { confirm }, e => { e.spatialMode = SoundSpatialMode.TwoD; e.bus = a.ui; e.priority = 70; });
        }

        private static GameObject BuildSoundManagerPrefab(DemoAssets a)
        {
            var go = new GameObject("Sonority Sound Manager");
            var m = go.AddComponent<SoundManager>();
            Set(m, "maxVoices", 32);
            Set(m, "masterBus", a.master);
            Set(m, "defaultBus", a.sfx);
            Set(m, "uiBus", a.ui);
            Set(m, "buses", new List<object> { a.master, a.music, a.sfx, a.ui, a.ambience, a.voice });
            Set(m, "persistAcrossScenes", true);
            Set(m, "raiseSoundNotifications", true);
            var path = GenPath("", "Sonority Sound Manager.prefab");
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static void BuildSynths(DemoAssets a)
        {
            var sf2 = AssetDatabase.LoadAssetAtPath<SoundFontAsset>(SoundFontPath);
            if (sf2 == null) Debug.LogWarning("[Sonority] Sonority GM.sf2 not found; the SoundFont synth will use the procedural bank.");

            var soundFont = ScriptableObject.CreateInstance<SoundFontSynthesizerAsset>();
            soundFont.soundFont = sf2;
            soundFont = Save(soundFont, GenPath("Synths", "SoundFont GM.asset"));

            var dx7 = Save(ScriptableObject.CreateInstance<DX7SynthesizerAsset>(), GenPath("Synths", "DX7 FM (GM).asset"));
            var dx7Play = ScriptableObject.CreateInstance<DX7SynthesizerAsset>();
            dx7Play.generalMidiMapping = false;
            dx7Play = Save(dx7Play, GenPath("Synths", "DX7 FM (Patches).asset"));

            var mt32 = ScriptableObject.CreateInstance<MT32SynthesizerAsset>();
            mt32.channelMapping = MT32ChannelMapping.Alternate;
            mt32.translateGmPrograms = true;
            mt32.powerUpMessage = "Sonority Jukebox";
            mt32 = Save(mt32, GenPath("Synths", "MT-32 LA (GM).asset"));
            var mt32Play = ScriptableObject.CreateInstance<MT32SynthesizerAsset>();
            mt32Play.powerUpMessage = "Sonority LA Synth";
            mt32Play = Save(mt32Play, GenPath("Synths", "MT-32 LA (Native).asset"));

            var opl3 = Save(ScriptableObject.CreateInstance<OPLSynthesizerAsset>(), GenPath("Synths", "OPL3 FM.asset"));
            var opl2 = ScriptableObject.CreateInstance<OPLSynthesizerAsset>();
            opl2.chipMode = OPLChipMode.OPL2;
            opl2 = Save(opl2, GenPath("Synths", "OPL2 FM (AdLib).asset"));

            var chip = Save(ScriptableObject.CreateInstance<ChipSynthesizerAsset>(), GenPath("Synths", "Chip PSG (GM).asset"));
            var chipPlay = ScriptableObject.CreateInstance<ChipSynthesizerAsset>();
            chipPlay.useGmProgramMap = false;
            chipPlay = Save(chipPlay, GenPath("Synths", "Chip PSG (Instruments).asset"));

            var sine = Save(ScriptableObject.CreateInstance<SineSynthesizerAsset>(), GenPath("Synths", "Sine.asset"));

            a.synths = new List<DemoSynth>
            {
                new DemoSynth { label = "SoundFont", description = "SoundFont 2 sampler playing the procedural Sonority GM bank (128 programs + drum kits).", gmAsset = soundFont, playAsset = soundFont, accent = new Color32(0x5E, 0xF0, 0xA8, 0xFF) },
                new DemoSynth { label = "DX7", description = "DX7-compatible 6-operator FM with original Sonority FM banks.", gmAsset = dx7, playAsset = dx7Play, accent = new Color32(0xFF, 0xB5, 0x47, 0xFF) },
                new DemoSynth { label = "MT-32", description = "MT-32-style LA synthesis: PCM attacks + synth partials, 32-partial limit, reverb.", gmAsset = mt32, playAsset = mt32Play, accent = new Color32(0xFF, 0x8A, 0x3D, 0xFF) },
                new DemoSynth { label = "OPL3", description = "OPL3 FM (Sound Blaster 16): 18 channels, 8 waveforms, stereo.", gmAsset = opl3, playAsset = opl3, accent = new Color32(0x4C, 0xD8, 0xFF, 0xFF) },
                new DemoSynth { label = "OPL2", description = "OPL2 FM (AdLib): 9 channels, 4 waveforms, mono.", gmAsset = opl2, playAsset = opl2, accent = new Color32(0x6B, 0xA8, 0xFF, 0xFF) },
                new DemoSynth { label = "Chip", description = "Chiptune PSG: pulse, triangle, noise and wavetable voices with frame macros.", gmAsset = chip, playAsset = chipPlay, accent = new Color32(0xFF, 0x6F, 0xB5, 0xFF) },
                new DemoSynth { label = "Sine", description = "The reference sine synthesizer: the simplest possible ISynthesizer.", gmAsset = sine, playAsset = sine, accent = new Color32(0xA7, 0x8B, 0xFA, 0xFF) },
            };
        }

        private static void BuildSongs(DemoAssets a)
        {
            a.songs = new List<DemoSong>();
            foreach (var r in DemoSongs.Library)
            {
                var asset = MidiFileAsset.Create(r.Build(), r.Title);
                asset = Save(asset, GenPath("Songs", r.Title + ".asset"));
                a.songs.Add(new DemoSong { title = r.Title, style = r.Style, midi = asset, recommendedSynth = a.FindSynth(r.Synth) });
            }
            // Pieces from the adaptive-music demos (if present).
            var extra = new (string file, string title, string style)[]
            {
                ("Overworld/Overworld.mid", "Wide Fields", "Adaptive overworld theme, D major, 120 bpm (layered)"),
                ("Overworld/Battle.mid", "Wide Fields (Battle)", "The battle variant in D minor, same layers"),
                ("Town/Harbour.mid", "Harbour", "Interactive town cue with hooks, 100 bpm"),
                ("Town/Tavern.mid", "Tavern", "Interactive town cue: the bard part is a hook"),
                ("Dungeon/Dungeon.mid", "Dungeon", "Layered dungeon piece with a tension layer"),
            };
            foreach (var (file, title, style) in extra)
            {
                var midi = AssetDatabase.LoadAssetAtPath<MidiFileAsset>(Root + "/Music/" + file);
                if (midi != null) a.songs.Add(new DemoSong { title = title, style = style, midi = midi, recommendedSynth = a.FindSynth("SoundFont") });
            }
        }

        private static VolumeProfile BuildVolumeProfile()
        {
            var path = GenPath("", "Demo Post Processing.asset");
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            foreach (var c in profile.components.ToArray())
            {
                profile.components.Remove(c);
                Object.DestroyImmediate(c, true);
            }
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(1.35f);
            bloom.threshold.Override(0.8f);
            bloom.scatter.Override(0.72f);
            bloom.highQualityFiltering.Override(true);
            var tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.34f);
            vig.smoothness.Override(0.5f);
            vig.color.Override(new Color(0.05f, 0.02f, 0.12f));
            var ca = profile.Add<ColorAdjustments>(true);
            ca.contrast.Override(10f);
            ca.saturation.Override(12f);
            ca.postExposure.Override(0.15f);
            ca.colorFilter.Override(Color.white);
            ca.hueShift.overrideState = false;
            foreach (var c in profile.components)
            {
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
            }
            EditorUtility.SetDirty(profile);
            return profile;
        }
    }
}
