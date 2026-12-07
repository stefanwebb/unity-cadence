// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>
    /// Parses SoundFont 2.01–2.04 files (RIFF "sfbk"): INFO, sdta (smpl + optional 24-bit sm24) and the
    /// nine pdta "hydra" sub-chunks, into a <see cref="SoundFontFile"/>. Compressed (SF3) samples are not supported.
    /// <para>
    /// Structural problems (bad RIFF, missing chunks, truncated records) throw <see cref="SoundFontException"/>
    /// with a description. Recoverable problems inside otherwise valid files (zones referencing missing
    /// instruments or samples, sample bounds outside the data, generators after a terminal) are repaired or
    /// skipped, like hardware players do; an instance's <see cref="Warnings"/> lists them after <see cref="Parse"/>.
    /// </para>
    /// </summary>
    public sealed class SoundFontReader
    {
        private const int PhdrSize = 38, BagSize = 4, ModSize = 10, GenSize = 4, InstSize = 22, ShdrSize = 46;

        /// <summary>Non-fatal issues found by the last <see cref="Parse"/> call.</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>Parses a SoundFont from bytes. Throws <see cref="SoundFontException"/> if malformed.</summary>
        public static SoundFontFile Read(byte[] data) => new SoundFontReader().Parse(data);

        /// <summary>Parses a SoundFont from a stream (read to the end).</summary>
        public static SoundFontFile Read(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return Read(ms.ToArray());
            }
        }

        /// <summary>Parses a SoundFont file from disk.</summary>
        public static SoundFontFile ReadFile(string path) => Read(File.ReadAllBytes(path));

        /// <summary>Quick check of the RIFF/sfbk signature without parsing.</summary>
        public static bool IsSoundFont(byte[] data) =>
            data != null && data.Length >= 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F'
            && data[8] == 's' && data[9] == 'f' && data[10] == 'b' && data[11] == 'k';

        private struct Chunk
        {
            public string Id;
            public int Offset; // of the payload
            public int Size;
        }

        private struct Bag { public int Gen, Mod; }

        /// <summary>Parses a SoundFont from bytes, collecting warnings into <see cref="Warnings"/>.</summary>
        public SoundFontFile Parse(byte[] data)
        {
            Warnings.Clear();
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Length < 12) throw new SoundFontException("File is too small to be a SoundFont.");
            if (Id(data, 0) != "RIFF") throw new SoundFontException("Not a RIFF file (missing 'RIFF' signature).");
            if (Id(data, 8) != "sfbk") throw new SoundFontException($"RIFF form type is '{Id(data, 8)}', expected 'sfbk' (not a SoundFont 2 file).");
            var riffSize = ReadI32(data, 4);
            var riffEnd = (int)Math.Min((long)data.Length, 8L + Math.Max(4, riffSize));
            if (riffSize > data.Length - 8) Warnings.Add($"RIFF size {riffSize} exceeds the file size; the file may be truncated.");

            Chunk? info = null, sdta = null, pdta = null;
            foreach (var c in Children(data, 12, riffEnd))
            {
                if (c.Id != "LIST" || c.Size < 4) continue;
                var type = Id(data, c.Offset);
                var inner = new Chunk { Id = type, Offset = c.Offset + 4, Size = c.Size - 4 };
                if (type == "INFO") info = inner;
                else if (type == "sdta") sdta = inner;
                else if (type == "pdta") pdta = inner;
            }
            if (pdta == null) throw new SoundFontException("Missing 'pdta' LIST chunk (preset data).");

            var sf = new SoundFontFile();
            if (info != null) ReadInfo(data, info.Value, sf.Info);
            else Warnings.Add("Missing INFO list.");
            ReadSampleData(data, sdta, sf);
            ReadHydra(data, pdta.Value, sf);
            return sf;
        }

        // ---- RIFF helpers ------------------------------------------------------------------------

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
                if (size < 0) throw new SoundFontException($"Chunk '{id}' at offset {o} has a negative size.");
                var payload = o + 8;
                if ((long)payload + size > end)
                {
                    Warnings.Add($"Chunk '{id}' at offset {o} is truncated ({size} bytes declared, {end - payload} available).");
                    size = end - payload;
                }
                yield return new Chunk { Id = id, Offset = payload, Size = size };
                o = payload + size + (size & 1);
            }
        }

        private static string ReadString(byte[] d, int o, int max)
        {
            var sb = new StringBuilder(max);
            for (var i = 0; i < max && o + i < d.Length; i++)
            {
                var b = d[o + i];
                if (b == 0) break;
                sb.Append(b < 32 ? ' ' : (char)b);
            }
            return sb.ToString().TrimEnd();
        }

        // ---- INFO ------------------------------------------------------------------------------------

        private void ReadInfo(byte[] d, Chunk list, SoundFontInfo info)
        {
            var sawVersion = false;
            foreach (var c in Children(d, list.Offset, list.Offset + list.Size))
            {
                switch (c.Id)
                {
                    case "ifil":
                        if (c.Size >= 4) { info.VersionMajor = ReadU16(d, c.Offset); info.VersionMinor = ReadU16(d, c.Offset + 2); sawVersion = true; }
                        break;
                    case "iver":
                        if (c.Size >= 4) { info.RomVersionMajor = ReadU16(d, c.Offset); info.RomVersionMinor = ReadU16(d, c.Offset + 2); }
                        break;
                    case "isng": info.SoundEngine = ReadString(d, c.Offset, c.Size); break;
                    case "INAM": info.Name = ReadString(d, c.Offset, c.Size); break;
                    case "irom": info.RomName = ReadString(d, c.Offset, c.Size); break;
                    case "ICRD": info.CreationDate = ReadString(d, c.Offset, c.Size); break;
                    case "IENG": info.Engineers = ReadString(d, c.Offset, c.Size); break;
                    case "IPRD": info.Product = ReadString(d, c.Offset, c.Size); break;
                    case "ICOP": info.Copyright = ReadString(d, c.Offset, c.Size); break;
                    case "ICMT": info.Comments = ReadString(d, c.Offset, c.Size); break;
                    case "ISFT": info.Software = ReadString(d, c.Offset, c.Size); break;
                }
            }
            if (!sawVersion) Warnings.Add("INFO has no 'ifil' version chunk.");
            if (info.VersionMajor > 2) throw new SoundFontException($"Unsupported SoundFont version {info.VersionMajor}.{info.VersionMinor} (SF3 compressed banks are not supported).");
        }

        // ---- sdta --------------------------------------------------------------------------------------

        private void ReadSampleData(byte[] d, Chunk? sdta, SoundFontFile sf)
        {
            if (sdta == null)
            {
                Warnings.Add("Missing 'sdta' list; the bank has no sample data.");
                return;
            }
            Chunk? smpl = null, sm24 = null;
            foreach (var c in Children(d, sdta.Value.Offset, sdta.Value.Offset + sdta.Value.Size))
            {
                if (c.Id == "smpl") smpl = c;
                else if (c.Id == "sm24") sm24 = c;
            }
            if (smpl == null)
            {
                Warnings.Add("Missing 'smpl' chunk; the bank has no sample data.");
                return;
            }
            var count = smpl.Value.Size / 2;
            var samples = new float[count];
            var o = smpl.Value.Offset;
            var use24 = sm24 != null && sf.Info.VersionMajor == 2 && sf.Info.VersionMinor >= 4
                        && (sm24.Value.Size == count || sm24.Value.Size == count + (count & 1));
            if (sm24 != null && !use24) Warnings.Add("Ignoring 'sm24' chunk (wrong size or version < 2.04).");
            if (use24)
            {
                var o24 = sm24.Value.Offset;
                for (var i = 0; i < count; i++)
                {
                    var v = (ReadI16(d, o + 2 * i) << 8) | d[o24 + i];
                    samples[i] = v / 8388608f;
                }
                sf.Is24Bit = true;
            }
            else
            {
                for (var i = 0; i < count; i++) samples[i] = ReadI16(d, o + 2 * i) / 32768f;
            }
            sf.SampleData = samples;
        }

        // ---- pdta ---------------------------------------------------------------------------------------

        private void ReadHydra(byte[] d, Chunk pdta, SoundFontFile sf)
        {
            var chunks = new Dictionary<string, Chunk>();
            foreach (var c in Children(d, pdta.Offset, pdta.Offset + pdta.Size)) chunks[c.Id] = c;
            foreach (var need in new[] { "phdr", "pbag", "pmod", "pgen", "inst", "ibag", "imod", "igen", "shdr" })
                if (!chunks.ContainsKey(need)) throw new SoundFontException($"Missing required pdta sub-chunk '{need}'.");

            var phdr = Records(chunks["phdr"], PhdrSize, 2);
            var pbag = Records(chunks["pbag"], BagSize, 1);
            var pmod = Records(chunks["pmod"], ModSize, 0);
            var pgen = Records(chunks["pgen"], GenSize, 0);
            var inst = Records(chunks["inst"], InstSize, 2);
            var ibag = Records(chunks["ibag"], BagSize, 1);
            var imod = Records(chunks["imod"], ModSize, 0);
            var igen = Records(chunks["igen"], GenSize, 0);
            var shdr = Records(chunks["shdr"], ShdrSize, 1);

            // Samples (last record is the EOS terminal).
            var dataLen = sf.SampleData.Length;
            for (var i = 0; i < shdr.Count - 1; i++)
            {
                var o = shdr.Offset + i * ShdrSize;
                var s = new SampleHeader
                {
                    Name = ReadString(d, o, 20),
                    Start = ReadI32(d, o + 20),
                    End = ReadI32(d, o + 24),
                    LoopStart = ReadI32(d, o + 28),
                    LoopEnd = ReadI32(d, o + 32),
                    SampleRate = ReadI32(d, o + 36),
                    OriginalPitch = d[o + 40],
                    PitchCorrection = (sbyte)d[o + 41],
                    SampleLink = ReadU16(d, o + 42),
                    Type = (SampleType)ReadU16(d, o + 44),
                };
                if ((s.Type & SampleType.Rom) == 0 && (s.Start < 0 || s.End > dataLen || s.Start > s.End))
                {
                    Warnings.Add($"Sample '{s.Name}' has bounds {s.Start}-{s.End} outside the {dataLen}-point sample data; clamped.");
                    s.Start = Math.Max(0, Math.Min(s.Start, dataLen));
                    s.End = Math.Max(s.Start, Math.Min(s.End, dataLen));
                }
                if (s.SampleRate <= 0)
                {
                    Warnings.Add($"Sample '{s.Name}' has sample rate {s.SampleRate}; using 44100.");
                    s.SampleRate = 44100;
                }
                sf.Samples.Add(s);
            }

            // Bags and generators/modulators.
            var pbags = ReadBags(d, pbag, "pbag");
            var ibags = ReadBags(d, ibag, "ibag");

            // Instruments (last record is the EOI terminal).
            for (var i = 0; i < inst.Count - 1; i++)
            {
                var o = inst.Offset + i * InstSize;
                var instrument = new Instrument { Name = ReadString(d, o, 20) };
                int b0 = ReadU16(d, o + 20), b1 = ReadU16(d, o + InstSize + 20);
                if (b1 < b0 || b1 > ibags.Length - 1) throw new SoundFontException($"Instrument '{instrument.Name}' has an invalid bag range {b0}-{b1}.");
                for (var b = b0; b < b1; b++)
                {
                    var zone = new InstrumentZone();
                    var terminal = ReadZone(d, ibags[b], ibags[b + 1], igen, imod, zone, GeneratorType.SampleId, out var index);
                    if (terminal)
                    {
                        if (index >= sf.Samples.Count)
                        {
                            Warnings.Add($"Instrument '{instrument.Name}' zone references missing sample {index}; zone skipped.");
                            continue;
                        }
                        zone.Sample = sf.Samples[index];
                        instrument.Zones.Add(zone);
                    }
                    else if (b == b0) instrument.GlobalZone = zone;
                    else Warnings.Add($"Instrument '{instrument.Name}' has a non-first zone without a sample; ignored.");
                }
                sf.Instruments.Add(instrument);
            }

            // Presets (last record is the EOP terminal).
            for (var i = 0; i < phdr.Count - 1; i++)
            {
                var o = phdr.Offset + i * PhdrSize;
                var preset = new Preset
                {
                    Name = ReadString(d, o, 20),
                    Program = ReadU16(d, o + 20),
                    Bank = ReadU16(d, o + 22),
                    Library = (uint)ReadI32(d, o + 26),
                    Genre = (uint)ReadI32(d, o + 30),
                    Morphology = (uint)ReadI32(d, o + 34),
                };
                int b0 = ReadU16(d, o + 24), b1 = ReadU16(d, o + PhdrSize + 24);
                if (b1 < b0 || b1 > pbags.Length - 1) throw new SoundFontException($"Preset '{preset.Name}' has an invalid bag range {b0}-{b1}.");
                for (var b = b0; b < b1; b++)
                {
                    var zone = new PresetZone();
                    var terminal = ReadZone(d, pbags[b], pbags[b + 1], pgen, pmod, zone, GeneratorType.Instrument, out var index);
                    if (terminal)
                    {
                        if (index >= sf.Instruments.Count)
                        {
                            Warnings.Add($"Preset '{preset.Name}' zone references missing instrument {index}; zone skipped.");
                            continue;
                        }
                        zone.Instrument = sf.Instruments[index];
                        preset.Zones.Add(zone);
                    }
                    else if (b == b0) preset.GlobalZone = zone;
                    else Warnings.Add($"Preset '{preset.Name}' has a non-first zone without an instrument; ignored.");
                }
                sf.Presets.Add(preset);
            }
        }

        private struct RecordSet { public int Offset, Count; }

        private static RecordSet Records(Chunk c, int size, int minCount)
        {
            if (c.Size % size != 0)
                throw new SoundFontException($"pdta sub-chunk '{c.Id}' has size {c.Size}, not a multiple of its {size}-byte record size.");
            var n = c.Size / size;
            if (n < minCount) throw new SoundFontException($"pdta sub-chunk '{c.Id}' has {n} records; at least {minCount} required.");
            return new RecordSet { Offset = c.Offset, Count = n };
        }

        private static Bag[] ReadBags(byte[] d, RecordSet set, string name)
        {
            var bags = new Bag[set.Count];
            for (var i = 0; i < set.Count; i++)
            {
                var o = set.Offset + i * BagSize;
                bags[i] = new Bag { Gen = ReadU16(d, o), Mod = ReadU16(d, o + 2) };
                if (i > 0 && (bags[i].Gen < bags[i - 1].Gen || bags[i].Mod < bags[i - 1].Mod))
                    throw new SoundFontException($"'{name}' indices are not monotonically increasing at record {i}.");
            }
            return bags;
        }

        /// <summary>Reads a zone's generators and modulators. Returns true if it ends with the given terminal generator.</summary>
        private bool ReadZone(byte[] d, Bag bag, Bag next, RecordSet gens, RecordSet mods, Zone zone, GeneratorType terminal, out int terminalIndex)
        {
            terminalIndex = -1;
            if (next.Gen > gens.Count || next.Mod > mods.Count)
                throw new SoundFontException("A zone references generators or modulators beyond the end of their chunk.");

            for (var m = bag.Mod; m < next.Mod; m++)
            {
                var o = mods.Offset + m * ModSize;
                zone.Modulators.Add(new Modulator(ReadU16(d, o), (GeneratorType)ReadU16(d, o + 2), ReadI16(d, o + 4), ReadU16(d, o + 6), ReadU16(d, o + 8)));
            }

            for (var g = bag.Gen; g < next.Gen; g++)
            {
                var o = gens.Offset + g * GenSize;
                var type = (GeneratorType)ReadU16(d, o);
                var amount = ReadI16(d, o + 2);
                if (type == terminal)
                {
                    terminalIndex = (ushort)amount;
                    return true; // generators after the terminal are ignored (SF2.04 7.5/7.9)
                }
                if (type == GeneratorType.Instrument || type == GeneratorType.SampleId || (int)type >= Generators.Count) continue;
                zone.Generators.Add(new Generator(type, amount));
            }
            return false;
        }
    }
}
