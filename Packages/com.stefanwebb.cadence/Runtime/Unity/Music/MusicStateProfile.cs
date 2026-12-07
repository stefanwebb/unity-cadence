// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Music;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Zelda-64-style adaptive mix definition shared by <see cref="LayeredMusicPlayer"/> (MIDI) and
    /// <see cref="StemMusicPlayer"/> (audio stems): named layers, music states with per-layer target volumes,
    /// fade times, priorities and optional song/segment, tempo and transposition, and continuous parameters
    /// mapped onto layer volumes through curves.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Music/Music State Profile", fileName = "New Music State Profile", order = 1202)]
    public sealed class MusicStateProfile : ScriptableObject
    {
        [Tooltip("The layers (groups of instruments that fade together).")]
        [SerializeField] private List<MusicLayerDefinition> layers = new List<MusicLayerDefinition>();

        [Tooltip("The music states.")]
        [SerializeField] private List<MusicStateDefinition> states = new List<MusicStateDefinition>();

        [Tooltip("Base state when the music starts.")]
        [SerializeField] private string initialState;

        [Tooltip("Continuous game parameters.")]
        [SerializeField] private List<MusicParameterDefinition> parameters = new List<MusicParameterDefinition>();

        [Tooltip("Parameter → layer volume curves.")]
        [SerializeField] private List<MusicParameterMappingDefinition> mappings = new List<MusicParameterMappingDefinition>();

        [Tooltip("Song id / segment used when no active state names one.")]
        [SerializeField] private string defaultSong;

        [Tooltip("Fade time (seconds) for volume changes caused only by parameters.")]
        [SerializeField, Min(0f)] private float parameterSmoothing = 0.25f;

        /// <summary>Layers.</summary>
        public List<MusicLayerDefinition> Layers => layers;

        /// <summary>States.</summary>
        public List<MusicStateDefinition> States => states;

        /// <summary>Parameters.</summary>
        public List<MusicParameterDefinition> Parameters => parameters;

        /// <summary>Parameter mappings.</summary>
        public List<MusicParameterMappingDefinition> Mappings => mappings;

        /// <summary>The initial base state (first state if empty).</summary>
        public string InitialState
        {
            get => !string.IsNullOrEmpty(initialState) ? initialState : states.Count > 0 ? states[0].name : null;
            set => initialState = value;
        }

        /// <summary>Default song id / segment.</summary>
        public string DefaultSong
        {
            get => defaultSong;
            set => defaultSong = value;
        }

        /// <summary>Parameter smoothing seconds.</summary>
        public float ParameterSmoothing
        {
            get => parameterSmoothing;
            set => parameterSmoothing = Mathf.Max(0f, value);
        }

        /// <summary>A state definition by name, or null.</summary>
        public MusicStateDefinition FindState(string stateName)
        {
            foreach (var s in states) if (s != null && string.Equals(s.name, stateName, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        /// <summary>A parameter definition by name, or null.</summary>
        public MusicParameterDefinition FindParameter(string parameterName)
        {
            foreach (var p in parameters) if (p != null && string.Equals(p.name, parameterName, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        /// <summary>Creates a fresh state machine (in the initial state, parameters at their defaults, snapped).</summary>
        public MusicStateMachine CreateStateMachine()
        {
            var ls = new List<MusicLayer>();
            foreach (var l in layers) if (l != null && !string.IsNullOrEmpty(l.name)) ls.Add(new MusicLayer(l.name, l.volume));
            var ss = new List<MusicState>();
            foreach (var s in states) if (s != null) ss.Add(s.ToState());
            var ms = new List<MusicParameterMapping>();
            foreach (var m in mappings) if (m != null && !string.IsNullOrEmpty(m.parameter) && !string.IsNullOrEmpty(m.layer)) ms.Add(m.ToMapping());
            var sm = new MusicStateMachine(ls, ss, ms)
            {
                DefaultSong = string.IsNullOrEmpty(defaultSong) ? null : defaultSong,
                ParameterSmoothing = parameterSmoothing,
            };
            foreach (var p in parameters) if (p != null && !string.IsNullOrEmpty(p.name)) sm.SetParameter(p.name, p.defaultValue);
            if (!string.IsNullOrEmpty(InitialState)) sm.SetState(InitialState);
            sm.SnapToTargets();
            return sm;
        }
    }
}
