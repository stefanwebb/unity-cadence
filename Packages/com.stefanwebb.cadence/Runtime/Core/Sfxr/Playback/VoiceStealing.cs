// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>Which playing voice to sacrifice when a limit is reached.</summary>
    public enum VoiceStealPolicy
    {
        /// <summary>Stop the voice that started first.</summary>
        Oldest,
        /// <summary>Stop the voice with the lowest current (audible) volume.</summary>
        Quietest,
        /// <summary>Stop the voice furthest from the listener.</summary>
        Furthest,
        /// <summary>Never steal: the new sound is not played.</summary>
        None,
    }

    /// <summary>A snapshot of one voice, as seen by <see cref="VoiceStealing"/>.</summary>
    public struct VoiceCandidate
    {
        /// <summary>False for a free voice.</summary>
        public bool Active;
        /// <summary>Importance; higher wins.</summary>
        public int Priority;
        /// <summary>Current audible volume (after fades, buses, distance if known).</summary>
        public float Volume;
        /// <summary>Time the voice started (any monotonic clock).</summary>
        public double StartTime;
        /// <summary>Distance to the listener (0 for 2D voices).</summary>
        public float Distance;
        /// <summary>Instance-limit group, e.g. an id of the sound event; −1 for none.</summary>
        public int Group;
        /// <summary>True if the voice may not be stolen (e.g. it is already fading out after a steal).</summary>
        public bool Protected;
    }

    /// <summary>
    /// Voice allocation decisions shared by the runtime voice pool. Pure functions over a span of
    /// <see cref="VoiceCandidate"/>s: allocation-free and engine-independent so they can be unit tested.
    /// </summary>
    public static class VoiceStealing
    {
        /// <summary>
        /// Returns the index of a free voice, or else of the voice to steal for a new sound of
        /// <paramref name="newPriority"/>: the lowest-priority voice whose priority is ≤ the new one, with
        /// ties broken by <paramref name="tieBreak"/>. Returns −1 if nothing may be stolen.
        /// </summary>
        public static int FindVoice(ReadOnlySpan<VoiceCandidate> voices, int newPriority, VoiceStealPolicy tieBreak)
        {
            for (var i = 0; i < voices.Length; i++) if (!voices[i].Active) return i;
            if (tieBreak == VoiceStealPolicy.None) return -1;

            var best = -1;
            for (var i = 0; i < voices.Length; i++)
            {
                ref readonly var v = ref voices[i];
                if (v.Protected || v.Priority > newPriority) continue;
                if (best < 0 || v.Priority < voices[best].Priority ||
                    (v.Priority == voices[best].Priority && Better(in v, in voices[best], tieBreak)))
                    best = i;
            }
            return best;
        }

        /// <summary>Number of active voices in <paramref name="group"/>.</summary>
        public static int CountGroup(ReadOnlySpan<VoiceCandidate> voices, int group)
        {
            var n = 0;
            for (var i = 0; i < voices.Length; i++) if (voices[i].Active && voices[i].Group == group && !voices[i].Protected) n++;
            return n;
        }

        /// <summary>
        /// For a per-event instance limit: returns the voice in <paramref name="group"/> to stop according to
        /// <paramref name="policy"/>, or −1 if <paramref name="policy"/> is <see cref="VoiceStealPolicy.None"/>
        /// (or the group has no stealable voice).
        /// </summary>
        public static int FindInstanceVictim(ReadOnlySpan<VoiceCandidate> voices, int group, VoiceStealPolicy policy)
        {
            if (policy == VoiceStealPolicy.None) return -1;
            var best = -1;
            for (var i = 0; i < voices.Length; i++)
            {
                ref readonly var v = ref voices[i];
                if (!v.Active || v.Protected || v.Group != group) continue;
                if (best < 0 || Better(in v, in voices[best], policy)) best = i;
            }
            return best;
        }

        /// <summary>
        /// Decides, without changing anything, how to make room for a new sound of <paramref name="group"/> and
        /// <paramref name="newPriority"/>. Returns false if the sound cannot play: then nothing may be stopped.
        /// <list type="bullet">
        /// <item>Not at the instance limit: <paramref name="voice"/> is a free voice, else the voice to steal
        /// (see <see cref="FindVoice"/>); <paramref name="instanceVictim"/> is −1.</item>
        /// <item>At the instance limit (<paramref name="atInstanceLimit"/>): an instance of the group must go
        /// (see <see cref="FindInstanceVictim"/>; none stealable = false). If a voice is free, the new sound uses
        /// it and <paramref name="instanceVictim"/> is the instance to fade out. If the pool is full, the new sound
        /// takes over the victim's own voice (<paramref name="voice"/> = victim, <paramref name="instanceVictim"/>
        /// = −1), so exactly one sound stops for the one that starts.</item>
        /// </list>
        /// The caller releases <paramref name="voice"/> first if it is active.
        /// </summary>
        public static bool TryAllocate(ReadOnlySpan<VoiceCandidate> voices, int group, bool atInstanceLimit, VoiceStealPolicy instancePolicy,
            int newPriority, VoiceStealPolicy stealPolicy, out int voice, out int instanceVictim)
        {
            voice = -1;
            instanceVictim = -1;
            var free = -1;
            for (var i = 0; i < voices.Length; i++) if (!voices[i].Active) { free = i; break; }

            if (atInstanceLimit)
            {
                var victim = FindInstanceVictim(voices, group, instancePolicy);
                if (victim < 0) return false;
                if (free >= 0)
                {
                    voice = free;
                    instanceVictim = victim;
                }
                else voice = victim;
                return true;
            }

            voice = free >= 0 ? free : FindVoice(voices, newPriority, stealPolicy);
            return voice >= 0;
        }

        // True if a is a better victim than b under the policy.
        private static bool Better(in VoiceCandidate a, in VoiceCandidate b, VoiceStealPolicy policy)
        {
            switch (policy)
            {
                case VoiceStealPolicy.Quietest: return a.Volume < b.Volume || (a.Volume == b.Volume && a.StartTime < b.StartTime);
                case VoiceStealPolicy.Furthest: return a.Distance > b.Distance || (a.Distance == b.Distance && a.StartTime < b.StartTime);
                default: return a.StartTime < b.StartTime;
            }
        }
    }
}
