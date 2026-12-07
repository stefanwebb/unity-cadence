// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Events;
using UnityEngine;

namespace StefanWebb.Cadence.Events
{
    /// <summary>
    /// Connects the Zero-Alloc Events bus to the sound system. Installed automatically when Play mode starts
    /// (before the first scene loads), it handles <see cref="PlaySoundRequest"/>, <see cref="StopSoundRequest"/>,
    /// <see cref="SetBusVolumeRequest"/>, <see cref="MuteBusRequest"/> and <see cref="DuckBusRequest"/>; raises
    /// <see cref="SoundStarted"/> / <see cref="SoundFinished"/> when the SoundManager's notification option is
    /// on; and activates the SoundManager's global <see cref="EventSoundMap"/>s. Handling a request does not
    /// allocate.
    /// </summary>
    public static class SoundEventBusListener
    {
        private static bool s_installed;
        private static readonly Dictionary<int, SoundHandle> s_byRequestId = new Dictionary<int, SoundHandle>(64);
        private static readonly Dictionary<int, int> s_requestIdByHandle = new Dictionary<int, int>(64);
        private static readonly List<IDisposable> s_globalMaps = new List<IDisposable>();

        private static readonly EventBus.EventHandler<PlaySoundRequest> s_onPlay = OnPlay;
        private static readonly EventBus.EventHandler<StopSoundRequest> s_onStop = OnStop;
        private static readonly EventBus.EventHandler<SetBusVolumeRequest> s_onVolume = OnVolume;
        private static readonly EventBus.EventHandler<MuteBusRequest> s_onMute = OnMute;
        private static readonly EventBus.EventHandler<DuckBusRequest> s_onDuck = OnDuck;

        /// <summary>True while the listener is subscribed.</summary>
        public static bool IsInstalled => s_installed;

        /// <summary>The handle of the sound started by the request with <paramref name="requestId"/>, or <see cref="SoundHandle.None"/>.</summary>
        public static SoundHandle GetHandle(int requestId) =>
            requestId != 0 && s_byRequestId.TryGetValue(requestId, out var h) && h.IsValid ? h : SoundHandle.None;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            // The event bus clears all subscriptions at the same point, so start over.
            s_installed = false;
            s_byRequestId.Clear();
            s_requestIdByHandle.Clear();
            s_globalMaps.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoInstall() => Install();

        /// <summary>Subscribes to the request events (idempotent).</summary>
        public static void Install()
        {
            if (s_installed) return;
            s_installed = true;
            EventBus.SubscribeTo(s_onPlay);
            EventBus.SubscribeTo(s_onStop);
            EventBus.SubscribeTo(s_onVolume);
            EventBus.SubscribeTo(s_onMute);
            EventBus.SubscribeTo(s_onDuck);
            SoundManager.SoundStarted += OnSoundStarted;
            SoundManager.SoundFinished += OnSoundFinished;
            SoundManager.Initialized += OnManagerInitialized;
            if (SoundManager.HasInstance) OnManagerInitialized(SoundManager.Instance);
        }

        /// <summary>Unsubscribes everything and deactivates global maps.</summary>
        public static void Uninstall()
        {
            if (!s_installed) return;
            s_installed = false;
            EventBus.UnsubscribeFrom(s_onPlay);
            EventBus.UnsubscribeFrom(s_onStop);
            EventBus.UnsubscribeFrom(s_onVolume);
            EventBus.UnsubscribeFrom(s_onMute);
            EventBus.UnsubscribeFrom(s_onDuck);
            SoundManager.SoundStarted -= OnSoundStarted;
            SoundManager.SoundFinished -= OnSoundFinished;
            SoundManager.Initialized -= OnManagerInitialized;
            foreach (var m in s_globalMaps) m.Dispose();
            s_globalMaps.Clear();
        }

