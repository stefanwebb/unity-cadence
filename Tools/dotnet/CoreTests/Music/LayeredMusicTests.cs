using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using Xunit;

namespace StefanWebb.Cadence.Tests.Music
{
    public class LayeredMusicTests
    {
        private static MusicStateMachine Overworld()
        {
            var layers = new[] { new MusicLayer("base"), new MusicLayer("melody"), new MusicLayer("drums"), new MusicLayer("danger"), new MusicLayer("night", 0.8f) };
            var states = new[]
            {
                new MusicState("Explore").SetLayer("base", 1).SetLayer("melody", 1),
                new MusicState("Riding", 1) { FadeTime = 1 }.SetLayer("base", 1).SetLayer("melody", 1).SetLayer("drums", 1),
                new MusicState("EnemyNear", 5) { FadeTime = 2, FadeUnit = MusicTimeUnit.Beats }.SetLayer("base", 1).SetLayer("danger", 1).SetLayer("drums", 0.5f),
                new MusicState("Battle", 10) { FadeTime = 0.5, Song = "battle", SongTiming = MusicTiming.NextBar, TempoScale = 1.1 }.SetLayer("base", 1).SetLayer("drums", 1).SetLayer("danger", 1),
                new MusicState("Night", 3) { Additive = true, FadeTime = 4, OverrideTranspose = true, Transpose = -2 }.SetLayer("night", 1).SetLayer("melody", 0.3f),
            };
            var maps = new[]
            {
                new MusicParameterMapping("danger", "danger", MusicCurve.FadeIn(0.2f, 0.8f), ParameterBlend.Max),
                new MusicParameterMapping("speed", "drums", new MusicCurve((0f, 0f), (5f, 1f)), ParameterBlend.Max),
            };
            var sm = new MusicStateMachine(layers, states, maps) { DefaultSong = "overworld" };
            sm.SetState("Explore");
            sm.Update(0);
            return sm;
        }

        [Fact]
        public void Curve_EvaluatesLinearSmoothStepAndClamps()
        {
            var c = new MusicCurve((1f, 10f), (0f, 0f), (2f, 10f));
            Assert.Equal(0f, c.Evaluate(-5f));
            Assert.Equal(5f, c.Evaluate(0.5f), 4);
            Assert.Equal(10f, c.Evaluate(1.5f), 4);
            Assert.Equal(10f, c.Evaluate(9f));
            var s = MusicCurve.FadeIn(0f, 1f);
            Assert.Equal(0.5f, s.Evaluate(0.5f), 4);
            Assert.True(s.Evaluate(0.25f) < 0.25f);
            var step = new MusicCurve(CurveInterpolation.Step, (0f, 0f), (1f, 1f), (2f, 2f));
            Assert.Equal(0f, step.Evaluate(0.99f));
            Assert.Equal(1f, step.Evaluate(1.5f));
            Assert.Equal(0.25f, new MusicCurve(x => x * x).Evaluate(0.5f));
        }

        [Fact]
        public void InitialState_SnapsWithoutFade()
        {
            var sm = Overworld();
            Assert.Equal("Explore", sm.CurrentStateName);
            Assert.Equal(1f, sm.GetLayerVolume("base"));
            Assert.Equal(1f, sm.GetLayerVolume("melody"));
            Assert.Equal(0f, sm.GetLayerVolume("drums"));
            Assert.False(sm.IsFading);
        }

        [Fact]
        public void StateChange_FadesLinearlyOverFadeTime()
        {
            var sm = Overworld();
            sm.SetState("Riding");
            sm.Update(0.25);
            Assert.Equal(0.25f, sm.GetLayerVolume("drums"), 3);
            sm.Update(0.5);
            Assert.Equal(0.75f, sm.GetLayerVolume("drums"), 3);
            Assert.True(sm.IsFading);
            sm.Update(0.5);
            Assert.Equal(1f, sm.GetLayerVolume("drums"));
            Assert.False(sm.IsFading);
        }

