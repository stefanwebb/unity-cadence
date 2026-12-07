using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Sfxr;
using Xunit;

namespace StefanWebb.Cadence.Tests.Sfxr
{
    public class ClipSelectorTests
    {
        [Fact]
        public void RandomRespectsWeights()
        {
            var s = new ClipSelector(1) { Mode = SoundPlaybackMode.Random };
            var w = new[] { 1f, 3f, 0f };
            var counts = new int[3];
            for (var i = 0; i < 40000; i++) counts[s.Next(w)]++;
            Assert.Equal(0, counts[2]);
            Assert.InRange(counts[1] / (double)counts[0], 2.7, 3.3);
        }

        [Fact]
        public void RandomNoRepeatNeverRepeats()
        {
            var s = new ClipSelector(2) { Mode = SoundPlaybackMode.RandomNoRepeat };
            var w = new[] { 1f, 1f, 5f, 1f };
            var last = -1;
            var seen = new HashSet<int>();
            for (var i = 0; i < 5000; i++)
            {
                var n = s.Next(w);
                Assert.NotEqual(last, n);
                seen.Add(n);
                last = n;
            }
            Assert.Equal(4, seen.Count);
        }

        [Fact]
        public void RandomNoRepeatWithTwoClipsAlternates()
        {
            var s = new ClipSelector(3) { Mode = SoundPlaybackMode.RandomNoRepeat };
            var w = new[] { 1f, 1f };
            var a = s.Next(w);
            for (var i = 0; i < 20; i++) { var b = s.Next(w); Assert.NotEqual(a, b); a = b; }
        }

        [Fact]
        public void SequentialCyclesAndSkipsDisabled()
        {
            var s = new ClipSelector { Mode = SoundPlaybackMode.Sequential };
            var w = new[] { 1f, 0f, 1f, 1f };
            var got = new List<int>();
            for (var i = 0; i < 7; i++) got.Add(s.Next(w));
            Assert.Equal(new[] { 0, 2, 3, 0, 2, 3, 0 }, got);
        }

        [Fact]
        public void ShufflePlaysEachOncePerCycleWithoutBoundaryRepeats()
        {
            var s = new ClipSelector(4) { Mode = SoundPlaybackMode.Shuffle };
            var w = new[] { 1f, 2f, 1f, 1f, 0f };
            var last = -1;
            for (var cycle = 0; cycle < 200; cycle++)
            {
                var seen = new HashSet<int>();
                for (var i = 0; i < 4; i++)
                {
                    var n = s.Next(w);
                    Assert.NotEqual(4, n);
                    Assert.NotEqual(last, n);
                    Assert.True(seen.Add(n), $"cycle {cycle}: {n} twice");
                    last = n;
                }
            }
        }

        [Fact]
        public void EmptyOrDisabledReturnsMinusOneAndSingleReturnsIt()
        {
            foreach (SoundPlaybackMode mode in Enum.GetValues(typeof(SoundPlaybackMode)))
            {
                var s = new ClipSelector { Mode = mode };
                Assert.Equal(-1, s.Next(Array.Empty<float>()));
                Assert.Equal(-1, s.Next(new[] { 0f, 0f }));
                Assert.Equal(1, s.Next(new[] { 0f, 1f }));
                Assert.Equal(1, s.Next(new[] { 0f, 1f }));
            }
        }

        [Fact]
        public void ShuffleAdaptsWhenEntriesChange()
        {
            var s = new ClipSelector(5) { Mode = SoundPlaybackMode.Shuffle };
            s.Next(new[] { 1f, 1f, 1f });
            for (var i = 0; i < 10; i++) Assert.InRange(s.Next(new[] { 1f, 1f }), 0, 1);
        }

        [Fact]
        public void SameSeedSameSequence()
        {
            var w = new[] { 1f, 1f, 1f, 1f };
            var a = new ClipSelector(42) { Mode = SoundPlaybackMode.Random };
            var b = new ClipSelector(42) { Mode = SoundPlaybackMode.Random };
            for (var i = 0; i < 100; i++) Assert.Equal(a.Next(w), b.Next(w));
        }
    }

    public class VoiceStealingTests
    {
        private static VoiceCandidate V(int prio, double start, float vol = 1f, float dist = 0f, int group = -1, bool active = true) =>
            new VoiceCandidate { Active = active, Priority = prio, StartTime = start, Volume = vol, Distance = dist, Group = group };