        private static void OnManagerInitialized(SoundManager manager)
        {
            foreach (var m in s_globalMaps) m.Dispose();
            s_globalMaps.Clear();
            var maps = manager.GlobalEventSoundMaps;
            for (var i = 0; i < maps.Count; i++)
                if (maps[i] is EventSoundMap map) s_globalMaps.Add(map.Activate(null));
        }

        private static void OnPlay(ref PlaySoundRequest e)
        {
            if (e.Sound == null) return;
            var mgr = SoundManager.Instance;
            if (mgr == null) return;
            var volume = e.Volume == 0f ? 1f : e.Volume;
            var pitch = e.Pitch == 0f ? 1f : e.Pitch;
            SoundHandle h;
            if (e.UI) h = mgr.PlayUI(e.Sound, volume, pitch);
            else if (e.Follow != null) h = mgr.Play(e.Sound, e.Follow, volume, pitch);
            else if (e.HasPosition) h = mgr.Play(e.Sound, e.Position, volume, pitch);
            else h = mgr.Play(e.Sound, volume, pitch);

            if (e.Id != 0 && h.Id != 0)
            {
                if (s_byRequestId.TryGetValue(e.Id, out var old)) s_requestIdByHandle.Remove(old.Id);
                s_byRequestId[e.Id] = h;
                s_requestIdByHandle[h.Id] = e.Id;
            }
        }

        private static void OnStop(ref StopSoundRequest e)
        {
            if (!SoundManager.HasInstance) return;
            var mgr = SoundManager.Instance;
            var fade = e.FadeOut > 0f ? e.FadeOut : -1f;
            if (e.All) { mgr.StopAll(fade); return; }
            if (e.Id != 0 && s_byRequestId.TryGetValue(e.Id, out var h)) h.Stop(fade);
            if (e.Sound != null) mgr.StopAll(e.Sound, fade);
            if (e.Bus != null) mgr.StopBus(e.Bus, fade);
        }

        private static SoundBus Resolve(SoundBus bus, string name) => bus != null ? bus : string.IsNullOrEmpty(name) ? null : SoundBus.Find(name);

        private static void OnVolume(ref SetBusVolumeRequest e)
        {
            var bus = Resolve(e.Bus, e.BusName);
            if (bus == null) return;
            if (e.FadeTime > 0f) bus.FadeVolume(e.Volume, e.FadeTime);
            else bus.Volume = e.Volume;
        }

        private static void OnMute(ref MuteBusRequest e)
        {
            var bus = Resolve(e.Bus, e.BusName);
            if (bus != null) bus.Mute = e.Mute;
        }

        private static void OnDuck(ref DuckBusRequest e)
        {
            var bus = Resolve(e.Bus, e.BusName);
            if (bus == null) return;
            if (e.Release) bus.ReleaseDuck();
            else
                bus.Duck(e.AmountDb,
                    e.Attack == 0f ? DuckBusRequest.DefaultAttack : e.Attack,
                    e.Hold == 0f ? DuckBusRequest.DefaultHold : e.Hold,
                    e.ReleaseTime == 0f ? DuckBusRequest.DefaultReleaseTime : e.ReleaseTime);
        }

        private static void OnSoundStarted(SoundHandle handle, SoundEvent sound, Vector3 position)
        {
            if (!SoundManager.HasInstance || !SoundManager.Instance.RaiseSoundNotifications) return;
            EventBus.Raise(new SoundStarted { Handle = handle, Sound = sound, Position = position });
        }

        private static void OnSoundFinished(SoundHandle handle, SoundEvent sound)
        {
            if (s_requestIdByHandle.TryGetValue(handle.Id, out var requestId))
            {
                s_requestIdByHandle.Remove(handle.Id);
                s_byRequestId.Remove(requestId);
            }
            if (!SoundManager.HasInstance || !SoundManager.Instance.RaiseSoundNotifications) return;
            EventBus.Raise(new SoundFinished { Handle = handle, Sound = sound });
        }
    }
}
