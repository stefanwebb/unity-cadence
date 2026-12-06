// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>Timbre groups a patch can select from.</summary>
    public enum MT32TimbreGroup
    {
        /// <summary>Preset group A (presets 0–63).</summary>
        A = 0,
        /// <summary>Preset group B (presets 64–127).</summary>
        B = 1,
        /// <summary>User timbre memory I-1..I-64.</summary>
        Memory = 2,
        /// <summary>Rhythm timbres R-1..R-64.</summary>
        Rhythm = 3,
    }

    /// <summary>Which MIDI channels the parts listen on.</summary>
    public enum MT32ChannelMapping
    {
        /// <summary>The MT-32 default: parts 1–8 on channels 2–9, rhythm on channel 10.</summary>
        Standard,
        /// <summary>The alternative mapping: parts 1–8 on channels 1–8, rhythm on channel 10.</summary>
        Alternate,
    }

    /// <summary>The four reverb types.</summary>
    public enum MT32ReverbMode
    {
        /// <summary>Small, dense room.</summary>
        Room = 0,
        /// <summary>Large, smooth concert hall.</summary>
        Hall = 1,
        /// <summary>Bright, dense plate.</summary>
        Plate = 2,
        /// <summary>Multi-tap stereo echo.</summary>
        TapDelay = 3,
    }

    /// <summary>
    /// One patch: what a program change selects (an entry of patch memory, and the first 8 bytes of
    /// a part's patch temp area).
    /// </summary>
    [Serializable]
    public struct MT32Patch
    {
        /// <summary>Timbre group.</summary>
        public MT32TimbreGroup TimbreGroup;
        /// <summary>Timbre number 0–63 within the group.</summary>
        public int TimbreNumber;
        /// <summary>Key shift −24..+24 semitones.</summary>
        public int KeyShift;
        /// <summary>Fine tune −50..+50 cents.</summary>
        public int FineTune;
        /// <summary>Pitch bender range 0–24 semitones.</summary>
        public int BenderRange;
        /// <summary>Assign mode 0–3 (POLY 1–4). 0–1 retrigger a key that is still sounding, 2–3 let repeated keys overlap.</summary>
        public int AssignMode;
        /// <summary>True if the part is sent to the reverb.</summary>
        public bool Reverb;

        /// <summary>Creates a patch selecting a timbre with default settings (bender range 12, reverb on).</summary>
        public MT32Patch(MT32TimbreGroup group, int number)
        {
            TimbreGroup = group;
            TimbreNumber = number;
            KeyShift = 0;
            FineTune = 0;
            BenderRange = 12;
            AssignMode = 0;
            Reverb = true;
        }

        /// <summary>The default patch for program <paramref name="program"/>: preset group A/B, timbre program % 64.</summary>
        public static MT32Patch Default(int program) =>
            new MT32Patch(program < 64 ? MT32TimbreGroup.A : MT32TimbreGroup.B, program & 63);

        /// <summary>Writes the 8 patch bytes.</summary>
        public void Write(Span<byte> dest)
        {
            dest[0] = (byte)TimbreGroup;
            dest[1] = (byte)Math.Max(0, Math.Min(63, TimbreNumber));
            dest[2] = (byte)Math.Max(0, Math.Min(48, KeyShift + 24));
            dest[3] = (byte)Math.Max(0, Math.Min(100, FineTune + 50));
            dest[4] = (byte)Math.Max(0, Math.Min(24, BenderRange));
            dest[5] = (byte)Math.Max(0, Math.Min(3, AssignMode));
            dest[6] = (byte)(Reverb ? 1 : 0);
            dest[7] = 0;
        }

        /// <summary>The 8 patch bytes.</summary>
        public byte[] ToBytes()
        {
            var b = new byte[MT32Address.PatchSize];
            Write(b);
            return b;
        }

        /// <summary>Parses 8 patch bytes.</summary>
        public static MT32Patch FromBytes(ReadOnlySpan<byte> b) => new MT32Patch
        {
            TimbreGroup = (MT32TimbreGroup)(b[0] & 3),
            TimbreNumber = b[1] & 63,
            KeyShift = Math.Min(48, (int)b[2]) - 24,
            FineTune = Math.Min(100, (int)b[3]) - 50,
            BenderRange = Math.Min(24, (int)b[4]),
            AssignMode = b[5] & 3,
            Reverb = b[6] != 0,
        };
    }

    /// <summary>One key of the rhythm setup map.</summary>
    [Serializable]
    public struct MT32RhythmKey
    {
        /// <summary>Timbre: 0–63 = user timbre memory I-1..I-64, 64–127 = rhythm timbre R-1..R-64.</summary>
        public int Timbre;
        /// <summary>Output level 0–100.</summary>
        public int Level;
        /// <summary>Panpot 0–14 (0 = right, 7 = centre, 14 = left).</summary>
        public int Pan;
        /// <summary>True if sent to the reverb.</summary>
        public bool Reverb;

        /// <summary>Creates a key mapping.</summary>
        public MT32RhythmKey(int timbre, int level, int pan, bool reverb)
        {
            Timbre = timbre;
            Level = level;
            Pan = pan;
            Reverb = reverb;
        }

        /// <summary>Writes the 4 bytes.</summary>
        public void Write(Span<byte> dest)
        {
            dest[0] = (byte)Math.Max(0, Math.Min(127, Timbre));
            dest[1] = (byte)Math.Max(0, Math.Min(100, Level));
            dest[2] = (byte)Math.Max(0, Math.Min(14, Pan));
            dest[3] = (byte)(Reverb ? 1 : 0);
        }

        /// <summary>Parses the 4 bytes.</summary>
        public static MT32RhythmKey FromBytes(ReadOnlySpan<byte> b) =>
            new MT32RhythmKey(b[0], Math.Min(100, (int)b[1]), Math.Min(14, (int)b[2]), b[3] != 0);
    }
}
