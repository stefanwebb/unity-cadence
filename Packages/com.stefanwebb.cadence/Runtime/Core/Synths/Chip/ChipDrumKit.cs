// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Synths.Chip
{
    /// <summary>Maps one MIDI key on the percussion channel to a drum sound (plus an optional layered second sound).</summary>
    [Serializable]
    public sealed class ChipDrumKey
    {
        /// <summary>MIDI key 0–127 (GM percussion keys are 35–81).</summary>
        public int Key = 36;

        /// <summary>Index into <see cref="ChipDrumKit.Sounds"/>, or −1 for silence.</summary>
        public int Sound;

        /// <summary>The note the sound is played at (pitches toms, selects the noise period).</summary>
        public int Note = 60;

        /// <summary>Optional second sound played together with the first (e.g. noise + triangle snare), or −1.</summary>
        public int Layer = -1;

        /// <summary>The note the layered sound is played at.</summary>
        public int LayerNote = 60;

        /// <summary>Stereo position −1..+1 added to the channel pan (spreads toms, hats).</summary>
        public float Pan;

        /// <summary>Gain multiplier for this key.</summary>
        public float Gain = 1f;

        /// <summary>Creates a key mapping that plays nothing.</summary>
        public ChipDrumKey() { }

        /// <summary>Creates a key mapping.</summary>
        public ChipDrumKey(int key, int sound, int note, int layer = -1, int layerNote = 60, float pan = 0f, float gain = 1f)
        {
            Key = key; Sound = sound; Note = note; Layer = layer; LayerNote = layerNote; Pan = pan; Gain = gain;
        }

        /// <summary>A copy.</summary>
        public ChipDrumKey Clone() => (ChipDrumKey)MemberwiseClone();
    }

    /// <summary>A drum kit for the MIDI percussion channel: a list of drum sounds and a key map that plays them.</summary>
    [Serializable]
    public sealed class ChipDrumKit
    {
        /// <summary>Display name.</summary>
        public string Name = "Drum Kit";

        /// <summary>The drum sounds (usually noise and triangle instruments with short volume envelopes).</summary>
        public List<ChipInstrument> Sounds = new List<ChipInstrument>();

        /// <summary>The key map. Keys not listed are silent.</summary>
        public List<ChipDrumKey> Keys = new List<ChipDrumKey>();

        /// <summary>Finds the mapping for a key, or null.</summary>
        public ChipDrumKey Find(int key)
        {
            if (Keys == null) return null;
            for (var i = 0; i < Keys.Count; i++) if (Keys[i] != null && Keys[i].Key == key) return Keys[i];
            return null;
        }

        /// <summary>A deep copy.</summary>
        public ChipDrumKit Clone()
        {
            var c = new ChipDrumKit { Name = Name };
            if (Sounds != null) foreach (var s in Sounds) c.Sounds.Add(s == null ? new ChipInstrument() : s.Clone());
            if (Keys != null) foreach (var k in Keys) if (k != null) c.Keys.Add(k.Clone());
            return c;
        }
    }
}
