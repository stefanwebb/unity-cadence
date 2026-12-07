using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StefanWebb.Cadence.Dsp;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Music;
using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.SoundFont;
using Xunit;

namespace StefanWebb.Cadence.Tests.Music.Compositions
{
    /// <summary>The heavy offline renders run alone, so they do not skew timing-sensitive benchmarks of other areas.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class MusicRenderCollection
    {
        public const string Name = "Music renders";
    }

    /// <summary>
    /// Builds the original demo compositions, checks them, writes the .mid files into
    /// <c>Assets/Cadence Demos/Music</c> (only when their bytes change) and renders listening demos to
    /// Tools/out. Audio stems for the stem player are rendered into <c>Assets/Cadence Demos/Music/Stems</c>
    /// when they are missing or when the environment variable CADENCE_RENDER_STEMS=1 is set.
    /// </summary>
    [Collection(MusicRenderCollection.Name)]
    public class DemoMusicTests
    {
        internal static string RepoRoot => Path.GetFullPath(Path.Combine(TestUtil.OutDir, "..", ".."));
        internal static string MusicDir => Path.Combine(RepoRoot, "Assets", "Cadence Demos", "Music");

        /// <summary>Every demo MIDI file: relative path → builder.</summary>
        internal static List<(string Path, Func<MidiBuilder> Build)> AllSongs()
        {
            var list = new List<(string, Func<MidiBuilder>)>
            {
                ("Overworld/Overworld.mid", OverworldTheme.Build),
                ("Overworld/Battle.mid", BattleTheme.Build),
                ("Overworld/Overworld_To_Battle.mid", BattleTheme.BuildTransitionIn),
                ("Overworld/Battle_To_Overworld.mid", BattleTheme.BuildTransitionOut),
                ("Town/Harbour.mid", TownSuite.Harbour),
                ("Town/Market.mid", TownSuite.Market),
                ("Town/Tavern.mid", TownSuite.Tavern),
                ("Town/Lighthouse.mid", TownSuite.Lighthouse),
                ("Dungeon/Dungeon.mid", DungeonTheme.Build),
                ("Stingers/ItemGet.mid", Stingers.ItemGet),
                ("Stingers/SecretFound.mid", Stingers.SecretFound),
                ("Stingers/Danger.mid", Stingers.Danger),
                ("Stingers/VictoryFanfare.mid", Stingers.VictoryFanfare),
            };
            foreach (var (a, b) in TownSuite.Neighbours)
            {
                var x = a; var y = b;
                list.Add(($"Town/Bridges/{x}_To_{y}.mid", () => TownSuite.Bridge(x, y)));
                list.Add(($"Town/Bridges/{y}_To_{x}.mid", () => TownSuite.Bridge(y, x)));
            }
            return list;
        }

        private static ISynthesizer Synth() => new SoundFontSynthesizer(ProceduralGeneralMidiBank.Shared);

        private static void WriteIfChanged(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
            File.WriteAllBytes(path, bytes);
        }

        [Fact]
        public void Compositions_AreValid_AndWrittenToAssets()
        {
            foreach (var (rel, build) in AllSongs())
            {
                var file = build().Build();
                var bytes = file.ToBytes();
                var back = MidiFile.Read(bytes);
                var seq = back.ToSequence();
                Assert.True(seq.NoteCount > 0, rel);
                Assert.True(seq.DurationSeconds > 1, rel);
                // Every note-on has a matching note-off, inside the MIDI range.
                var open = new Dictionary<int, int>();
                for (var i = 0; i < seq.EventCount; i++)
                {
                    var e = seq.GetEvent(i);
                    if (e.Kind != MidiEventKind.Channel) continue;
                    var key = (e.Message.Channel << 7) | e.Message.Data1;
                    if (e.Message.IsNoteOn) open[key] = (open.TryGetValue(key, out var c) ? c : 0) + 1;
                    else if (e.Message.IsNoteOff) open[key] = (open.TryGetValue(key, out var c2) ? c2 : 0) - 1;
                }
                Assert.All(open.Values, v => Assert.Equal(0, v));
                // Marker scripts compile without warnings.
                var cue = new InteractiveCue(Path.GetFileNameWithoutExtension(rel), seq, new MusicHookTable());
                Assert.True(cue.Warnings.Count == 0, rel + ": " + string.Join("; ", cue.Warnings));
                WriteIfChanged(Path.Combine(MusicDir, rel), bytes);
            }
        }

