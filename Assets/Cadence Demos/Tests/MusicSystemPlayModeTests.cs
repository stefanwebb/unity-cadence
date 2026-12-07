// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Events;
using StefanWebb.Cadence.Midi;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cadence.Demos.Tests
{
    /// <summary>
    /// Play-mode checks of music-system behaviour the demos rely on: MIDI players fade out on Stop(fadeSeconds),
    /// SetOutputBus applies the bus once (through MidiPlayer.Bus, no extra SoundBusRouting), and an event → music
    /// rule with a broken filter is disabled instead of firing unfiltered.
    /// </summary>
    public sealed class MusicSystemPlayModeTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.Destroy(_go);
        }

        private MidiPlayer CreatePlayer<TMusic>() where TMusic : Component
        {
            _go = new GameObject("Music Test");
            _go.SetActive(false);
            _go.AddComponent<AudioSource>().playOnAwake = false;
            var player = _go.AddComponent<MidiPlayer>();
            player.PlayOnAwake = false;
            player.Synthesizer = ScriptableObject.CreateInstance<SineSynthesizerAsset>();
            if (typeof(TMusic) != typeof(MidiPlayer)) _go.AddComponent<TMusic>();
            _go.SetActive(true);
            return player;
        }

        private static MidiSequence LongNotes()
        {
            var b = new MidiBuilder().Tempo(120).TimeSignature(4, 4);
            var t = b.Track("pad", 0);
            for (var bar = 0; bar < 8; bar++) t.Note(bar * 4, 4, 60, 100);
            return b.BuildSequence();
        }

        [UnityTest]
        public IEnumerator MidiPlayer_FadeOutAndStop_FadesThenStopsAndRestoresVolume()
        {
            var player = CreatePlayer<MidiPlayer>();
            player.Volume = 0.8f;
            player.Play(LongNotes());
            for (var t = 0f; t < 0.3f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(player.IsPlaying, "did not start");

            player.FadeOutAndStop(0.5f);
            for (var t = 0f; t < 0.2f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(player.IsPlaying, "stopped before the fade finished");
            Assert.IsTrue(player.IsFadingOut);

            for (var t = 0f; t < 1.0f && player.IsFadingOut; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsFalse(player.IsFadingOut, "fade never finished");
            Assert.IsFalse(player.IsPlaying, "not stopped after the fade");
            Assert.AreEqual(0.8f, player.Volume, 1e-6f, "the fade must not change the user's volume");

            // Playing during a fade cancels it.
            player.Play();
            for (var t = 0f; t < 0.2f; t += Time.unscaledDeltaTime) yield return null;
            player.FadeOutAndStop(2f);
            yield return null;
            player.Play();
            Assert.IsFalse(player.IsFadingOut);
            for (var t = 0f; t < 0.3f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(player.IsPlaying);
        }

        [UnityTest]
        public IEnumerator SetOutputBus_UsesMidiPlayerBus_WithoutAddingARouting()
        {
            var player = CreatePlayer<InteractiveMusicPlayer>();
            var bus = ScriptableObject.CreateInstance<SoundBus>();
            IMusicPlayer music = _go.GetComponent<InteractiveMusicPlayer>();
            music.SetOutputBus(bus);
            yield return null;
            Assert.AreSame(bus, player.Bus);
            Assert.IsNull(_go.GetComponent<SoundBusRouting>(), "a SoundBusRouting would apply the bus a second time");
            music.SetOutputBus(null);
            Assert.IsNull(player.Bus);
            Object.Destroy(_go);

            player = CreatePlayer<LayeredMusicPlayer>();
            music = _go.GetComponent<LayeredMusicPlayer>();
            music.SetOutputBus(bus);
            yield return null;
            Assert.AreSame(bus, player.Bus);
            Assert.IsNull(_go.GetComponent<SoundBusRouting>());
            Object.Destroy(bus);
        }

        [Test]
        public void EventMusicBinding_WithInvalidFilter_IsDisabled()
        {
            var bad = new EventMusicBinding { eventType = EventTypeReference.Of<MidiBeat>(), action = MusicEventAction.SetState, target = "Battle" };
            bad.filters.Add(new EventFieldFilter { member = "NoSuchMember", op = FilterOperator.Equal, value = "1" });
            LogAssert.Expect(LogType.Error, new Regex("DISABLED.*NoSuchMember"));
            Assert.IsNull(bad.Subscribe(() => null));

            var badValue = new EventMusicBinding { eventType = EventTypeReference.Of<MidiBeat>(), action = MusicEventAction.SetState, target = "Battle" };
            badValue.filters.Add(new EventFieldFilter { member = "Bar", op = FilterOperator.Equal, value = "not a number" });
            LogAssert.Expect(LogType.Error, new Regex("DISABLED.*Bar"));
            Assert.IsNull(badValue.Subscribe(() => null));

            var good = new EventMusicBinding { eventType = EventTypeReference.Of<MidiBeat>(), action = MusicEventAction.SetState, target = "Battle" };
            good.filters.Add(new EventFieldFilter { member = "Bar", op = FilterOperator.Equal, value = "2" });
            var sub = good.Subscribe(() => null);
            Assert.IsNotNull(sub);
            sub.Dispose();
        }
    }
}
