// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Synths.Chip;
using StefanWebb.Cadence.Synthesis;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Creates a <see cref="ChipSynthesizer"/>: a chiptune programmable sound generator with pulse, triangle,
    /// noise and wavetable channels and tracker-style instruments. The instrument list, GM program map
    /// and drum kit are edited in the Inspector and default to the built-in "Cadence Chip" set.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/Chiptune PSG", fileName = "Chiptune Synth", order = 60)]
    public sealed class ChipSynthesizerAsset : SynthesizerAsset
    {
        [Header("Output")]
        [Tooltip("Authentic: raw aliasing oscillators, 4-bit volume, hardware pitch steps, NES mixer. Clean: band-limited oscillators, smooth volume.")]
        public ChipOutputMode mode = ChipOutputMode.Authentic;

        [Tooltip("Console-style analogue output filter applied to the mix.")]
        public ChipOutputFilter outputFilter = ChipOutputFilter.Famicom;

        [Tooltip("Authentic mode: mix through the NES APU's non-linear DAC curves.")]
        public bool nonLinearMixer = true;

        [Tooltip("Authentic mode: quantise pitches to what the hardware timers can produce.")]
        public bool quantizePitch = true;

        [Header("Voices")]
        [Tooltip("Authentic mode: limit simultaneous voices per channel type, like a real chip (oldest voice of a type is stolen).")]
        public bool limitVoices;

        [Tooltip("Per-channel-type limits used when Limit Voices is on (NES: 2 pulse, 1 triangle, 1 noise; plus 1 Game Boy-style wave).")]
        public ChipVoiceLimits voiceLimits = new ChipVoiceLimits();

        [Tooltip("Size of the voice pool: the polyphony ceiling in clean mode.")]
        [Range(4, 128)] public int maxVoices = 64;

        [Tooltip("Macro tick rate in Hz (60 = NTSC frame rate, 50 = PAL).")]
        [Range(10f, 240f)] public float macroTickRate = 60f;

        [Tooltip("Bank 0 programs go through the GM program map. Off (or bank MSB >= 1): program N plays instrument N.")]
        public bool useGmProgramMap = true;

        [Tooltip("Peak depth in cents of the mod-wheel vibrato.")]
        [Range(0f, 200f)] public float modWheelVibratoCents = 50f;

        [Tooltip("Linear output gain.")]
        [Range(0f, 2f)] public float masterVolume = 1f;

        [Header("Instruments")]
        [Tooltip("Melodic instruments. Empty = the built-in Cadence Chip instruments (the program map and drum kit below still apply).")]
        public List<ChipInstrument> instruments = ChipBuiltInBank.CreateInstruments();

        [Tooltip("For each GM program 0-127, the index of the instrument to play.")]
        public int[] programMap = ChipBuiltInBank.CreateGmProgramMap();

        [Tooltip("Drum kit for percussion channels (MIDI channel 10).")]
        public ChipDrumKit drumKit = ChipBuiltInBank.CreateDrumKit();

        /// <summary>Replaces the instruments, program map and drum kit with the built-in "Cadence Chip" set.</summary>
        public void ResetToBuiltIn()
        {
            var set = ChipBuiltInBank.Create();
            instruments = set.Instruments;
            programMap = set.ProgramMap;
            drumKit = set.DrumKit;
        }

        /// <summary>
        /// A deep copy of the instruments, program map and drum kit as a <see cref="ChipInstrumentSet"/>, so later
        /// Inspector edits do not touch a running synth. If the instrument list is empty the built-in melodic
        /// instruments are used, but this asset's program map (indices into the built-in instruments then) and drum
        /// kit are kept (each falls back to the built-in one only if missing: a null kit, or with no instruments a null or
        /// wrong-length map).
        /// </summary>
        public ChipInstrumentSet BuildInstrumentSet()
        {
            var useBuiltIn = instruments == null || instruments.Count == 0;
            var set = new ChipInstrumentSet
            {
                Name = name,
                Instruments = useBuiltIn ? ChipBuiltInBank.CreateInstruments() : instruments,
                ProgramMap = useBuiltIn && (programMap == null || programMap.Length != ChipInstrumentSet.ProgramCount)
                    ? ChipBuiltInBank.CreateGmProgramMap()
                    : programMap,
                DrumKit = drumKit ?? ChipBuiltInBank.CreateDrumKit(),
            }.Clone();
            set.Sanitize();
            return set;
        }

        /// <summary>Copies this asset's output and voice settings onto a synth.</summary>
        public void ApplySettings(ChipSynthesizer synth)
        {
            synth.OutputMode = mode;
            synth.OutputFilter = outputFilter;
            synth.NonLinearMixer = nonLinearMixer;
            synth.QuantizePitch = quantizePitch;
            synth.LimitVoices = limitVoices;
            synth.VoiceLimits = (voiceLimits ?? new ChipVoiceLimits()).Clone();
            synth.MacroTickRate = macroTickRate;
            synth.UseGmProgramMap = useGmProgramMap;
            synth.ModWheelVibratoCents = modWheelVibratoCents;
            synth.MasterVolume = masterVolume;
        }

        /// <summary>Creates a new, uninitialized <see cref="ChipSynthesizer"/> configured from this asset.</summary>
        public ChipSynthesizer CreateChipSynthesizer()
        {
            var synth = new ChipSynthesizer(BuildInstrumentSet(), maxVoices);
            ApplySettings(synth);
            return synth;
        }

        /// <inheritdoc />
        public override ISynthesizer CreateSynthesizer() => CreateChipSynthesizer();

        private void OnValidate()
        {
            if (instruments == null) instruments = new List<ChipInstrument>();
            if (programMap == null || programMap.Length != ChipInstrumentSet.ProgramCount)
            {
                var map = ChipBuiltInBank.CreateGmProgramMap();
                if (programMap != null) for (var i = 0; i < Mathf.Min(map.Length, programMap.Length); i++) map[i] = programMap[i];
                programMap = map;
            }
            if (drumKit == null) drumKit = ChipBuiltInBank.CreateDrumKit();
            if (voiceLimits == null) voiceLimits = new ChipVoiceLimits();
        }
    }
}