        [Fact]
        public void LoopingSongs_LoopOnBarLines_WithDecisionPoints()
        {
            foreach (var (rel, build) in AllSongs().Where(s => !s.Path.Contains("Stingers") && !s.Path.Contains("Bridges") && !s.Path.Contains("_To_")))
            {
                var seq = build().BuildSequence();
                var map = seq.TempoMap;
                Assert.True(map.TicksToMusicalPosition(seq.LengthTicks).IsOnBar, rel);
                var end = seq.LoopEndTick >= 0 ? seq.LoopEndTick : seq.LengthTicks;
                Assert.True(map.TicksToMusicalPosition(end).IsOnBar, rel);
                var cue = new InteractiveCue(rel, seq);
                Assert.True(cue.DecisionPoints.Count >= 2, rel);
            }
        }

        // ---- Listening renders (Tools/out) -------------------------------------------------------

        private static (float[] L, float[] R) RenderEngine(MidiPlaybackEngine engine, double seconds, Action<double> perBlock = null, int block = 512)
        {
            var sr = engine.SampleRate;
            var frames = (int)(seconds * sr);
            var l = new float[frames];
            var r = new float[frames];
            for (var pos = 0; pos < frames; pos += block)
            {
                perBlock?.Invoke((double)pos / sr);
                var n = Math.Min(block, frames - pos);
                engine.Render(l.AsSpan(pos, n), r.AsSpan(pos, n));
            }
            return (l, r);
        }

        private static void CheckAudio(string name, float[] l, float[] r)
        {
            Assert.True(TestUtil.AllFinite(l) && TestUtil.AllFinite(r), name);
            var peak = Math.Max(TestUtil.Peak(l), TestUtil.Peak(r));
            Assert.True(peak < 1.0f, $"{name}: peak {peak}");
            Assert.True(TestUtil.Rms(l) > 0.005, $"{name}: too quiet");
        }

        [Fact]
        public void Render_AllSongs_ToOut()
        {
            foreach (var (rel, build) in AllSongs())
            {
                var seq = build().BuildSequence();
                var res = MidiOfflineRenderer.Render(seq, Synth(), new OfflineRenderOptions { SampleRate = 32000, TailSeconds = 2.5 });
                CheckAudio(rel, res.Left, res.Right);
                res.SaveWav(Path.Combine(TestUtil.OutDir, "Music_" + rel.Replace('/', '_').Replace(".mid", ".wav")));
            }
        }

        [Fact]
        public void Render_TownSuite_WithScriptedRoomChanges()
        {
            var music = new InteractiveMusicEngine();
            var cues = new Dictionary<string, InteractiveCue>();
            foreach (var loc in TownSuite.Locations)
            {
                var build = AllSongs().First(s => s.Path == $"Town/{loc}.mid").Build;
                cues[loc] = music.AddCue(new InteractiveCue(loc, build().BuildSequence(), music.Hooks));
            }
            foreach (var (a, b) in TownSuite.Neighbours)
            {
                foreach (var (x, y) in new[] { (a, b), (b, a) })
                {
                    music.AddCue(new InteractiveCue($"{x}_To_{y}", TownSuite.Bridge(x, y).BuildSequence(), music.Hooks) { IsBridge = true });
                    music.Transitions.Add(x, y, MusicTiming.NextDecisionPoint, bridge: $"{x}_To_{y}");
                }
            }
            music.RebuildTransitions();
            var engine = new MidiPlaybackEngine(Synth(), 32000);
            music.Attach(engine);
            music.Play("Harbour");

            var script = new List<(double T, Action A)>
            {
                (7.0, () => music.SetHook("fog", 1)),
                (14.0, () => music.SetHook("fog", 0)),
                (17.0, () => music.RequestCue("Market")),
                (30.0, () => music.SetHook("suspicious", 1)),
                (45.0, () => music.SetHook("suspicious", 0)),
                (52.0, () => music.RequestCue("Tavern")),
                (60.0, () => music.SetHook("bard", 1)),
                (78.0, () => music.RequestCue("Lighthouse")),
                (88.0, () => music.SetHook("beam", 1)),
                (100.0, () => music.RequestCue("Harbour")),
            };
            var next = 0;
            var changes = new List<string>();
            var (l, r) = RenderEngine(engine, 118, t =>
            {
                while (next < script.Count && t >= script[next].T) script[next++].A();
                while (music.Events.TryDequeue(out var e))
                    if (e.Type == InteractiveMusicEventType.CueChanged) changes.Add(music.GetCue(e.CueId)?.Name);
            });
            CheckAudio("town", l, r);
            TestUtil.SaveWav("Music_TownSuite_Interactive.wav", l, r, 32000);
            Assert.Equal(new[] { "Harbour_To_Market", "Market", "Market_To_Tavern", "Tavern", "Tavern_To_Lighthouse", "Lighthouse", "Lighthouse_To_Harbour", "Harbour" }, changes);
        }

