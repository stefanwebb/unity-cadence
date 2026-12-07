// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A designer-friendly "wave soundbank": General MIDI instruments and a drum kit built from your own
    /// <see cref="AudioClip"/>s, played by the <see cref="SoundFontSynthesizer"/>. This asset is itself a
    /// <see cref="SynthesizerAsset"/>, so MIDI players can use it directly.
    /// <para>
    /// At <see cref="CreateSynthesizer"/> (main thread) the clips' sample data is read and converted into an
    /// in-memory SoundFont, cached until the asset changes. <b>Clips must be readable</b>: set their import
    /// <i>Load Type</i> to <i>Decompress On Load</i> (streaming or compressed-in-memory clips cannot be read;
    /// such zones are skipped with a warning). Stereo clips become linked left/right sample pairs.
    /// </para>
    /// <para>
    /// Programs this bank does not define can fall back to another SoundFont, or to the built-in procedural
    /// General MIDI bank, so a game can replace just a few instruments.
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/Wave Soundbank (AudioClips)", fileName = "Wave Soundbank", order = 1)]
    public sealed class WaveSoundBankAsset : SynthesizerAsset
    {
        /// <summary>A volume envelope in seconds and a 0..1 sustain level.</summary>
        [Serializable]
        public struct Envelope
        {
            /// <summary>Attack time in seconds (linear fade-in).</summary>
            [Min(0f)] public float attack;
            /// <summary>Time in seconds to fall from the peak to the sustain level (0 = no decay).</summary>
            [Min(0f)] public float decay;
            /// <summary>Sustain level 0..1 (1 = stay at full level; 0 = the note dies after the decay).</summary>
            [Range(0f, 1f)] public float sustain;
            /// <summary>Release time in seconds after note-off.</summary>
            [Min(0f)] public float release;

            /// <summary>A short attack, no decay, full sustain and a 0.3 s release.</summary>
            public static Envelope Default => new Envelope { attack = 0.005f, decay = 0f, sustain = 1f, release = 0.3f };
        }

        /// <summary>One sample mapped to a key and velocity range.</summary>
        [Serializable]
        public sealed class SampleZone
        {
            /// <summary>The audio (Load Type must be Decompress On Load).</summary>
            public AudioClip clip;
            /// <summary>The MIDI key at which the clip plays at its recorded pitch (60 = middle C).</summary>
            [Range(0, 127)] public int rootKey = 60;
            /// <summary>Lowest key that plays this zone.</summary>
            [Range(0, 127)] public int keyLow;
            /// <summary>Highest key that plays this zone.</summary>
            [Range(0, 127)] public int keyHigh = 127;
            /// <summary>Lowest velocity that plays this zone.</summary>
            [Range(0, 127)] public int velocityLow;
            /// <summary>Highest velocity that plays this zone.</summary>
            [Range(0, 127)] public int velocityHigh = 127;
            /// <summary>Loop the clip while the note is held.</summary>
            public bool loop;
            /// <summary>Loop start in sample frames (with loopEnd 0, the whole clip loops).</summary>
            [Min(0)] public int loopStart;
            /// <summary>Loop end in sample frames, exclusive (0 = end of the clip).</summary>
            [Min(0)] public int loopEnd;
            /// <summary>Transposition in semitones.</summary>
            [Range(-48, 48)] public int tuneSemitones;
            /// <summary>Fine tuning in cents.</summary>
            [Range(-99, 99)] public int tuneCents;
            /// <summary>Level in dB (0 = as recorded).</summary>
            [Range(-48f, 0f)] public float volumeDb;
            /// <summary>Stereo position −1 (left) … 1 (right).</summary>
            [Range(-1f, 1f)] public float pan;
            /// <summary>Volume envelope.</summary>
            public Envelope envelope = Envelope.Default;
        }

        /// <summary>A melodic instrument selected by bank select + program change.</summary>
        [Serializable]
        public sealed class Instrument
        {
            /// <summary>Display name (also the preset name).</summary>
            public string name = "Instrument";
            /// <summary>Bank (bank select MSB); 0 for General MIDI.</summary>
            [Range(0, 127)] public int bank;
            /// <summary>Program number 0–127 (GM numbering, e.g. 0 = Acoustic Grand Piano).</summary>
            [Range(0, 127)] public int program;
            /// <summary>Sample zones; they may overlap to layer sounds.</summary>
            public List<SampleZone> zones = new List<SampleZone>();
        }

        /// <summary>One drum sound on a percussion key.</summary>
        [Serializable]
        public sealed class DrumSound
        {
            /// <summary>The percussion key (GM: 35–81, e.g. 36 kick, 38 snare, 42 closed hi-hat).</summary>
            [Range(0, 127)] public int key = 36;
            /// <summary>The audio (Load Type must be Decompress On Load).</summary>
            public AudioClip clip;
            /// <summary>Transposition in semitones.</summary>
            [Range(-24, 24)] public int tuneSemitones;
            /// <summary>Level in dB.</summary>
            [Range(-48f, 0f)] public float volumeDb;
            /// <summary>Stereo position −1 … 1.</summary>
            [Range(-1f, 1f)] public float pan;
            /// <summary>Sounds sharing a non-zero choke group cut each other off (e.g. 1 for all hi-hats).</summary>
            [Range(0, 127)] public int chokeGroup;
            /// <summary>Fade-out time after note-off; drums normally ring out, so keep this long.</summary>
            [Min(0f)] public float release = 2f;
        }

        /// <summary>Melodic instruments.</summary>
        public List<Instrument> instruments = new List<Instrument>();

        /// <summary>Drum sounds (played on the percussion channel, MIDI channel 10).</summary>
        public List<DrumSound> drumKit = new List<DrumSound>();

        /// <summary>The kit's program number on bank 128 (0 = GM standard kit).</summary>
        [Range(0, 127)] public int drumKitProgram;

        /// <summary>
        /// Optional SoundFont used for programs this bank does not define, and for drum keys its kit leaves empty
        /// (a percussion key without a zone in <see cref="drumKit"/> plays the fallback bank's kit). Melodic key ranges
        /// an instrument leaves empty are not filled in (they stay silent).
        /// </summary>
        [Tooltip("Optional SoundFont for programs this bank does not define and for drum keys the kit leaves empty.")]
        public SoundFontAsset fallbackSoundFont;

        /// <summary>When no fallback SoundFont is set, use the built-in procedural General MIDI bank for missing programs and drum keys.</summary>
        [Tooltip("If no fallback SoundFont is set, use the built-in procedural General MIDI bank for missing programs and drum keys.")]
        public bool proceduralGmFallback = true;

        /// <summary>Maximum simultaneous voices.</summary>
        [Range(8, 256)] public int polyphony = SoundFontSynthesizer.DefaultPolyphony;

        /// <summary>Sample interpolation quality.</summary>
        public SampleInterpolation interpolation = SampleInterpolation.Hermite;

        /// <summary>Reverb bus level.</summary>
        [Range(0f, 2f)] public float reverbLevel = 0.6f;

        /// <summary>Reverb room size.</summary>
        [Range(0f, 1f)] public float reverbRoomSize = 0.65f;

        /// <summary>Reverb high-frequency damping (as on <see cref="SoundFontSynthesizerAsset.reverbDamping"/>).</summary>
        [Range(0f, 1f), Tooltip("High-frequency damping of the reverb tail.")]
        public float reverbDamping = 0.45f;

        /// <summary>Chorus bus level.</summary>
        [Range(0f, 3f)] public float chorusLevel = 1.2f;

        /// <summary>Overall output gain.</summary>
        [Range(0f, 2f)] public float masterVolume = 1f;

        [NonSerialized] private SoundFontFile _built;
        [NonSerialized] private readonly List<string> _warnings = new List<string>();

        /// <summary>Warnings from the last build (unreadable clips, empty zones...).</summary>
        public IReadOnlyList<string> LastBuildWarnings => _warnings;

        /// <inheritdoc />
        public override ISynthesizer CreateSynthesizer()
        {
            var built = GetOrBuildSoundFont();
            var banks = new List<SoundFontFile> { built };
            if (fallbackSoundFont != null)
            {
                if (fallbackSoundFont.TryGetSoundFont(out var fb, out var error)) banks.Add(fb);
                else Debug.LogWarning($"[Cadence] Fallback SoundFont '{fallbackSoundFont.name}' could not be parsed ({error}).", this);
            }
            else if (proceduralGmFallback) banks.Add(ProceduralGeneralMidiBank.Shared);

            var synth = new SoundFontSynthesizer(banks, Mathf.Max(1, polyphony))
            {
                Interpolation = interpolation,
                ReverbLevel = reverbLevel,
                ReverbRoomSize = reverbRoomSize,
                ReverbDamping = reverbDamping,
                ChorusLevel = chorusLevel,
                MasterVolume = masterVolume,
            };
            return synth;
        }

        /// <summary>Returns the cached in-memory SoundFont, building it from the clips if needed. Main thread.</summary>
        public SoundFontFile GetOrBuildSoundFont()
        {
            if (_built != null) return _built;
            _warnings.Clear();
            _built = BuildSoundFont(_warnings);
            foreach (var w in _warnings) Debug.LogWarning("[Cadence] " + w, this);
            return _built;
        }

        /// <summary>Discards the cached SoundFont; the next synthesizer rebuilds it from the clips.</summary>
        public void InvalidateCache() => _built = null;

        private void OnValidate() => InvalidateCache();

        /// <summary>
        /// Builds a new SoundFont from the clips (main thread: reads AudioClip data). Problems are appended to
        /// <paramref name="warnings"/> and the affected zones skipped.
        /// </summary>
        public SoundFontFile BuildSoundFont(List<string> warnings = null)
        {
            var b = new SoundFontBuilder(name);
            b.Info.Software = "Cadence Wave Soundbank";
            var clipCache = new Dictionary<(AudioClip, int, int), SampleHeader[]>();

            foreach (var instrument in instruments)
            {
                if (instrument == null) continue;
                var label = string.IsNullOrEmpty(instrument.name) ? $"Program {instrument.program}" : instrument.name;
                var inst = b.AddInstrument(label);
                foreach (var zone in instrument.zones)
                {
                    if (zone == null) continue;
                    if (zone.clip == null) { warnings?.Add($"{name}: instrument '{label}' has a zone without a clip; skipped."); continue; }
                    var headers = GetSamples(b, zone.clip, zone.loop, zone.loopStart, zone.loopEnd, clipCache, warnings);
                    if (headers == null) continue;
                    for (var c = 0; c < headers.Length; c++)
                    {
                        var z = b.AddZone(inst, headers[c], Math.Min(zone.keyLow, zone.keyHigh), Math.Max(zone.keyLow, zone.keyHigh),
                            Math.Min(zone.velocityLow, zone.velocityHigh), Math.Max(zone.velocityLow, zone.velocityHigh));
                        z.SetGenerator(GeneratorType.OverridingRootKey, Mathf.Clamp(zone.rootKey, 0, 127));
                        if (zone.loop) z.SetGenerator(GeneratorType.SampleModes, 1);
                        ApplyCommon(z, zone.tuneSemitones, zone.tuneCents, zone.volumeDb, PanFor(zone.pan, c, headers.Length), zone.envelope);
                    }
                }
                if (inst.Zones.Count == 0) warnings?.Add($"{name}: instrument '{label}' has no playable zones.");
                b.AddPreset(label, instrument.bank, instrument.program, inst);
            }

            if (drumKit.Count > 0)
            {
                var kit = b.AddInstrument("Drum Kit");
                foreach (var drum in drumKit)
                {
                    if (drum == null || drum.clip == null) continue;
                    var headers = GetSamples(b, drum.clip, false, 0, 0, clipCache, warnings);
                    if (headers == null) continue;
                    for (var c = 0; c < headers.Length; c++)
                    {
                        var z = b.AddZone(kit, headers[c], drum.key, drum.key);
                        z.SetGenerator(GeneratorType.OverridingRootKey, drum.key);
                        if (drum.chokeGroup > 0) z.SetGenerator(GeneratorType.ExclusiveClass, drum.chokeGroup);
                        ApplyCommon(z, drum.tuneSemitones, 0, drum.volumeDb, PanFor(drum.pan, c, headers.Length),
                            new Envelope { attack = 0.001f, decay = 0f, sustain = 1f, release = drum.release });
                    }
                }
                b.AddPreset("Drum Kit", 128, drumKitProgram, kit);
            }
            return b.Build();
        }

        private static float PanFor(float pan, int channel, int channels)
        {
            if (channels < 2) return pan;
            return Mathf.Clamp(pan + (channel == 0 ? -1f : 1f), -1f, 1f);
        }

        private static void ApplyCommon(InstrumentZone z, int semitones, int cents, float volumeDb, float pan, Envelope env)
        {
            if (semitones != 0) z.SetGenerator(GeneratorType.CoarseTune, semitones);
            if (cents != 0) z.SetGenerator(GeneratorType.FineTune, cents);
            // The sampler scales static attenuation by 0.4 (EMU convention), so store dB × 25 centibels.
            if (volumeDb < 0f) z.SetGenerator(GeneratorType.InitialAttenuation, Mathf.Clamp(Mathf.RoundToInt(-volumeDb * 25f), 0, 1440));
            if (Mathf.Abs(pan) > 0.001f) z.SetGenerator(GeneratorType.Pan, Mathf.RoundToInt(Mathf.Clamp(pan, -1f, 1f) * 500f));
            z.SetGenerator(GeneratorType.AttackVolEnv, Timecents(env.attack));
            z.SetGenerator(GeneratorType.ReleaseVolEnv, Timecents(Mathf.Max(0.002f, env.release)));
            if (env.sustain < 0.999f)
            {
                var sustainCb = env.sustain <= 0.0001f ? 1440 : Mathf.Min(1440, Mathf.RoundToInt(-200f * Mathf.Log10(env.sustain)));
                // SF2 decay times are for a full 96 dB fall; scale so the sustain level is reached after env.decay.
                var full = env.decay <= 0f ? 0.001f : env.decay * 960f / Mathf.Max(1, Mathf.Min(960, sustainCb));
                z.SetGenerator(GeneratorType.DecayVolEnv, Timecents(full));
                z.SetGenerator(GeneratorType.SustainVolEnv, sustainCb);
            }
        }

        private static int Timecents(float seconds) =>
            seconds <= 0.001f ? -12000 : Mathf.Clamp(Mathf.RoundToInt(1200f * Mathf.Log(seconds, 2f)), -12000, 8000);

        /// <summary>Reads a clip (once per clip and loop setting) and adds it as one mono or two stereo samples.</summary>
        private SampleHeader[] GetSamples(SoundFontBuilder b, AudioClip clip, bool loop, int loopStart, int loopEnd,
            Dictionary<(AudioClip, int, int), SampleHeader[]> cache, List<string> warnings)
        {
            var key = (clip, loop ? loopStart : -1, loop ? loopEnd : -1);
            if (cache.TryGetValue(key, out var cached)) return cached;

            float[] interleaved;
            int frames, channels;
            if (!TryReadClip(clip, out interleaved, out frames, out channels, out var problem))
            {
                warnings?.Add($"{name}: cannot read AudioClip '{clip.name}' ({problem}). Set its Load Type to 'Decompress On Load' in the import settings.");
                cache[key] = null;
                return null;
            }

            int ls = -1, le = -1;
            if (loop)
            {
                le = loopEnd <= 0 || loopEnd > frames ? frames : loopEnd;
                ls = Mathf.Clamp(loopStart, 0, Mathf.Max(0, le - 2));
                if (le - ls < 2) { ls = -1; le = -1; }
            }

            var use = Math.Min(channels, 2);
            var headers = new SampleHeader[use];
            for (var c = 0; c < use; c++)
            {
                var data = new float[frames];
                if (channels == 1) Array.Copy(interleaved, data, frames);
                else for (var i = 0; i < frames; i++) data[i] = interleaved[i * channels + c];
                var suffix = use == 2 ? (c == 0 ? " L" : " R") : "";
                headers[c] = b.AddSample(clip.name + suffix, data, clip.frequency, 60, 0, ls, le);
            }
            if (use == 2) b.LinkStereo(headers[0], headers[1]);
            cache[key] = headers;
            return headers;
        }

        /// <summary>Reads an AudioClip's PCM data (main thread). Returns false with a reason if Unity cannot provide it.</summary>
        public static bool TryReadClip(AudioClip clip, out float[] interleaved, out int frames, out int channels, out string problem)
        {
            interleaved = null;
            frames = 0;
            channels = 0;
            problem = null;
            if (clip == null) { problem = "no clip"; return false; }
            if (clip.loadType == AudioClipLoadType.Streaming) { problem = "the clip is streamed"; return false; }
            if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData()) { problem = "audio data could not be loaded"; return false; }
            frames = clip.samples;
            channels = clip.channels;
            if (frames <= 0 || channels <= 0) { problem = "the clip is empty"; return false; }
            interleaved = new float[frames * channels];
            if (!clip.GetData(interleaved, 0))
            {
                problem = clip.loadType == AudioClipLoadType.CompressedInMemory ? "the clip is compressed in memory" : "GetData failed";
                interleaved = null;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Sets the key range of every zone of an instrument from the root keys: each key goes to the zone with the
        /// nearest root (splits halfway between neighbouring roots; the lowest and highest roots extend to 0/127).
        /// Zones sharing a root (e.g. velocity layers) get the same range.
        /// </summary>
        public static void AutoAssignKeyRanges(Instrument instrument)
        {
            if (instrument == null || instrument.zones.Count == 0) return;
            var roots = new List<int>();
            foreach (var z in instrument.zones)
                if (z != null && !roots.Contains(z.rootKey)) roots.Add(z.rootKey);
            roots.Sort();
            foreach (var z in instrument.zones)
            {
                if (z == null) continue;
                var i = roots.IndexOf(z.rootKey);
                z.keyLow = Mathf.Clamp(i == 0 ? 0 : (roots[i - 1] + roots[i]) / 2 + 1, 0, 127);
                z.keyHigh = Mathf.Clamp(i == roots.Count - 1 ? 127 : (roots[i] + roots[i + 1]) / 2, 0, 127);
            }
        }
    }
}
