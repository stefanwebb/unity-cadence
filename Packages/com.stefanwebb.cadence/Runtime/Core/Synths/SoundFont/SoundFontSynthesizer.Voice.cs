// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace StefanWebb.Cadence.Synths.SoundFont
{
    public sealed partial class SoundFontSynthesizer
    {
        private const int StageDelay = 0, StageAttack = 1, StageHold = 2, StageDecay = 3, StageSustain = 4, StageRelease = 5, StageFinished = 6;

        /// <summary>
        /// One sounding sample: playback position, envelopes, LFOs, filter and output gains. All state is
        /// preallocated; <see cref="Start"/> re-initializes a pooled instance without allocating.
        /// </summary>
        private sealed class Voice
        {
            private readonly SoundFontSynthesizer _s;
            private readonly float[] _gen = new float[Generators.Count];

            public bool Active, Released, Killed;
            public int Channel, Key, NoteId, ExclusiveClass;
            public int ModKey, ModVelocity;
            /// <summary>Current linear output gain (pre-pan), used to choose voices to steal.</summary>
            public float Loudness;

            private Region _region;
            private float[] _data;

            // Sample playback.
            private double _pos, _inc, _rateRatio;
            private int _start, _end, _loopStart, _loopEnd, _loopLen, _loopMode, _root;
            private float _pitchCorrection;
            private bool _looped, _sampleEnded;

            // Volume envelope (amplitude for attack, centibels of attenuation afterwards).
            private int _volStage, _volLeft, _volDelaySamples, _volAttackSamples, _volHoldSamples;
            private float _volAmp, _volAtt, _volAttackStep, _volDecayRate, _volSustain, _volReleaseRate;

            // Modulation envelope (0..1).
            private int _modStage, _modLeft, _modDelaySamples, _modAttackSamples, _modHoldSamples;
            private float _modValue, _modAttackStep, _modDecayRate, _modSustain, _modReleaseRate;

            // LFOs (triangle, phase in cycles).
            private float _modLfoPhase, _modLfoInc, _vibLfoPhase, _vibLfoInc, _modLfoValue, _vibLfoValue;
            private int _modLfoDelay, _vibLfoDelay;

            // Filter (topology-preserving state-variable low-pass) with per-sample coefficient ramps.
            private bool _filterOn, _filterInit;
            private float _ic1, _ic2, _a1, _a2, _a3, _ta1, _ta2, _ta3, _da1, _da2, _da3, _fcSmoothed, _q, _filterGain;

            // Output.
            private float _gainL, _gainR, _targetL, _targetR, _dL, _dR, _panL, _panR, _rev, _cho, _attModCb;
            private bool _gainInit;

            public Voice(SoundFontSynthesizer owner) { _s = owner; }

            private float G(GeneratorType g) => _gen[(int)g];

            // ---- lifecycle ----------------------------------------------------------------------------

            public void Start(Region r, float[] data, int channel, int key, int velocity, int noteId)
            {
                _region = r;
                _data = data;
                Channel = channel;
                Key = key;
                NoteId = noteId;
                Active = true;
                Released = false;
                Killed = false;
                _sampleEnded = false;
                var gs = r.Gens;
                ModKey = gs[(int)GeneratorType.Keynum] >= 0 ? (int)gs[(int)GeneratorType.Keynum] : key;
                ModVelocity = gs[(int)GeneratorType.Velocity] >= 0 ? (int)gs[(int)GeneratorType.Velocity] : velocity;
                ExclusiveClass = r.ExclusiveClass;
                ComputeGens();

                // Sample addresses with fine and coarse offsets.
                var s = r.Sample;
                var len = data.Length;
                _start = Clamp(s.Start + (int)G(GeneratorType.StartAddrsOffset) + 32768 * (int)G(GeneratorType.StartAddrsCoarseOffset), 0, Math.Max(0, len - 1));
                _end = Clamp(s.End + (int)G(GeneratorType.EndAddrsOffset) + 32768 * (int)G(GeneratorType.EndAddrsCoarseOffset), _start + 1, len);
                _loopStart = s.LoopStart + (int)G(GeneratorType.StartloopAddrsOffset) + 32768 * (int)G(GeneratorType.StartloopAddrsCoarseOffset);
                _loopEnd = s.LoopEnd + (int)G(GeneratorType.EndloopAddrsOffset) + 32768 * (int)G(GeneratorType.EndloopAddrsCoarseOffset);
                _loopMode = (int)gs[(int)GeneratorType.SampleModes] & 3;
                if (_loopMode == 2) _loopMode = 0;
                if (_loopStart < _start) _loopStart = _start;
                if (_loopEnd > _end) _loopEnd = _end;
                if (_loopEnd - _loopStart < 2) _loopMode = 0;
                _loopLen = Math.Max(1, _loopEnd - _loopStart);
                _pos = _start;
                _looped = false;

                var overrideRoot = gs[(int)GeneratorType.OverridingRootKey];
                _root = overrideRoot >= 0 ? (int)overrideRoot : s.OriginalPitch <= 127 ? s.OriginalPitch : 60;
                _pitchCorrection = s.PitchCorrection;
                _rateRatio = s.SampleRate / (double)_s.SampleRate;

                float sr = _s.SampleRate;
                var keyFrom60 = 60 - ModKey;

                // Volume envelope.
                _volDelaySamples = DelaySamples(G(GeneratorType.DelayVolEnv), sr);
                _volAttackSamples = Samples(G(GeneratorType.AttackVolEnv), sr);
                _volHoldSamples = DelaySamples(G(GeneratorType.HoldVolEnv) + G(GeneratorType.KeynumToVolEnvHold) * keyFrom60, sr);
                _volDecayRate = 960f / Math.Max(1, Samples(G(GeneratorType.DecayVolEnv) + G(GeneratorType.KeynumToVolEnvDecay) * keyFrom60, sr));
                _volSustain = Math.Max(0f, Math.Min(1440f, G(GeneratorType.SustainVolEnv)));
                _volAmp = 0f;
                _volAtt = 0f;
                EnterVol(StageDelay);

                // Modulation envelope.
                _modDelaySamples = DelaySamples(G(GeneratorType.DelayModEnv), sr);
                _modAttackSamples = Samples(G(GeneratorType.AttackModEnv), sr);
                _modHoldSamples = DelaySamples(G(GeneratorType.HoldModEnv) + G(GeneratorType.KeynumToModEnvHold) * keyFrom60, sr);
                _modDecayRate = 1f / Math.Max(1, Samples(G(GeneratorType.DecayModEnv) + G(GeneratorType.KeynumToModEnvDecay) * keyFrom60, sr));
                _modSustain = 1f - Math.Max(0f, Math.Min(1000f, G(GeneratorType.SustainModEnv))) / 1000f;
                _modValue = 0f;
                EnterMod(StageDelay);

                // LFOs.
                _modLfoDelay = DelaySamples(G(GeneratorType.DelayModLfo), sr);
                _modLfoInc = AbsCentsToHz(Generators.Clamp((int)GeneratorType.FreqModLfo, G(GeneratorType.FreqModLfo))) / sr;
                _vibLfoDelay = DelaySamples(G(GeneratorType.DelayVibLfo), sr);
                _vibLfoInc = AbsCentsToHz(Generators.Clamp((int)GeneratorType.FreqVibLfo, G(GeneratorType.FreqVibLfo))) / sr;
                _modLfoPhase = _vibLfoPhase = 0f;
                _modLfoValue = _vibLfoValue = 0f;

                // Filter: bypass when it is wide open and nothing can move it.
                var fc0 = G(GeneratorType.InitialFilterFc);
                _filterOn = !(fc0 >= 13000f && G(GeneratorType.ModEnvToFilterFc) == 0f && G(GeneratorType.ModLfoToFilterFc) == 0f
                              && G(GeneratorType.InitialFilterQ) <= 30f);
                _filterInit = false;
                _ic1 = _ic2 = 0f;

                _gainInit = false;
                _gainL = _gainR = 0f;
                Loudness = 1f;
                UpdateRealtime();
            }

            public void Release(bool fast)
            {
                if (!Active) return;
                Released = true;
                if (fast) Killed = true;
                float sr = _s.SampleRate;

                if (_volStage < StageHold)
                {
                    // Convert the linear attack level into attenuation so the release is a dB ramp.
                    _volAtt = _volAmp > 1.6e-5f ? -200f * (float)Math.Log10(_volAmp) : 960f;
                    _volAmp = 1f;
                }
                if (_volStage != StageFinished)
                {
                    var seconds = Math.Max(0.002f, TimecentsToSeconds(Generators.Clamp((int)GeneratorType.ReleaseVolEnv, G(GeneratorType.ReleaseVolEnv))));
                    if (fast) seconds = Math.Min(seconds, 0.005f);
                    _volReleaseRate = 960f / (seconds * sr);
                    _volStage = StageRelease;
                }
                if (_modStage != StageFinished)
                {
                    var seconds = Math.Max(0.001f, TimecentsToSeconds(Generators.Clamp((int)GeneratorType.ReleaseModEnv, G(GeneratorType.ReleaseModEnv))));
                    if (fast) seconds = Math.Min(seconds, 0.005f);
                    _modReleaseRate = 1f / (seconds * sr);
                    _modStage = StageRelease;
                }
            }

            /// <summary>Re-evaluates modulators after a controller change and refreshes the derived values.</summary>
            public void UpdateModulators()
            {
                ComputeGens();
                UpdateRealtime();
            }

            private void ComputeGens()
            {
                var r = _region;
                Array.Copy(r.Gens, _gen, Generators.Count);
                var mods = r.Modulators;
                var ext = _s.UseSoundControllers;
                for (var i = 0; i < mods.Length; i++)
                {
                    ref var m = ref mods[i];
                    if (m.Extension && !ext) continue;
                    var a = _s.SourceValue(m.SrcKind, m.SrcIndex, m.SrcCurve, m.SrcBipolar, m.SrcNegative, this);
                    if (a == 0f) continue;
                    if (m.AmtKind != ModSourceKind.None)
                    {
                        a *= _s.SourceValue(m.AmtKind, m.AmtIndex, m.AmtCurve, m.AmtBipolar, m.AmtNegative, this);
                        if (a == 0f) continue;
                    }
                    var value = m.Amount * a;
                    if (m.Absolute && value < 0f) value = -value;
                    _gen[m.Destination] += value;
                }
            }

            private void UpdateRealtime()
            {
                var pan = Math.Max(-500f, Math.Min(500f, G(GeneratorType.Pan)));
                var angle = (pan / 1000f + 0.5f) * (float)(Math.PI * 0.5);
                _panL = (float)Math.Cos(angle);
                _panR = (float)Math.Sin(angle);
                _rev = Math.Max(0f, Math.Min(1000f, G(GeneratorType.ReverbEffectsSend))) / 1000f;
                _cho = Math.Max(0f, Math.Min(1000f, G(GeneratorType.ChorusEffectsSend))) / 1000f;
                var qDb = Math.Max(0f, Math.Min(960f, G(GeneratorType.InitialFilterQ))) / 10f;
                _q = (float)Math.Pow(10.0, (qDb - 3.01) / 20.0);
                _filterGain = _q > 1f ? 1f / (float)Math.Sqrt(_q) : 1f;
                _attModCb = G(GeneratorType.InitialAttenuation) - _region.StaticAttenuation;
            }

            // ---- envelopes ------------------------------------------------------------------------------

            private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

            private static int Samples(float timecents, float sr)
            {
                if (timecents < -12000f) timecents = -12000f; else if (timecents > 8000f) timecents = 8000f;
                return (int)(TimecentsToSeconds(timecents) * sr + 0.5f);
            }

            private static int DelaySamples(float timecents, float sr) => timecents <= -12000f ? 0 : Samples(timecents, sr);

            private void EnterVol(int stage)
            {
                while (true)
                {
                    _volStage = stage;
                    switch (stage)
                    {
                        case StageDelay:
                            _volLeft = _volDelaySamples;
                            if (_volLeft > 0) return;
                            stage = StageAttack;
                            continue;
                        case StageAttack:
                            _volLeft = _volAttackSamples;
                            if (_volLeft > 0) { _volAttackStep = (1f - _volAmp) / _volLeft; return; }
                            _volAmp = 1f;
                            stage = StageHold;
                            continue;
                        case StageHold:
                            _volAmp = 1f;
                            _volLeft = _volHoldSamples;
                            if (_volLeft > 0) return;
                            stage = StageDecay;
                            continue;
                        case StageDecay:
                            if (_volAtt >= Math.Min(_volSustain, 960f)) { stage = StageSustain; continue; }
                            return;
                        case StageSustain:
                            _volAtt = Math.Min(_volSustain, 960f);
                            if (_volSustain >= 960f) _volStage = StageFinished;
                            return;
                        default:
                            return;
                    }
                }
            }

            private void AdvanceVol(int m)
            {
                while (m > 0)
                {
                    switch (_volStage)
                    {
                        case StageDelay:
                        {
                            var k = Math.Min(m, _volLeft);
                            _volLeft -= k; m -= k;
                            if (_volLeft <= 0) EnterVol(StageAttack);
                            break;
                        }
                        case StageAttack:
                        {
                            var k = Math.Min(m, _volLeft);
                            _volAmp += k * _volAttackStep;
                            _volLeft -= k; m -= k;
                            if (_volLeft <= 0) { _volAmp = 1f; EnterVol(StageHold); }
                            break;
                        }
                        case StageHold:
                        {
                            var k = Math.Min(m, _volLeft);
                            _volLeft -= k; m -= k;
                            if (_volLeft <= 0) EnterVol(StageDecay);
                            break;
                        }
                        case StageDecay:
                        {
                            var target = Math.Min(_volSustain, 960f);
                            var need = (target - _volAtt) / _volDecayRate;
                            if (need <= m)
                            {
                                m -= (int)Math.Ceiling(need);
                                EnterVol(StageSustain);
                            }
                            else
                            {
                                _volAtt += m * _volDecayRate;
                                m = 0;
                            }
                            break;
                        }
                        case StageRelease:
                            _volAtt += m * _volReleaseRate;
                            m = 0;
                            if (_volAtt >= 960f) { _volAtt = 960f; _volStage = StageFinished; }
                            break;
                        default:
                            m = 0;
                            break;
                    }
                }
            }

            private void EnterMod(int stage)
            {
                while (true)
                {
                    _modStage = stage;
                    switch (stage)
                    {
                        case StageDelay:
                            _modLeft = _modDelaySamples;
                            if (_modLeft > 0) return;
                            stage = StageAttack;
                            continue;
                        case StageAttack:
                            _modLeft = _modAttackSamples;
                            if (_modLeft > 0) { _modAttackStep = (1f - _modValue) / _modLeft; return; }
                            _modValue = 1f;
                            stage = StageHold;
                            continue;
                        case StageHold:
                            _modValue = 1f;
                            _modLeft = _modHoldSamples;
                            if (_modLeft > 0) return;
                            stage = StageDecay;
                            continue;
                        case StageDecay:
                            if (_modValue <= _modSustain) { stage = StageSustain; continue; }
                            return;
                        case StageSustain:
                            _modValue = _modSustain;
                            return;
                        default:
                            return;
                    }
                }
            }

            private void AdvanceMod(int m)
            {
                while (m > 0)
                {
                    switch (_modStage)
                    {
                        case StageDelay:
                        {
                            var k = Math.Min(m, _modLeft);
                            _modLeft -= k; m -= k;
                            if (_modLeft <= 0) EnterMod(StageAttack);
                            break;
                        }
                        case StageAttack:
                        {
                            var k = Math.Min(m, _modLeft);
                            _modValue += k * _modAttackStep;
                            _modLeft -= k; m -= k;
                            if (_modLeft <= 0) { _modValue = 1f; EnterMod(StageHold); }
                            break;
                        }
                        case StageHold:
                        {
                            var k = Math.Min(m, _modLeft);
                            _modLeft -= k; m -= k;
                            if (_modLeft <= 0) EnterMod(StageDecay);
                            break;
                        }
                        case StageDecay:
                        {
                            var need = (_modValue - _modSustain) / _modDecayRate;
                            if (need <= m)
                            {
                                m -= (int)Math.Ceiling(need);
                                EnterMod(StageSustain);
                            }
                            else
                            {
                                _modValue -= m * _modDecayRate;
                                m = 0;
                            }
                            break;
                        }
                        case StageRelease:
                            _modValue -= m * _modReleaseRate;
                            m = 0;
                            if (_modValue <= 0f) { _modValue = 0f; _modStage = StageFinished; }
                            break;
                        default:
                            m = 0;
                            break;
                    }
                }
            }

            private static float AdvanceLfo(ref float phase, ref int delay, float inc, int m)
            {
                if (delay > 0)
                {
                    if (delay >= m) { delay -= m; return 0f; }
                    m -= delay;
                    delay = 0;
                }
                phase += inc * m;
                phase -= (int)phase;
                return phase < 0.25f ? 4f * phase : phase < 0.75f ? 2f - 4f * phase : 4f * phase - 4f;
            }

            // ---- control rate ----------------------------------------------------------------------------

            private void UpdateControl(int m)
            {
                AdvanceVol(m);
                AdvanceMod(m);
                _modLfoValue = AdvanceLfo(ref _modLfoPhase, ref _modLfoDelay, _modLfoInc, m);
                _vibLfoValue = AdvanceLfo(ref _vibLfoPhase, ref _vibLfoDelay, _vibLfoInc, m);
                var modEnv = _modValue;

                // Pitch.
                var ch = _s.Channels[Channel];
                var cents = (ModKey - _root) * G(GeneratorType.ScaleTuning)
                            + G(GeneratorType.CoarseTune) * 100f + G(GeneratorType.FineTune) + _pitchCorrection
                            + ch.FineTuneCents + ch.CoarseTuneSemitones * 100f + _s.MasterTuneSemitones * 100f
                            + modEnv * G(GeneratorType.ModEnvToPitch)
                            + _modLfoValue * G(GeneratorType.ModLfoToPitch)
                            + _vibLfoValue * G(GeneratorType.VibLfoToPitch);
                var inc = _rateRatio * Math.Pow(2.0, cents / 1200.0);
                _inc = inc > 1024.0 ? 1024.0 : inc;

                // Filter.
                float sr = _s.SampleRate;
                if (_filterOn)
                {
                    var fc = G(GeneratorType.InitialFilterFc) + modEnv * G(GeneratorType.ModEnvToFilterFc)
                                                              + _modLfoValue * G(GeneratorType.ModLfoToFilterFc);
                    if (fc < 1500f) fc = 1500f; else if (fc > 13500f) fc = 13500f;
                    if (!_filterInit) _fcSmoothed = fc;
                    else _fcSmoothed += (fc - _fcSmoothed) * _s._fcSmoothing;
                    var hz = AbsCentsToHz(_fcSmoothed);
                    if (hz > 0.45f * sr) hz = 0.45f * sr;
                    var g = (float)Math.Tan(Math.PI * hz / sr);
                    var k = 1f / _q;
                    _ta1 = 1f / (1f + g * (g + k));
                    _ta2 = g * _ta1;
                    _ta3 = g * _ta2;
                    if (!_filterInit)
                    {
                        _a1 = _ta1; _a2 = _ta2; _a3 = _ta3;
                        _da1 = _da2 = _da3 = 0f;
                        _filterInit = true;
                    }
                    else
                    {
                        var invM = 1f / m;
                        _da1 = (_ta1 - _a1) * invM;
                        _da2 = (_ta2 - _a2) * invM;
                        _da3 = (_ta3 - _a3) * invM;
                    }
                }

                // Amplitude: envelope × attenuation (static scaled + modulators) × tremolo × headroom.
                var att = _region.StaticAttenuation * _s.AttenuationScale + _attModCb;
                if (att < 0f) att = 0f; else if (att > 1440f) att = 1440f;
                att += _volAtt - _modLfoValue * G(GeneratorType.ModLfoToVolume);
                var gain = att >= 1440f ? 0f : _volAmp * (float)Math.Pow(10.0, -att / 200.0) * _s.Gain;
                if (_filterOn) gain *= _filterGain;
                Loudness = gain;
                _targetL = gain * _panL;
                _targetR = gain * _panR;
                if (!_gainInit)
                {
                    _gainL = 0f;
                    _gainR = 0f;
                    _gainInit = true;
                }
                var inv = 1f / m;
                _dL = (_targetL - _gainL) * inv;
                _dR = (_targetR - _gainR) * inv;
            }

            // ---- rendering --------------------------------------------------------------------------------

            public void Render(int n, SampleInterpolation interpolation, bool reverbOn, bool chorusOn)
            {
                var off = 0;
                while (off < n)
                {
                    var m = Math.Min(ControlBlock, n - off);
                    UpdateControl(m);
                    Fetch(m, interpolation);
                    if (_filterOn) Filter(m);
                    Mix(off, m, reverbOn, chorusOn);
                    if (_volStage == StageFinished || _sampleEnded)
                    {
                        Active = false;
                        return;
                    }
                    off += m;
                }
            }

            private void Fetch(int m, SampleInterpolation interpolation)
            {
                var d = _data;
                var dst = _s._tmp;
                var pos = _pos;
                var inc = _inc;
                var produced = 0;
                while (produced < m)
                {
                    var looping = _loopMode == 1 || (_loopMode == 3 && !Released);
                    if (looping)
                    {
                        if (pos >= _loopEnd)
                        {
                            pos -= _loopLen;
                            while (pos >= _loopEnd) pos -= _loopLen;
                            _looped = true;
                        }
                    }
                    else if (pos >= _end)
                    {
                        Array.Clear(dst, produced, m - produced);
                        _sampleEnded = true;
                        break;
                    }

                    var hb = looping ? _loopEnd - 2 : Math.Min(_end, d.Length - 2);
                    var lb = looping && _looped ? _loopStart + 1 : 1;
                    var ip = (int)pos;
                    if (ip >= lb && ip < hb)
                    {
                        var cnt = (int)((hb - 1e-6 - pos) / inc) + 1;
                        if (cnt > m - produced) cnt = m - produced;
                        if (cnt < 1) cnt = 1;
                        switch (interpolation)
                        {
                            case SampleInterpolation.Hermite: FetchHermite(d, ref pos, inc, dst, produced, cnt); break;
                            case SampleInterpolation.Linear: FetchLinear(d, ref pos, inc, dst, produced, cnt); break;
                            default: FetchNearest(d, ref pos, inc, dst, produced, cnt); break;
                        }
                        produced += cnt;
                    }
                    else
                    {
                        dst[produced++] = FetchSlow(pos, interpolation, looping);
                        pos += inc;
                    }
                }
                _pos = pos;
            }

            private static void FetchHermite(float[] d, ref double pos, double inc, float[] dst, int off, int cnt)
            {
                var p = pos;
                for (var i = 0; i < cnt; i++)
                {
                    var ip = (int)p;
                    var t = (float)(p - ip);
                    var y0 = d[ip - 1];
                    var y1 = d[ip];
                    var y2 = d[ip + 1];
                    var y3 = d[ip + 2];
                    var c1 = 0.5f * (y2 - y0);
                    var c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3;
                    var c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
                    dst[off + i] = ((c3 * t + c2) * t + c1) * t + y1;
                    p += inc;
                }
                pos = p;
            }

            private static void FetchLinear(float[] d, ref double pos, double inc, float[] dst, int off, int cnt)
            {
                var p = pos;
                for (var i = 0; i < cnt; i++)
                {
                    var ip = (int)p;
                    var t = (float)(p - ip);
                    var y1 = d[ip];
                    dst[off + i] = y1 + t * (d[ip + 1] - y1);
                    p += inc;
                }
                pos = p;
            }

            private static void FetchNearest(float[] d, ref double pos, double inc, float[] dst, int off, int cnt)
            {
                var p = pos;
                for (var i = 0; i < cnt; i++)
                {
                    dst[off + i] = d[(int)p];
                    p += inc;
                }
                pos = p;
            }

            private float FetchSlow(double pos, SampleInterpolation interpolation, bool looping)
            {
                var ip = (int)pos;
                var t = (float)(pos - ip);
                var y1 = Get(ip, looping);
                switch (interpolation)
                {
                    case SampleInterpolation.None: return y1;
                    case SampleInterpolation.Linear: return y1 + t * (Get(ip + 1, looping) - y1);
                    default:
                    {
                        var y0 = Get(ip - 1, looping);
                        var y2 = Get(ip + 1, looping);
                        var y3 = Get(ip + 2, looping);
                        var c1 = 0.5f * (y2 - y0);
                        var c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3;
                        var c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
                        return ((c3 * t + c2) * t + c1) * t + y1;
                    }
                }
            }

            private float Get(int i, bool looping)
            {
                if (looping)
                {
                    if (i >= _loopEnd) i -= _loopLen;
                    else if (_looped && i < _loopStart) i += _loopLen;
                }
                else if (i >= _end || i < _start - 1) return 0f;
                return (uint)i < (uint)_data.Length ? _data[i] : 0f;
            }

            private void Filter(int m)
            {
                var t = _s._tmp;
                float ic1 = _ic1, ic2 = _ic2, a1 = _a1, a2 = _a2, a3 = _a3;
                float da1 = _da1, da2 = _da2, da3 = _da3;
                for (var i = 0; i < m; i++)
                {
                    var v3 = t[i] - ic2;
                    var v1 = a1 * ic1 + a2 * v3;
                    var v2 = ic2 + a2 * ic1 + a3 * v3;
                    ic1 = 2f * v1 - ic1;
                    ic2 = 2f * v2 - ic2;
                    t[i] = v2;
                    a1 += da1; a2 += da2; a3 += da3;
                }
                if (Math.Abs(ic1) < 1e-15f) ic1 = 0f;
                if (Math.Abs(ic2) < 1e-15f) ic2 = 0f;
                _ic1 = ic1; _ic2 = ic2;
                _a1 = _ta1; _a2 = _ta2; _a3 = _ta3;
            }

            private void Mix(int off, int m, bool reverbOn, bool chorusOn)
            {
                var t = _s._tmp;
                var outL = _s._mixL;
                var outR = _s._mixR;
                float gl = _gainL, gr = _gainR, dl = _dL, dr = _dR;
                var rev = reverbOn ? _rev : 0f;
                var cho = chorusOn ? _cho : 0f;
                if (rev > 0f || cho > 0f)
                {
                    if (rev > 0f) _s._reverbFed = true;
                    if (cho > 0f) _s._chorusFed = true;
                    var revL = _s._revL; var revR = _s._revR;
                    var choL = _s._choL; var choR = _s._choR;
                    for (var i = 0; i < m; i++)
                    {
                        var x = t[i];
                        var l = x * gl;
                        var r = x * gr;
                        var o = off + i;
                        outL[o] += l;
                        outR[o] += r;
                        revL[o] += l * rev;
                        revR[o] += r * rev;
                        choL[o] += l * cho;
                        choR[o] += r * cho;
                        gl += dl;
                        gr += dr;
                    }
                }
                else
                {
                    for (var i = 0; i < m; i++)
                    {
                        var x = t[i];
                        var o = off + i;
                        outL[o] += x * gl;
                        outR[o] += x * gr;
                        gl += dl;
                        gr += dr;
                    }
                }
                _gainL = _targetL;
                _gainR = _targetR;
            }
        }
    }
}
