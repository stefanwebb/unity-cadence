// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Synths.DX7;
using StefanWebb.Cadence.Synthesis;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Configures a <see cref="DX7Synthesizer"/>: a DX7-compatible 6-operator FM synth, 16-part
    /// multitimbral. Reference it from a MIDI player or music system like any other
    /// <see cref="SynthesizerAsset"/>.
    /// <para>
    /// Live patch editing from game code: call <see cref="QueueOperatorParameter"/>,
    /// <see cref="QueueParameter"/> or <see cref="QueuePatch"/> on this asset to edit every synth
    /// created from it, or cast a player's synthesizer to <see cref="DX7Synthesizer"/> to edit just
    /// that one. Edits are queued lock-free and applied on the audio thread.
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/DX7 FM", fileName = "DX7 FM Synth", order = 20)]
    public sealed class DX7SynthesizerAsset : SynthesizerAsset
    {
        /// <summary>Voice banks (.syx files with DX7 32-voice bulk dumps). Empty = the built-in Cadence FM banks. When set, programs select from these banks even with <see cref="generalMidiMapping"/> on.</summary>
        [Tooltip("DX7 voice banks (.syx 32-voice bulk dumps). Programs 0-31 play the first bank, 32-63 the second, and so on. Leave empty to use the built-in Cadence FM 1 and 2 banks.")]
        public List<SysExAsset> banks = new List<SysExAsset>();

        /// <summary>
        /// Play channel 10 as an FM drum kit and, while no user banks are in use, map General MIDI program numbers to
        /// the closest built-in patch. If <see cref="banks"/> contains DX7 voice data (or the synth receives a 32-voice
        /// bulk dump) melodic programs select from those banks by number instead, so your banks are always heard.
        /// See <see cref="DX7Synthesizer.GeneralMidiMapping"/>.
        /// </summary>
        [Tooltip("Channel 10 plays an FM drum kit, and while no banks are assigned above (and no bulk dump was received) GM program numbers map to the closest built-in patch. " +
                 "With banks assigned, programs select from your banks by number (0-31 first bank, 32-63 second...). Turn off to also play channel 10 melodically.")]
        public bool generalMidiMapping = true;

        /// <summary>Program selected on each MIDI channel at start and after a reset (index = channel 0–15).</summary>
        [Tooltip("Program selected on each MIDI channel (1-16) at start and after a reset.")]
        public int[] initialPrograms = new int[16];

        /// <summary>Maximum voices a single channel may use.</summary>
        [Range(1, 64), Tooltip("Maximum simultaneous notes per MIDI channel.")]
        public int polyphonyPerChannel = 16;

        /// <summary>Total voices shared by all channels.</summary>
        [Range(1, 256), Tooltip("Total voice pool shared by all channels. Oldest/released notes are stolen when it runs out.")]
        public int maxVoices = 64;

        /// <summary>Emulate the original's lo-fi 12-bit DAC, output filter and noise floor.</summary>
        [Tooltip("Emulate the DX7's lo-fi output: 12-bit floating-point DAC, gentle output low-pass and a faint noise floor.")]
        public bool vintageMode;

        /// <summary>Output gain.</summary>
        [Range(0f, 4f), Tooltip("Output gain of the synth.")]
        public float masterVolume = 1f;

        private readonly List<WeakReference<DX7Synthesizer>> _instances = new List<WeakReference<DX7Synthesizer>>();

        /// <summary>
        /// Decodes <see cref="banks"/> into <see cref="DX7Bank"/>s (all bulk dumps and single-voice
        /// dumps found in the files). Returns the built-in banks if there are none.
        /// </summary>
        public List<DX7Bank> LoadBanks() => LoadBanks(banks);

        /// <summary>Decodes DX7 banks from SysEx assets; returns the built-in banks if none are found.</summary>
        public static List<DX7Bank> LoadBanks(IEnumerable<SysExAsset> assets)
        {
            var result = DecodeBanks(assets);
            if (result.Count == 0) result.AddRange(DX7BuiltInBanks.CreateAll());
            return result;
        }

        /// <summary>Decodes DX7 banks from SysEx assets (warning about files without voice data); empty if none are found.</summary>
        private static List<DX7Bank> DecodeBanks(IEnumerable<SysExAsset> assets)
        {
            var result = new List<DX7Bank>();
            if (assets != null)
            {
                foreach (var a in assets)
                {
                    if (a == null) continue;
                    var found = DX7Bank.LoadAll(a.Bytes, a.name);
                    if (found.Count == 0) Debug.LogWarning($"[Cadence] '{a.name}' contains no DX7 voice data.", a);
                    result.AddRange(found);
                }
            }
            return result;
        }

        /// <inheritdoc />
        public override ISynthesizer CreateSynthesizer()
        {
            var synth = new DX7Synthesizer(polyphonyPerChannel, maxVoices)
            {
                GeneralMidiMapping = generalMidiMapping,
                VintageMode = vintageMode,
                MasterVolume = masterVolume,
            };
            if (initialPrograms != null)
                for (var i = 0; i < Math.Min(16, initialPrograms.Length); i++)
                    synth.InitialPrograms[i] = Mathf.Clamp(initialPrograms[i], 0, 127);
            if (banks != null && banks.Count > 0)
            {
                // Only real user data counts as user banks (files without voice data keep the built-in banks and GM mapping).
                var user = DecodeBanks(banks);
                if (user.Count > 0) synth.SetBanks(user);
            }
            lock (_instances)
            {
                _instances.RemoveAll(w => !w.TryGetTarget(out _));
                _instances.Add(new WeakReference<DX7Synthesizer>(synth));
            }
            return synth;
        }

        /// <summary>The synths created from this asset that are still alive (allocates a list).</summary>
        public List<DX7Synthesizer> GetLiveInstances()
        {
            var list = new List<DX7Synthesizer>();
            lock (_instances)
            {
                foreach (var w in _instances)
                    if (w.TryGetTarget(out var s)) list.Add(s);
            }
            return list;
        }

        /// <summary>Queues a voice parameter (VCED number 0–155) on a channel of every live synth from this asset. Thread-safe.</summary>
        public void QueueParameter(int channel, int parameter, int value)
        {
            lock (_instances)
                foreach (var w in _instances)
                    if (w.TryGetTarget(out var s)) s.QueueParameter(channel, parameter, value);
        }

        /// <summary>Queues an operator parameter (op 0 = OP1 … 5 = OP6) on a channel of every live synth from this asset. Thread-safe.</summary>
        public void QueueOperatorParameter(int channel, int op, DX7OperatorParam parameter, int value) =>
            QueueParameter(channel, DX7Parameters.OperatorParameter(op, parameter), value);

        /// <summary>Queues a function parameter (64–77) on a channel of every live synth from this asset. Thread-safe.</summary>
        public void QueueFunctionParameter(int channel, int parameter, int value)
        {
            lock (_instances)
                foreach (var w in _instances)
                    if (w.TryGetTarget(out var s)) s.QueueFunctionParameter(channel, parameter, value);
        }

        /// <summary>Queues a whole patch into a channel's edit buffer of every live synth from this asset. Thread-safe.</summary>
        public void QueuePatch(int channel, DX7Patch patch)
        {
            lock (_instances)
                foreach (var w in _instances)
                    if (w.TryGetTarget(out var s)) s.QueuePatch(channel, patch);
        }

        private void OnValidate()
        {
            if (initialPrograms == null || initialPrograms.Length != 16)
            {
                var old = initialPrograms ?? Array.Empty<int>();
                initialPrograms = new int[16];
                Array.Copy(old, initialPrograms, Math.Min(16, old.Length));
            }
            for (var i = 0; i < 16; i++) initialPrograms[i] = Mathf.Clamp(initialPrograms[i], 0, 127);
            maxVoices = Mathf.Max(maxVoices, 1);
        }
    }
}