        [Fact]
        public void PrefersFreeVoice()
        {
            var v = new[] { V(5, 0), V(5, 1, active: false), V(1, 2) };
            Assert.Equal(1, VoiceStealing.FindVoice(v, 0, VoiceStealPolicy.Oldest));
        }

        [Fact]
        public void StealsLowestPriorityThenByPolicy()
        {
            var v = new[] { V(5, 0, 0.1f), V(2, 3, 0.9f, 10), V(2, 1, 0.5f, 30), V(2, 2, 0.2f, 20), V(9, 0) };
            Assert.Equal(2, VoiceStealing.FindVoice(v, 5, VoiceStealPolicy.Oldest));
            Assert.Equal(3, VoiceStealing.FindVoice(v, 5, VoiceStealPolicy.Quietest));
            Assert.Equal(2, VoiceStealing.FindVoice(v, 5, VoiceStealPolicy.Furthest));
        }

        [Fact]
        public void NeverStealsHigherPriorityOrProtected()
        {
            var v = new[] { V(5, 0), V(6, 0) };
            Assert.Equal(-1, VoiceStealing.FindVoice(v, 4, VoiceStealPolicy.Oldest));
            Assert.Equal(0, VoiceStealing.FindVoice(v, 5, VoiceStealPolicy.Oldest));
            v[0].Protected = true;
            Assert.Equal(-1, VoiceStealing.FindVoice(v, 5, VoiceStealPolicy.Oldest));
            Assert.Equal(-1, VoiceStealing.FindVoice(new[] { V(0, 0) }, 10, VoiceStealPolicy.None));
        }

        [Fact]
        public void InstanceLimitVictims()
        {
            var v = new[] { V(5, 4, 0.5f, 1, group: 7), V(5, 1, 0.9f, 5, group: 7), V(5, 0, 0.1f, 9, group: 3), V(5, 2, 0.2f, 2, group: 7) };
            Assert.Equal(3, VoiceStealing.CountGroup(v, 7));
            Assert.Equal(1, VoiceStealing.FindInstanceVictim(v, 7, VoiceStealPolicy.Oldest));
            Assert.Equal(3, VoiceStealing.FindInstanceVictim(v, 7, VoiceStealPolicy.Quietest));
            Assert.Equal(1, VoiceStealing.FindInstanceVictim(v, 7, VoiceStealPolicy.Furthest));
            Assert.Equal(-1, VoiceStealing.FindInstanceVictim(v, 7, VoiceStealPolicy.None));
            Assert.Equal(-1, VoiceStealing.FindInstanceVictim(v, 99, VoiceStealPolicy.Oldest));
        }

        [Fact]
        public void TryAllocate_AtInstanceLimit_WithFreeVoice_FadesVictimAndUsesFreeVoice()
        {
            var v = new[] { V(5, 0, group: 7), V(5, 1, active: false), V(9, 2, group: 3) };
            Assert.True(VoiceStealing.TryAllocate(v, 7, true, VoiceStealPolicy.Oldest, 5, VoiceStealPolicy.Oldest, out var voice, out var victim));
            Assert.Equal(1, voice);
            Assert.Equal(0, victim);
        }

        [Fact]
        public void TryAllocate_AtInstanceLimit_PoolFullOfHigherPriority_ReusesTheVictimsVoice()
        {
            // The bug: the old code faded out voice 0, then found no stealable voice (voice 1 outranks the new
            // sound) and rejected the new sound anyway. Now the new sound takes over the victim's voice.
            var v = new[] { V(5, 0, group: 7), V(9, 1, group: 3) };
            Assert.True(VoiceStealing.TryAllocate(v, 7, true, VoiceStealPolicy.Oldest, 5, VoiceStealPolicy.Oldest, out var voice, out var victim));
            Assert.Equal(0, voice);
            Assert.Equal(-1, victim);
        }

        [Fact]
        public void TryAllocate_AtInstanceLimit_NothingStealable_ChangesNothing()
        {
            var v = new[] { V(5, 0, group: 7), V(5, 1, active: false) };
            Assert.False(VoiceStealing.TryAllocate(v, 7, true, VoiceStealPolicy.None, 5, VoiceStealPolicy.Oldest, out var voice, out var victim));
            Assert.Equal(-1, voice);
            Assert.Equal(-1, victim);
            v[0].Protected = true; // already fading out
            Assert.False(VoiceStealing.TryAllocate(v, 7, true, VoiceStealPolicy.Oldest, 5, VoiceStealPolicy.Oldest, out voice, out victim));
            Assert.Equal(-1, victim);
        }

