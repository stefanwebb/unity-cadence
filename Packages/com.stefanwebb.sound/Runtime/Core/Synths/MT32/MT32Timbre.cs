// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>Byte offsets of the 58 parameters of one partial, in MT-32 timbre layout.</summary>
    public static class MT32PartialOffset
    {
        /// <summary>WG pitch coarse 0–96 (36 = no transposition).</summary>
        public const int PitchCoarse = 0;
        /// <summary>WG pitch fine 0–100 (−50..+50 cents).</summary>
        public const int PitchFine = 1;
        /// <summary>WG pitch key follow 0–16 (−1, −1/2, −1/4, 0, 1/8, 1/4, 3/8, 1/2, 5/8, 3/4, 7/8, 1, 5/4, 3/2, 2, s1, s2).</summary>
        public const int PitchKeyFollow = 2;
        /// <summary>WG pitch bender switch 0–1.</summary>
        public const int BenderSwitch = 3;
        /// <summary>WG waveform/PCM bank 0–3: bit 0 = sawtooth (synth partials), bit 1 = PCM bank 2.</summary>
        public const int Waveform = 4;
        /// <summary>WG PCM wave number 0–127.</summary>
        public const int PcmWave = 5;
        /// <summary>WG pulse width 0–100.</summary>
        public const int PulseWidth = 6;
        /// <summary>WG pulse width velocity sensitivity 0–14 (−7..+7).</summary>
        public const int PulseWidthVelocitySens = 7;
        /// <summary>Pitch envelope depth 0–10.</summary>
        public const int PEnvDepth = 8;
        /// <summary>Pitch envelope velocity sensitivity 0–3.</summary>
        public const int PEnvVelocitySens = 9;
        /// <summary>Pitch envelope time key follow 0–4.</summary>
        public const int PEnvTimeKeyFollow = 10;
        /// <summary>Pitch envelope time 1 (times 1–4 follow at 11–14), 0–100.</summary>
        public const int PEnvTime1 = 11;
        /// <summary>Pitch envelope level 0 (levels 0–2 at 15–17), 0–100 (−50..+50).</summary>
        public const int PEnvLevel0 = 15;
        /// <summary>Pitch envelope sustain level 0–100 (−50..+50).</summary>
        public const int PEnvSustain = 18;
        /// <summary>Pitch envelope end (release) level 0–100 (−50..+50).</summary>
        public const int PEnvEnd = 19;
        /// <summary>Pitch LFO rate 0–100.</summary>
        public const int LfoRate = 20;
        /// <summary>Pitch LFO depth 0–100.</summary>
        public const int LfoDepth = 21;
        /// <summary>Pitch LFO modulation (wheel) sensitivity 0–100.</summary>
        public const int LfoModSens = 22;
        /// <summary>TVF cutoff frequency 0–100.</summary>
        public const int TvfCutoff = 23;
        /// <summary>TVF resonance 0–30.</summary>
        public const int TvfResonance = 24;
        /// <summary>TVF key follow 0–14 (−1 … 2).</summary>
        public const int TvfKeyFollow = 25;
        /// <summary>TVF bias point 0–127 (0–63 = below A1..C7, 64–127 = above A1..C7).</summary>
        public const int TvfBiasPoint = 26;
        /// <summary>TVF bias level 0–14 (−7..+7).</summary>
        public const int TvfBiasLevel = 27;
        /// <summary>TVF envelope depth 0–100.</summary>
        public const int TvfEnvDepth = 28;
        /// <summary>TVF envelope velocity sensitivity 0–100.</summary>
        public const int TvfEnvVelocitySens = 29;
        /// <summary>TVF envelope depth key follow 0–4.</summary>
        public const int TvfEnvDepthKeyFollow = 30;
        /// <summary>TVF envelope time key follow 0–4.</summary>
        public const int TvfEnvTimeKeyFollow = 31;
        /// <summary>TVF envelope time 1 (times 1–5 at 32–36), 0–100.</summary>
        public const int TvfEnvTime1 = 32;
        /// <summary>TVF envelope level 1 (levels 1–3 at 37–39), 0–100.</summary>
        public const int TvfEnvLevel1 = 37;
        /// <summary>TVF envelope sustain level 0–100.</summary>
        public const int TvfEnvSustain = 40;
        /// <summary>TVA level 0–100.</summary>
        public const int TvaLevel = 41;
        /// <summary>TVA velocity sensitivity 0–100 (−50..+50).</summary>
        public const int TvaVelocitySens = 42;
        /// <summary>TVA bias point 1, 0–127.</summary>
        public const int TvaBiasPoint1 = 43;
        /// <summary>TVA bias level 1, 0–12 (−12..0).</summary>
        public const int TvaBiasLevel1 = 44;
        /// <summary>TVA bias point 2, 0–127.</summary>
        public const int TvaBiasPoint2 = 45;
        /// <summary>TVA bias level 2, 0–12 (−12..0).</summary>
        public const int TvaBiasLevel2 = 46;
        /// <summary>TVA envelope time key follow 0–4.</summary>
        public const int TvaEnvTimeKeyFollow = 47;
        /// <summary>TVA envelope time velocity follow 0–4.</summary>
        public const int TvaEnvTimeVelocityFollow = 48;
        /// <summary>TVA envelope time 1 (times 1–5 at 49–53), 0–100.</summary>
        public const int TvaEnvTime1 = 49;
        /// <summary>TVA envelope level 1 (levels 1–3 at 54–56), 0–100.</summary>
        public const int TvaEnvLevel1 = 54;
        /// <summary>TVA envelope sustain level 0–100.</summary>
        public const int TvaEnvSustain = 57;
    }

    /// <summary>Key follow values (index into the table for <see cref="MT32PartialOffset.PitchKeyFollow"/> / TVF key follow).</summary>
    public static class MT32KeyFollow
    {
        /// <summary>Pitch key follow ratios for index 0–16 (s1/s2 are slightly stretched tunings).</summary>
        public static readonly float[] Pitch =
            { -1f, -0.5f, -0.25f, 0f, 0.125f, 0.25f, 0.375f, 0.5f, 0.625f, 0.75f, 0.875f, 1f, 1.25f, 1.5f, 2f, 1.0025f, 1.005f };

        /// <summary>TVF key follow ratios for index 0–14.</summary>
        public static readonly float[] Filter =
            { -1f, -0.5f, -0.25f, 0f, 0.125f, 0.25f, 0.375f, 0.5f, 0.625f, 0.75f, 0.875f, 1f, 1.25f, 1.5f, 2f };

        /// <summary>Index of key follow 0 (fixed pitch).</summary>
        public const int Fixed = 3;
        /// <summary>Index of key follow 1/2.</summary>
        public const int Half = 7;
        /// <summary>Index of key follow 1 (normal keyboard tracking).</summary>
        public const int Normal = 11;
    }

    /// <summary>How the two partials of a pair are combined.</summary>
    public enum MT32PairMix
    {
        /// <summary>Both partials are mixed.</summary>
        Mix,
        /// <summary>The first partial is heard plus the ring modulation of both.</summary>
        RingWithTop,
        /// <summary>Only the ring modulation of both is heard.</summary>
        RingOnly,
        /// <summary>First partial to the left, second partial to the right.</summary>
        Stereo,
    }

    /// <summary>The 13 partial-pair structures of LA synthesis.</summary>
    public static class MT32Structure
    {
        /// <summary>Number of structures.</summary>
        public const int Count = 13;

        private static readonly bool[] TopPcm = { false, false, true, true, false, false, true, true, false, true, false, true, false };
        private static readonly bool[] BottomPcm = { false, false, false, false, true, true, true, true, false, false, true, true, false };
        private static readonly MT32PairMix[] Mixes =
        {
            MT32PairMix.Mix, MT32PairMix.RingWithTop, MT32PairMix.Mix, MT32PairMix.RingWithTop,
            MT32PairMix.Mix, MT32PairMix.RingWithTop, MT32PairMix.Mix, MT32PairMix.RingWithTop,
            MT32PairMix.RingOnly, MT32PairMix.RingOnly, MT32PairMix.RingOnly, MT32PairMix.RingOnly,
            MT32PairMix.Stereo,
        };

        private static readonly string[] Names =
        {
            "S + S", "S + Ring(S,S)", "P + S", "P + Ring(P,S)", "S + P", "S + Ring(S,P)", "P + P", "P + Ring(P,P)",
            "Ring(S,S)", "Ring(P,S)", "Ring(S,P)", "Ring(P,P)", "S | S stereo",
        };

        /// <summary>True if the first (top) partial of the pair plays PCM for structure byte 0–12.</summary>
        public static bool IsTopPcm(int structure) => TopPcm[Clamp(structure)];

        /// <summary>True if the second (bottom) partial of the pair plays PCM for structure byte 0–12.</summary>
        public static bool IsBottomPcm(int structure) => BottomPcm[Clamp(structure)];

        /// <summary>How the pair is combined for structure byte 0–12.</summary>
        public static MT32PairMix GetMix(int structure) => Mixes[Clamp(structure)];

        /// <summary>Short description for structure byte 0–12, e.g. "P + S".</summary>
        public static string GetName(int structure) => Names[Clamp(structure)];

        private static int Clamp(int s) => s < 0 ? 0 : s > 12 ? 12 : s;

        /// <summary>Structure byte: synth + synth.</summary>
        public const int SS = 0;
        /// <summary>Structure byte: synth + ring(synth, synth).</summary>
        public const int SRingS = 1;
        /// <summary>Structure byte: PCM + synth.</summary>
        public const int PS = 2;
        /// <summary>Structure byte: PCM + ring(PCM, synth).</summary>
        public const int PRingS = 3;
        /// <summary>Structure byte: synth + PCM.</summary>
        public const int SP = 4;
        /// <summary>Structure byte: synth + ring(synth, PCM).</summary>
        public const int SRingP = 5;
        /// <summary>Structure byte: PCM + PCM.</summary>
        public const int PP = 6;
        /// <summary>Structure byte: PCM + ring(PCM, PCM).</summary>
        public const int PRingP = 7;
        /// <summary>Structure byte: ring(synth, synth) only.</summary>
        public const int RingSS = 8;
        /// <summary>Structure byte: ring(PCM, synth) only.</summary>
        public const int RingPS = 9;
        /// <summary>Structure byte: ring(synth, PCM) only.</summary>
        public const int RingSP = 10;
        /// <summary>Structure byte: ring(PCM, PCM) only.</summary>
        public const int RingPP = 11;
        /// <summary>Structure byte: synth left, synth right.</summary>
        public const int SSStereo = 12;
    }

    /// <summary>
    /// The 58 parameters of one partial, stored in the exact MT-32 byte layout (see
    /// <see cref="MT32PartialOffset"/>), with fluent setters that take musical values. Used to author
    /// timbres in code, e.g. to upload a custom timbre with <see cref="MT32SysEx.TimbreTemp"/>.
    /// </summary>
    public sealed class MT32PartialParams
    {
        /// <summary>Number of bytes per partial.</summary>
        public const int Size = 58;

        /// <summary>The raw parameter bytes.</summary>
        public readonly byte[] Data = new byte[Size];

        /// <summary>Creates a neutral partial: square wave, pitch C4 tracking the keyboard, open filter, organ envelope.</summary>
        public MT32PartialParams()
        {
            Data[MT32PartialOffset.PitchCoarse] = 36;
            Data[MT32PartialOffset.PitchFine] = 50;
            Data[MT32PartialOffset.PitchKeyFollow] = MT32KeyFollow.Normal;
            Data[MT32PartialOffset.BenderSwitch] = 1;
            Data[MT32PartialOffset.PulseWidthVelocitySens] = 7;
            for (var i = 0; i < 5; i++) Data[MT32PartialOffset.PEnvLevel0 + i] = 50;
            Data[MT32PartialOffset.TvfCutoff] = 100;
            Data[MT32PartialOffset.TvfKeyFollow] = MT32KeyFollow.Fixed;
            Data[MT32PartialOffset.TvfBiasPoint] = 64;
            Data[MT32PartialOffset.TvfBiasLevel] = 7;
            Data[MT32PartialOffset.TvaLevel] = 100;
            Data[MT32PartialOffset.TvaVelocitySens] = 50;
            Data[MT32PartialOffset.TvaBiasPoint1] = 64;
            Data[MT32PartialOffset.TvaBiasLevel1] = 12;
            Data[MT32PartialOffset.TvaBiasPoint2] = 0;
            Data[MT32PartialOffset.TvaBiasLevel2] = 12;
            Data[MT32PartialOffset.TvaEnvTime1 + 4] = 10;
            for (var i = 0; i < 4; i++) Data[MT32PartialOffset.TvaEnvLevel1 + i] = 100;
        }

        /// <summary>Reads 58 bytes in MT-32 layout.</summary>
        public static MT32PartialParams FromBytes(ReadOnlySpan<byte> bytes)
        {
            var p = new MT32PartialParams();
            bytes.Slice(0, Size).CopyTo(p.Data);
            return p;
        }

        /// <summary>A deep copy.</summary>
        public MT32PartialParams Clone() => FromBytes(Data);

        /// <summary>Gets or sets a raw parameter byte.</summary>
        public byte this[int offset] { get => Data[offset]; set => Data[offset] = (byte)(value & 0x7F); }

        private static byte B(int v, int max) => (byte)(v < 0 ? 0 : v > max ? max : v);

        /// <summary>Synth partial with a square wave of pulse width 0–100.</summary>
        public MT32PartialParams Square(int pulseWidth = 0, int pwVelocitySens = 0)
        {
            Data[MT32PartialOffset.Waveform] = 0;
            Data[MT32PartialOffset.PulseWidth] = B(pulseWidth, 100);
            Data[MT32PartialOffset.PulseWidthVelocitySens] = B(pwVelocitySens + 7, 14);
            return this;
        }

        /// <summary>Synth partial with a sawtooth wave.</summary>
        public MT32PartialParams Saw()
        {
            Data[MT32PartialOffset.Waveform] = 1;
            return this;
        }

        /// <summary>PCM partial playing wave 0–127 (only used when the structure makes this partial PCM).</summary>
        public MT32PartialParams Pcm(int wave)
        {
            Data[MT32PartialOffset.Waveform] = 0;
            Data[MT32PartialOffset.PcmWave] = B(wave, 127);
            return this;
        }

        /// <summary>Pitch: transposition in semitones (−36..+60), fine tune in cents (−50..+50) and key follow index (see <see cref="MT32KeyFollow"/>).</summary>
        public MT32PartialParams Pitch(int semitones, int fineCents = 0, int keyFollow = MT32KeyFollow.Normal, bool bender = true)
        {
            Data[MT32PartialOffset.PitchCoarse] = B(36 + semitones, 96);
            Data[MT32PartialOffset.PitchFine] = B(50 + fineCents, 100);
            Data[MT32PartialOffset.PitchKeyFollow] = B(keyFollow, 16);
            Data[MT32PartialOffset.BenderSwitch] = (byte)(bender ? 1 : 0);
            return this;
        }

        /// <summary>Pitch LFO: rate, depth and mod wheel sensitivity, 0–100 each.</summary>
        public MT32PartialParams Lfo(int rate, int depth, int modSens = 40)
        {
            Data[MT32PartialOffset.LfoRate] = B(rate, 100);
            Data[MT32PartialOffset.LfoDepth] = B(depth, 100);
            Data[MT32PartialOffset.LfoModSens] = B(modSens, 100);
            return this;
        }

        /// <summary>
        /// Pitch envelope. Depth 0–10, velocity sensitivity 0–3, times 0–100, levels −50..+50
        /// (start, after T1, after T2, sustain, end after release T4).
        /// </summary>
        public MT32PartialParams PitchEnv(int depth, int t1, int t2, int t3, int t4, int l0, int l1, int l2, int sustain, int end,
            int velocitySens = 0, int timeKeyFollow = 0)
        {
            Data[MT32PartialOffset.PEnvDepth] = B(depth, 10);
            Data[MT32PartialOffset.PEnvVelocitySens] = B(velocitySens, 3);
            Data[MT32PartialOffset.PEnvTimeKeyFollow] = B(timeKeyFollow, 4);
            Data[MT32PartialOffset.PEnvTime1] = B(t1, 100);
            Data[MT32PartialOffset.PEnvTime1 + 1] = B(t2, 100);
            Data[MT32PartialOffset.PEnvTime1 + 2] = B(t3, 100);
            Data[MT32PartialOffset.PEnvTime1 + 3] = B(t4, 100);
            Data[MT32PartialOffset.PEnvLevel0] = B(l0 + 50, 100);
            Data[MT32PartialOffset.PEnvLevel0 + 1] = B(l1 + 50, 100);
            Data[MT32PartialOffset.PEnvLevel0 + 2] = B(l2 + 50, 100);
            Data[MT32PartialOffset.PEnvSustain] = B(sustain + 50, 100);
            Data[MT32PartialOffset.PEnvEnd] = B(end + 50, 100);
            return this;
        }

        /// <summary>TVF: cutoff 0–100, resonance 0–30, key follow index 0–14 (<see cref="MT32KeyFollow.Filter"/>).</summary>
        public MT32PartialParams Filter(int cutoff, int resonance = 0, int keyFollow = MT32KeyFollow.Half)
        {
            Data[MT32PartialOffset.TvfCutoff] = B(cutoff, 100);
            Data[MT32PartialOffset.TvfResonance] = B(resonance, 30);
            Data[MT32PartialOffset.TvfKeyFollow] = B(keyFollow, 14);
            return this;
        }

        /// <summary>TVF bias: point key (MIDI note 33–96), above (true) or below the point, level −7..+7.</summary>
        public MT32PartialParams FilterBias(int pointKey, bool above, int level)
        {
            var p = Math.Max(0, Math.Min(63, pointKey - 33));
            Data[MT32PartialOffset.TvfBiasPoint] = (byte)(above ? 64 + p : p);
            Data[MT32PartialOffset.TvfBiasLevel] = B(level + 7, 14);
            return this;
        }

        /// <summary>
        /// TVF envelope: depth 0–100, times T1–T5 0–100, levels L1–L3 and sustain 0–100, velocity
        /// sensitivity 0–100 and depth/time key follow 0–4.
        /// </summary>
        public MT32PartialParams FilterEnv(int depth, int t1, int t2, int t3, int t4, int t5, int l1, int l2, int l3, int sustain,
            int velocitySens = 0, int depthKeyFollow = 0, int timeKeyFollow = 0)
        {
            Data[MT32PartialOffset.TvfEnvDepth] = B(depth, 100);
            Data[MT32PartialOffset.TvfEnvVelocitySens] = B(velocitySens, 100);
            Data[MT32PartialOffset.TvfEnvDepthKeyFollow] = B(depthKeyFollow, 4);
            Data[MT32PartialOffset.TvfEnvTimeKeyFollow] = B(timeKeyFollow, 4);
            Data[MT32PartialOffset.TvfEnvTime1] = B(t1, 100);
            Data[MT32PartialOffset.TvfEnvTime1 + 1] = B(t2, 100);
            Data[MT32PartialOffset.TvfEnvTime1 + 2] = B(t3, 100);
            Data[MT32PartialOffset.TvfEnvTime1 + 3] = B(t4, 100);
            Data[MT32PartialOffset.TvfEnvTime1 + 4] = B(t5, 100);
            Data[MT32PartialOffset.TvfEnvLevel1] = B(l1, 100);
            Data[MT32PartialOffset.TvfEnvLevel1 + 1] = B(l2, 100);
            Data[MT32PartialOffset.TvfEnvLevel1 + 2] = B(l3, 100);
            Data[MT32PartialOffset.TvfEnvSustain] = B(sustain, 100);
            return this;
        }

        /// <summary>TVA: level 0–100 and velocity sensitivity −50..+50.</summary>
        public MT32PartialParams Level(int level, int velocitySens = 25)
        {
            Data[MT32PartialOffset.TvaLevel] = B(level, 100);
            Data[MT32PartialOffset.TvaVelocitySens] = B(velocitySens + 50, 100);
            return this;
        }

        /// <summary>TVA bias: two attenuation points (MIDI note, above/below) with level −12..0.</summary>
        public MT32PartialParams LevelBias(int point1Key, bool above1, int level1, int point2Key = 33, bool above2 = false, int level2 = 0)
        {
            var p1 = Math.Max(0, Math.Min(63, point1Key - 33));
            var p2 = Math.Max(0, Math.Min(63, point2Key - 33));
            Data[MT32PartialOffset.TvaBiasPoint1] = (byte)(above1 ? 64 + p1 : p1);
            Data[MT32PartialOffset.TvaBiasLevel1] = B(level1 + 12, 12);
            Data[MT32PartialOffset.TvaBiasPoint2] = (byte)(above2 ? 64 + p2 : p2);
            Data[MT32PartialOffset.TvaBiasLevel2] = B(level2 + 12, 12);
            return this;
        }

        /// <summary>TVA envelope: times T1–T5 and levels L1–L3, sustain (0–100), plus time key/velocity follow 0–4.</summary>
        public MT32PartialParams AmpEnv(int t1, int t2, int t3, int t4, int t5, int l1, int l2, int l3, int sustain,
            int timeKeyFollow = 0, int timeVelocityFollow = 0)
        {
            Data[MT32PartialOffset.TvaEnvTime1] = B(t1, 100);
            Data[MT32PartialOffset.TvaEnvTime1 + 1] = B(t2, 100);
            Data[MT32PartialOffset.TvaEnvTime1 + 2] = B(t3, 100);
            Data[MT32PartialOffset.TvaEnvTime1 + 3] = B(t4, 100);
            Data[MT32PartialOffset.TvaEnvTime1 + 4] = B(t5, 100);
            Data[MT32PartialOffset.TvaEnvLevel1] = B(l1, 100);
            Data[MT32PartialOffset.TvaEnvLevel1 + 1] = B(l2, 100);
            Data[MT32PartialOffset.TvaEnvLevel1 + 2] = B(l3, 100);
            Data[MT32PartialOffset.TvaEnvSustain] = B(sustain, 100);
            Data[MT32PartialOffset.TvaEnvTimeKeyFollow] = B(timeKeyFollow, 4);
            Data[MT32PartialOffset.TvaEnvTimeVelocityFollow] = B(timeVelocityFollow, 4);
            return this;
        }
    }

    /// <summary>
    /// A complete timbre: a name, two pair structures, a partial mute mask, an envelope mode and
    /// four partials, convertible to and from the 246-byte MT-32 timbre layout.
    /// </summary>
    public sealed class MT32Timbre
    {
        /// <summary>Number of bytes in a timbre (14 common + 4 × 58 partial).</summary>
        public const int Size = 246;
        /// <summary>Length of the name field.</summary>
        public const int NameLength = 10;

        /// <summary>Name (up to 10 ASCII characters).</summary>
        public string Name = "New Timbre";
        /// <summary>Structure byte 0–12 of partials 1+2 (see <see cref="MT32Structure"/>).</summary>
        public int Structure12;
        /// <summary>Structure byte 0–12 of partials 3+4.</summary>
        public int Structure34;
        /// <summary>Bit n set = partial n+1 sounds. 1 = partial 1 only, 3 = partials 1+2, 15 = all four.</summary>
        public int PartialMask = 1;
        /// <summary>True for "no sustain" envelope mode: envelopes run through even while the key is held and Note Off is ignored.</summary>
        public bool NoSustain;
        /// <summary>The four partials.</summary>
        public readonly MT32PartialParams[] Partials =
            { new MT32PartialParams(), new MT32PartialParams(), new MT32PartialParams(), new MT32PartialParams() };

        /// <summary>Creates a timbre with a name.</summary>
        public MT32Timbre(string name = "New Timbre") { Name = name; }

        /// <summary>Number of partials that sound (bits set in <see cref="PartialMask"/>).</summary>
        public int PartialCount
        {
            get { var c = 0; for (var i = 0; i < 4; i++) if ((PartialMask & (1 << i)) != 0) c++; return c; }
        }

        /// <summary>Writes the 246-byte MT-32 layout into <paramref name="dest"/>.</summary>
        public void Write(Span<byte> dest)
        {
            for (var i = 0; i < NameLength; i++)
            {
                var c = Name != null && i < Name.Length ? Name[i] : ' ';
                dest[i] = (byte)(c >= 32 && c < 127 ? c : '?');
            }
            dest[MT32TimbreOffset.Structure12] = (byte)Math.Max(0, Math.Min(12, Structure12));
            dest[MT32TimbreOffset.Structure34] = (byte)Math.Max(0, Math.Min(12, Structure34));
            dest[MT32TimbreOffset.PartialMute] = (byte)(PartialMask & 15);
            dest[MT32TimbreOffset.EnvMode] = (byte)(NoSustain ? 1 : 0);
            for (var p = 0; p < 4; p++)
                Partials[p].Data.AsSpan().CopyTo(dest.Slice(MT32TimbreOffset.FirstPartial + p * MT32PartialParams.Size));
        }

        /// <summary>Returns the 246-byte MT-32 layout.</summary>
        public byte[] ToBytes()
        {
            var b = new byte[Size];
            Write(b);
            return b;
        }

        /// <summary>Parses the 246-byte MT-32 layout.</summary>
        public static MT32Timbre FromBytes(ReadOnlySpan<byte> bytes)
        {
            var t = new MT32Timbre(ReadName(bytes))
            {
                Structure12 = Math.Min(12, (int)bytes[MT32TimbreOffset.Structure12]),
                Structure34 = Math.Min(12, (int)bytes[MT32TimbreOffset.Structure34]),
                PartialMask = bytes[MT32TimbreOffset.PartialMute] & 15,
                NoSustain = bytes[MT32TimbreOffset.EnvMode] != 0,
            };
            for (var p = 0; p < 4; p++)
                bytes.Slice(MT32TimbreOffset.FirstPartial + p * MT32PartialParams.Size, MT32PartialParams.Size).CopyTo(t.Partials[p].Data);
            return t;
        }

        /// <summary>Reads the 10-character name from timbre bytes (trailing spaces trimmed).</summary>
        public static string ReadName(ReadOnlySpan<byte> bytes)
        {
            var c = new char[NameLength];
            for (var i = 0; i < NameLength; i++) c[i] = bytes[i] >= 32 && bytes[i] < 127 ? (char)bytes[i] : ' ';
            return new string(c).TrimEnd();
        }

        /// <summary>A deep copy.</summary>
        public MT32Timbre Clone() => FromBytes(ToBytes());

        /// <summary>Partial <paramref name="i"/> (0–3).</summary>
        public MT32PartialParams this[int i] => Partials[i];
    }
}
