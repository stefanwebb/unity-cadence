// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.



namespace Sonority.Demos
{
    /// <summary>One demo scene as listed in the hub.</summary>
    public sealed class DemoInfo
    {
        /// <summary>Scene name (as in Build Settings).</summary>
        public string Scene;
        /// <summary>Card title.</summary>
        public string Title;
        /// <summary>One-line subtitle shown in the scene header.</summary>
        public string Tagline;
        /// <summary>Card description.</summary>
        public string Description;
        /// <summary>Feature tags shown on the card.</summary>
        public string[] Tags;
        /// <summary>Shown on the card when the scene is not in the build yet.</summary>
        public string LockedNote;
    }

    /// <summary>The list of demo scenes, in hub order.</summary>
    public static class DemoCatalog
    {
        /// <summary>Scene name of the hub.</summary>
        public const string HubScene = "Sonority Demo Hub";

        /// <summary>All demos (excluding the hub).</summary>
        public static readonly DemoInfo[] All =
        {
            new DemoInfo
            {
                Scene = "Sound Effects Playground",
                Title = "Sound Effects Playground",
                Tagline = "Sound events, voices, buses, ducking, ambience, footsteps, occlusion and live sfxr",
                Description = "Walk an arena full of sound: random containers, instance limits, cooldowns, priority stealing, orbiting 3D emitters, occlusion, ambient zones, footsteps per surface, a live bus mixer with ducking and an sfxr generator.",
                Tags = new[] { "SoundEvent", "Voices", "Buses", "Ducking", "sfxr", "3D" },
            },
            new DemoInfo
            {
                Scene = "Event Bus Integration",
                Title = "Event Bus Integration",
                Tagline = "Gameplay events drive sounds three ways, music events drive gameplay",
                Description = "An auto-playing mini game raises Zero-Alloc Events. Sounds bind via typed SoundOnEvent<T>, designer SoundEventTrigger rules with filters, and PlaySoundRequests. MIDI beats and markers come back over the bus.",
                Tags = new[] { "IEvent", "SoundOnEvent", "Filters", "Requests", "MIDI events" },
            },
            new DemoInfo
            {
                Scene = "MIDI Jukebox",
                Title = "MIDI Jukebox",
                Tagline = "Original songs composed in code, hot-swappable synthesizers, 16-channel mixer",
                Description = "Songs written with MidiBuilder play through any synth: SoundFont, DX7 FM, LA-like, OPL2/OPL3, chip PSG or sine. Switch live, mute and solo channels, change tempo and key, and watch the piano roll.",
                Tags = new[] { "MidiPlayer", "MidiBuilder", "Synth swap", "Mixer", "Piano roll" },
            },
            new DemoInfo
            {
                Scene = "Synth Playground",
                Title = "Synth Playground",
                Tagline = "Play every synthesizer from your keyboard and look inside",
                Description = "A playable keyboard for each engine: browse DX7 patches with algorithm diagrams and envelopes, drive the LA-like synth's LCD like a 1990 adventure game, flip the OPL between AdLib and SB16, watch chip macros.",
                Tags = new[] { "DX7", "LA-like", "OPL", "Chip", "Scope" },
            },
            new DemoInfo
            {
                Scene = "Adaptive Overworld",
                Title = "Adaptive Overworld",
                Tagline = "Layered interactive music in the style of a 64-bit era adventure",
                Description = "Roam a field: running adds percussion, enemies fade in danger layers, contact starts battle music with a stinger, and night swaps the melody. Lights pulse on the beat.",
                Tags = new[] { "Layers", "States", "Stingers", "MusicClock" },
                LockedNote = "Arrives with the adaptive-music update",
            },
            new DemoInfo
            {
                Scene = "Harbour Town",
                Title = "Harbour Town",
                Tagline = "Seamless interactive MIDI transitions in the style of iMUSE",
                Description = "Walk between locations in a harbour town. Each move queues a musical transition at the next decision point, a character arms a hook, and the LA-like synth's LCD shows where you are.",
                Tags = new[] { "Interactive MIDI", "Cues", "Hooks", "LA-like" },
                LockedNote = "Arrives with the adaptive-music update",
            },
            new DemoInfo
            {
                Scene = "Stem Music",
                Title = "Stems & Stingers",
                Tagline = "AudioClip stems, quantized segment switching and stingers",
                Description = "Toggle stem layers, switch segments on the next bar, fire stingers and watch the timeline: the adaptive toolkit for recorded music.",
                Tags = new[] { "Stems", "Segments", "Stingers", "Timeline" },
                LockedNote = "Arrives with the adaptive-music update",
            },
        };

        /// <summary>True if the scene is in the build list and can be loaded.</summary>
        public static bool IsAvailable(DemoInfo info) => info != null && UnityEngine.Application.CanStreamedLevelBeLoaded(info.Scene);

        /// <summary>Finds the entry for a scene name (or null).</summary>
        public static DemoInfo Find(string sceneName)
        {
            foreach (var d in All) if (d.Scene == sceneName) return d;
            return null;
        }
    }
}
