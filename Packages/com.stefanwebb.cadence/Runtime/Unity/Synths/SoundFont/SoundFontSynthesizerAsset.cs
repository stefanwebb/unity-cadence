// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Threading.Tasks;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Creates a <see cref="SoundFontSynthesizer"/>: a General MIDI / GS wavetable sampler. Leave
    /// <see cref="soundFont"/> empty to use the built-in procedural "Cadence GM" bank (generated once per
    /// session in about a second and cached), or assign any imported .sf2.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/SoundFont Sampler", fileName = "SoundFont Sampler", order = 0)]
    public sealed class SoundFontSynthesizerAsset : SynthesizerAsset
    {
        /// <summary>The bank to play. Null uses the built-in procedural General MIDI bank.</summary>
        [Tooltip("The SoundFont (.sf2) to play. Leave empty to use the built-in procedural General MIDI bank.")]
        public SoundFontAsset soundFont;

        /// <summary>Optional second bank searched for programs the first one lacks (e.g. a small custom bank over a GM bank).</summary>
        [Tooltip("Optional fallback bank for programs the main bank does not contain. Leave empty for none.")]
        public SoundFontAsset fallbackSoundFont;

        /// <summary>When true and no fallback is assigned, the procedural GM bank fills in missing programs.</summary>
        [Tooltip("If the main bank lacks a program (and no fallback is set), use the built-in procedural General MIDI bank.")]
        public bool proceduralGmFallback;

        /// <summary>Maximum simultaneous voices.</summary>
        [Range(8, 256), Tooltip("Maximum simultaneous voices. Quiet and released voices are stolen first.")]
        public int polyphony = SoundFontSynthesizer.DefaultPolyphony;

        /// <summary>Sample interpolation quality.</summary>
        [Tooltip("Hermite sounds best; Linear is cheaper; None gives a gritty lo-fi character.")]
        public SampleInterpolation interpolation = SampleInterpolation.Hermite;

        /// <summary>Reverb bus output level.</summary>
        [Range(0f, 2f), Tooltip("Reverb bus level (0 disables the reverb).")]
        public float reverbLevel = 0.6f;

        /// <summary>Reverb room size (tail length).</summary>
        [Range(0f, 1f), Tooltip("Reverb room size: larger values give longer tails.")]
        public float reverbRoomSize = 0.65f;

        /// <summary>Reverb high-frequency damping.</summary>
        [Range(0f, 1f), Tooltip("High-frequency damping of the reverb tail.")]
        public float reverbDamping = 0.45f;

        /// <summary>Chorus bus output level.</summary>
        [Range(0f, 3f), Tooltip("Chorus bus level (0 disables the chorus).")]
        public float chorusLevel = 1.2f;

        /// <summary>Overall output gain.</summary>
        [Range(0f, 2f), Tooltip("Overall output volume.")]
        public float masterVolume = 1f;

        /// <summary>
        /// Returns the main bank (the procedural GM bank if none is assigned or it fails to parse, with an error logged).
        /// Main thread.
        /// </summary>
        public SoundFontFile GetSoundFont()
        {
            if (soundFont == null) return ProceduralGeneralMidiBank.Shared;
            if (soundFont.TryGetSoundFont(out var sf, out var error)) return sf;
            Debug.LogError($"[Cadence] SoundFont '{soundFont.name}' could not be parsed ({error}); using the procedural General MIDI bank instead.", this);
            return ProceduralGeneralMidiBank.Shared;
        }

        /// <inheritdoc />
        public override ISynthesizer CreateSynthesizer()
        {
            var main = GetSoundFont();
            SoundFontFile fallback = null;
            if (fallbackSoundFont != null)
            {
                if (fallbackSoundFont.TryGetSoundFont(out var fb, out var error)) fallback = fb;
                else Debug.LogWarning($"[Cadence] Fallback SoundFont '{fallbackSoundFont.name}' could not be parsed ({error}); ignoring it.", this);
            }
            else if (proceduralGmFallback && soundFont != null) fallback = ProceduralGeneralMidiBank.Shared;

            var banks = fallback != null && fallback != main ? new[] { main, fallback } : new[] { main };
            return Configure(new SoundFontSynthesizer(banks, Mathf.Max(1, polyphony)));
        }

        /// <summary>Applies this asset's settings (interpolation, effects, volume) to a synthesizer.</summary>
        public SoundFontSynthesizer Configure(SoundFontSynthesizer synth)
        {
            synth.Interpolation = interpolation;
            synth.ReverbLevel = reverbLevel;
            synth.ReverbRoomSize = reverbRoomSize;
            synth.ReverbDamping = reverbDamping;
            synth.ChorusLevel = chorusLevel;
            synth.MasterVolume = masterVolume;
            return synth;
        }

        /// <summary>
        /// Parses the bank(s) and builds playback data ahead of time so the first <see cref="CreateSynthesizer"/>
        /// is instant. Main thread; see <see cref="PreloadProceduralBankAsync"/> for a background alternative.
        /// </summary>
        public void Preload()
        {
            GetSoundFont().Prepare();
            if (fallbackSoundFont != null) fallbackSoundFont.Preload();
        }

        /// <summary>
        /// Generates the procedural General MIDI bank on a worker thread (about a second of CPU), so that it is
        /// ready before music starts. Safe to call repeatedly.
        /// </summary>
        public static Task PreloadProceduralBankAsync() =>
            ProceduralGeneralMidiBank.IsSharedCreated ? Task.CompletedTask : Task.Run(() => ProceduralGeneralMidiBank.Shared.Prepare());
    }
}
