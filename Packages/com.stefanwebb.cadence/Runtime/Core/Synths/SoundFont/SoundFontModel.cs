// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    /// <summary>Thrown when SoundFont data is malformed or unsupported.</summary>
    public sealed class SoundFontException : Exception
    {
        /// <summary>Creates the exception with a message.</summary>
        public SoundFontException(string message) : base(message) { }

        /// <summary>Creates the exception with a message and an inner exception.</summary>
        public SoundFontException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>One generator: an operator and its 16-bit amount (signed value or lo/hi byte range).</summary>
    [Serializable]
    public struct Generator
    {
        /// <summary>The operator.</summary>
        public GeneratorType Type;
        /// <summary>The raw amount.</summary>
        public short Amount;

        /// <summary>Creates a generator with a signed amount.</summary>
        public Generator(GeneratorType type, short amount) { Type = type; Amount = amount; }

        /// <summary>Creates a range generator (key or velocity range).</summary>
        public static Generator Range(GeneratorType type, int lo, int hi) =>
            new Generator(type, (short)((lo & 0xFF) | ((hi & 0xFF) << 8)));

        /// <summary>Low byte of a range amount.</summary>
        public byte RangeLo => (byte)(Amount & 0xFF);

        /// <summary>High byte of a range amount.</summary>
        public byte RangeHi => (byte)((Amount >> 8) & 0xFF);

        /// <summary>The amount as an unsigned word (instrument/sample indices).</summary>
        public ushort UAmount => (ushort)Amount;

        /// <inheritdoc />
        public override string ToString() => Generators.IsRange(Type) ? $"{Type}={RangeLo}-{RangeHi}" : $"{Type}={Amount}";
    }

    /// <summary>
    /// A zone: a list of generators and modulators. Preset zones reference an <see cref="Instrument"/>,
    /// instrument zones a <see cref="SampleHeader"/>; global zones reference neither.
    /// </summary>
    public class Zone
    {
        /// <summary>Generators in file order (key range first, velocity range second, terminal excluded).</summary>
        public readonly List<Generator> Generators = new List<Generator>();

        /// <summary>Modulators in file order.</summary>
        public readonly List<Modulator> Modulators = new List<Modulator>();

        /// <summary>Gets a generator's amount if the zone sets it.</summary>
        public bool TryGetGenerator(GeneratorType type, out short amount)
        {
            for (var i = Generators.Count - 1; i >= 0; i--)
            {
                if (Generators[i].Type != type) continue;
                amount = Generators[i].Amount;
                return true;
            }
            amount = 0;
            return false;
        }

        /// <summary>Sets (replaces or appends) a generator, keeping key/velocity ranges first as the spec requires.</summary>
        public void SetGenerator(GeneratorType type, short amount)
        {
            for (var i = 0; i < Generators.Count; i++)
            {
                if (Generators[i].Type != type) continue;
                Generators[i] = new Generator(type, amount);
                return;
            }
            var g = new Generator(type, amount);
            if (type == GeneratorType.KeyRange) Generators.Insert(0, g);
            else if (type == GeneratorType.VelRange)
                Generators.Insert(Generators.Count > 0 && Generators[0].Type == GeneratorType.KeyRange ? 1 : 0, g);
            else Generators.Add(g);
        }

        /// <summary>Sets a generator from an int, clamped to the 16-bit range.</summary>
        public void SetGenerator(GeneratorType type, int amount) =>
            SetGenerator(type, (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, amount)));

        /// <summary>Sets the key range (inclusive MIDI keys).</summary>
        public void SetKeyRange(int lo, int hi) => SetGenerator(GeneratorType.KeyRange, Generator.Range(GeneratorType.KeyRange, lo, hi).Amount);

        /// <summary>Sets the velocity range (inclusive).</summary>
        public void SetVelocityRange(int lo, int hi) => SetGenerator(GeneratorType.VelRange, Generator.Range(GeneratorType.VelRange, lo, hi).Amount);

        /// <summary>Removes a generator if present.</summary>
        public bool RemoveGenerator(GeneratorType type)
        {
            for (var i = 0; i < Generators.Count; i++)
            {
                if (Generators[i].Type != type) continue;
                Generators.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>The zone's key range, or 0–127 if it does not set one.</summary>
        public void GetKeyRange(out int lo, out int hi) => GetRange(GeneratorType.KeyRange, out lo, out hi);

        /// <summary>The zone's velocity range, or 0–127 if it does not set one.</summary>
        public void GetVelocityRange(out int lo, out int hi) => GetRange(GeneratorType.VelRange, out lo, out hi);

        private void GetRange(GeneratorType type, out int lo, out int hi)
        {
            if (TryGetGenerator(type, out var a))
            {
                lo = a & 0xFF;
                hi = (a >> 8) & 0xFF;
            }
            else
            {
                lo = 0;
                hi = 127;
            }
        }
    }

    /// <summary>A preset zone: generators (additive offsets) and modulators applied on top of an instrument.</summary>
    public sealed class PresetZone : Zone
    {
        /// <summary>The instrument this zone plays (null for a global zone).</summary>
        public Instrument Instrument;
    }

    /// <summary>An instrument zone: generators (absolute values) and modulators applied to a sample.</summary>
    public sealed class InstrumentZone : Zone
    {
        /// <summary>The sample this zone plays (null for a global zone).</summary>
        public SampleHeader Sample;
    }

    /// <summary>A preset (what MIDI selects with bank select + program change).</summary>
    public sealed class Preset
    {
        /// <summary>Name (up to 20 ASCII characters in the file).</summary>
        public string Name = "";
        /// <summary>MIDI program 0–127.</summary>
        public int Program;
        /// <summary>MIDI bank; 128 is the GM percussion bank.</summary>
        public int Bank;
        /// <summary>Reserved fields kept for round-tripping.</summary>
        public uint Library, Genre, Morphology;
        /// <summary>Optional global zone whose generators/modulators are defaults for the other zones.</summary>
        public PresetZone GlobalZone;
        /// <summary>The (non-global) zones.</summary>
        public readonly List<PresetZone> Zones = new List<PresetZone>();

        /// <inheritdoc />
        public override string ToString() => $"{Bank:D3}:{Program:D3} {Name}";
    }

    /// <summary>An instrument: a set of zones mapping keys/velocities to samples.</summary>
    public sealed class Instrument
    {
        /// <summary>Name (up to 20 ASCII characters in the file).</summary>
        public string Name = "";
        /// <summary>Optional global zone whose generators/modulators are defaults for the other zones.</summary>
        public InstrumentZone GlobalZone;
        /// <summary>The (non-global) zones.</summary>
        public readonly List<InstrumentZone> Zones = new List<InstrumentZone>();

        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>SF2 sample link types (bit flags; 0x8000 = ROM sample).</summary>
    [Flags]
    public enum SampleType : ushort
    {
        /// <summary>Mono sample.</summary>
        Mono = 1,
        /// <summary>Right channel of a stereo pair.</summary>
        Right = 2,
        /// <summary>Left channel of a stereo pair.</summary>
        Left = 4,
        /// <summary>Linked sample (unsupported chains; played as mono).</summary>
        Linked = 8,
        /// <summary>Sample lives in synthesizer ROM (no data; not playable).</summary>
        Rom = 0x8000,
    }

    /// <summary>
    /// A sample header. Positions are absolute indices into <see cref="SoundFontFile.SampleData"/>;
    /// <see cref="End"/> and <see cref="LoopEnd"/> are exclusive (the first point after the sample / loop).
    /// </summary>
    public sealed class SampleHeader
    {
        /// <summary>Name (up to 20 ASCII characters in the file).</summary>
        public string Name = "";
        /// <summary>First sample point.</summary>
        public int Start;
        /// <summary>First point after the sample.</summary>
        public int End;
        /// <summary>First point of the loop.</summary>
        public int LoopStart;
        /// <summary>First point after the loop (equivalent to <see cref="LoopStart"/>).</summary>
        public int LoopEnd;
        /// <summary>Native sample rate in Hz.</summary>
        public int SampleRate = 44100;
        /// <summary>MIDI key at which the sample plays at its recorded pitch (255 = unpitched, treated as 60).</summary>
        public byte OriginalPitch = 60;
        /// <summary>Pitch correction in cents applied on playback.</summary>
        public sbyte PitchCorrection;
        /// <summary>Index of the linked sample (stereo partner) in <see cref="SoundFontFile.Samples"/>.</summary>
        public ushort SampleLink;
        /// <summary>Link type.</summary>
        public SampleType Type = SampleType.Mono;

        /// <summary>Length in sample points.</summary>
        public int Length => End - Start;

        /// <inheritdoc />
        public override string ToString() => $"{Name} ({Length} @ {SampleRate} Hz, key {OriginalPitch})";
    }

    /// <summary>The INFO list: version and descriptive text.</summary>
    public sealed class SoundFontInfo
    {
        /// <summary>SoundFont version (ifil), e.g. 2.1 or 2.4.</summary>
        public ushort VersionMajor = 2, VersionMinor = 1;
        /// <summary>Target sound engine (isng). Required; default "EMU8000".</summary>
        public string SoundEngine = "EMU8000";
        /// <summary>Bank name (INAM). Required.</summary>
        public string Name = "Untitled";
        /// <summary>Optional ROM name and version (irom/iver).</summary>
        public string RomName;
        /// <summary>Optional ROM version.</summary>
        public ushort RomVersionMajor, RomVersionMinor;
        /// <summary>Optional creation date (ICRD).</summary>
        public string CreationDate;
        /// <summary>Optional sound designers/engineers (IENG).</summary>
        public string Engineers;
        /// <summary>Optional intended product (IPRD).</summary>
        public string Product;
        /// <summary>Optional copyright (ICOP).</summary>
        public string Copyright;
        /// <summary>Optional comments (ICMT).</summary>
        public string Comments;
        /// <summary>Optional creating tool (ISFT).</summary>
        public string Software;

        /// <summary>All non-empty fields as (label, value) pairs, for inspectors.</summary>
        public IEnumerable<KeyValuePair<string, string>> GetFields()
        {
            yield return new KeyValuePair<string, string>("Name", Name);
            yield return new KeyValuePair<string, string>("Version", $"{VersionMajor}.{VersionMinor:D2}");
            yield return new KeyValuePair<string, string>("Sound engine", SoundEngine);
            if (!string.IsNullOrEmpty(RomName)) yield return new KeyValuePair<string, string>("ROM", $"{RomName} {RomVersionMajor}.{RomVersionMinor}");
            if (!string.IsNullOrEmpty(CreationDate)) yield return new KeyValuePair<string, string>("Created", CreationDate);
            if (!string.IsNullOrEmpty(Engineers)) yield return new KeyValuePair<string, string>("Engineers", Engineers);
            if (!string.IsNullOrEmpty(Product)) yield return new KeyValuePair<string, string>("Product", Product);
            if (!string.IsNullOrEmpty(Copyright)) yield return new KeyValuePair<string, string>("Copyright", Copyright);
            if (!string.IsNullOrEmpty(Software)) yield return new KeyValuePair<string, string>("Software", Software);
            if (!string.IsNullOrEmpty(Comments)) yield return new KeyValuePair<string, string>("Comments", Comments);
        }
    }

    /// <summary>
    /// The object model of a SoundFont 2 bank: presets → preset zones → instruments → instrument zones →
    /// samples, plus the sample data. Produced by <see cref="SoundFontReader"/>, <see cref="SoundFontBuilder"/>
    /// or <see cref="ProceduralGeneralMidiBank"/>; written by <see cref="SoundFontWriter"/>.
    /// <para>
    /// Threading: build or edit a bank on one thread; once any <see cref="SoundFontSynthesizer"/> uses it,
    /// treat it as immutable. Any number of synthesizers on any threads may then share one instance.
    /// If you edit a bank after it has been played, call <see cref="InvalidatePlaybackCache"/>.
    /// </para>
    /// </summary>
    public sealed class SoundFontFile
    {
        /// <summary>INFO fields.</summary>
        public SoundFontInfo Info = new SoundFontInfo();

        /// <summary>Presets in file order.</summary>
        public readonly List<Preset> Presets = new List<Preset>();

        /// <summary>Instruments in file order.</summary>
        public readonly List<Instrument> Instruments = new List<Instrument>();

        /// <summary>Sample headers in file order.</summary>
        public readonly List<SampleHeader> Samples = new List<SampleHeader>();

        /// <summary>
        /// All sample points normalized to −1..1 (16-bit values / 32768, or 24-bit / 8388608 when
        /// <see cref="Is24Bit"/>). Includes the zero padding between samples, exactly as stored in the file.
        /// </summary>
        public float[] SampleData = Array.Empty<float>();

        /// <summary>True if the bank carries 24-bit sample data (an sm24 chunk); the writer then emits sm24 too.</summary>
        public bool Is24Bit;

        private object _playback;
        private readonly object _playbackLock = new object();

        /// <summary>Finds a preset by bank and program, or null.</summary>
        public Preset FindPreset(int bank, int program)
        {
            for (var i = 0; i < Presets.Count; i++)
                if (Presets[i].Bank == bank && Presets[i].Program == program) return Presets[i];
            return null;
        }

        /// <summary>Total sample memory used for playback in bytes (4 bytes per point).</summary>
        public long SampleMemoryBytes => (long)SampleData.Length * sizeof(float);

        /// <summary>Discards the cached, pre-resolved playback data (call after editing a bank that has been played).</summary>
        public void InvalidatePlaybackCache()
        {
            lock (_playbackLock) _playback = null;
        }

        /// <summary>Thread-safe, lazily built playback data shared by all synthesizers.</summary>
        internal CompiledSoundFont GetCompiled()
        {
            var p = System.Threading.Volatile.Read(ref _playback);
            if (p != null) return (CompiledSoundFont)p;
            lock (_playbackLock)
            {
                if (_playback == null) _playback = new CompiledSoundFont(this);
                return (CompiledSoundFont)_playback;
            }
        }

        /// <summary>Builds the playback data now (e.g. on a loading screen) instead of on the first note.</summary>
        public void Prepare() => GetCompiled();

        /// <summary>Counts the regions (resolved preset × instrument zones) a preset can play.</summary>
        public static int CountRegions(Preset preset)
        {
            var n = 0;
            foreach (var pz in preset.Zones)
                if (pz.Instrument != null) n += pz.Instrument.Zones.Count;
            return n;
        }
    }
}