        [Fact]
        public void Render_Overworld_MorphingThroughStates()
        {
            var sm = OverworldStateMachine();
            var music = new InteractiveMusicEngine();
            var field = music.AddCue(new InteractiveCue("overworld", OverworldTheme.Build().BuildSequence(), music.Hooks));
            var battle = music.AddCue(new InteractiveCue("battle", BattleTheme.Build().BuildSequence(), music.Hooks));
            var engine = new MidiPlaybackEngine(Synth(), 32000);
            music.Attach(engine);
            music.Play("overworld");
            sm.SetState("Explore");
            sm.SnapToTargets();
            var channels = LayerChannels;

            var script = new List<(double T, Action A)>
            {
                (8, () => sm.SetState("Riding")),
                (20, () => sm.SetStateActive("EnemyNear", true)),
                (28, () => sm.SetStateActive("Battle", true)),
                (46, () => { sm.SetStateActive("Battle", false); sm.SetStateActive("EnemyNear", false); sm.SetState("Explore"); }),
                (56, () => sm.SetStateActive("Night", true)),
            };
            var next = 0;
            var lastT = 0.0;
            var (l, r) = RenderEngine(engine, 76, t =>
            {
                while (next < script.Count && t >= script[next].T) script[next++].A();
                sm.Update(t - lastT, 0.5, 4);
                lastT = t;
                if (sm.TryConsumeSongChange(out var song, out var by))
                    music.RequestCue(song, new TransitionRule { Timing = by?.SongTiming ?? MusicTiming.NextBar, Mapping = PositionMapping.SameBar });
                for (var i = 0; i < sm.Layers.Count; i++)
                    foreach (var ch in channels[sm.Layers[i].Name]) engine.Sequencer.SetChannelVolume(ch, sm.GetLayerVolume(i));
            }, 1024);
            CheckAudio("overworld morph", l, r);
            TestUtil.SaveWav("Music_Overworld_LayeredStates.wav", l, r, 32000);
        }

        internal static readonly Dictionary<string, int[]> LayerChannels = new Dictionary<string, int[]>
        {
            { "base", new[] { 0, 1, 3 } },
            { "melody", new[] { 2 } },
            { "riding", new[] { 4, 9 } },
            { "danger", new[] { 5, 6 } },
            { "night", new[] { 7, 8 } },
        };

        internal static MusicStateMachine OverworldStateMachine()
        {
            var layers = LayerChannels.Keys.Select(k => new MusicLayer(k)).ToArray();
            var states = new[]
            {
                new MusicState("Explore") { FadeTime = 2 }.SetLayer("base", 1).SetLayer("melody", 1),
                new MusicState("Riding", 1) { FadeTime = 1 }.SetLayer("base", 1).SetLayer("melody", 1).SetLayer("riding", 1),
                new MusicState("EnemyNear", 5) { FadeTime = 2, FadeUnit = MusicTimeUnit.Beats }.SetLayer("base", 1).SetLayer("melody", 0.5f).SetLayer("riding", 0.6f).SetLayer("danger", 1),
                new MusicState("Battle", 10) { FadeTime = 0.25, Song = "battle", SongTiming = MusicTiming.NextBar }.SetLayer("base", 1).SetLayer("melody", 1).SetLayer("riding", 1).SetLayer("danger", 1),
                new MusicState("Night", 3) { Additive = true, FadeTime = 4 }.SetLayer("night", 1).SetLayer("melody", 0.35f).SetLayer("riding", 0f),
            };
            return new MusicStateMachine(layers, states) { DefaultSong = "overworld" };
        }

