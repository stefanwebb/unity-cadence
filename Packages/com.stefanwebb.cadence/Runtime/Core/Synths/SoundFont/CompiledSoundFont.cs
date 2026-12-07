// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>Decoded modulator source kinds, so voices never decode SFModulator bits at run time.</summary>
    internal enum ModSourceKind : byte
    {
        None,          // constant 1
        Controller,    // MIDI CC (Index)
        Velocity,
        Key,
        PolyPressure,
        ChannelPressure,
        PitchWheel,
        PitchWheelSensitivity,
        Unsupported,   // links, unknown controllers: constant 0
    }

    /// <summary>A modulator with its sources pre-decoded.</summary>
    internal struct CompiledModulator
    {
        public ModSourceKind SrcKind, AmtKind;
        public byte SrcIndex, AmtIndex;
        public ModulatorCurve SrcCurve, AmtCurve;
        public bool SrcBipolar, SrcNegative, AmtBipolar, AmtNegative;
        public int Destination;
        public float Amount;
        public bool Absolute;
        /// <summary>True for Cadence's optional sound-controller defaults (CC71–74).</summary>
        public bool Extension;

        public static CompiledModulator From(Modulator m, bool extension)
        {
            var c = new CompiledModulator
            {
                Destination = (ushort)m.Destination,
                Amount = m.Amount,
                Absolute = m.Transform == 2,
                Extension = extension,
            };
            Decode(m.Source, out c.SrcKind, out c.SrcIndex, out c.SrcCurve, out c.SrcBipolar, out c.SrcNegative);
            Decode(m.AmountSource, out c.AmtKind, out c.AmtIndex, out c.AmtCurve, out c.AmtBipolar, out c.AmtNegative);
            if ((m.Destination & (GeneratorType)0x8000) != 0 || (int)m.Destination >= Generators.Count) c.Destination = -1; // links unsupported
            return c;
        }

        private static void Decode(ushort src, out ModSourceKind kind, out byte index, out ModulatorCurve curve, out bool bipolar, out bool negative)
        {
            index = (byte)ModulatorSource.Index(src);
            curve = ModulatorSource.Curve(src);
            if (curve > ModulatorCurve.Switch) curve = ModulatorCurve.Linear;
            bipolar = ModulatorSource.IsBipolar(src);
            negative = ModulatorSource.IsNegative(src);
            if (ModulatorSource.IsMidiController(src))
            {
                // CCs that are themselves bank select, data entry, RPN/NRPN or mode messages are illegal sources.
                kind = index == 0 || index == 6 || index == 32 || index == 38 || (index >= 98 && index <= 101) || index >= 120
                    ? ModSourceKind.Unsupported : ModSourceKind.Controller;
                return;
            }
            switch ((ModulatorController)index)
            {
                case ModulatorController.None: kind = ModSourceKind.None; break;
                case ModulatorController.NoteOnVelocity: kind = ModSourceKind.Velocity; break;
                case ModulatorController.NoteOnKey: kind = ModSourceKind.Key; break;
                case ModulatorController.PolyPressure: kind = ModSourceKind.PolyPressure; break;
                case ModulatorController.ChannelPressure: kind = ModSourceKind.ChannelPressure; break;
                case ModulatorController.PitchWheel: kind = ModSourceKind.PitchWheel; break;
                case ModulatorController.PitchWheelSensitivity: kind = ModSourceKind.PitchWheelSensitivity; break;
                default: kind = ModSourceKind.Unsupported; break;
            }
        }
    }

    /// <summary>
    /// One playable region: a preset zone × instrument zone pair with intersected key/velocity ranges,
    /// summed generators (instrument absolute + preset offsets) and the merged modulator list.
    /// </summary>
    internal sealed class Region
    {
        public int KeyLo, KeyHi, VelLo, VelHi;
        public readonly float[] Gens = new float[Generators.Count];
        public CompiledModulator[] Modulators;
        public SampleHeader Sample;
        /// <summary>The instrument-level initialAttenuation plus the preset offset (before modulators).</summary>
        public float StaticAttenuation;
        public int ExclusiveClass;
        public bool Playable;
    }

    internal sealed class CompiledPreset
    {
        public Preset Preset;
        public Region[] Regions;
    }

    /// <summary>
    /// Immutable, pre-resolved playback data for a <see cref="SoundFontFile"/>, built once and shared by
    /// every synthesizer that plays the bank (see <see cref="SoundFontFile.GetCompiled"/>).
    /// </summary>
    internal sealed class CompiledSoundFont
    {
        public readonly SoundFontFile Source;
        public readonly float[] Data;
        private readonly Dictionary<int, CompiledPreset> _byBankProgram = new Dictionary<int, CompiledPreset>();
        private readonly CompiledPreset[] _anyBankByProgram = new CompiledPreset[128];
        private readonly CompiledPreset _firstMelodic, _firstPercussion;

        public CompiledSoundFont(SoundFontFile sf)
        {
            Source = sf;
            Data = sf.SampleData ?? Array.Empty<float>();
            var defaults = Modulator.CreateDefaults();
            var extensions = Modulator.CreateSoundControllerDefaults();

            foreach (var preset in sf.Presets)
            {
                var cp = new CompiledPreset { Preset = preset, Regions = CompilePreset(preset, defaults, extensions) };
                var key = Key(preset.Bank, preset.Program);
                if (!_byBankProgram.ContainsKey(key)) _byBankProgram.Add(key, cp);
                if (preset.Bank == 128)
                {
                    if (_firstPercussion == null) _firstPercussion = cp;
                }
                else
                {
                    if (_firstMelodic == null) _firstMelodic = cp;
                    var prog = preset.Program & 127;
                    if (_anyBankByProgram[prog] == null || preset.Bank < _anyBankByProgram[prog].Preset.Bank) _anyBankByProgram[prog] = cp;
                }
            }
        }

        private static int Key(int bank, int program) => (bank << 7) | (program & 127);

        /// <summary>Exact lookup (allocation-free).</summary>
        public CompiledPreset Find(int bank, int program) =>
            _byBankProgram.TryGetValue(Key(bank, program), out var p) ? p : null;

        /// <summary>Any melodic bank's preset for the program (lowest bank wins).</summary>
        public CompiledPreset FindAnyBank(int program) => _anyBankByProgram[program & 127];

        public CompiledPreset FirstMelodic => _firstMelodic;
        public CompiledPreset FirstPercussion => _firstPercussion;

        // ---- compilation -----------------------------------------------------------------------------

        private static Region[] CompilePreset(Preset preset, Modulator[] defaults, Modulator[] extensions)
        {
            var regions = new List<Region>();
            var pGlobal = preset.GlobalZone;
            foreach (var pz in preset.Zones)
            {
                var inst = pz.Instrument;
                if (inst == null) continue;

                // Preset-level ranges (local overrides global) and additive offsets.
                GetRange(pz, pGlobal, GeneratorType.KeyRange, out var pkLo, out var pkHi);
                GetRange(pz, pGlobal, GeneratorType.VelRange, out var pvLo, out var pvHi);
                var offsets = new float[Generators.Count];
                if (pGlobal != null) ApplyOffsets(pGlobal, offsets);
                ApplyOffsets(pz, offsets);

                var presetMods = new List<Modulator>();
                if (pGlobal != null) MergeModulators(presetMods, pGlobal.Modulators);
                MergeModulators(presetMods, pz.Modulators);

                var iGlobal = inst.GlobalZone;
                foreach (var iz in inst.Zones)
                {
                    if (iz.Sample == null) continue;
                    GetRange(iz, iGlobal, GeneratorType.KeyRange, out var ikLo, out var ikHi);
                    GetRange(iz, iGlobal, GeneratorType.VelRange, out var ivLo, out var ivHi);
                    var r = new Region
                    {
                        KeyLo = Math.Max(pkLo, ikLo), KeyHi = Math.Min(pkHi, ikHi),
                        VelLo = Math.Max(pvLo, ivLo), VelHi = Math.Min(pvHi, ivHi),
                        Sample = iz.Sample,
                    };
                    if (r.KeyLo > r.KeyHi || r.VelLo > r.VelHi) continue; // ranges do not intersect

                    // Instrument level: defaults, then global, then local (absolute values).
                    for (var g = 0; g < Generators.Count; g++) r.Gens[g] = Generators.GetDefault((GeneratorType)g);
                    if (iGlobal != null) ApplyAbsolute(iGlobal, r.Gens);
                    ApplyAbsolute(iz, r.Gens);
                    for (var g = 0; g < Generators.Count; g++)
                        if (Generators.IsValidAtPresetLevel((GeneratorType)g)) r.Gens[g] += offsets[g];
                    r.StaticAttenuation = r.Gens[(int)GeneratorType.InitialAttenuation];
                    r.ExclusiveClass = (int)r.Gens[(int)GeneratorType.ExclusiveClass];
                    r.Playable = (iz.Sample.Type & SampleType.Rom) == 0 && iz.Sample.End > iz.Sample.Start;

                    // Modulators: defaults ← instrument global ← instrument local, then preset modulators add on top.
                    var instMods = new List<Modulator>(defaults);
                    var extFlags = new List<bool>();
                    for (var k = 0; k < defaults.Length; k++) extFlags.Add(false);
                    foreach (var e in extensions) { instMods.Add(e); extFlags.Add(true); }
                    if (iGlobal != null) MergeModulators(instMods, iGlobal.Modulators, extFlags);
                    MergeModulators(instMods, iz.Modulators, extFlags);

                    var compiled = new List<CompiledModulator>(instMods.Count + presetMods.Count);
                    for (var k = 0; k < instMods.Count; k++)
                    {
                        var cm = CompiledModulator.From(instMods[k], extFlags[k]);
                        if (cm.Destination >= 0 && cm.Amount != 0) compiled.Add(cm);
                    }
                    foreach (var m in presetMods)
                    {
                        var cm = CompiledModulator.From(m, false);
                        if (cm.Destination >= 0 && cm.Amount != 0 && Generators.IsValidAtPresetLevel((GeneratorType)cm.Destination)) compiled.Add(cm);
                    }
                    r.Modulators = compiled.ToArray();
                    regions.Add(r);
                }
            }
            return regions.ToArray();
        }

        private static void GetRange(Zone local, Zone global, GeneratorType type, out int lo, out int hi)
        {
            if (local.TryGetGenerator(type, out var a) || (global != null && global.TryGetGenerator(type, out a)))
            {
                lo = a & 0xFF;
                hi = (a >> 8) & 0xFF;
                if (lo > 127) lo = 127;
                if (hi > 127) hi = 127;
            }
            else
            {
                lo = 0;
                hi = 127;
            }
        }

        private static void ApplyAbsolute(Zone zone, float[] gens)
        {
            foreach (var g in zone.Generators)
            {
                var i = (int)g.Type;
                if (i >= Generators.Count || Generators.IsRange(g.Type)) continue;
                gens[i] = g.Amount;
            }
        }

        /// <summary>Applies preset-level offsets; a local zone's value replaces (not adds to) the global zone's.</summary>
        private static void ApplyOffsets(Zone zone, float[] offsets)
        {
            foreach (var g in zone.Generators)
            {
                var i = (int)g.Type;
                if (i >= Generators.Count || Generators.IsRange(g.Type) || !Generators.IsValidAtPresetLevel(g.Type)) continue;
                offsets[i] = g.Amount;
            }
        }

        private static void MergeModulators(List<Modulator> list, List<Modulator> overrides, List<bool> flags = null)
        {
            foreach (var m in overrides)
            {
                var replaced = false;
                for (var k = 0; k < list.Count; k++)
                {
                    if (!list[k].IsIdenticalTo(m)) continue;
                    list[k] = m;
                    if (flags != null) flags[k] = false;
                    replaced = true;
                    break;
                }
                if (replaced) continue;
                list.Add(m);
                flags?.Add(false);
            }
        }
    }
}
