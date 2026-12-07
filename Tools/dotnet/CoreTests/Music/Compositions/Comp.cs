using System;
using System.Collections.Generic;
using System.Globalization;
using StefanWebb.Cadence.Midi;

namespace StefanWebb.Cadence.Tests.Music.Compositions
{
    /// <summary>
    /// Small composition toolkit on top of <see cref="MidiBuilder"/>: voice-led chord voicings, accented
    /// melody lines, arpeggios and bass figures. All demo music in Cadence is original and written with it.
    /// </summary>
    internal static class Comp
    {
        private static readonly Dictionary<MidiTrackBuilder, int[]> LastVoicing = new Dictionary<MidiTrackBuilder, int[]>();

        public static int N(string name) => NoteName.Parse(name);

        /// <summary>Channel setup at beat 0: volume, pan, reverb, chorus.</summary>
        public static MidiTrackBuilder Setup(this MidiTrackBuilder t, int volume, int pan = 64, int reverb = 50, int chorus = 0)
        {
            t.Volume(0, volume).Pan(0, pan).Reverb(0, reverb);
            if (chorus > 0) t.Chorus(0, chorus);
            return t;
        }

        /// <summary>Splits "G/B" into ("G", "B").</summary>
        private static (string Chord, string Bass) Split(string symbol)
        {
            var i = symbol.IndexOf('/');
            return i > 0 ? (symbol.Substring(0, i), symbol.Substring(i + 1)) : (symbol, null);
        }

        /// <summary>Pitch classes of a chord symbol (slash bass ignored).</summary>
        public static int[] PitchClasses(string symbol)
        {
            var notes = Chord.Parse(Split(symbol).Chord, 4);
            var pcs = new List<int>();
            foreach (var n in notes)
            {
                var pc = ((n % 12) + 12) % 12;
                if (!pcs.Contains(pc)) pcs.Add(pc);
            }
            return pcs.ToArray();
        }

        /// <summary>The bass note of a chord symbol (slash bass or root) in the octave starting at <paramref name="low"/>.</summary>
        public static int BassNote(string symbol, int low)
        {
            var (chord, bass) = Split(symbol);
            int pc;
            if (bass != null) pc = ((NoteName.Parse(bass + "4") % 12) + 12) % 12;
            else pc = ((Chord.Parse(chord, 4)[0] % 12) + 12) % 12;
            var n = low - ((low % 12) + 12) % 12 + pc;
            if (n < low) n += 12;
            return n;
        }

        /// <summary>A voicing of <paramref name="voices"/> notes in [low, high] that moves as little as possible from the track's previous one.</summary>
        public static int[] Voice(MidiTrackBuilder t, string symbol, int low, int high, int voices = 4)
        {
            var pcs = PitchClasses(symbol);
            LastVoicing.TryGetValue(t, out var prev);
            int[] best = null;
            var bestCost = double.MaxValue;
            for (var start = low; start < low + 12; start++)
            {
                var pc0 = ((start % 12) + 12) % 12;
                var idx = Array.IndexOf(pcs, pc0);
                if (idx < 0) continue;
                var v = new int[voices];
                var n = start;
                for (var k = 0; k < voices; k++)
                {
                    var pc = pcs[(idx + k) % pcs.Length];
                    while (((n % 12) + 12) % 12 != pc) n++;
                    v[k] = n;
                    n++;
                }
                if (v[voices - 1] > high) continue;
                double cost;
                if (prev == null || prev.Length != voices) cost = Math.Abs((v[0] + v[voices - 1]) / 2.0 - (low + high) / 2.0);
                else
                {
                    cost = 0;
                    for (var k = 0; k < voices; k++) cost += Math.Abs(v[k] - prev[k]);
                }
                if (cost < bestCost) { bestCost = cost; best = v; }
            }
            best = best ?? Chord.Parse(Split(symbol).Chord, 4);
            LastVoicing[t] = best;
            return best;
        }

        /// <summary>A sustained, voice-led chord.</summary>
        public static MidiTrackBuilder Pad(this MidiTrackBuilder t, double beat, double length, string chord, int low, int high, int velocity, int voices = 4)
        {
            foreach (var n in Voice(t, chord, low, high, voices)) t.Note(beat, length, n, velocity);
            return t;
        }