        // ---- Stems ---------------------------------------------------------------------------

        private const int StemRate = 22050;

        /// <summary>Renders a song with only <paramref name="channels"/> audible, once through, plus a tail.</summary>
        internal static (float[] L, float[] R) RenderStem(MidiSequence seq, int[] channels, double tailSeconds)
        {
            var engine = new MidiPlaybackEngine(Synth(), StemRate);
            var s = engine.Sequencer;
            s.Load(seq);
            for (var c = 0; c < 16; c++) s.SetChannelMute(c, Array.IndexOf(channels, c) < 0);
            s.LoopEnabled = false;
            s.Play();
            return RenderEngine(engine, seq.DurationSeconds + tailSeconds);
        }

        internal static readonly (string File, Func<MidiBuilder> Song, int[] Channels)[] StemPlan =
        {
            ("Overworld_base.wav", OverworldTheme.Build, LayerChannels["base"]),
            ("Overworld_melody.wav", OverworldTheme.Build, LayerChannels["melody"]),
            ("Overworld_riding.wav", OverworldTheme.Build, LayerChannels["riding"]),
            ("Overworld_danger.wav", OverworldTheme.Build, LayerChannels["danger"]),
            ("Overworld_night.wav", OverworldTheme.Build, LayerChannels["night"]),
            ("Battle_base.wav", BattleTheme.Build, new[] { 0, 1, 2, 3 }),
            ("Battle_riding.wav", BattleTheme.Build, LayerChannels["riding"]),
            ("Battle_danger.wav", BattleTheme.Build, LayerChannels["danger"]),
            ("Overworld_To_Battle.wav", BattleTheme.BuildTransitionIn, Enumerable.Range(0, 16).ToArray()),
            ("Battle_To_Overworld.wav", BattleTheme.BuildTransitionOut, Enumerable.Range(0, 16).ToArray()),
        };

        /// <summary>Seconds of tail rendered after each segment's musical end.</summary>
        internal const double StemTail = 2.5;

        [Fact]
        public void Stems_AreRenderedTimeAligned()
        {
            var dir = Path.Combine(MusicDir, "Stems");
            var force = Environment.GetEnvironmentVariable("CADENCE_RENDER_STEMS") == "1";
            long total = 0;
            foreach (var (fileName, song, channels) in StemPlan)
            {
                var path = Path.Combine(dir, fileName);
                if (!force && File.Exists(path))
                {
                    total += new FileInfo(path).Length;
                    continue;
                }
                var seq = song().BuildSequence();
                var (l, r) = RenderStem(seq, channels, StemTail);
                Assert.True(TestUtil.AllFinite(l) && Math.Max(TestUtil.Peak(l), TestUtil.Peak(r)) < 1f, fileName);
                Assert.Equal((int)((seq.DurationSeconds + StemTail) * StemRate), l.Length); // aligned: all stems of a song have equal length
                Directory.CreateDirectory(dir);
                WavFile.Write(path, WavFile.Interleave(l, r), 2, StemRate);
                total += new FileInfo(path).Length;
            }
            Assert.True(total < 25L * 1024 * 1024, $"stems total {total / 1048576.0:0.0} MB");
        }

        [Fact]
        public void Stems_SumToTheFullMix()
        {
            // The stems of a song add up to the mix (same engine, same synth, only channel gains differ).
            var seq = BattleTheme.BuildTransitionIn().BuildSequence();
            var (al, _) = RenderStem(seq, new[] { 0, 1 }, 0.5);
            var (bl, _) = RenderStem(seq, new[] { 2, 3, 9 }, 0.5);
            var (ml, _) = RenderStem(seq, new[] { 0, 1, 2, 3, 9 }, 0.5);
            double err = 0, sig = 0;
            for (var i = 0; i < ml.Length; i++)
            {
                var d = al[i] + bl[i] - ml[i];
                err += d * d;
                sig += ml[i] * ml[i];
            }
            Assert.True(err / sig < 0.05, $"relative error {err / sig}"); // reverb/voice limits make it near, not exact
        }
    }
}
