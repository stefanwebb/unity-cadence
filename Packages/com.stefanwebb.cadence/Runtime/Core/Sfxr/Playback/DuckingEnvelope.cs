// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

namespace StefanWebb.Cadence.Sfxr
{
    /// <summary>
    /// Attack / hold / release envelope for bus ducking. <see cref="Amount"/> goes 0 → 1 over the attack
    /// while the trigger is active, stays at its level for the hold time after the trigger stops, then
    /// returns to 0 over the release. The ducking gain is applied in decibels
    /// (<see cref="GainDb"/> = amount × depth), so ramps sound even. A struct: keep it in a field.
    /// </summary>
    public struct DuckingEnvelope
    {
        private float _amount;
        private float _holdLeft;

        /// <summary>Current envelope value, 0 (no ducking) .. 1 (fully ducked).</summary>
        public float Amount => _amount;

        /// <summary>True while the envelope is above zero.</summary>
        public bool IsActive => _amount > 0f;

        /// <summary>
        /// Advances the envelope by <paramref name="deltaTime"/> seconds and returns <see cref="Amount"/>.
        /// </summary>
        /// <param name="triggerActive">True while the triggering bus/sound is playing.</param>
        /// <param name="deltaTime">Elapsed time in seconds (unscaled time is recommended).</param>
        /// <param name="attack">Seconds to go from 0 to fully ducked (0 = instant).</param>
        /// <param name="hold">Seconds to stay ducked after the trigger stops.</param>
        /// <param name="release">Seconds to go from fully ducked back to 0 (0 = instant).</param>
        public float Update(bool triggerActive, float deltaTime, float attack, float hold, float release)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            if (triggerActive)
            {
                _holdLeft = hold > 0f ? hold : 0f;
                _amount = attack <= 0f ? 1f : _amount + deltaTime / attack;
            }
            else if (_holdLeft > 0f)
            {
                // Keep attacking towards full during the hold, so a short trigger still ducks fully.
                var t = deltaTime < _holdLeft ? deltaTime : _holdLeft;
                _holdLeft -= deltaTime;
                if (_amount < 1f) _amount = attack <= 0f ? 1f : _amount + t / attack;
                if (_holdLeft < 0f)
                {
                    var rest = -_holdLeft;
                    _holdLeft = 0f;
                    _amount = release <= 0f ? 0f : _amount - rest / release;
                }
            }
            else
            {
                _amount = release <= 0f ? 0f : _amount - deltaTime / release;
            }
            if (_amount > 1f) _amount = 1f;
            if (_amount < 0f) _amount = 0f;
            return _amount;
        }

        /// <summary>Ducking in dB for a given depth (e.g. depth −12 dB at amount 0.5 → −6 dB).</summary>
        public float GainDb(float depthDb) => depthDb * _amount;

        /// <summary>Returns to the idle state.</summary>
        public void Reset() { _amount = 0f; _holdLeft = 0f; }
    }

    /// <summary>
    /// A linear gain ramp used for fades: <see cref="Start"/> a ramp to a target over a duration, then
    /// call <see cref="Update"/> every frame. A struct: keep it in a field.
    /// </summary>
    public struct GainRamp
    {
        private float _value, _target, _rate;

        /// <summary>Current gain.</summary>
        public float Value => _value;
        /// <summary>Gain the ramp is heading to.</summary>
        public float Target => _target;
        /// <summary>True while the ramp has not reached its target.</summary>
        public bool IsRamping => _value != _target;

        /// <summary>Jumps to <paramref name="value"/> with no ramp.</summary>
        public void Set(float value) { _value = value; _target = value; _rate = 0f; }

        /// <summary>Starts a ramp from the current value to <paramref name="target"/> over <paramref name="seconds"/>.</summary>
        public void Start(float target, float seconds)
        {
            _target = target;
            if (seconds <= 0f) { _value = target; _rate = 0f; return; }
            var d = target - _value;
            _rate = (d < 0f ? -d : d) / seconds;
            if (_rate <= 0f) _value = target;
        }

        /// <summary>Advances by <paramref name="deltaTime"/> seconds; returns true when the target is reached.</summary>
        public bool Update(float deltaTime)
        {
            if (_value == _target) return true;
            var step = _rate * deltaTime;
            if (_value < _target) { _value += step; if (_value >= _target) _value = _target; }
            else { _value -= step; if (_value <= _target) _value = _target; }
            return _value == _target;
        }
    }
}
