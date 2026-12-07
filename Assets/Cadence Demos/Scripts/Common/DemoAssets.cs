// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>A song in the demo library.</summary>
    [Serializable]
    public sealed class DemoSong
    {
        /// <summary>Display title.</summary>
        public string title;
        /// <summary>Style / description line.</summary>
        public string style;
        /// <summary>The MIDI data.</summary>
        public MidiFileAsset midi;
        /// <summary>The synth it was written for (index into <see cref="DemoAssets.synths"/>).</summary>
        public int recommendedSynth;
    }

    /// <summary>A synthesizer choice in the demos.</summary>
    [Serializable]
    public sealed class DemoSynth
    {
        /// <summary>Button label.</summary>
        public string label;
        /// <summary>Longer description.</summary>
        public string description;
        /// <summary>Asset used for General MIDI songs (jukebox).</summary>
        public SynthesizerAsset gmAsset;
        /// <summary>Asset used for direct playing (synth playground; may equal <see cref="gmAsset"/>).</summary>
        public SynthesizerAsset playAsset;
        /// <summary>Accent colour for this engine.</summary>
        public Color accent = Color.white;
    }

    /// <summary>
    /// Shared references for every demo scene (created by the demo scene builder): UI theme, the configured
    /// SoundManager prefab, buses, songs and synthesizer assets.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Demos/Demo Assets", fileName = "Demo Assets")]
    public sealed class DemoAssets : ScriptableObject
    {
        [Header("UI")]
        /// <summary>Panel settings for runtime UI documents.</summary>
        public PanelSettings panelSettings;
        /// <summary>Emissive URP Lit template for runtime-created neon materials.</summary>
        public Material litTemplate;

        [Header("Audio setup")]
        /// <summary>Configured SoundManager prefab instantiated when no manager exists.</summary>
        public GameObject soundManagerPrefab;
        /// <summary>Root bus.</summary>
        public SoundBus master;
        /// <summary>Music bus.</summary>
        public SoundBus music;
        /// <summary>Sound-effects bus.</summary>
        public SoundBus sfx;
        /// <summary>UI bus.</summary>
        public SoundBus ui;
        /// <summary>Ambience bus.</summary>
        public SoundBus ambience;
        /// <summary>Voice / dialogue bus (ducks music).</summary>
        public SoundBus voice;

        [Header("UI sounds")]
        /// <summary>Hover blip.</summary>
        public SoundEvent uiHover;
        /// <summary>Click.</summary>
        public SoundEvent uiClick;
        /// <summary>Confirm / scene change.</summary>
        public SoundEvent uiConfirm;

        [Header("Music")]
        /// <summary>The song library.</summary>
        public List<DemoSong> songs = new List<DemoSong>();
        /// <summary>Synthesizer choices.</summary>
        public List<DemoSynth> synths = new List<DemoSynth>();

        /// <summary>All buses in mixer order.</summary>
        public IEnumerable<SoundBus> Buses
        {
            get
            {
                yield return master;
                yield return music;
                yield return sfx;
                yield return ui;
                yield return ambience;
                yield return voice;
            }
        }

        /// <summary>Finds a song by title (or null).</summary>
        public DemoSong FindSong(string title)
        {
            foreach (var s in songs) if (s != null && s.title == title) return s;
            return null;
        }

        /// <summary>Index of a synth by label (or -1).</summary>
        public int FindSynth(string label)
        {
            for (var i = 0; i < synths.Count; i++) if (synths[i] != null && synths[i].label == label) return i;
            return -1;
        }
    }
}