        /// <summary>
        /// A melody line in MidiTrackBuilder notation ("C5:1 D5:0.5 r:0.5 E5+G5:2"), with automatic accents:
        /// downbeats louder, offbeats softer. Returns the beat after the last note.
        /// </summary>
        public static double Line(this MidiTrackBuilder t, double start, string notation, int velocity, double gate = 0.92, double beatsPerBar = 4)
        {
            var beat = start;
            double length = 1;
            foreach (var raw in notation.Replace("|", " ").Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw == "|") continue;
                var parts = raw.Split(':');
                if (parts.Length > 1 && parts[1].Length > 0) length = ParseLength(parts[1]);
                var vel = velocity;
                var inBar = beat % beatsPerBar;
                if (Math.Abs(inBar) < 1e-6) vel += 8;
                else if (Math.Abs(inBar % 1.0) < 1e-6) vel += 2;
                else vel -= 6;
                if (parts.Length > 2) vel = int.Parse(parts[2], CultureInfo.InvariantCulture);
                var p = parts[0];
                if (p != "r" && p != "-")
                    foreach (var n in p.Split('+')) t.Note(beat, length * gate, NoteName.Parse(n), Math.Max(1, Math.Min(127, vel)));
                beat += length;
            }
            return beat;
        }

        private static double ParseLength(string s)
        {
            var slash = s.IndexOf('/');
            if (slash > 0) return double.Parse(s.Substring(0, slash), CultureInfo.InvariantCulture) / double.Parse(s.Substring(slash + 1), CultureInfo.InvariantCulture);
            return double.Parse(s, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// An arpeggio over a chord: <paramref name="pattern"/> lists chord-tone indices (0 = lowest of the
        /// voicing; 4 = lowest + octave for a 4-note chord...), one per step.
        /// </summary>
        public static MidiTrackBuilder Arp(this MidiTrackBuilder t, double beat, string chord, int low, int[] pattern, double step, int velocity, double gate = 0.9)
        {
            var pcs = PitchClasses(chord);
            var tones = new List<int>();
            var n = low;
            while (tones.Count < pcs.Length * 3)
            {
                if (Array.IndexOf(pcs, ((n % 12) + 12) % 12) >= 0) tones.Add(n);
                n++;
            }
            for (var i = 0; i < pattern.Length; i++)
            {
                if (pattern[i] < 0) continue;
                var vel = velocity + (i == 0 ? 6 : (i % 2 == 0 ? 0 : -6));
                t.Note(beat + i * step, step * gate, tones[Math.Min(tones.Count - 1, pattern[i])], vel);
            }
            return t;
        }

        /// <summary>
        /// A bass figure: tokens "R" (root/slash bass), "5" (fifth above), "8" (octave), "3"/"b3" (third),
        /// "7"/"b7", ">" (chromatic approach to the next chord's bass is not known here: use a scale step up), "r" (rest),
        /// each with a length ("R:1.5 5:0.5 R:2").
        /// </summary>
        public static MidiTrackBuilder Bass(this MidiTrackBuilder t, double beat, string chord, string figure, int low, int velocity, double gate = 0.85)
        {
            var root = BassNote(chord, low);
            var chordRoot = BassNote(Split(chord).Chord, low);
            double length = 1;
            foreach (var raw in figure.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = raw.Split(':');
                if (parts.Length > 1) length = ParseLength(parts[1]);
                int? note = null;
                switch (parts[0])
                {
                    case "R": note = root; break;
                    case "5": note = chordRoot + 7; break;
                    case "8": note = root + 12; break;
                    case "3": note = chordRoot + 4; break;
                    case "b3": note = chordRoot + 3; break;
                    case "7": note = chordRoot + 11; break;
                    case "b7": note = chordRoot + 10; break;
                    case "6": note = chordRoot + 9; break;
                    case "2": note = chordRoot + 2; break;
                    case "-5": note = chordRoot - 5; break;
                    case "r": break;
                    default: note = NoteName.Parse(parts[0]); break;
                }
                var inBar = beat % 4;
                var vel = velocity + (Math.Abs(inBar) < 1e-6 ? 8 : Math.Abs(inBar % 1) < 1e-6 ? 0 : -8);
                if (note.HasValue) t.Note(beat, length * gate, note.Value, Math.Min(127, vel));
                beat += length;
            }
            return t;
        }

        /// <summary>Clears voice-leading memory (between pieces).</summary>
        public static void Reset() => LastVoicing.Clear();
    }
}
