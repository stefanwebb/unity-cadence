// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using StefanWebb.Sound.Synthesis;
using UnityEngine;

namespace StefanWebb.Sound.Munt
{
    /// <summary>
    /// Creates a <see cref="MuntSynthesizer"/>: Munt's ROM-based MT-32 emulation. Assign it to a MIDI player like any
    /// other synthesizer asset. Requires the native libmt32emu library (build it with
    /// <c>Native~/build-libmt32emu.sh</c> / <c>.ps1</c>) and MT-32 or CM-32L ROM images dumped from hardware you own.
    /// <para>
    /// ROM paths may be absolute, or relative to <see cref="Application.streamingAssetsPath"/>. They are resolved on the
    /// main thread in <see cref="CreateSynthesizer"/>. Set the fields from code (e.g. from a settings screen where the
    /// player picks their own ROM files) and rebuild the player to apply them.
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "Sonority/Synthesizers/MT-32 (Munt)", fileName = "MT-32 Munt Synth", order = 31)]
    public sealed class MuntSynthesizerAsset : SynthesizerAsset
    {
        /// <summary>Control ROM image: absolute, or relative to StreamingAssets.</summary>
        [Header("ROM images (not included: dump your own)")]
        [Tooltip("Control ROM image (e.g. MT32_CONTROL.ROM or CM32L_CONTROL.ROM). Absolute path, or relative to the StreamingAssets folder.")]
        public string controlRomPath = "MT32_CONTROL.ROM";

        /// <summary>PCM ROM image: absolute, or relative to StreamingAssets.</summary>
        [Tooltip("PCM ROM image (e.g. MT32_PCM.ROM or CM32L_PCM.ROM). Absolute path, or relative to the StreamingAssets folder.")]
        public string pcmRomPath = "MT32_PCM.ROM";

        /// <summary>Analogue output stage emulation.</summary>
        [Header("Emulation")]
        [Tooltip("Emulation of the analogue output stage. Accurate models the output filter at 48 kHz including the audible aliasing above 16 kHz; Digital Only is cheapest.")]
        public MuntAnalogOutputMode analogOutputMode = MuntAnalogOutputMode.Accurate;

        /// <summary>Wave generator: bit-accurate 16-bit or smoother float.</summary>
        [Tooltip("Bit16s: bit-accurate LA32 model (most authentic, including its noise). Float: simplified, cleaner wave generator.")]
        public MuntRendererType rendererType = MuntRendererType.Bit16s;

        /// <summary>Maximum simultaneous partials (32 on the hardware).</summary>
        [Range(8, 256)]
        [Tooltip("Maximum simultaneous partials. The hardware has 32; raise it to stop dense music dropping notes.")]
        public int partialCount = 32;

        /// <summary>Quality of the resampler from the emulator's native rate to the output rate.</summary>
        [Tooltip("Quality of the resampler that converts the emulator's native rate to Unity's output rate.")]
        public MuntSampleRateConversionQuality sampleRateConversionQuality = MuntSampleRateConversionQuality.Good;

        /// <summary>Enable the emulated reverb's wet output.</summary>
        [Header("Output")]
        [Tooltip("Enable the wet output of the emulated reverb.")]
        public bool reverbEnabled = true;

        /// <summary>Gain of the dry output channels (1 = hardware level).</summary>
        [Range(0f, 4f)]
        [Tooltip("Gain of the dry (non-reverb) output channels. 1 = the hardware's level.")]
        public float outputGain = 1f;

        /// <summary>Gain of the wet reverb channels (1 = hardware level).</summary>
        [Range(0f, 4f)]
        [Tooltip("Gain of the wet reverb output channels. 1 = the hardware's level.")]
        public float reverbGain = 1f;

        /// <summary>Linear gain applied by Sonority after the emulator.</summary>
        [Range(0f, 2f)]
        [Tooltip("Linear gain applied by Sonority after the emulator (not visible to SysEx).")]
        public float volume = 1f;

        /// <summary>SysEx files sent when the synth opens and after every reset.</summary>
        [Header("Startup")]
        [Tooltip("SysEx files (.syx) sent in order when the emulator opens and after every reset, like a game's MT-32 initialisation: custom timbres, patches, rhythm setup, reverb and display messages.")]
        public List<SysExAsset> startupSysEx = new List<SysExAsset>();

        /// <summary>Deliver MIDI through libmt32emu's event queue (recommended).</summary>
        [Header("Advanced")]
        [Tooltip("Deliver MIDI through the emulator's event queue (recommended): it waits while a stolen poly is being aborted and lets zero-length notes sound, like the hardware. Off uses the immediate-play functions, which drop events in those cases.")]
        public bool useMidiQueue = true;

        [NonSerialized] private WeakReference<MuntSynthesizer> _lastCreated;

        /// <summary>The synthesizer most recently created from this asset, if it is still alive (for Inspector status).</summary>
        public MuntSynthesizer LastCreatedSynthesizer =>
            _lastCreated != null && _lastCreated.TryGetTarget(out var s) ? s : null;

        /// <summary>
        /// Resolves a ROM path: empty stays empty, absolute paths are returned as-is, relative paths are combined with
        /// <see cref="Application.streamingAssetsPath"/>. Main thread only.
        /// </summary>
        public static string ResolveRomPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            path = path.Trim();
            try
            {
                return Path.IsPathRooted(path) ? path : Path.Combine(Application.streamingAssetsPath, path);
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        /// <summary>The control ROM path resolved with <see cref="ResolveRomPath"/>.</summary>
        public string ResolvedControlRomPath => ResolveRomPath(controlRomPath);

        /// <summary>The PCM ROM path resolved with <see cref="ResolveRomPath"/>.</summary>
        public string ResolvedPcmRomPath => ResolveRomPath(pcmRomPath);

        /// <summary>Builds the settings a <see cref="MuntSynthesizer"/> is created with. Main thread only.</summary>
        public MuntSettings CreateSettings()
        {
            var sysex = new List<byte[]>();
            if (startupSysEx != null)
                foreach (var s in startupSysEx)
                    if (s != null) sysex.AddRange(s.GetMessages());

            return new MuntSettings
            {
                ControlRomPath = ResolvedControlRomPath,
                PcmRomPath = ResolvedPcmRomPath,
                AnalogOutputMode = analogOutputMode,
                RendererType = rendererType,
                SampleRateConversionQuality = sampleRateConversionQuality,
                PartialCount = partialCount,
                ReverbEnabled = reverbEnabled,
                OutputGain = outputGain,
                ReverbOutputGain = reverbGain,
                MasterVolume = volume,
                UseMidiQueue = useMidiQueue,
                StartupSysEx = sysex.ToArray(),
            };
        }

        /// <inheritdoc />
        /// <remarks>
        /// Logs a warning (once per call) if the native library or a ROM file is missing; the synthesizer is still
        /// returned and renders silence, with the reason in <see cref="MuntSynthesizer.Status"/>.
        /// </remarks>
        public override ISynthesizer CreateSynthesizer()
        {
            var settings = CreateSettings();
            if (!MuntLibrary.TryGetVersion(out _, out var error))
                Debug.LogWarning($"[Sonority] {name}: {error} The MT-32 (Munt) synth will be silent.", this);
            else if (!File.Exists(settings.ControlRomPath) || !File.Exists(settings.PcmRomPath))
                Debug.LogWarning($"[Sonority] {name}: MT-32 ROM file(s) not found (control: '{settings.ControlRomPath}', " +
                                 $"PCM: '{settings.PcmRomPath}'). The MT-32 (Munt) synth will be silent.", this);

            var synth = new MuntSynthesizer(settings);
            _lastCreated = new WeakReference<MuntSynthesizer>(synth);
            return synth;
        }

        private void OnValidate()
        {
            partialCount = Mathf.Clamp(partialCount, 8, 256);
            outputGain = Mathf.Max(0f, outputGain);
            reverbGain = Mathf.Max(0f, reverbGain);
            volume = Mathf.Clamp(volume, 0f, 2f);
        }
    }
}
