// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.LA;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Creates an LA-like synthesizer (<see cref="LASynthesizer"/>). Assign it to a MIDI
    /// player to play music written for the MT-32 (it accepts MT-32-format SysEx); add the game's setup file(s) to
    /// <see cref="startupSysEx"/> and they are sent after every reset, as the game would at start-up.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/LA-like", fileName = "LA-like Synth", order = 30)]
    public sealed class LASynthesizerAsset : SynthesizerAsset
    {
        /// <summary>SysEx files (.syx) sent in order after every reset: custom timbres, patches, rhythm setup, display messages.</summary>
        [Tooltip("SysEx files (.syx) sent in order after every reset, like a game's MT-32 initialisation: custom timbres, patches, rhythm setup, reverb and display messages.")]
        public List<SysExAsset> startupSysEx = new List<SysExAsset>();

        /// <summary>Which MIDI channels the parts listen on.</summary>
        [Tooltip("Standard: parts 1–8 on MIDI channels 2–9, rhythm on 10 (MT-32 default). Alternate: parts 1–8 on channels 1–8, rhythm on 10.")]
        public LAChannelMapping channelMapping = LAChannelMapping.Standard;

        /// <summary>Enforce the 32-partial limit with partial reserve (authentic note dropping) or lift it.</summary>
        [Tooltip("Enforce the 32-partial limit with partial reserve and note stealing, so dense music drops notes like the real unit. Untick to lift the limit to 256 partials.")]
        public bool partialLimit = true;

        /// <summary>Reverb mode at reset (games usually set their own with SysEx).</summary>
        [Header("Defaults at reset")]
        [Tooltip("Reverb mode at reset; MT-32 music usually sets its own via SysEx.")]
        public LAReverbMode reverbMode = LAReverbMode.Room;

        /// <summary>Reverb time 0–7 at reset.</summary>
        [Range(0, 7)] public int reverbTime = 5;

        /// <summary>Reverb level 0–7 at reset (0 = off).</summary>
        [Range(0, 7)] public int reverbLevel = 3;

        /// <summary>Master volume 0–100 at reset (system area; SysEx can change it).</summary>
        [Range(0, 100)] [Tooltip("Master volume (system area) at reset. Music SysEx may change it.")]
        public int masterVolume = 100;

        /// <summary>Linear output gain applied after the synth (not visible to SysEx).</summary>
        [Header("Output")]
        [Range(0f, 2f)] [Tooltip("Linear output gain applied after the synthesizer.")]
        public float outputGain = 1f;

        /// <summary>Text shown on the LCD after a reset (max 20 characters).</summary>
        [Tooltip("Text shown on the LCD after a reset (max 20 characters).")]
        public string powerUpMessage = LALcd.DefaultPowerUpMessage;

        /// <summary>SysEx device ID (16 = 0x10, the MT-32 default).</summary>
        [Header("Compatibility")]
        [Range(0, 127)] [Tooltip("SysEx device ID the unit answers to. 16 (0x10) is the MT-32 default.")]
        public int deviceId = LAAddress.DefaultDeviceId;

        /// <summary>Accept MT-32 SysEx for any device ID.</summary>
        [Tooltip("Accept MT-32 SysEx addressed to any device ID.")]
        public bool acceptAnyDeviceId;

        /// <summary>Use the General MIDI pan direction for CC 10 (0 = left) instead of the MT-32's (0 = right).</summary>
        [Tooltip("Use the General MIDI direction for CC 10 (0 = left). The original MT-32 maps CC 10 straight onto its panpot, where 0 is right.")]
        public bool gmPanDirection;

        /// <summary>Translate General MIDI program numbers to the closest LA presets (for playing GM files).</summary>
        [Tooltip("Treat program changes as General MIDI programs and translate them to the closest preset. Useful for GM files (with the Alternate channel mapping); leave off for MT-32 music.")]
        public bool translateGmPrograms;

        /// <summary>Ignore GM/GS/XG reset and universal master volume SysEx, as the original MT-32 does.</summary>
        [Tooltip("Ignore GM/GS/XG resets and universal master volume SysEx like the original MT-32, so a player's 'GM System On' cannot wipe uploaded timbres.")]
        public bool ignoreUniversalSysEx = true;

        [NonSerialized] private readonly List<WeakReference<LASynthesizer>> _instances = new List<WeakReference<LASynthesizer>>();

        /// <inheritdoc />
        public override ISynthesizer CreateSynthesizer() => CreateLA();

        /// <summary>Creates a new, uninitialised <see cref="LASynthesizer"/> configured from this asset.</summary>
        public LASynthesizer CreateLA()
        {
            LASynthesizer.WarmUp(); // generate the PCM bank here on the main thread, not in Initialize on the audio thread
            var s = new LASynthesizer
            {
                PartialLimitEnabled = partialLimit,
                ChannelMapping = channelMapping,
                DefaultReverbMode = reverbMode,
                DefaultReverbTime = reverbTime,
                DefaultReverbLevel = reverbLevel,
                DefaultMasterLevel = masterVolume,
                MasterVolume = outputGain,
                PowerUpMessage = powerUpMessage,
                DeviceId = (byte)Mathf.Clamp(deviceId, 0, 127),
                AcceptAnyDeviceId = acceptAnyDeviceId,
                GmPanDirection = gmPanDirection,
                TranslateGmPrograms = translateGmPrograms,
                IgnoreUniversalSysEx = ignoreUniversalSysEx,
            };
            if (startupSysEx != null)
                foreach (var asset in startupSysEx)
                    if (asset != null) s.StartupMessages.AddRange(asset.GetMessages());

            lock (_instances)
            {
                _instances.RemoveAll(w => !w.TryGetTarget(out _));
                _instances.Add(new WeakReference<LASynthesizer>(s));
            }
            return s;
        }

        /// <summary>
        /// The most recently created instance that has been initialised and is still alive (e.g. playing
        /// in a <c>SynthesizerSource</c>), for editor displays and debugging. Main thread.
        /// </summary>
        public bool TryGetRunningInstance(out LASynthesizer synth)
        {
            lock (_instances)
            {
                for (var i = _instances.Count - 1; i >= 0; i--)
                {
                    if (!_instances[i].TryGetTarget(out var s)) { _instances.RemoveAt(i); continue; }
                    if (s.SampleRate > 0) { synth = s; return true; }
                }
            }
            synth = null;
            return false;
        }

        /// <summary>Forgets created instances (they keep running; they are just no longer tracked).</summary>
        public void ClearInstanceTracking()
        {
            lock (_instances) _instances.Clear();
        }
    }
}