        [Fact]
        public void FadeInBeats_UsesTempo()
        {
            var sm = Overworld();
            sm.SetStateActive("EnemyNear", true); // 2 beats
            sm.Update(0.5, secondsPerBeat: 0.5);  // one beat at 120 BPM
            Assert.Equal(0.5f, sm.GetLayerVolume("danger"), 3);
            Assert.Equal(0.5f, sm.GetLayerVolume("melody"), 3); // full state: unlisted layers fade to 0
        }

        [Fact]
        public void Priority_HigherStateWins_AndReleasingRestoresLower()
        {
            var sm = Overworld();
            var changes = new List<string>();
            sm.StateChanged += (a, b) => changes.Add($"{a}->{b}");
            sm.SetStateActive("Battle", true);
            sm.SetStateActive("EnemyNear", true); // lower priority than Battle: Battle stays on top
            sm.SnapToTargets();
            Assert.Equal("Battle", sm.CurrentStateName);
            Assert.Equal(1f, sm.GetLayerVolume("drums"));
            Assert.Equal(0f, sm.GetLayerVolume("melody"));
            sm.SetStateActive("Battle", false);
            sm.SnapToTargets();
            Assert.Equal("EnemyNear", sm.CurrentStateName);
            Assert.Equal(0.5f, sm.GetLayerVolume("drums"));
            sm.SetStateActive("EnemyNear", false);
            sm.SnapToTargets();
            Assert.Equal("Explore", sm.CurrentStateName);
            Assert.Equal(new[] { "Explore->Battle", "Battle->EnemyNear", "EnemyNear->Explore" }, changes);
        }

        [Fact]
        public void AdditiveState_OverridesOnlyItsLayers_AndTranspose()
        {
            var sm = Overworld();
            sm.SetState("Riding");
            sm.SetStateActive("Night", true);
            sm.SnapToTargets();
            Assert.Equal("Night", sm.CurrentStateName);
            Assert.Equal(0.8f, sm.GetLayerVolume("night"), 4); // base volume 0.8
            Assert.Equal(0.3f, sm.GetLayerVolume("melody"), 4);
            Assert.Equal(1f, sm.GetLayerVolume("drums"));       // inherited from Riding
            Assert.Equal(-2, sm.Transpose);
        }

        [Fact]
        public void Parameters_DriveLayersThroughCurves()
        {
            var sm = Overworld();
            sm.SetParameter("danger", 0.5f);
            sm.Update(1.0);
            Assert.Equal(0.5f, sm.GetLayerVolume("danger"), 3); // smoothstep midpoint, Max with state's 0
            sm.SetParameter("speed", 5f);
            sm.Update(sm.ParameterSmoothing / 2);
            Assert.Equal(0.5f, sm.GetLayerVolume("drums"), 3);   // halfway through the smoothing time
            sm.Update(1);
            Assert.Equal(1f, sm.GetLayerVolume("drums"));
            Assert.Equal(1f, sm.EvaluateLayerTarget(sm.IndexOfLayer("drums")));
        }

        [Fact]
        public void SongAndTempo_FollowTheStack()
        {
            var sm = Overworld();
            Assert.Equal("overworld", sm.Song);
            Assert.False(sm.TryConsumeSongChange(out _, out _));
            sm.SetStateActive("Battle", true);
            Assert.True(sm.TryConsumeSongChange(out var song, out var by));
            Assert.Equal("battle", song);
            Assert.Equal("Battle", by.Name);
            Assert.False(sm.TryConsumeSongChange(out _, out _));
            sm.Update(0.25);
            Assert.Equal(1.05, sm.TempoScale, 6); // tempo glides over the 0.5 s fade
            sm.SetStateActive("Battle", false);
            Assert.True(sm.TryConsumeSongChange(out song, out by));
            Assert.Equal("overworld", song);
            Assert.Null(by);
        }

        [Fact]
        public void LongStateFade_IsNotCutShortByParameterChanges()
        {
            var sm = Overworld();
            sm.SetStateActive("Night", true); // 4 s fade
            sm.Update(1);
            var v1 = sm.GetLayerVolume("night");
            Assert.Equal(0.2f, v1, 3);
            sm.SetParameter("speed", 1f); // unrelated parameter change re-targets drums only
            sm.Update(1);
            Assert.Equal(0.4f, sm.GetLayerVolume("night"), 3);
        }
    }
}
