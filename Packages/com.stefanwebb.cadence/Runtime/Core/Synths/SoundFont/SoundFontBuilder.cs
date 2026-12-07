// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>
    /// Helper for building a <see cref="SoundFontFile"/> in code: appends sample data (with the 46 zero
    /// points the spec requires after each sample) and creates instruments and presets.
    /// </summary>
    /// <example>
    /// <code>
    /// var b = new SoundFontBuilder("My Bank");
    /// var s = b.AddSample("Sine C4", data, 22050, rootKey: 60, loopStart: 0, loopEnd: data.Length);
    /// var inst = b.AddInstrument("Sine");
    /// var z = b.AddZone(inst, s);
    /// z.SetGenerator(GeneratorType.SampleModes, 1);
    /// b.AddPreset("Sine", bank: 0, program: 0, inst);
    /// SoundFontFile bank = b.Build();
    /// </code>
    /// </example>
    public sealed class SoundFontBuilder
    {
        /// <summary>Zero points appended after every sample (SF2.04 7.10 requires at least 46).</summary>
        public const int SamplePadding = 46;

        private readonly SoundFontFile _sf = new SoundFontFile();
        private readonly List<float> _data = new List<float>(1 << 16);
        private bool _built;

        /// <summary>Creates a builder for a bank with the given INAM name.</summary>
        public SoundFontBuilder(string name)
        {
            _sf.Info.Name = name ?? "Untitled";
            _sf.Info.VersionMajor = 2;
            _sf.Info.VersionMinor = 1;
        }

        /// <summary>The INFO fields of the bank being built.</summary>
        public SoundFontInfo Info => _sf.Info;

        /// <summary>Number of sample points added so far (including padding).</summary>
        public int SamplePoints => _data.Count;

        /// <summary>
        /// Appends a mono sample. <paramref name="loopStart"/>/<paramref name="loopEnd"/> are relative to the
        /// sample's first point (end exclusive); pass −1 for no loop (the header then stores a tiny dummy loop).
        /// </summary>
        public SampleHeader AddSample(string name, float[] data, int sampleRate, int rootKey = 60, int pitchCorrectionCents = 0,
            int loopStart = -1, int loopEnd = -1, SampleType type = SampleType.Mono)
        {
            if (_built) throw new InvalidOperationException("Build() has already been called.");
            if (data == null) throw new ArgumentNullException(nameof(data));
            var start = _data.Count;
            _data.AddRange(data);
            for (var i = 0; i < SamplePadding; i++) _data.Add(0f);
            var h = new SampleHeader
            {
                Name = name ?? "",
                Start = start,
                End = start + data.Length,
                SampleRate = sampleRate,
                OriginalPitch = (byte)Math.Max(0, Math.Min(127, rootKey)),
                PitchCorrection = (sbyte)Math.Max(-128, Math.Min(127, pitchCorrectionCents)),
                Type = type,
            };
            if (loopStart >= 0 && loopEnd > loopStart && loopEnd <= data.Length)
            {
                h.LoopStart = start + loopStart;
                h.LoopEnd = start + loopEnd;
            }
            else
            {
                h.LoopStart = start;
                h.LoopEnd = Math.Min(start + 8, start + data.Length);
            }
            _sf.Samples.Add(h);
            return h;
        }

        /// <summary>Links two samples as a stereo pair (sets their types to Left/Right and cross-links indices).</summary>
        public void LinkStereo(SampleHeader left, SampleHeader right)
        {
            left.Type = SampleType.Left;
            right.Type = SampleType.Right;
            left.SampleLink = (ushort)_sf.Samples.IndexOf(right);
            right.SampleLink = (ushort)_sf.Samples.IndexOf(left);
        }

        /// <summary>Creates an instrument.</summary>
        public Instrument AddInstrument(string name)
        {
            var i = new Instrument { Name = name ?? "" };
            _sf.Instruments.Add(i);
            return i;
        }

        /// <summary>Adds a zone playing <paramref name="sample"/> to an instrument, optionally limited to a key range.</summary>
        public InstrumentZone AddZone(Instrument instrument, SampleHeader sample, int keyLo = 0, int keyHi = 127, int velLo = 0, int velHi = 127)
        {
            var z = new InstrumentZone { Sample = sample };
            if (keyLo != 0 || keyHi != 127) z.SetKeyRange(keyLo, keyHi);
            if (velLo != 0 || velHi != 127) z.SetVelocityRange(velLo, velHi);
            instrument.Zones.Add(z);
            return z;
        }

        /// <summary>Returns the instrument's global zone, creating it if necessary.</summary>
        public static InstrumentZone GlobalZone(Instrument instrument) => instrument.GlobalZone ?? (instrument.GlobalZone = new InstrumentZone());

        /// <summary>Returns the preset's global zone, creating it if necessary.</summary>
        public static PresetZone GlobalZone(Preset preset) => preset.GlobalZone ?? (preset.GlobalZone = new PresetZone());

        /// <summary>Creates a preset with one zone per given instrument (each covering all keys).</summary>
        public Preset AddPreset(string name, int bank, int program, params Instrument[] instruments)
        {
            var p = new Preset { Name = name ?? "", Bank = bank, Program = program };
            if (instruments != null)
                foreach (var i in instruments) p.Zones.Add(new PresetZone { Instrument = i });
            _sf.Presets.Add(p);
            return p;
        }

        /// <summary>Finishes the bank. The builder cannot be used afterwards.</summary>
        public SoundFontFile Build()
        {
            if (_built) throw new InvalidOperationException("Build() has already been called.");
            _built = true;
            _sf.SampleData = _data.ToArray();
            _data.Clear();
            return _sf;
        }
    }
}
