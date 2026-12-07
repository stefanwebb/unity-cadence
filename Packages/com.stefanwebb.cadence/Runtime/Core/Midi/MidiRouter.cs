// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Synthesis;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>
    /// Fans the 16 MIDI channels out to one or more receivers, with optional channel and program
    /// remapping. Lets one song drive several synthesizers, e.g. channels 1–8 on an LA-like synth
    /// and channel 10 on a SoundFont, or layer two synths on one channel.
    /// <para>
    /// Configuration methods use copy-on-write, so they may be called from the main thread while the
    /// audio thread routes messages (each message sees either the old or the new table). Change routes
    /// while notes are sounding and their Note Offs go to the new destination: prefer configuring
    /// before playback or calling <see cref="MidiPlaybackEngine.AllNotesOff"/> first.
    /// </para>
    /// <example>
    /// <code>
    /// var router = new MidiRouter(soundFont);                // everything to the SoundFont...
    /// router.RouteChannels(0, 7, la);                      // ...except channels 1-8
    /// router.AddRoute(0, fmSynth);                           // also layer an FM synth on channel 1
    /// router.SetRoute(3, soundFont, targetChannel: 5);       // channel 4 plays on the SoundFont's channel 6
    /// router.RemapProgram(2, 0, 48);                         // channel 3: piano becomes strings
    /// var engine = new MidiPlaybackEngine(router, 48000);   // renders soundFont, la and fmSynth
    /// </code>
    /// </example>
    /// </summary>
    public sealed class MidiRouter : IMidiReceiver
    {
        /// <summary>Maximum number of destinations per source channel.</summary>
        public const int MaxRoutesPerChannel = 8;

        private readonly struct Route
        {
            public readonly IMidiReceiver Receiver;
            public readonly int TargetChannel; // −1 = same channel

            public Route(IMidiReceiver receiver, int targetChannel)
            {
                Receiver = receiver;
                TargetChannel = targetChannel;
            }
        }

        private sealed class Table
        {
            public Route[][] Routes = new Route[16][];
            public byte[] ProgramMap; // null = identity; else 16 × 128
            public IMidiReceiver[] Receivers = Array.Empty<IMidiReceiver>();
            public ISynthesizer[] Synths = Array.Empty<ISynthesizer>();
            public IMidiReceiver[] SysExTargets; // null = all receivers
        }

        private volatile Table _table;
        private readonly object _writeLock = new object();

        /// <summary>Creates a router with no routes (everything is dropped until routes are added).</summary>
        public MidiRouter()
        {
            var t = new Table();
            for (var i = 0; i < 16; i++) t.Routes[i] = Array.Empty<Route>();
            _table = t;
        }

        /// <summary>Creates a router that sends all 16 channels to <paramref name="receiver"/>.</summary>
        public MidiRouter(IMidiReceiver receiver) : this()
        {
            if (receiver != null) RouteAll(receiver);
        }

        /// <summary>Distinct synthesizers among the receivers (the ones a host must render).</summary>
        public IReadOnlyList<ISynthesizer> Synthesizers => _table.Synths;

        /// <summary>Distinct receivers.</summary>
        public IReadOnlyList<IMidiReceiver> Receivers => _table.Receivers;

        internal ISynthesizer[] SynthArray => _table.Synths;

        // ---- Configuration ---------------------------------------------------------------------

        /// <summary>Replaces the routes of a channel with a single destination (null = silence the channel).</summary>
        public void SetRoute(int channel, IMidiReceiver receiver, int targetChannel = -1)
        {
            Modify(t => t.Routes[channel & 15] = receiver == null ? Array.Empty<Route>() : new[] { new Route(receiver, Normalize(targetChannel)) });
        }

        /// <summary>Adds a destination to a channel (layering). Ignored if the channel already has <see cref="MaxRoutesPerChannel"/>.</summary>
        public void AddRoute(int channel, IMidiReceiver receiver, int targetChannel = -1)
        {
            if (receiver == null) return;
            Modify(t =>
            {
                var old = t.Routes[channel & 15];
                if (old.Length >= MaxRoutesPerChannel) return;
                var n = new Route[old.Length + 1];
                Array.Copy(old, n, old.Length);
                n[old.Length] = new Route(receiver, Normalize(targetChannel));
                t.Routes[channel & 15] = n;
            });
        }

        /// <summary>Sends every channel to one receiver (replacing existing routes).</summary>
        public void RouteAll(IMidiReceiver receiver)
        {
            Modify(t =>
            {
                for (var c = 0; c < 16; c++) t.Routes[c] = receiver == null ? Array.Empty<Route>() : new[] { new Route(receiver, -1) };
            });
        }

        /// <summary>
        /// Sends channels <paramref name="firstChannel"/>…<paramref name="lastChannel"/> (zero-based, inclusive) to a
        /// receiver, replacing their routes, optionally shifting the channel number by <paramref name="channelOffset"/>.
        /// </summary>
        public void RouteChannels(int firstChannel, int lastChannel, IMidiReceiver receiver, int channelOffset = 0)
        {
            Modify(t =>
            {
                for (var c = Math.Max(0, firstChannel); c <= Math.Min(15, lastChannel); c++)
                {
                    var target = channelOffset == 0 ? -1 : ((c + channelOffset) % 16 + 16) % 16;
                    t.Routes[c] = receiver == null ? Array.Empty<Route>() : new[] { new Route(receiver, target) };
                }
            });
        }

        /// <summary>Removes all destinations of a channel.</summary>
        public void ClearRoutes(int channel) => SetRoute(channel, null);

        /// <summary>Removes a receiver from every channel.</summary>
        public void RemoveReceiver(IMidiReceiver receiver)
        {
            Modify(t =>
            {
                for (var c = 0; c < 16; c++)
                {
                    var list = new List<Route>(t.Routes[c]);
                    list.RemoveAll(r => ReferenceEquals(r.Receiver, receiver));
                    t.Routes[c] = list.ToArray();
                }
            });
        }

        /// <summary>The receivers of a channel (allocates; for inspectors).</summary>
        public IMidiReceiver[] GetReceivers(int channel)
        {
            var routes = _table.Routes[channel & 15];
            var r = new IMidiReceiver[routes.Length];
            for (var i = 0; i < routes.Length; i++) r[i] = routes[i].Receiver;
            return r;
        }

        /// <summary>Program changes to <paramref name="fromProgram"/> on a channel are sent as <paramref name="toProgram"/>.</summary>
        public void RemapProgram(int channel, int fromProgram, int toProgram)
        {
            Modify(t =>
            {
                if (t.ProgramMap == null)
                {
                    t.ProgramMap = new byte[16 * 128];
                    for (var i = 0; i < t.ProgramMap.Length; i++) t.ProgramMap[i] = (byte)(i & 127);
                }
                else t.ProgramMap = (byte[])t.ProgramMap.Clone();
                t.ProgramMap[((channel & 15) << 7) | (fromProgram & 127)] = (byte)(toProgram & 127);
            });
        }

        /// <summary>Remaps a program on every channel.</summary>
        public void RemapProgram(int fromProgram, int toProgram)
        {
            for (var c = 0; c < 16; c++) RemapProgram(c, fromProgram, toProgram);
        }

        /// <summary>Removes all program remapping.</summary>
        public void ClearProgramRemap() => Modify(t => t.ProgramMap = null);

        /// <summary>
        /// Restricts SysEx to the given receivers (e.g. only the LA-like synth should receive MT-32-format setup dumps).
        /// Pass null or nothing to send SysEx to every receiver (the default).
        /// </summary>
        public void SetSysExTargets(params IMidiReceiver[] targets) =>
            Modify(t => t.SysExTargets = targets == null || targets.Length == 0 ? null : (IMidiReceiver[])targets.Clone());

        // ---- IMidiReceiver ---------------------------------------------------------------------

        /// <inheritdoc/>
        public void ProcessMidiMessage(MidiMessage message)
        {
            var t = _table;
            if (message.Status >= 0xF0)
            {
                foreach (var r in t.Receivers) r.ProcessMidiMessage(message);
                return;
            }
            var routes = t.Routes[message.Channel];
            for (var i = 0; i < routes.Length; i++)
            {
                var m = message;
                var route = routes[i];
                if (route.TargetChannel >= 0) m = new MidiMessage((byte)((m.Status & 0xF0) | route.TargetChannel), m.Data1, m.Data2);
                if (t.ProgramMap != null && m.Command == MidiCommand.ProgramChange)
                    m = new MidiMessage(m.Status, t.ProgramMap[(message.Channel << 7) | m.Data1], 0);
                route.Receiver.ProcessMidiMessage(m);
            }
        }

        /// <inheritdoc/>
        public void ProcessSysEx(ReadOnlySpan<byte> data)
        {
            var t = _table;
            var targets = t.SysExTargets ?? t.Receivers;
            for (var i = 0; i < targets.Length; i++) targets[i].ProcessSysEx(data);
        }

        // ---- Internals -------------------------------------------------------------------------

        private static int Normalize(int targetChannel) => targetChannel < 0 ? -1 : targetChannel & 15;

        private void Modify(Action<Table> change)
        {
            lock (_writeLock)
            {
                var old = _table;
                var t = new Table
                {
                    Routes = (Route[][])old.Routes.Clone(),
                    ProgramMap = old.ProgramMap,
                    SysExTargets = old.SysExTargets,
                };
                change(t);
                var receivers = new List<IMidiReceiver>();
                var synths = new List<ISynthesizer>();
                foreach (var routes in t.Routes)
                {
                    foreach (var r in routes)
                    {
                        if (receivers.Contains(r.Receiver)) continue;
                        receivers.Add(r.Receiver);
                        if (r.Receiver is ISynthesizer s) synths.Add(s);
                    }
                }
                if (t.SysExTargets != null)
                    foreach (var r in t.SysExTargets)
                        if (r is ISynthesizer s && !synths.Contains(s)) synths.Add(s);
                t.Receivers = receivers.ToArray();
                t.Synths = synths.ToArray();
                _table = t;
            }
        }
    }
}
