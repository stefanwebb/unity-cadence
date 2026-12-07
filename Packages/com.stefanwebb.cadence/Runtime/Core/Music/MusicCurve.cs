// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Music
{
    /// <summary>How a <see cref="MusicCurve"/> interpolates between keys.</summary>
    public enum CurveInterpolation
    {
        /// <summary>Straight lines.</summary>
        Linear,
        /// <summary>Smoothstep (ease in/out) between keys.</summary>
        Smooth,
        /// <summary>Hold each key's value until the next key.</summary>
        Step,
    }

    /// <summary>
    /// A simple engine-free curve mapping a game parameter (e.g. "danger" 0–1) to a value (e.g. a layer
    /// volume): sorted (x, y) keys, clamped outside the first/last key, or any custom function (Unity's
    /// AnimationCurve plugs in that way). Evaluating does not allocate.
    /// </summary>
    public sealed class MusicCurve
    {
        private readonly float[] _x;
        private readonly float[] _y;
        private readonly Func<float, float> _function;

        /// <summary>Creates a curve through the given keys (sorted by x automatically).</summary>
        public MusicCurve(params (float X, float Y)[] keys) : this(CurveInterpolation.Linear, keys) { }

        /// <summary>Creates a curve through the given keys with an interpolation mode.</summary>
        public MusicCurve(CurveInterpolation interpolation, params (float X, float Y)[] keys)
        {
            Interpolation = interpolation;
            var list = new List<(float X, float Y)>(keys ?? Array.Empty<(float, float)>());
            list.Sort((a, b) => a.X.CompareTo(b.X));
            if (list.Count == 0) list.Add((0f, 1f));
            _x = new float[list.Count];
            _y = new float[list.Count];
            for (var i = 0; i < list.Count; i++)
            {
                _x[i] = list[i].X;
                _y[i] = list[i].Y;
            }
        }

        /// <summary>Wraps a custom function (e.g. <c>animationCurve.Evaluate</c>; called on the thread that evaluates).</summary>
        public MusicCurve(Func<float, float> function)
        {
            _function = function ?? throw new ArgumentNullException(nameof(function));
            _x = Array.Empty<float>();
            _y = Array.Empty<float>();
        }

        /// <summary>Interpolation between keys.</summary>
        public CurveInterpolation Interpolation { get; }

        /// <summary>Number of keys (0 for function curves).</summary>
        public int KeyCount => _x.Length;

        /// <summary>The value at <paramref name="x"/>.</summary>
        public float Evaluate(float x)
        {
            if (_function != null) return _function(x);
            var n = _x.Length;
            if (x <= _x[0]) return _y[0];
            if (x >= _x[n - 1]) return _y[n - 1];
            var i = 1;
            while (i < n && _x[i] < x) i++;
            var x0 = _x[i - 1];
            var x1 = _x[i];
            var t = x1 > x0 ? (x - x0) / (x1 - x0) : 1f;
            switch (Interpolation)
            {
                case CurveInterpolation.Step: return x >= x1 ? _y[i] : _y[i - 1];
                case CurveInterpolation.Smooth: t = t * t * (3f - 2f * t); break;
            }
            return _y[i - 1] + (_y[i] - _y[i - 1]) * t;
        }

        /// <summary>y = x clamped to 0–1.</summary>
        public static MusicCurve Linear01 => new MusicCurve((0f, 0f), (1f, 1f));

        /// <summary>A constant.</summary>
        public static MusicCurve Constant(float value) => new MusicCurve((0f, value));

        /// <summary>0 below <paramref name="from"/>, rising (smoothly) to 1 at <paramref name="to"/>.</summary>
        public static MusicCurve FadeIn(float from, float to) => new MusicCurve(CurveInterpolation.Smooth, (from, 0f), (to, 1f));

        /// <summary>1 below <paramref name="from"/>, falling (smoothly) to 0 at <paramref name="to"/>.</summary>
        public static MusicCurve FadeOut(float from, float to) => new MusicCurve(CurveInterpolation.Smooth, (from, 1f), (to, 0f));
    }
}
