// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// Note-name parsing: "C4" = 60 (middle C), "F#3" = 54, "Bb2" = 46, "C-1" = 0, "G9" = 127.
    /// Accepts sharps (#, s), flats (b), double accidentals ("C##", "Dbb") and lower-case letters.
    /// </summary>
    public static class NoteName
    {
        private static readonly int[] LetterSemitones = { 9, 11, 0, 2, 4, 5, 7 }; // A B C D E F G

        /// <summary>Parses a note name; throws <see cref="FormatException"/> if invalid.</summary>
        public static int Parse(string name)
        {
            if (!TryParse(name, out var n)) throw new FormatException($"Invalid note name '{name}'. Expected e.g. C4, F#3, Bb2.");
            return n;
        }

        /// <summary>Parses a note name, or a plain MIDI number ("60").</summary>
        public static bool TryParse(string name, out int note)
        {
            note = 0;
            if (string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            if (int.TryParse(name, out var number))
            {
                note = number;
                return number >= 0 && number <= 127;
            }
            var c = char.ToUpperInvariant(name[0]);
            if (c < 'A' || c > 'G') return false;
            var semi = LetterSemitones[c - 'A'];
            var i = 1;
            while (i < name.Length)
            {
                var a = name[i];
                if (a == '#' || a == 's' || a == '♯') semi++;
                else if (a == 'b' || a == '♭') semi--;
                else break;
                i++;
            }
            if (i >= name.Length || !int.TryParse(name.Substring(i), out var octave)) return false;
            var n = (octave + 1) * 12 + semi;
            if (n < 0 || n > 127) return false;
            note = n;
            return true;
        }

        /// <summary>The name of a MIDI note with sharps, e.g. 61 → "C#4".</summary>
        public static string ToName(int note) => MidiNote.ToName(note);

        /// <summary>Pitch class name (no octave) of a note, e.g. 61 → "C#".</summary>
        public static string PitchClass(int note)
        {
            var s = MidiNote.ToName(((note % 12) + 12) % 12 + 60);
            return s.Substring(0, s.Length - 1);
        }
    }

    /// <summary>Scale interval patterns (semitones above the root) and helpers to pick notes from them.</summary>
    public static class Scale
    {
        /// <summary>Major (Ionian).</summary>
        public static readonly int[] Major = { 0, 2, 4, 5, 7, 9, 11 };
        /// <summary>Natural minor (Aeolian).</summary>
        public static readonly int[] Minor = { 0, 2, 3, 5, 7, 8, 10 };
        /// <summary>Harmonic minor.</summary>
        public static readonly int[] HarmonicMinor = { 0, 2, 3, 5, 7, 8, 11 };
        /// <summary>Melodic minor (ascending).</summary>
        public static readonly int[] MelodicMinor = { 0, 2, 3, 5, 7, 9, 11 };
        /// <summary>Dorian mode.</summary>
        public static readonly int[] Dorian = { 0, 2, 3, 5, 7, 9, 10 };
        /// <summary>Phrygian mode.</summary>
        public static readonly int[] Phrygian = { 0, 1, 3, 5, 7, 8, 10 };
        /// <summary>Lydian mode.</summary>
        public static readonly int[] Lydian = { 0, 2, 4, 6, 7, 9, 11 };
        /// <summary>Mixolydian mode.</summary>
        public static readonly int[] Mixolydian = { 0, 2, 4, 5, 7, 9, 10 };
        /// <summary>Locrian mode.</summary>
        public static readonly int[] Locrian = { 0, 1, 3, 5, 6, 8, 10 };
        /// <summary>Major pentatonic.</summary>
        public static readonly int[] MajorPentatonic = { 0, 2, 4, 7, 9 };
        /// <summary>Minor pentatonic.</summary>
        public static readonly int[] MinorPentatonic = { 0, 3, 5, 7, 10 };
        /// <summary>Blues (minor pentatonic plus the flat fifth).</summary>
        public static readonly int[] Blues = { 0, 3, 5, 6, 7, 10 };
        /// <summary>Whole tone.</summary>
        public static readonly int[] WholeTone = { 0, 2, 4, 6, 8, 10 };
        /// <summary>Chromatic.</summary>
        public static readonly int[] Chromatic = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };

        /// <summary>
        /// The note at a zero-based scale degree. Degrees beyond the scale wrap into higher octaves and
        /// negative degrees go below the root: Degree(60, Major, 7) = 72, Degree(60, Major, -1) = 59.
        /// </summary>
        public static int Degree(int root, int[] scale, int degree)
        {
            var n = scale.Length;
            var octave = degree >= 0 ? degree / n : -((-degree + n - 1) / n);
            var index = degree - octave * n;
            return root + octave * 12 + scale[index];
        }

        /// <summary>Degree with a note-name root, e.g. Degree("A3", Scale.Minor, 2).</summary>
        public static int Degree(string root, int[] scale, int degree) => Degree(NoteName.Parse(root), scale, degree);

        /// <summary>All notes of a scale from the root over <paramref name="octaves"/> octaves (plus the top root).</summary>
        public static int[] Notes(int root, int[] scale, int octaves = 1)
        {
            var result = new int[scale.Length * octaves + 1];
            for (var i = 0; i < result.Length; i++) result[i] = Degree(root, scale, i);
            return result;
        }

        /// <summary>Snaps a note to the nearest note of a scale (ties go down).</summary>
        public static int Quantize(int note, int root, int[] scale)
        {
            var best = note;
            var bestDist = int.MaxValue;
            for (var o = -1; o <= 1; o++)
            {
                foreach (var s in scale)
                {
                    var baseNote = note - ((((note - root) % 12) + 12) % 12) + s + o * 12;
                    var d = Math.Abs(baseNote - note);
                    if (d < bestDist || (d == bestDist && baseNote < best)) { bestDist = d; best = baseNote; }
                }
            }
            return best;
        }

        /// <summary>
        /// Builds a diatonic triad (or seventh chord with <paramref name="notes"/> = 4) on a scale degree:
        /// DiatonicChord(60, Major, 4) = G major triad (G4 B4 D5).
        /// </summary>
        public static int[] DiatonicChord(int root, int[] scale, int degree, int notes = 3)
        {
            var r = new int[notes];
            for (var i = 0; i < notes; i++) r[i] = Degree(root, scale, degree + 2 * i);
            return r;
        }
    }

    /// <summary>Chord qualities understood by <see cref="Chord"/>.</summary>
    public enum ChordQuality
    {
        /// <summary>Major triad (0 4 7).</summary>
        Major,
        /// <summary>Minor triad (0 3 7).</summary>
        Minor,
        /// <summary>Diminished triad (0 3 6).</summary>
        Diminished,
        /// <summary>Augmented triad (0 4 8).</summary>
        Augmented,
        /// <summary>Suspended second (0 2 7).</summary>
        Sus2,
        /// <summary>Suspended fourth (0 5 7).</summary>
        Sus4,
        /// <summary>Power chord (0 7 12).</summary>
        Power,
        /// <summary>Major seventh (0 4 7 11).</summary>
        Major7,
        /// <summary>Minor seventh (0 3 7 10).</summary>
        Minor7,
        /// <summary>Dominant seventh (0 4 7 10).</summary>
        Dominant7,
        /// <summary>Half-diminished seventh (0 3 6 10).</summary>
        HalfDiminished7,
        /// <summary>Diminished seventh (0 3 6 9).</summary>
        Diminished7,
        /// <summary>Minor-major seventh (0 3 7 11).</summary>
        MinorMajor7,
        /// <summary>Major sixth (0 4 7 9).</summary>
        Major6,
        /// <summary>Minor sixth (0 3 7 9).</summary>
        Minor6,
        /// <summary>Added ninth (0 4 7 14).</summary>
        Add9,
        /// <summary>Major ninth (0 4 7 11 14).</summary>
        Major9,
        /// <summary>Minor ninth (0 3 7 10 14).</summary>
        Minor9,
        /// <summary>Dominant ninth (0 4 7 10 14).</summary>
        Dominant9,
    }

    /// <summary>
    /// Chord construction: <c>Chord.Major("C4")</c> = {60, 64, 67}; <c>Chord.Parse("Am7")</c>;
    /// <c>Chord.Build(57, ChordQuality.Minor7, inversion: 1)</c>.
    /// </summary>
    public static class Chord
    {
        private static readonly int[][] Intervals =
        {
            new[] { 0, 4, 7 }, new[] { 0, 3, 7 }, new[] { 0, 3, 6 }, new[] { 0, 4, 8 },
            new[] { 0, 2, 7 }, new[] { 0, 5, 7 }, new[] { 0, 7, 12 },
            new[] { 0, 4, 7, 11 }, new[] { 0, 3, 7, 10 }, new[] { 0, 4, 7, 10 }, new[] { 0, 3, 6, 10 },
            new[] { 0, 3, 6, 9 }, new[] { 0, 3, 7, 11 }, new[] { 0, 4, 7, 9 }, new[] { 0, 3, 7, 9 },
            new[] { 0, 4, 7, 14 }, new[] { 0, 4, 7, 11, 14 }, new[] { 0, 3, 7, 10, 14 }, new[] { 0, 4, 7, 10, 14 },
        };

        // Longest suffixes first so "maj7" wins over "m".
        private static readonly KeyValuePair<string, ChordQuality>[] Suffixes =
        {
            new KeyValuePair<string, ChordQuality>("mmaj7", ChordQuality.MinorMajor7),
            new KeyValuePair<string, ChordQuality>("maj9", ChordQuality.Major9),
            new KeyValuePair<string, ChordQuality>("maj7", ChordQuality.Major7),
            new KeyValuePair<string, ChordQuality>("add9", ChordQuality.Add9),
            new KeyValuePair<string, ChordQuality>("dim7", ChordQuality.Diminished7),
            new KeyValuePair<string, ChordQuality>("sus2", ChordQuality.Sus2),
            new KeyValuePair<string, ChordQuality>("sus4", ChordQuality.Sus4),
            new KeyValuePair<string, ChordQuality>("m7b5", ChordQuality.HalfDiminished7),
            new KeyValuePair<string, ChordQuality>("min7", ChordQuality.Minor7),
            new KeyValuePair<string, ChordQuality>("M7", ChordQuality.Major7),
            new KeyValuePair<string, ChordQuality>("m9", ChordQuality.Minor9),
            new KeyValuePair<string, ChordQuality>("m7", ChordQuality.Minor7),
            new KeyValuePair<string, ChordQuality>("m6", ChordQuality.Minor6),
            new KeyValuePair<string, ChordQuality>("dim", ChordQuality.Diminished),
            new KeyValuePair<string, ChordQuality>("aug", ChordQuality.Augmented),
            new KeyValuePair<string, ChordQuality>("min", ChordQuality.Minor),
            new KeyValuePair<string, ChordQuality>("maj", ChordQuality.Major),
            new KeyValuePair<string, ChordQuality>("sus", ChordQuality.Sus4),
            new KeyValuePair<string, ChordQuality>("9", ChordQuality.Dominant9),
            new KeyValuePair<string, ChordQuality>("7", ChordQuality.Dominant7),
            new KeyValuePair<string, ChordQuality>("6", ChordQuality.Major6),
            new KeyValuePair<string, ChordQuality>("5", ChordQuality.Power),
            new KeyValuePair<string, ChordQuality>("+", ChordQuality.Augmented),
            new KeyValuePair<string, ChordQuality>("o", ChordQuality.Diminished),
            new KeyValuePair<string, ChordQuality>("m", ChordQuality.Minor),
            new KeyValuePair<string, ChordQuality>("", ChordQuality.Major),
        };

        /// <summary>The intervals (semitones above the root) of a quality. Returns a new array.</summary>
        public static int[] GetIntervals(ChordQuality quality) => (int[])Intervals[(int)quality].Clone();

        /// <summary>
        /// Builds a chord on a root. <paramref name="inversion"/> moves the lowest notes up an octave
        /// that many times (1 = first inversion).
        /// </summary>
        public static int[] Build(int root, ChordQuality quality, int inversion = 0)
        {
            var iv = Intervals[(int)quality];
            var notes = new int[iv.Length];
            for (var i = 0; i < iv.Length; i++) notes[i] = root + iv[i];
            for (var k = 0; k < inversion; k++)
            {
                var low = notes[0];
                Array.Copy(notes, 1, notes, 0, notes.Length - 1);
                notes[notes.Length - 1] = low + 12;
            }
            return notes;
        }

        /// <summary>Builds a chord on a note-name root.</summary>
        public static int[] Build(string root, ChordQuality quality, int inversion = 0) => Build(NoteName.Parse(root), quality, inversion);

        /// <summary>Major triad.</summary>
        public static int[] Major(string root) => Build(root, ChordQuality.Major);
        /// <summary>Minor triad.</summary>
        public static int[] Minor(string root) => Build(root, ChordQuality.Minor);
        /// <summary>Diminished triad.</summary>
        public static int[] Diminished(string root) => Build(root, ChordQuality.Diminished);
        /// <summary>Augmented triad.</summary>
        public static int[] Augmented(string root) => Build(root, ChordQuality.Augmented);
        /// <summary>Major seventh.</summary>
        public static int[] Major7(string root) => Build(root, ChordQuality.Major7);
        /// <summary>Minor seventh.</summary>
        public static int[] Minor7(string root) => Build(root, ChordQuality.Minor7);
        /// <summary>Dominant seventh.</summary>
        public static int[] Dominant7(string root) => Build(root, ChordQuality.Dominant7);
        /// <summary>Major triad on a MIDI note.</summary>
        public static int[] Major(int root) => Build(root, ChordQuality.Major);
        /// <summary>Minor triad on a MIDI note.</summary>
        public static int[] Minor(int root) => Build(root, ChordQuality.Minor);

        /// <summary>
        /// Parses chord symbols such as "C", "Am", "F#m7", "Bbmaj7", "G7", "Dsus4", "Edim", "C/E"
        /// (slash bass placed an octave below). The root octave defaults to <paramref name="defaultOctave"/>
        /// unless given ("C3maj7" is not supported; use "Cmaj7" with an octave argument).
        /// </summary>
        public static int[] Parse(string symbol, int defaultOctave = 4)
        {
            if (string.IsNullOrWhiteSpace(symbol)) throw new FormatException("Empty chord symbol.");
            symbol = symbol.Trim();
            string bass = null;
            var slash = symbol.IndexOf('/');
            if (slash > 0)
            {
                bass = symbol.Substring(slash + 1);
                symbol = symbol.Substring(0, slash);
            }
            var rootLen = 1;
            if (symbol.Length > 1 && (symbol[1] == '#' || symbol[1] == 'b')) rootLen = 2;
            var root = NoteName.Parse(symbol.Substring(0, rootLen) + defaultOctave);
            var suffix = symbol.Substring(rootLen);
            var quality = ChordQuality.Major;
            var found = false;
            foreach (var kv in Suffixes)
            {
                if (suffix == kv.Key) { quality = kv.Value; found = true; break; }
            }
            if (!found) throw new FormatException($"Unknown chord quality '{suffix}' in '{symbol}'.");
            var notes = Build(root, quality);
            if (bass == null) return notes;
            var b = NoteName.Parse(bass + defaultOctave);
            while (b >= notes[0]) b -= 12;
            var withBass = new int[notes.Length + 1];
            withBass[0] = b;
            Array.Copy(notes, 0, withBass, 1, notes.Length);
            return withBass;
        }
    }
}
