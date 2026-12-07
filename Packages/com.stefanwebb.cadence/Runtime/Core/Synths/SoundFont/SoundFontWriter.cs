// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>
    /// Serializes a <see cref="SoundFontFile"/> to a valid SoundFont 2 file. Sample data is written as
    /// 16-bit PCM (plus an sm24 chunk and version 2.04 when <see cref="SoundFontFile.Is24Bit"/>). Sample
    /// headers are written verbatim, so a file read with <see cref="SoundFontReader"/> round-trips exactly.
    /// </summary>
    public static class SoundFontWriter
    {
        /// <summary>Writes the bank to a byte array.</summary>
        public static byte[] Write(SoundFontFile sf)
        {
            using (var ms = new MemoryStream())
            {
                Write(sf, ms);
                return ms.ToArray();
            }
        }

        /// <summary>Writes the bank to a file.</summary>
        public static void WriteFile(SoundFontFile sf, string path)
        {
            using (var f = File.Create(path)) Write(sf, f);
        }

        /// <summary>Writes the bank to a stream.</summary>
        public static void Write(SoundFontFile sf, Stream stream)
        {
            if (sf == null) throw new ArgumentNullException(nameof(sf));
            var info = BuildInfo(sf);
            var sdta = BuildSdta(sf);
            var pdta = BuildPdta(sf);

            var w = new BinaryWriter(stream, Encoding.ASCII, true);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(4 + info.Length + sdta.Length + pdta.Length);
            w.Write(Encoding.ASCII.GetBytes("sfbk"));
            w.Write(info);
            w.Write(sdta);
            w.Write(pdta);
            w.Flush();
        }

        // ---- helpers -------------------------------------------------------------------------------

        private static byte[] List(string type, Action<BinaryWriter> body)
        {
            using (var ms = new MemoryStream())
            {
                var w = new BinaryWriter(ms);
                w.Write(Encoding.ASCII.GetBytes("LIST"));
                w.Write(0);
                w.Write(Encoding.ASCII.GetBytes(type));
                body(w);
                w.Flush();
                var bytes = ms.ToArray();
                var size = bytes.Length - 8;
                bytes[4] = (byte)size; bytes[5] = (byte)(size >> 8); bytes[6] = (byte)(size >> 16); bytes[7] = (byte)(size >> 24);
                return bytes;
            }
        }

        private static void Chunk(BinaryWriter w, string id, byte[] payload)
        {
            w.Write(Encoding.ASCII.GetBytes(id));
            w.Write(payload.Length);
            w.Write(payload);
            if ((payload.Length & 1) != 0) w.Write((byte)0);
        }

        private static void StringChunk(BinaryWriter w, string id, string value, int maxLength = 256)
        {
            if (value == null) return;
            var bytes = Ascii(value, maxLength - 1);
            // Zero-terminated, padded to an even length (SF2.04 5.1).
            var len = bytes.Length + 1;
            if ((len & 1) != 0) len++;
            var payload = new byte[len];
            Array.Copy(bytes, payload, bytes.Length);
            Chunk(w, id, payload);
        }

        private static byte[] Ascii(string s, int max)
        {
            var n = Math.Min(s.Length, max);
            var b = new byte[n];
            for (var i = 0; i < n; i++) b[i] = s[i] < 256 && s[i] >= 32 ? (byte)s[i] : (byte)'?';
            return b;
        }

        private static void FixedName(BinaryWriter w, string name)
        {
            var b = Ascii(name ?? "", 19);
            w.Write(b);
            for (var i = b.Length; i < 20; i++) w.Write((byte)0);
        }

        // ---- INFO -----------------------------------------------------------------------------------

        private static byte[] BuildInfo(SoundFontFile sf)
        {
            var i = sf.Info;
            return List("INFO", w =>
            {
                var major = i.VersionMajor == 0 ? (ushort)2 : i.VersionMajor;
                var minor = sf.Is24Bit ? Math.Max((ushort)4, i.VersionMinor) : i.VersionMinor;
                Chunk(w, "ifil", new[] { (byte)major, (byte)(major >> 8), (byte)minor, (byte)(minor >> 8) });
                StringChunk(w, "isng", string.IsNullOrEmpty(i.SoundEngine) ? "EMU8000" : i.SoundEngine);
                StringChunk(w, "INAM", string.IsNullOrEmpty(i.Name) ? "Untitled" : i.Name);
                if (!string.IsNullOrEmpty(i.RomName))
                {
                    StringChunk(w, "irom", i.RomName);
                    Chunk(w, "iver", new[] { (byte)i.RomVersionMajor, (byte)(i.RomVersionMajor >> 8), (byte)i.RomVersionMinor, (byte)(i.RomVersionMinor >> 8) });
                }
                if (!string.IsNullOrEmpty(i.CreationDate)) StringChunk(w, "ICRD", i.CreationDate);
                if (!string.IsNullOrEmpty(i.Engineers)) StringChunk(w, "IENG", i.Engineers);
                if (!string.IsNullOrEmpty(i.Product)) StringChunk(w, "IPRD", i.Product);
                if (!string.IsNullOrEmpty(i.Copyright)) StringChunk(w, "ICOP", i.Copyright);
                if (!string.IsNullOrEmpty(i.Comments)) StringChunk(w, "ICMT", i.Comments, 65536);
                if (!string.IsNullOrEmpty(i.Software)) StringChunk(w, "ISFT", i.Software);
            });
        }

        // ---- sdta -----------------------------------------------------------------------------------

        private static byte[] BuildSdta(SoundFontFile sf)
        {
            var data = sf.SampleData ?? Array.Empty<float>();
            return List("sdta", w =>
            {
                var smpl = new byte[data.Length * 2];
                byte[] sm24 = sf.Is24Bit ? new byte[data.Length] : null;
                for (var k = 0; k < data.Length; k++)
                {
                    int v16;
                    if (sm24 != null)
                    {
                        var v24 = (int)Math.Round(data[k] * 8388608.0);
                        if (v24 > 8388607) v24 = 8388607; else if (v24 < -8388608) v24 = -8388608;
                        v16 = v24 >> 8;
                        sm24[k] = (byte)(v24 & 0xFF);
                    }
                    else
                    {
                        v16 = (int)Math.Round(data[k] * 32768.0);
                        if (v16 > 32767) v16 = 32767; else if (v16 < -32768) v16 = -32768;
                    }
                    smpl[2 * k] = (byte)v16;
                    smpl[2 * k + 1] = (byte)(v16 >> 8);
                }
                Chunk(w, "smpl", smpl);
                if (sm24 != null) Chunk(w, "sm24", sm24);
            });
        }

        // ---- pdta -----------------------------------------------------------------------------------

        private static byte[] BuildPdta(SoundFontFile sf)
        {
            var instIndex = new Dictionary<Instrument, int>();
            for (var i = 0; i < sf.Instruments.Count; i++) instIndex[sf.Instruments[i]] = i;
            var sampleIndex = new Dictionary<SampleHeader, int>();
            for (var i = 0; i < sf.Samples.Count; i++) sampleIndex[sf.Samples[i]] = i;

            using (var phdr = new MemoryStream()) using (var pbag = new MemoryStream()) using (var pmod = new MemoryStream()) using (var pgen = new MemoryStream())
            using (var inst = new MemoryStream()) using (var ibag = new MemoryStream()) using (var imod = new MemoryStream()) using (var igen = new MemoryStream())
            using (var shdr = new MemoryStream())
            {
                var wPhdr = new BinaryWriter(phdr); var wPbag = new BinaryWriter(pbag); var wPmod = new BinaryWriter(pmod); var wPgen = new BinaryWriter(pgen);
                var wInst = new BinaryWriter(inst); var wIbag = new BinaryWriter(ibag); var wImod = new BinaryWriter(imod); var wIgen = new BinaryWriter(igen);
                var wShdr = new BinaryWriter(shdr);
                int genCount = 0, modCount = 0, bagCount = 0;

                // Presets.
                foreach (var p in sf.Presets)
                {
                    FixedName(wPhdr, p.Name);
                    wPhdr.Write((ushort)p.Program);
                    wPhdr.Write((ushort)p.Bank);
                    wPhdr.Write((ushort)bagCount);
                    wPhdr.Write(p.Library);
                    wPhdr.Write(p.Genre);
                    wPhdr.Write(p.Morphology);
                    if (p.GlobalZone != null)
                    {
                        WriteZone(wPbag, wPgen, wPmod, p.GlobalZone, null, ref genCount, ref modCount);
                        bagCount++;
                    }
                    foreach (var z in p.Zones)
                    {
                        if (z.Instrument == null) throw new SoundFontException($"Preset '{p.Name}' has a non-global zone without an instrument.");
                        if (!instIndex.TryGetValue(z.Instrument, out var idx))
                            throw new SoundFontException($"Preset '{p.Name}' references instrument '{z.Instrument.Name}' that is not in the bank's Instruments list.");
                        WriteZone(wPbag, wPgen, wPmod, z, new Generator(GeneratorType.Instrument, (short)idx), ref genCount, ref modCount);
                        bagCount++;
                    }
                }
                FixedName(wPhdr, "EOP");
                wPhdr.Write((ushort)0); wPhdr.Write((ushort)0); wPhdr.Write((ushort)bagCount);
                wPhdr.Write(0u); wPhdr.Write(0u); wPhdr.Write(0u);
                wPbag.Write((ushort)genCount); wPbag.Write((ushort)modCount);
                WriteTerminalMod(wPmod);
                wPgen.Write((ushort)0); wPgen.Write((short)0);
                CheckWord(bagCount, "preset zones"); CheckWord(genCount, "preset generators"); CheckWord(modCount, "preset modulators");

                // Instruments.
                genCount = 0; modCount = 0; bagCount = 0;
                foreach (var ins in sf.Instruments)
                {
                    FixedName(wInst, ins.Name);
                    wInst.Write((ushort)bagCount);
                    if (ins.GlobalZone != null)
                    {
                        WriteZone(wIbag, wIgen, wImod, ins.GlobalZone, null, ref genCount, ref modCount);
                        bagCount++;
                    }
                    foreach (var z in ins.Zones)
                    {
                        if (z.Sample == null) throw new SoundFontException($"Instrument '{ins.Name}' has a non-global zone without a sample.");
                        if (!sampleIndex.TryGetValue(z.Sample, out var idx))
                            throw new SoundFontException($"Instrument '{ins.Name}' references sample '{z.Sample.Name}' that is not in the bank's Samples list.");
                        WriteZone(wIbag, wIgen, wImod, z, new Generator(GeneratorType.SampleId, (short)idx), ref genCount, ref modCount);
                        bagCount++;
                    }
                }
                FixedName(wInst, "EOI");
                wInst.Write((ushort)bagCount);
                wIbag.Write((ushort)genCount); wIbag.Write((ushort)modCount);
                WriteTerminalMod(wImod);
                wIgen.Write((ushort)0); wIgen.Write((short)0);
                CheckWord(bagCount, "instrument zones"); CheckWord(genCount, "instrument generators"); CheckWord(modCount, "instrument modulators");

                // Samples.
                foreach (var s in sf.Samples)
                {
                    FixedName(wShdr, s.Name);
                    wShdr.Write(s.Start); wShdr.Write(s.End); wShdr.Write(s.LoopStart); wShdr.Write(s.LoopEnd);
                    wShdr.Write(s.SampleRate);
                    wShdr.Write(s.OriginalPitch);
                    wShdr.Write((byte)s.PitchCorrection);
                    wShdr.Write(s.SampleLink);
                    wShdr.Write((ushort)s.Type);
                }
                FixedName(wShdr, "EOS");
                for (var k = 0; k < 26; k++) wShdr.Write((byte)0);

                foreach (var bw in new[] { wPhdr, wPbag, wPmod, wPgen, wInst, wIbag, wImod, wIgen, wShdr }) bw.Flush();
                return List("pdta", w =>
                {
                    Chunk(w, "phdr", phdr.ToArray());
                    Chunk(w, "pbag", pbag.ToArray());
                    Chunk(w, "pmod", pmod.ToArray());
                    Chunk(w, "pgen", pgen.ToArray());
                    Chunk(w, "inst", inst.ToArray());
                    Chunk(w, "ibag", ibag.ToArray());
                    Chunk(w, "imod", imod.ToArray());
                    Chunk(w, "igen", igen.ToArray());
                    Chunk(w, "shdr", shdr.ToArray());
                });
            }
        }

        private static void CheckWord(int count, string what)
        {
            if (count > 65535) throw new SoundFontException($"Too many {what} ({count}); the SF2 format allows at most 65535.");
        }

        private static void WriteTerminalMod(BinaryWriter w)
        {
            for (var k = 0; k < 5; k++) w.Write((ushort)0);
        }

        private static void WriteZone(BinaryWriter bag, BinaryWriter gen, BinaryWriter mod, Zone zone, Generator? terminal, ref int genCount, ref int modCount)
        {
            bag.Write((ushort)genCount);
            bag.Write((ushort)modCount);

            // Key range first, velocity range second, terminal last (SF2.04 8.1.2 ordering rules).
            if (zone.TryGetGenerator(GeneratorType.KeyRange, out var kr)) { WriteGen(gen, GeneratorType.KeyRange, kr); genCount++; }
            if (zone.TryGetGenerator(GeneratorType.VelRange, out var vr)) { WriteGen(gen, GeneratorType.VelRange, vr); genCount++; }
            foreach (var g in zone.Generators)
            {
                if (g.Type == GeneratorType.KeyRange || g.Type == GeneratorType.VelRange || g.Type == GeneratorType.Instrument || g.Type == GeneratorType.SampleId) continue;
                WriteGen(gen, g.Type, g.Amount);
                genCount++;
            }
            if (terminal.HasValue) { WriteGen(gen, terminal.Value.Type, terminal.Value.Amount); genCount++; }

            foreach (var m in zone.Modulators)
            {
                mod.Write(m.Source);
                mod.Write((ushort)m.Destination);
                mod.Write(m.Amount);
                mod.Write(m.AmountSource);
                mod.Write(m.Transform);
                modCount++;
            }
        }

        private static void WriteGen(BinaryWriter w, GeneratorType type, short amount)
        {
            w.Write((ushort)type);
            w.Write(amount);
        }
    }
}
