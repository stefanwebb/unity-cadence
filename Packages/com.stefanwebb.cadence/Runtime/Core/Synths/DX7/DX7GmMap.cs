// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// Maps the 128 General MIDI programs, and the GM percussion keys of channel 10, to the closest
    /// patches of the built-in banks (<see cref="DX7BuiltInBanks"/>), so a GM MIDI file plays
    /// sensibly on <see cref="DX7Synthesizer"/> with <see cref="DX7Synthesizer.GeneralMidiMapping"/> on.
    /// </summary>
    public static partial class DX7GmMap
    {
        /// <summary>The built-in bank and voice index for a GM program 0–127.</summary>
        public static void GetMelodic(int program, out int bank, out int voice)
        {
            var e = Melodic[program & 127];
            bank = e >> 5;
            voice = e & 31;
        }

        /// <summary>
        /// The built-in bank, voice and played MIDI note for a GM percussion key (35–81). Returns
        /// false for keys without a drum sound.
        /// </summary>
        public static bool TryGetDrum(int key, out int bank, out int voice, out int pitchNote)
        {
            bank = voice = pitchNote = 0;
            if (key < 0 || key > 127) return false;
            var e = Drums[key];
            if (e == 0) return false;
            bank = (e >> 13) & 3;
            voice = (e >> 8) & 31;
            pitchNote = e & 127;
            return true;
        }
    }
}