        [Fact]
        public void TryAllocate_BelowLimit_UsesFreeVoiceOrGlobalSteal()
        {
            var v = new[] { V(5, 0, group: 7), V(2, 1, group: 3) };
            Assert.True(VoiceStealing.TryAllocate(v, 7, false, VoiceStealPolicy.Oldest, 5, VoiceStealPolicy.Oldest, out var voice, out var victim));
            Assert.Equal(1, voice);
            Assert.Equal(-1, victim);
            Assert.False(VoiceStealing.TryAllocate(v, 7, false, VoiceStealPolicy.Oldest, 1, VoiceStealPolicy.Oldest, out voice, out victim));
            Assert.Equal(-1, voice);
        }
    }

    public class DuckingEnvelopeTests
    {
        [Fact]
        public void AttackHoldRelease()
        {
            var e = new DuckingEnvelope();
            const float dt = 0.01f;
            // attack 0.1 s
            for (var i = 0; i < 5; i++) e.Update(true, dt, 0.1f, 0.2f, 0.5f);
            Assert.InRange(e.Amount, 0.49f, 0.51f);
            for (var i = 0; i < 10; i++) e.Update(true, dt, 0.1f, 0.2f, 0.5f);
            Assert.Equal(1f, e.Amount);
            Assert.Equal(-12f, e.GainDb(-12f), 3);
            // hold 0.2 s
            for (var i = 0; i < 19; i++) e.Update(false, dt, 0.1f, 0.2f, 0.5f);
            Assert.Equal(1f, e.Amount);
            // release 0.5 s
            for (var i = 0; i < 26; i++) e.Update(false, dt, 0.1f, 0.2f, 0.5f);
            Assert.InRange(e.Amount, 0.45f, 0.55f);
            for (var i = 0; i < 30; i++) e.Update(false, dt, 0.1f, 0.2f, 0.5f);
            Assert.Equal(0f, e.Amount);
            Assert.False(e.IsActive);
        }

        [Fact]
        public void ShortTriggerStillDucksDuringHold()
        {
            var e = new DuckingEnvelope();
            e.Update(true, 0.01f, 0.1f, 0.3f, 0.5f);
            for (var i = 0; i < 15; i++) e.Update(false, 0.01f, 0.1f, 0.3f, 0.5f);
            Assert.Equal(1f, e.Amount);
        }

        [Fact]
        public void ZeroTimesAreInstant()
        {
            var e = new DuckingEnvelope();
            Assert.Equal(1f, e.Update(true, 0.016f, 0f, 0f, 0f));
            Assert.Equal(0f, e.Update(false, 0.016f, 0f, 0f, 0f));
        }

        [Fact]
        public void LargeStepsAcrossHoldContinueIntoRelease()
        {
            var e = new DuckingEnvelope();
            e.Update(true, 1f, 0f, 0.1f, 1f);
            e.Update(false, 0.6f, 0f, 0.1f, 1f); // 0.1 hold + 0.5 release
            Assert.InRange(e.Amount, 0.49f, 0.51f);
        }

        [Fact]
        public void GainRampReachesTarget()
        {
            var r = new GainRamp();
            r.Set(0f);
            r.Start(1f, 0.5f);
            for (var i = 0; i < 25; i++) r.Update(0.01f);
            Assert.InRange(r.Value, 0.49f, 0.51f);
            for (var i = 0; i < 30; i++) r.Update(0.01f);
            Assert.Equal(1f, r.Value);
            Assert.False(r.IsRamping);
            r.Start(0f, 0f);
            Assert.Equal(0f, r.Value);
        }

        [Fact]
        public void SoundMathConversions()
        {
            Assert.Equal(2f, SoundMath.SemitonesToRatio(12f), 4);
            Assert.Equal(-12f, SoundMath.RatioToSemitones(0.5f), 3);
            Assert.Equal(0f, SoundMath.DbToLinear(-80f));
            Assert.Equal(1f, SoundMath.DbToLinear(0f), 5);
            Assert.Equal(-6.02f, SoundMath.LinearToDb(0.5f), 2);
            Assert.Equal(SoundMath.MinDb, SoundMath.LinearToDb(0f));
        }
    }
}
