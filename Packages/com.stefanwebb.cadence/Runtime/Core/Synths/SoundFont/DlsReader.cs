// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>
    /// Reads Downloadable Sounds (DLS Level 1 and Level 2) collections — RIFF "DLS " files such as .dls — into
    /// the same <see cref="SoundFontFile"/> model the SoundFont synthesizer plays.
    /// <para>
    /// Mapping: each DLS instrument becomes an SF2 instrument plus a preset (bank = bank-select MSB, or 128 for
    /// drum instruments); regions become instrument zones (key/velocity ranges, key group → exclusive class,
    /// wsmp unity note/fine tune/attenuation/loops); waves become samples (8/16-bit PCM). Articulation
    /// connection blocks map to SF2 generators (envelopes, LFOs, filter, pan, tuning) and, for controller
    /// sources, to SF2 modulators. Connections equivalent to the SF2 default modulators (velocity and CC7/CC11
    /// to attenuation, CC10 to pan, pitch wheel to pitch) are left to those defaults.
    /// </para>
    /// <para>Malformed files throw <see cref="SoundFontException"/>; recoverable issues are listed in <see cref="Warnings"/>.</para>
    /// </summary>
    public sealed class DlsReader
    {
        /// <summary>Non-fatal issues found by the last <see cref="Parse"/> call.</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>Parses DLS bytes into a SoundFont model.</summary>
        public static SoundFontFile Read(byte[] data) => new DlsReader().Parse(data);

        /// <summary>Parses a DLS file from disk.</summary>
        public static SoundFontFile ReadFile(string path) => Read(File.ReadAllBytes(path));

        /// <summary>Quick check of the RIFF/DLS signature.</summary>
        public static bool IsDls(byte[] data) =>
            data != null && data.Length >= 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F'
            && data[8] == 'D' && data[9] == 'L' && data[10] == 'S' && data[11] == ' ';

        // ---- connection constants (DLS 1 / DLS 2) --------------------------------------------------------

        private const ushort SrcNone = 0x0000, SrcLfo = 0x0001, SrcVelocity = 0x0002, SrcKey = 0x0003, SrcEg1 = 0x0004, SrcEg2 = 0x0005,
            SrcPitchWheel = 0x0006, SrcPolyPressure = 0x0007, SrcChannelPressure = 0x0008, SrcVibrato = 0x0009,
            SrcCc1 = 0x0081, SrcCc7 = 0x0087, SrcCc10 = 0x008A, SrcCc11 = 0x008B, SrcCc91 = 0x00DB, SrcCc93 = 0x00DD, SrcRpn0 = 0x0100;

        private const ushort DstNone = 0x0000, DstAttenuation = 0x0001, DstPitch = 0x0003, DstPan = 0x0004,
            DstLfoFrequency = 0x0104, DstLfoDelay = 0x0105, DstVibFrequency = 0x0114, DstVibDelay = 0x0115,
            DstEg1Attack = 0x0206, DstEg1Decay = 0x0207, DstEg1Release = 0x0209, DstEg1Sustain = 0x020A, DstEg1Delay = 0x020B, DstEg1Hold = 0x020C,
            DstEg2Attack = 0x030A, DstEg2Decay = 0x030B, DstEg2Release = 0x030D, DstEg2Sustain = 0x030E, DstEg2Delay = 0x030F, DstEg2Hold = 0x0310,
            DstFilterCutoff = 0x0500, DstFilterQ = 0x0501, DstChorus = 0x0080, DstReverb = 0x0081;

        private struct Chunk
        {
            public string Id;
            public int Offset, Size;
        }

        private struct Connection
        {
            public ushort Source, Control, Destination, Transform;
            public int Scale;
        }

        private sealed class Wsmp
        {
            public int UnityNote = 60;
            public int FineTune;
            public int Attenuation; // centibels × 65536 (gain; negative = quieter)
            public bool Loop;
            public int LoopType;
            public int LoopStart, LoopLength;
        }

        private sealed class Wave
        {
            public SampleHeader Header;
            public Wsmp Wsmp;
        }

        /// <summary>Parses DLS bytes, collecting warnings.</summary>
        public SoundFontFile Parse(byte[] d)
        {
            Warnings.Clear();
            if (d == null) throw new ArgumentNullException(nameof(d));
            if (!IsDls(d)) throw new SoundFontException("Not a DLS file (missing RIFF 'DLS ' signature).");
            var end = (int)Math.Min(d.Length, 8L + Math.Max(4, ReadI32(d, 4)));

            Chunk? lins = null, ptbl = null, wvpl = null, info = null;
            foreach (var c in Children(d, 12, end))
            {
                if (c.Id == "ptbl") ptbl = c;
                else if (c.Id == "LIST" && c.Size >= 4)
                {
                    var type = Id(d, c.Offset);
                    var inner = new Chunk { Id = type, Offset = c.Offset + 4, Size = c.Size - 4 };
                    if (type == "lins") lins = inner;
                    else if (type == "wvpl") wvpl = inner;
                    else if (type == "INFO") info = inner;
                }
            }
            if (lins == null) throw new SoundFontException("DLS file has no 'lins' instrument list.");
            if (ptbl == null || wvpl == null) throw new SoundFontException("DLS file has no wave pool ('ptbl'/'wvpl').");

            var sf = new SoundFontFile();
            sf.Info.Name = "DLS Collection";
            sf.Info.Software = "Converted from DLS by Cadence";
            if (info != null) ReadInfo(d, info.Value, sf.Info);

            var waves = ReadWavePool(d, ptbl.Value, wvpl.Value, sf);

            foreach (var c in Children(d, lins.Value.Offset, lins.Value.Offset + lins.Value.Size))
            {
                if (c.Id != "LIST" || c.Size < 4 || Id(d, c.Offset) != "ins ") continue;
                ReadInstrument(d, new Chunk { Id = "ins ", Offset = c.Offset + 4, Size = c.Size - 4 }, waves, sf);
            }
            return sf;
        }

        // ---- RIFF helpers --------------------------------------------------------------------------------

        private static string Id(byte[] d, int o) =>
            o + 4 <= d.Length ? new string(new[] { (char)d[o], (char)d[o + 1], (char)d[o + 2], (char)d[o + 3] }) : "";

        private static int ReadI32(byte[] d, int o) => d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24);
        private static ushort ReadU16(byte[] d, int o) => (ushort)(d[o] | (d[o + 1] << 8));
        private static short ReadI16(byte[] d, int o) => (short)(d[o] | (d[o + 1] << 8));

        private IEnumerable<Chunk> Children(byte[] d, int start, int end)
        {
            var o = start;
            while (o + 8 <= end)
            {
                var id = Id(d, o);
                var size = ReadI32(d, o + 4);
                if (size < 0) throw new SoundFontException($"DLS chunk '{id}' at offset {o} has a negative size.");
                var payload = o + 8;
                if ((long)payload + size > end)
                {
                    Warnings.Add($"DLS chunk '{id}' at offset {o} is truncated.");
                    size = end - payload;
                }
                yield return new Chunk { Id = id, Offset = payload, Size = size };
                o = payload + size + (size & 1);
            }
        }

        private static string ReadString(byte[] d, int o, int max)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < max && o + i < d.Length && d[o + i] != 0; i++) sb.Append(d[o + i] < 32 ? ' ' : (char)d[o + i]);
            return sb.ToString().Trim();
        }

        private void ReadInfo(byte[] d, Chunk list, SoundFontInfo info)
        {
            foreach (var c in Children(d, list.Offset, list.Offset + list.Size))
            {
                var s = ReadString(d, c.Offset, c.Size);
                switch (c.Id)
                {
                    case "INAM": if (s.Length > 0) info.Name = s; break;
                    case "ICOP": info.Copyright = s; break;
                    case "ICMT": info.Comments = s; break;
                    case "IENG": info.Engineers = s; break;
                    case "ICRD": info.CreationDate = s; break;
                    case "IPRD": info.Product = s; break;
                }
            }
        }

        // ---- waves -------------------------------------------------------------------------------------------

        private List<Wave> ReadWavePool(byte[] d, Chunk ptbl, Chunk wvpl, SoundFontFile sf)
        {
            if (ptbl.Size < 8) throw new SoundFontException("DLS 'ptbl' chunk is too small.");
            var cbSize = ReadI32(d, ptbl.Offset);
            var cues = ReadI32(d, ptbl.Offset + 4);
            if (cbSize < 8 || cues < 0 || cbSize + (long)cues * 4 > ptbl.Size) throw new SoundFontException("DLS 'ptbl' chunk is malformed.");

            var data = new List<float>();
            var waves = new List<Wave>(cues);
            for (var i = 0; i < cues; i++)
            {
                var offset = ReadI32(d, ptbl.Offset + cbSize + i * 4);
                var pos = wvpl.Offset + offset;
                if (offset < 0 || pos + 12 > wvpl.Offset + wvpl.Size || Id(d, pos) != "LIST" || Id(d, pos + 8) != "wave")
                {
                    Warnings.Add($"DLS wave cue {i} does not point at a 'wave' list; skipped.");
                    waves.Add(null);
                    continue;
                }
                var size = ReadI32(d, pos + 4);
                waves.Add(ReadWave(d, pos + 12, Math.Min(size - 4, wvpl.Offset + wvpl.Size - pos - 12), i, data, sf));
            }
            sf.SampleData = data.ToArray();
            return waves;
        }

        private Wave ReadWave(byte[] d, int start, int size, int index, List<float> data, SoundFontFile sf)
        {
            int format = 0, channels = 0, rate = 0, bits = 0;
            Chunk? dataChunk = null;
            Wsmp wsmp = null;
            var name = $"Wave {index}";
            foreach (var c in Children(d, start, start + size))
            {
                if (c.Id == "fmt " && c.Size >= 16)
                {
                    format = ReadU16(d, c.Offset);
                    channels = ReadU16(d, c.Offset + 2);
                    rate = ReadI32(d, c.Offset + 4);
                    bits = ReadU16(d, c.Offset + 14);
                }
                else if (c.Id == "data") dataChunk = c;
                else if (c.Id == "wsmp") wsmp = ReadWsmp(d, c);
                else if (c.Id == "LIST" && c.Size >= 4 && Id(d, c.Offset) == "INFO")
                {
                    foreach (var ic in Children(d, c.Offset + 4, c.Offset + c.Size))
                        if (ic.Id == "INAM") name = ReadString(d, ic.Offset, ic.Size);
                }
            }
            if (dataChunk == null || channels <= 0 || rate <= 0)
            {
                Warnings.Add($"DLS wave {index} has no usable format or data; skipped.");
                return null;
            }
            if (format != 1 || (bits != 8 && bits != 16))
            {
                Warnings.Add($"DLS wave {index} uses unsupported format {format}/{bits}-bit; skipped.");
                return null;
            }
            var bytesPerFrame = bits / 8 * channels;
            var frames = dataChunk.Value.Size / bytesPerFrame;
            if (channels > 1) Warnings.Add($"DLS wave {index} has {channels} channels; only the first is used.");

            var startIndex = data.Count;
            for (var f = 0; f < frames; f++)
            {
                var o = dataChunk.Value.Offset + f * bytesPerFrame;
                data.Add(bits == 8 ? (d[o] - 128) / 128f : ReadI16(d, o) / 32768f);
            }
            for (var p = 0; p < SoundFontBuilder.SamplePadding; p++) data.Add(0f);

            wsmp = wsmp ?? new Wsmp();
            var h = new SampleHeader
            {
                Name = name.Length > 19 ? name.Substring(0, 19) : name,
                Start = startIndex,
                End = startIndex + frames,
                SampleRate = rate,
                OriginalPitch = (byte)Math.Max(0, Math.Min(127, wsmp.UnityNote)),
                PitchCorrection = (sbyte)Math.Max(-128, Math.Min(127, wsmp.FineTune)),
                Type = SampleType.Mono,
            };
            if (wsmp.Loop && wsmp.LoopLength > 1 && wsmp.LoopStart >= 0 && wsmp.LoopStart + wsmp.LoopLength <= frames)
            {
                h.LoopStart = startIndex + wsmp.LoopStart;
                h.LoopEnd = h.LoopStart + wsmp.LoopLength;
            }
            else
            {
                h.LoopStart = startIndex;
                h.LoopEnd = Math.Min(startIndex + 8, startIndex + frames);
            }
            sf.Samples.Add(h);
            return new Wave { Header = h, Wsmp = wsmp };
        }

        private static Wsmp ReadWsmp(byte[] d, Chunk c)
        {
            if (c.Size < 20) return null;
            var cb = ReadI32(d, c.Offset);
            var w = new Wsmp
            {
                UnityNote = ReadU16(d, c.Offset + 4),
                FineTune = ReadI16(d, c.Offset + 6),
                Attenuation = ReadI32(d, c.Offset + 8),
            };
            var loops = ReadI32(d, c.Offset + 16);
            if (loops > 0 && cb + 16 <= c.Size)
            {
                var o = c.Offset + cb;
                w.Loop = true;
                w.LoopType = ReadI32(d, o + 4);
                w.LoopStart = ReadI32(d, o + 8);
                w.LoopLength = ReadI32(d, o + 12);
            }
            return w;
        }

        // ---- instruments ---------------------------------------------------------------------------------------

        private void ReadInstrument(byte[] d, Chunk ins, List<Wave> waves, SoundFontFile sf)
        {
            uint bank = 0, program = 0;
            var name = "Instrument";
            var hasHeader = false;
            Chunk? lrgn = null;
            var articulation = new List<Connection>();
            foreach (var c in Children(d, ins.Offset, ins.Offset + ins.Size))
            {
                if (c.Id == "insh" && c.Size >= 12)
                {
                    bank = (uint)ReadI32(d, c.Offset + 4);
                    program = (uint)ReadI32(d, c.Offset + 8);
                    hasHeader = true;
                }
                else if (c.Id == "LIST" && c.Size >= 4)
                {
                    var type = Id(d, c.Offset);
                    var inner = new Chunk { Id = type, Offset = c.Offset + 4, Size = c.Size - 4 };
                    if (type == "lrgn") lrgn = inner;
                    else if (type == "lart" || type == "lar2") ReadArticulation(d, inner, articulation);
                    else if (type == "INFO")
                        foreach (var ic in Children(d, inner.Offset, inner.Offset + inner.Size))
                            if (ic.Id == "INAM") name = ReadString(d, ic.Offset, ic.Size);
                }
            }
            if (!hasHeader)
            {
                Warnings.Add($"DLS instrument '{name}' has no 'insh' header; skipped.");
                return;
            }

            var instrument = new Instrument { Name = Truncate(name) };
            if (articulation.Count > 0)
            {
                instrument.GlobalZone = new InstrumentZone();
                ApplyArticulation(articulation, instrument.GlobalZone);
            }

            if (lrgn != null)
            {
                foreach (var c in Children(d, lrgn.Value.Offset, lrgn.Value.Offset + lrgn.Value.Size))
                {
                    if (c.Id != "LIST" || c.Size < 4) continue;
                    var type = Id(d, c.Offset);
                    if (type != "rgn " && type != "rgn2") continue;
                    var zone = ReadRegion(d, new Chunk { Id = type, Offset = c.Offset + 4, Size = c.Size - 4 }, waves, name);
                    if (zone != null) instrument.Zones.Add(zone);
                }
            }

            sf.Instruments.Add(instrument);
            var drums = (bank & 0x80000000u) != 0;
            sf.Presets.Add(new Preset
            {
                Name = instrument.Name,
                Bank = drums ? 128 : (int)((bank >> 8) & 0x7F),
                Program = (int)(program & 0x7F),
                Zones = { new PresetZone { Instrument = instrument } },
            });
        }

        private InstrumentZone ReadRegion(byte[] d, Chunk rgn, List<Wave> waves, string instrumentName)
        {
            int keyLo = 0, keyHi = 127, velLo = 0, velHi = 127, keyGroup = 0, tableIndex = -1;
            Wsmp wsmp = null;
            var articulation = new List<Connection>();
            foreach (var c in Children(d, rgn.Offset, rgn.Offset + rgn.Size))
            {
                switch (c.Id)
                {
                    case "rgnh" when c.Size >= 12:
                        keyLo = ReadU16(d, c.Offset); keyHi = ReadU16(d, c.Offset + 2);
                        velLo = ReadU16(d, c.Offset + 4); velHi = ReadU16(d, c.Offset + 6);
                        keyGroup = ReadU16(d, c.Offset + 10);
                        break;
                    case "wsmp": wsmp = ReadWsmp(d, c); break;
                    case "wlnk" when c.Size >= 12: tableIndex = ReadI32(d, c.Offset + 8); break;
                    case "LIST" when c.Size >= 4:
                    {
                        var type = Id(d, c.Offset);
                        if (type == "lart" || type == "lar2") ReadArticulation(d, new Chunk { Id = type, Offset = c.Offset + 4, Size = c.Size - 4 }, articulation);
                        break;
                    }
                }
            }
            if (tableIndex < 0 || tableIndex >= waves.Count || waves[tableIndex] == null)
            {
                Warnings.Add($"DLS instrument '{instrumentName}' has a region linked to missing wave {tableIndex}; skipped.");
                return null;
            }
            var wave = waves[tableIndex];
            var z = new InstrumentZone { Sample = wave.Header };
            z.SetKeyRange(Math.Min(127, keyLo), Math.Min(127, keyHi));
            if (velLo != 0 || velHi < 127) z.SetVelocityRange(Math.Min(127, velLo), Math.Min(127, velHi));
            if (keyGroup > 0) z.SetGenerator(GeneratorType.ExclusiveClass, Math.Min(127, keyGroup));

            var s = wsmp ?? wave.Wsmp;
            if (s.UnityNote != wave.Header.OriginalPitch) z.SetGenerator(GeneratorType.OverridingRootKey, Math.Max(0, Math.Min(127, s.UnityNote)));
            var fine = s.FineTune - wave.Header.PitchCorrection;
            if (fine != 0) z.SetGenerator(GeneratorType.FineTune, Math.Max(-99, Math.Min(99, fine)));
            if (s.Attenuation < 0)
            {
                // DLS gain is in centibels × 65536; the sampler applies the EMU 0.4 factor to static attenuation.
                var cb = -s.Attenuation / 65536.0 / 0.4;
                z.SetGenerator(GeneratorType.InitialAttenuation, (int)Math.Round(Math.Min(1440, cb)));
            }
            if (s.Loop && s.LoopLength > 1)
            {
                z.SetGenerator(GeneratorType.SampleModes, s.LoopType == 1 ? 3 : 1);
                var h = wave.Header;
                var ls = h.Start + s.LoopStart;
                var le = ls + s.LoopLength;
                if (ls != h.LoopStart) SetOffset(z, ls - h.LoopStart, GeneratorType.StartloopAddrsOffset, GeneratorType.StartloopAddrsCoarseOffset);
                if (le != h.LoopEnd) SetOffset(z, le - h.LoopEnd, GeneratorType.EndloopAddrsOffset, GeneratorType.EndloopAddrsCoarseOffset);
            }
            if (articulation.Count > 0) ApplyArticulation(articulation, z);
            return z;
        }

        private static void SetOffset(Zone z, int delta, GeneratorType fine, GeneratorType coarse)
        {
            var c = delta / 32768;
            var f = delta - c * 32768;
            if (c != 0) z.SetGenerator(coarse, c);
            if (f != 0) z.SetGenerator(fine, f);
        }

        private void ReadArticulation(byte[] d, Chunk list, List<Connection> into)
        {
            foreach (var c in Children(d, list.Offset, list.Offset + list.Size))
            {
                if ((c.Id != "art1" && c.Id != "art2") || c.Size < 8) continue;
                var cb = ReadI32(d, c.Offset);
                var count = ReadI32(d, c.Offset + 4);
                for (var i = 0; i < count; i++)
                {
                    var o = c.Offset + cb + i * 12;
                    if (o + 12 > c.Offset + c.Size) { Warnings.Add("DLS articulation chunk is truncated."); break; }
                    into.Add(new Connection
                    {
                        Source = ReadU16(d, o), Control = ReadU16(d, o + 2), Destination = ReadU16(d, o + 4),
                        Transform = ReadU16(d, o + 6), Scale = ReadI32(d, o + 8),
                    });
                }
            }
        }

        // ---- articulation → generators/modulators ---------------------------------------------------------

        private static void ApplyArticulation(List<Connection> connections, Zone z)
        {
            foreach (var c in connections)
            {
                var value = c.Scale / 65536.0;
                if (c.Source == SrcNone && c.Control == SrcNone)
                {
                    ApplyStatic(z, c.Destination, c.Scale, value);
                    continue;
                }

                // Modulation sources that SF2 models as generators (LFOs, vibrato, EG2).
                var target = ModulationTarget(c.Source, c.Destination);
                if (target.HasValue)
                {
                    if (c.Control == SrcNone) z.SetGenerator(target.Value, Clamp16(value));
                    else
                    {
                        var ctrl = MapSource(c.Control, (c.Transform >> 4) & 0xF, (c.Transform & 0x100) != 0, (c.Transform & 0x200) != 0);
                        if (ctrl.HasValue) z.Modulators.Add(new Modulator(ctrl.Value, target.Value, Clamp16(value)));
                    }
                    continue;
                }

                if (IsDefaultEquivalent(c)) continue;

                // Controller-driven connections become SF2 modulators.
                var dest = StaticTarget(c.Destination);
                if (!dest.HasValue) continue;
                var srcTransform = (c.Transform >> 10) & 0xF;
                if (srcTransform == 0 && (c.Transform & 0xF) == 1) srcTransform = 1; // DLS1 concave
                var src = MapSource(c.Source, srcTransform, (c.Transform & 0x4000) != 0, (c.Transform & 0x8000) != 0);
                if (!src.HasValue) continue;
                ushort amtSrc = 0;
                if (c.Control != SrcNone)
                {
                    var ctrl = MapSource(c.Control, (c.Transform >> 4) & 0xF, (c.Transform & 0x100) != 0, (c.Transform & 0x200) != 0);
                    if (!ctrl.HasValue) continue;
                    amtSrc = ctrl.Value;
                }
                var amount = c.Destination == DstAttenuation ? -value : value; // DLS gain vs SF2 attenuation
                z.Modulators.Add(new Modulator(src.Value, dest.Value, Clamp16(amount), amtSrc));
            }
        }

        private static void ApplyStatic(Zone z, ushort destination, int scale, double value)
        {
            switch (destination)
            {
                case DstEg1Attack: z.SetGenerator(GeneratorType.AttackVolEnv, TimeCents(scale)); break;
                case DstEg1Decay: z.SetGenerator(GeneratorType.DecayVolEnv, TimeCents(scale)); break;
                case DstEg1Release: z.SetGenerator(GeneratorType.ReleaseVolEnv, TimeCents(scale)); break;
                case DstEg1Delay: z.SetGenerator(GeneratorType.DelayVolEnv, TimeCents(scale)); break;
                case DstEg1Hold: z.SetGenerator(GeneratorType.HoldVolEnv, TimeCents(scale)); break;
                case DstEg1Sustain:
                {
                    // 0.1 % units of full level → centibels of attenuation.
                    var level = value / 1000.0;
                    var cb = level <= 0.0001 ? 1440 : (int)Math.Round(Math.Min(1440, Math.Max(0, -200 * Math.Log10(level))));
                    z.SetGenerator(GeneratorType.SustainVolEnv, cb);
                    break;
                }
                case DstEg2Attack: z.SetGenerator(GeneratorType.AttackModEnv, TimeCents(scale)); break;
                case DstEg2Decay: z.SetGenerator(GeneratorType.DecayModEnv, TimeCents(scale)); break;
                case DstEg2Release: z.SetGenerator(GeneratorType.ReleaseModEnv, TimeCents(scale)); break;
                case DstEg2Delay: z.SetGenerator(GeneratorType.DelayModEnv, TimeCents(scale)); break;
                case DstEg2Hold: z.SetGenerator(GeneratorType.HoldModEnv, TimeCents(scale)); break;
                case DstEg2Sustain: z.SetGenerator(GeneratorType.SustainModEnv, (int)Math.Round(Math.Max(0, Math.Min(1000, 1000 - value)))); break;
                case DstLfoFrequency: z.SetGenerator(GeneratorType.FreqModLfo, Clamp16(value)); break;
                case DstLfoDelay: z.SetGenerator(GeneratorType.DelayModLfo, TimeCents(scale)); break;
                case DstVibFrequency: z.SetGenerator(GeneratorType.FreqVibLfo, Clamp16(value)); break;
                case DstVibDelay: z.SetGenerator(GeneratorType.DelayVibLfo, TimeCents(scale)); break;
                case DstFilterCutoff: if (scale != int.MinValue && value < 13500) z.SetGenerator(GeneratorType.InitialFilterFc, Clamp16(value)); break;
                case DstFilterQ: z.SetGenerator(GeneratorType.InitialFilterQ, Clamp16(value)); break;
                case DstPan: z.SetGenerator(GeneratorType.Pan, Clamp16(Math.Max(-500, Math.Min(500, value)))); break;
                case DstAttenuation: if (value < 0) z.SetGenerator(GeneratorType.InitialAttenuation, Clamp16(Math.Min(1440, -value / 0.4))); break;
                case DstPitch:
                {
                    var cents = (int)Math.Round(value);
                    var semis = cents / 100;
                    if (semis != 0) z.SetGenerator(GeneratorType.CoarseTune, semis);
                    if (cents - semis * 100 != 0) z.SetGenerator(GeneratorType.FineTune, cents - semis * 100);
                    break;
                }
                case DstChorus: z.SetGenerator(GeneratorType.ChorusEffectsSend, Clamp16(Math.Max(0, Math.Min(1000, value)))); break;
                case DstReverb: z.SetGenerator(GeneratorType.ReverbEffectsSend, Clamp16(Math.Max(0, Math.Min(1000, value)))); break;
            }
        }

        private static GeneratorType? ModulationTarget(ushort source, ushort destination)
        {
            switch (source)
            {
                case SrcLfo:
                    if (destination == DstPitch) return GeneratorType.ModLfoToPitch;
                    if (destination == DstAttenuation) return GeneratorType.ModLfoToVolume;
                    if (destination == DstFilterCutoff) return GeneratorType.ModLfoToFilterFc;
                    return null;
                case SrcVibrato:
                    return destination == DstPitch ? GeneratorType.VibLfoToPitch : (GeneratorType?)null;
                case SrcEg2:
                    if (destination == DstPitch) return GeneratorType.ModEnvToPitch;
                    if (destination == DstFilterCutoff) return GeneratorType.ModEnvToFilterFc;
                    return null;
                default:
                    return null;
            }
        }

        private static GeneratorType? StaticTarget(ushort destination)
        {
            switch (destination)
            {
                case DstAttenuation: return GeneratorType.InitialAttenuation;
                case DstPitch: return GeneratorType.FineTune;
                case DstPan: return GeneratorType.Pan;
                case DstEg1Attack: return GeneratorType.AttackVolEnv;
                case DstEg1Decay: return GeneratorType.DecayVolEnv;
                case DstEg1Release: return GeneratorType.ReleaseVolEnv;
                case DstEg1Hold: return GeneratorType.HoldVolEnv;
                case DstEg1Sustain: return GeneratorType.SustainVolEnv;
                case DstEg2Attack: return GeneratorType.AttackModEnv;
                case DstEg2Decay: return GeneratorType.DecayModEnv;
                case DstEg2Hold: return GeneratorType.HoldModEnv;
                case DstFilterCutoff: return GeneratorType.InitialFilterFc;
                case DstFilterQ: return GeneratorType.InitialFilterQ;
                case DstChorus: return GeneratorType.ChorusEffectsSend;
                case DstReverb: return GeneratorType.ReverbEffectsSend;
                default: return null;
            }
        }

        /// <summary>Connections already covered by the SF2 default modulators.</summary>
        private static bool IsDefaultEquivalent(Connection c)
        {
            if (c.Destination == DstAttenuation && (c.Source == SrcVelocity || c.Source == SrcCc7 || c.Source == SrcCc11)) return true;
            if (c.Destination == DstPan && c.Source == SrcCc10) return true;
            if (c.Destination == DstPitch && c.Source == SrcPitchWheel) return true;
            if (c.Destination == DstReverb && c.Source == SrcCc91) return true;
            if (c.Destination == DstChorus && c.Source == SrcCc93) return true;
            return false;
        }

        private static ushort? MapSource(ushort dlsSource, int transform, bool bipolar, bool invert)
        {
            var curve = transform == 1 ? ModulatorCurve.Concave : transform == 2 ? ModulatorCurve.Convex : transform == 3 ? ModulatorCurve.Switch : ModulatorCurve.Linear;
            switch (dlsSource)
            {
                case SrcVelocity: return ModulatorSource.General(ModulatorController.NoteOnVelocity, curve, bipolar, invert);
                case SrcKey: return ModulatorSource.General(ModulatorController.NoteOnKey, curve, bipolar, invert);
                case SrcPitchWheel: return ModulatorSource.General(ModulatorController.PitchWheel, curve, true, invert);
                case SrcPolyPressure: return ModulatorSource.General(ModulatorController.PolyPressure, curve, bipolar, invert);
                case SrcChannelPressure: return ModulatorSource.General(ModulatorController.ChannelPressure, curve, bipolar, invert);
                case SrcRpn0: return ModulatorSource.General(ModulatorController.PitchWheelSensitivity, curve, bipolar, invert);
                default:
                    if (dlsSource >= 0x80 && dlsSource <= 0xFF) return ModulatorSource.Midi(dlsSource - 0x80, curve, bipolar, invert);
                    return null;
            }
        }

        /// <summary>DLS absolute time cents (× 65536; 0x80000000 = zero time) → SF2 timecents.</summary>
        private static int TimeCents(int scale)
        {
            if (scale == int.MinValue) return -12000;
            var tc = scale / 65536.0;
            return (int)Math.Round(Math.Max(-12000, Math.Min(8000, tc)));
        }

        private static short Clamp16(double v) => (short)Math.Round(Math.Max(short.MinValue, Math.Min(short.MaxValue, v)));

        private static string Truncate(string s) => s.Length <= 19 ? s : s.Substring(0, 19);
    }
}
