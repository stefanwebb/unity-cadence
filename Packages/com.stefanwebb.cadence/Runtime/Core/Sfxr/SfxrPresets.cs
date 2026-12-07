// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>Categories of procedurally generated sound effects (see <see cref="SfxrPresets"/>).</summary>
    public enum SfxrPreset
    {
        /// <summary>Bright arpeggiated blip: coins, gems, pick-ups.</summary>
        PickupCoin,
        /// <summary>Fast downward zap: lasers, blasters.</summary>
        LaserShoot,
        /// <summary>Noisy rumble with punch: explosions, impacts.</summary>
        Explosion,
        /// <summary>Rising, often vibrating or repeating tone: power-ups, level-ups.</summary>
        PowerUp,
        /// <summary>Short harsh downward burst: damage, hits.</summary>
        HitHurt,
        /// <summary>Short upward sweep: jumps.</summary>
        Jump,
        /// <summary>Short neutral beep: menu selection.</summary>
        BlipSelect,
        /// <summary>Short low filtered noise thud: footsteps.</summary>
        Footstep,
        /// <summary>Very short, high, clean tick: UI buttons, toggles.</summary>
        UiClick,
        /// <summary>Creaking hinge or a heavy slam.</summary>
        Door,
        /// <summary>Shimmering, phased, rising tone: spells, sparkles.</summary>
        Magic,
        /// <summary>A plain sustained sine tone (useful for testing).</summary>
        Tone,
        /// <summary>Anything goes: same as <see cref="SfxrParams.Randomize"/>.</summary>
        Random,
    }

    /// <summary>
    /// Generators for each <see cref="SfxrPreset"/>. Every call with a different seed gives a different
    /// variation within the category; the same seed always gives the same parameters.
    /// </summary>
    public static class SfxrPresets
    {
        /// <summary>Number of presets (values of <see cref="SfxrPreset"/>).</summary>
        public const int Count = 13;

        /// <summary>Human-readable name of a preset ("Pickup / Coin", ...).</summary>
        public static string DisplayName(SfxrPreset preset)
        {
            switch (preset)
            {
                case SfxrPreset.PickupCoin: return "Pickup / Coin";
                case SfxrPreset.LaserShoot: return "Laser / Shoot";
                case SfxrPreset.Explosion: return "Explosion";
                case SfxrPreset.PowerUp: return "Power-up";
                case SfxrPreset.HitHurt: return "Hit / Hurt";
                case SfxrPreset.Jump: return "Jump";
                case SfxrPreset.BlipSelect: return "Blip / Select";
                case SfxrPreset.Footstep: return "Footstep";
                case SfxrPreset.UiClick: return "UI Click";
                case SfxrPreset.Door: return "Door";
                case SfxrPreset.Magic: return "Magic";
                case SfxrPreset.Tone: return "Tone";
                default: return "Random";
            }
        }

        /// <summary>Creates a new variation of <paramref name="preset"/> for <paramref name="seed"/>.</summary>
        public static SfxrParams Create(SfxrPreset preset, int seed)
        {
            var p = new SfxrParams();
            Apply(p, preset, seed);
            return p;
        }

        /// <summary>Overwrites <paramref name="p"/> with a variation of <paramref name="preset"/>.</summary>
        public static void Apply(SfxrParams p, SfxrPreset preset, int seed)
        {
            if (preset == SfxrPreset.Random) { p.Randomize(seed); return; }
            var r = new SfxrRandom(seed * 7919 + (int)preset * 104729);
            p.Reset();
            switch (preset)
            {
                case SfxrPreset.PickupCoin:
                    p.waveType = r.Chance(0.6f) ? SfxrWaveType.Square : SfxrWaveType.Sawtooth;
                    p.squareDuty = r.Range(0f, 0.6f);
                    p.startFrequency = r.Range(0.42f, 0.88f);
                    p.sustainTime = r.Range(0.02f, 0.12f);
                    p.decayTime = r.Range(0.12f, 0.42f);
                    p.sustainPunch = r.Range(0.3f, 0.62f);
                    if (r.Chance(0.6f)) { p.arpeggioSpeed = r.Range(0.5f, 0.72f); p.arpeggioMod = r.Range(0.2f, 0.6f); }
                    break;

                case SfxrPreset.LaserShoot:
                {
                    var w = r.NextInt(3);
                    p.waveType = w == 0 ? SfxrWaveType.Square : w == 1 ? SfxrWaveType.Sawtooth : SfxrWaveType.Sine;
                    if (w == 2 && r.Chance(0.5f)) p.waveType = SfxrWaveType.Square;
                    p.startFrequency = r.Range(0.5f, 1f);
                    p.minFrequency = System.Math.Max(0.2f, p.startFrequency - 0.2f - r.Range(0f, 0.6f));
                    p.slide = -r.Range(0.15f, 0.35f);
                    if (r.Chance(0.33f)) { p.startFrequency = r.Range(0.3f, 0.9f); p.minFrequency = r.Range(0f, 0.1f); p.slide = -r.Range(0.35f, 0.65f); }
                    if (r.Chance(0.5f)) { p.squareDuty = r.Range(0f, 0.5f); p.dutySweep = r.Range(0f, 0.2f); }
                    else { p.squareDuty = r.Range(0.4f, 0.9f); p.dutySweep = -r.Range(0f, 0.7f); }
                    p.sustainTime = r.Range(0.1f, 0.3f);
                    p.decayTime = r.Range(0.05f, 0.45f);
                    if (r.Chance(0.5f)) p.sustainPunch = r.Range(0f, 0.3f);
                    if (r.Chance(0.33f)) { p.phaserOffset = r.Range(0f, 0.2f); p.phaserSweep = -r.Range(0f, 0.2f); }
                    if (r.Chance(0.5f)) p.highPassCutoff = r.Range(0f, 0.3f);
                    break;
                }

                case SfxrPreset.Explosion:
                    p.waveType = r.Chance(0.75f) ? SfxrWaveType.Noise : SfxrWaveType.PinkNoise;
                    if (r.Chance(0.5f)) { p.startFrequency = r.Range(0.1f, 0.5f); p.slide = r.Range(-0.1f, 0.3f); }
                    else { var f = r.Range(0.2f, 0.9f); p.startFrequency = f * f; p.slide = r.Range(-0.2f, 0f); }
                    if (r.Chance(0.2f)) p.slide = 0f;
                    if (r.Chance(0.33f)) p.repeatSpeed = r.Range(0.3f, 0.8f);
                    p.sustainTime = r.Range(0.1f, 0.4f);
                    p.decayTime = r.Range(0.35f, 0.8f);
                    p.sustainPunch = r.Range(0.2f, 0.8f);
                    if (r.Chance(0.5f)) { p.phaserOffset = r.Range(-0.3f, 0.6f); p.phaserSweep = -r.Range(0f, 0.3f); }
                    if (r.Chance(0.33f)) { p.vibratoDepth = r.Range(0f, 0.7f); p.vibratoSpeed = r.Range(0f, 0.6f); }
                    if (r.Chance(0.33f)) { p.arpeggioSpeed = r.Range(0.6f, 0.9f); p.arpeggioMod = r.Range(-0.8f, 0.8f); }
                    if (r.Chance(0.5f)) { p.lowPassCutoff = r.Range(0.4f, 0.8f); p.lowPassSweep = -r.Range(0f, 0.25f); }
                    p.volume = 0.42f;
                    break;

                case SfxrPreset.PowerUp:
                    p.waveType = r.Chance(0.5f) ? SfxrWaveType.Sawtooth : SfxrWaveType.Square;
                    p.squareDuty = r.Range(0f, 0.6f);
                    if (r.Chance(0.5f))
                    {
                        p.startFrequency = r.Range(0.2f, 0.5f);
                        p.slide = r.Range(0.1f, 0.5f);
                        p.repeatSpeed = r.Range(0.4f, 0.8f);
                    }
                    else
                    {
                        p.startFrequency = r.Range(0.2f, 0.5f);
                        p.slide = r.Range(0.05f, 0.25f);
                        if (r.Chance(0.5f)) { p.vibratoDepth = r.Range(0f, 0.7f); p.vibratoSpeed = r.Range(0f, 0.6f); }
                    }
                    p.sustainTime = r.Range(0.05f, 0.4f);
                    p.decayTime = r.Range(0.1f, 0.5f);
                    break;

                case SfxrPreset.HitHurt:
                {
                    var w = r.NextInt(3);
                    p.waveType = w == 0 ? SfxrWaveType.Square : w == 1 ? SfxrWaveType.Sawtooth : SfxrWaveType.Noise;
                    if (p.waveType == SfxrWaveType.Square) p.squareDuty = r.Range(0f, 0.6f);
                    p.startFrequency = r.Range(0.2f, 0.8f);
                    p.slide = -r.Range(0.3f, 0.7f);
                    p.sustainTime = r.Range(0.02f, 0.1f);
                    p.decayTime = r.Range(0.1f, 0.3f);
                    if (r.Chance(0.5f)) p.highPassCutoff = r.Range(0f, 0.3f);
                    break;
                }

                case SfxrPreset.Jump:
                    p.waveType = SfxrWaveType.Square;
                    p.squareDuty = r.Range(0f, 0.6f);
                    p.startFrequency = r.Range(0.3f, 0.6f);
                    p.slide = r.Range(0.1f, 0.3f);
                    p.sustainTime = r.Range(0.1f, 0.4f);
                    p.decayTime = r.Range(0.1f, 0.3f);
                    if (r.Chance(0.5f)) p.highPassCutoff = r.Range(0f, 0.3f);
                    if (r.Chance(0.5f)) p.lowPassCutoff = r.Range(0.4f, 1f);
                    break;

                case SfxrPreset.BlipSelect:
                    p.waveType = r.Chance(0.5f) ? SfxrWaveType.Square : SfxrWaveType.Sawtooth;
                    if (p.waveType == SfxrWaveType.Square) p.squareDuty = r.Range(0f, 0.6f);
                    p.startFrequency = r.Range(0.2f, 0.6f);
                    p.sustainTime = r.Range(0.1f, 0.2f);
                    p.decayTime = r.Range(0.1f, 0.3f);
                    p.highPassCutoff = 0.1f;
                    break;

                case SfxrPreset.Footstep:
                    p.waveType = r.Chance(0.6f) ? SfxrWaveType.PinkNoise : SfxrWaveType.Noise;
                    p.startFrequency = r.Range(0.12f, 0.35f);
                    p.slide = -r.Range(0f, 0.1f);
                    p.attackTime = r.Range(0f, 0.03f);
                    p.sustainTime = r.Range(0.02f, 0.06f);
                    p.decayTime = r.Range(0.22f, 0.3f);
                    p.sustainPunch = r.Range(0.2f, 0.5f);
                    p.lowPassCutoff = r.Range(0.25f, 0.5f);
                    p.lowPassSweep = -r.Range(0.05f, 0.3f);
                    p.lowPassResonance = r.Range(0f, 0.3f);
                    p.highPassCutoff = r.Range(0.03f, 0.1f);
                    p.volume = 0.6f;
                    break;

                case SfxrPreset.UiClick:
                    p.waveType = r.Chance(0.5f) ? SfxrWaveType.Square : SfxrWaveType.Sine;
                    p.squareDuty = r.Range(0.2f, 0.7f);
                    p.startFrequency = r.Range(0.55f, 0.85f);
                    p.slide = r.Chance(0.5f) ? -r.Range(0f, 0.1f) : 0f;
                    p.sustainTime = r.Range(0.01f, 0.04f);
                    p.decayTime = r.Range(0.08f, 0.16f);
                    p.highPassCutoff = r.Range(0.15f, 0.3f);
                    p.volume = 0.4f;
                    break;

                case SfxrPreset.Door:
                    if (r.Chance(0.5f))
                    {
                        // Creak: low buzzy saw with slow irregular vibrato through a resonant low-pass.
                        p.waveType = SfxrWaveType.Sawtooth;
                        p.startFrequency = r.Range(0.1f, 0.18f);
                        p.slide = r.Range(-0.06f, 0.06f);
                        p.vibratoDepth = r.Range(0.15f, 0.35f);
                        p.vibratoSpeed = r.Range(0.25f, 0.5f);
                        p.attackTime = r.Range(0.1f, 0.25f);
                        p.sustainTime = r.Range(0.35f, 0.55f);
                        p.decayTime = r.Range(0.25f, 0.4f);
                        p.lowPassCutoff = r.Range(0.35f, 0.5f);
                        p.lowPassResonance = r.Range(0.4f, 0.7f);
                        p.highPassCutoff = r.Range(0.05f, 0.12f);
                    }
                    else
                    {
                        // Slam: heavy low noise thump with a long, darkening tail.
                        p.waveType = SfxrWaveType.PinkNoise;
                        p.startFrequency = r.Range(0.08f, 0.2f);
                        p.slide = -r.Range(0.02f, 0.1f);
                        p.sustainTime = r.Range(0.05f, 0.12f);
                        p.decayTime = r.Range(0.35f, 0.55f);
                        p.sustainPunch = r.Range(0.5f, 0.8f);
                        p.lowPassCutoff = r.Range(0.3f, 0.45f);
                        p.lowPassSweep = -r.Range(0.1f, 0.3f);
                        p.volume = 0.5f;
                    }
                    break;

                case SfxrPreset.Magic:
                    p.waveType = r.Chance(0.5f) ? SfxrWaveType.Sine : SfxrWaveType.Triangle;
                    p.startFrequency = r.Range(0.3f, 0.5f);
                    p.slide = r.Range(0.04f, 0.14f);
                    p.vibratoDepth = r.Range(0.15f, 0.35f);
                    p.vibratoSpeed = r.Range(0.45f, 0.7f);
                    p.phaserOffset = r.Range(0.1f, 0.3f);
                    p.phaserSweep = r.Range(-0.15f, 0.15f);
                    if (r.Chance(0.6f)) { p.repeatSpeed = r.Range(0.45f, 0.7f); p.arpeggioMod = r.Range(0.2f, 0.45f); p.arpeggioSpeed = r.Range(0.6f, 0.8f); }
                    p.attackTime = r.Range(0.05f, 0.2f);
                    p.sustainTime = r.Range(0.25f, 0.4f);
                    p.decayTime = r.Range(0.35f, 0.5f);
                    p.volume = 0.45f;
                    break;

                case SfxrPreset.Tone:
                    p.waveType = SfxrWaveType.Sine;
                    p.startFrequency = 0.35f;
                    p.sustainTime = 0.6f;
                    p.decayTime = 0.3f;
                    break;
            }
            p.seed = r.NextSeed();
            p.Validate();
        }
    }
}
