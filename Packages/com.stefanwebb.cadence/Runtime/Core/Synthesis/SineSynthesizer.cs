// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synthesis
{
    /// <summary>
    /// The simplest possible <see cref="SynthesizerBase"/>: a polyphonic sine organ with a linear
    /// attack/release. Useful as a fallback, for tests, and as a reference for writing synths.
    /// </summary>
    public sealed class SineSynthesizer : SynthesizerBase
    {
        private struct Voice
        {
            public bool Active, Releasing;
            public int Channel, Note;
            public double Phase;
            public float Velocity, Env;
        }

        private readonly Voice[] _voices;
        private float _attackStep, _releaseStep;

        public SineSynthesizer(int polyphony = 32) { _voices = new Voice[polyphony]; }

        public override string Name => "Sine";

        public override int ActiveVoiceCount
        {
            get { var c = 0; foreach (var v in _voices) if (v.Active) c++; return c; }
        }

        protected override void OnInitialize(int sampleRate)
        {
            _attackStep = 1f / (0.005f * sampleRate);
            _releaseStep = 1f / (0.15f * sampleRate);
        }

        protected override void OnReset() { Array.Clear(_voices, 0, _voices.Length); }

        protected override void OnNoteOn(int channel, int note, int velocity)
        {
            if (Channels[channel].IsPercussion) return;
            var slot = 0;
            for (var i = 0; i < _voices.Length; i++)
            {
                if (!_voices[i].Active) { slot = i; break; }
                if (_voices[i].Env < _voices[slot].Env) slot = i; // steal the quietest
            }
            _voices[slot] = new Voice { Active = true, Channel = channel, Note = note, Velocity = velocity / 127f };
        }

        protected override void OnNoteOff(int channel, int note, int velocity)
        {
            for (var i = 0; i < _voices.Length; i++)
                if (_voices[i].Active && !_voices[i].Releasing && _voices[i].Channel == channel && _voices[i].Note == note)
                    _voices[i].Releasing = true;
        }

        protected override void OnAllSoundOff(int channel)
        {
            for (var i = 0; i < _voices.Length; i++) if (_voices[i].Channel == channel) _voices[i].Active = false;
        }

        protected override void RenderVoices(Span<float> left, Span<float> right)
        {
            for (var v = 0; v < _voices.Length; v++)
            {
                ref var voice = ref _voices[v];
                if (!voice.Active) continue;
                var ch = Channels[voice.Channel];
                var freq = 440.0 * Math.Pow(2.0, (EffectivePitch(voice.Channel, voice.Note) - 69.0) / 12.0);
                var inc = 2.0 * Math.PI * freq / SampleRate;
                ch.GetPanGains(0f, out var pl, out var pr);
                var gain = voice.Velocity * ch.Gain * 0.2f;
                for (var i = 0; i < left.Length; i++)
                {
                    if (voice.Releasing)
                    {
                        voice.Env -= _releaseStep;
                        if (voice.Env <= 0f) { voice.Active = false; break; }
                    }
                    else if (voice.Env < 1f) voice.Env = Math.Min(1f, voice.Env + _attackStep);

                    var s = (float)Math.Sin(voice.Phase) * voice.Env * gain;
                    voice.Phase += inc;
                    if (voice.Phase > 2.0 * Math.PI) voice.Phase -= 2.0 * Math.PI;
                    left[i] += s * pl;
                    right[i] += s * pr;
                }
            }
        }
    }
}
