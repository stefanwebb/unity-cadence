// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Sound;
using StefanWebb.Sound.Sfxr;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// The live sfxr generator panel: preset buttons, randomize / mutate, a few editable parameters and the
    /// rendered waveform. Sounds are generated at runtime into a <see cref="SfxrClipAsset"/> and played
    /// through the SoundManager (2D on the SFX bus, or in 3D next to the player).
    /// </summary>
    public sealed class SfxrLab
    {
        private readonly SfxrClipAsset _lab;
        private readonly WaveformView _wave;
        private readonly Label _info;
        private readonly Label _code;
        private readonly SoundBus _bus;
        private readonly Func<Vector3> _worldPos;
        private readonly List<(SfxrParamId id, Slider slider)> _sliders = new List<(SfxrParamId, Slider)>();
        private int _seed = 1;
        private SfxrPreset _preset = SfxrPreset.PickupCoin;
        private bool _syncing;
        private float _lastAutoPlay;
        private SoundHandle _handle;
        private float _playStart = -1f;

        /// <summary>The panel element.</summary>
        public VisualElement Panel { get; }

        /// <summary>Generations so far.</summary>
        public int Count { get; private set; }

        private static readonly SfxrParamId[] Editable =
        {
            SfxrParamId.StartFrequency, SfxrParamId.Slide, SfxrParamId.SustainTime, SfxrParamId.DecayTime,
            SfxrParamId.VibratoDepth, SfxrParamId.LowPassCutoff, SfxrParamId.SquareDuty, SfxrParamId.RepeatSpeed,
        };

        /// <summary>Builds the panel.</summary>
        public SfxrLab(SoundBus bus, Func<Vector3> worldPos)
        {
            _bus = bus;
            _worldPos = worldPos;
            _lab = ScriptableObject.CreateInstance<SfxrClipAsset>();
            _lab.name = "Live sfxr";
            _lab.hideFlags = HideFlags.DontSave;

            Panel = DemoUI.Panel("sfxr generator", "Procedural retro sound effects generated live. Pick a category, then mutate or tweak.");
            var presets = DemoUI.Box("sd-wrap");
            for (var i = 0; i < SfxrPresets.Count; i++)
            {
                var p = (SfxrPreset)i;
                presets.Add(DemoUI.Button(SfxrPresets.DisplayName(p), () => Generate(p), "sd-btn--small"));
            }
            Panel.Add(presets);

            _wave = new WaveformView();
            _wave.style.marginTop = 6;
            Panel.Add(_wave);
            _info = DemoUI.Text("", "sd-small", "sd-amber");
            _info.style.marginTop = 3;
            Panel.Add(_info);

            var row = DemoUI.Row();
            row.style.marginTop = 4;
            row.Add(DemoUI.Button("▶ Play", Play, "sd-btn--amber"));
            row.Add(DemoUI.Button("Mutate", Mutate));
            row.Add(DemoUI.Button("Randomize", () => Generate(SfxrPreset.Random)));
            row.Add(DemoUI.Button("Fire in 3D", PlayIn3D));
            Panel.Add(row);

            foreach (var id in Editable)
            {
                var info = SfxrParams.GetInfo(id);
                var captured = id;
                var s = DemoUI.SliderRow(Panel, info.Label, info.Min, info.Max, 0f, v => OnSlider(captured, v),
                    v => SfxrParams.FormatValue(captured, v), info.Tooltip);
                _sliders.Add((id, s));
            }
            _code = DemoUI.Text("", "sd-tiny", "sd-muted");
            _code.style.whiteSpace = WhiteSpace.Normal;
            _code.style.marginTop = 4;
            Panel.Add(_code);

            Generate(SfxrPreset.PickupCoin, play: false);
        }

        /// <summary>Generates a new variation of a preset (and plays it).</summary>
        public void Generate(SfxrPreset preset, bool play = true)
        {
            _preset = preset;
            _seed = (_seed * 1103515245 + 12345) & 0x7FFFFFFF;
            _lab.parameters = SfxrPresets.Create(preset, _seed);
            Rebuild(play);
        }

        /// <summary>Mutates the current sound slightly.</summary>
        public void Mutate()
        {
            _seed++;
            _lab.parameters.Mutate(_seed, 0.08f);
            Rebuild(true);
        }

        private void OnSlider(SfxrParamId id, float v)
        {
            if (_syncing) return;
            _lab.parameters[id] = v;
            _lab.parameters.Validate();
            Rebuild(false);
            if (Time.unscaledTime - _lastAutoPlay > 0.25f)
            {
                _lastAutoPlay = Time.unscaledTime;
                Play();
            }
        }

        private void Rebuild(bool play)
        {
            Count++;
            _lab.Generate();
            _wave.SetSamples(_lab.Samples);
            var p = _lab.parameters;
            _info.text = SfxrPresets.DisplayName(_preset) + "  ·  " + p.waveType + "  ·  " + p.DurationSeconds.ToString("0.00") + " s  ·  seed " + p.seed;
            _code.text = p.ToCompactString();
            _syncing = true;
            foreach (var (id, slider) in _sliders) slider.SetValueWithoutNotify(p[id]);
            _syncing = false;
            if (play) Play();
        }

        /// <summary>Plays the current sound (2D).</summary>
        public void Play()
        {
            if (!SoundManager.HasInstance && SoundManager.Instance == null) return;
            _handle.Stop(0.01f);
            _handle = SoundManager.Instance.PlayClip2D(_lab.Clip, _bus, 0.9f);
            _playStart = Time.unscaledTime;
        }

        /// <summary>Plays the current sound positioned near the player.</summary>
        public void PlayIn3D()
        {
            if (SoundManager.Instance == null) return;
            var pos = _worldPos != null ? _worldPos() : Vector3.zero;
            var offset = UnityEngine.Random.insideUnitCircle * 6f;
            SoundManager.Instance.PlayClip(_lab.Clip, pos + new Vector3(offset.x, 1f, offset.y), _bus);
        }

        /// <summary>Animates the playhead (call every frame).</summary>
        public void Tick()
        {
            if (_playStart < 0f) return;
            var d = Mathf.Max(0.01f, _lab.Duration);
            var t = (Time.unscaledTime - _playStart) / d;
            _wave.Playhead = t <= 1f ? t : -1f;
            if (t > 1f) _playStart = -1f;
            _wave.MarkDirtyRepaint();
        }
    }
}
