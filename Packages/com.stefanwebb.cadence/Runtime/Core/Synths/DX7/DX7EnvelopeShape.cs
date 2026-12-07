// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Synths.DX7
{
    /// <summary>
    /// Computes the shape of DX7 envelopes over time with the same rules as the synth engine, for
    /// drawing in editors and for documentation. Allocates; not for the audio thread.
    /// </summary>
    public static class DX7EnvelopeShape
    {
        /// <summary>One point of an envelope curve.</summary>
        public struct Point
        {
            /// <summary>Time in seconds from Note On.</summary>
            public float Time;
            /// <summary>Linear amplitude 0..1 (operator EG) or pitch offset in semitones (pitch EG).</summary>
            public float Value;
            /// <summary>Envelope stage 0–3 at this point.</summary>
            public int Stage;
        }

        /// <summary>
        /// Simulates an operator envelope: key held until the sustain is reached (at most
        /// <paramref name="maxHold"/> seconds, and at least <paramref name="minHold"/>), then released
        /// for at most <paramref name="maxRelease"/> seconds. Output level and scaling are not applied.
        /// </summary>
        /// <param name="op">The operator.</param>
        /// <param name="note">MIDI note (affects keyboard rate scaling).</param>
        /// <param name="releaseTime">Receives the time of the Note Off.</param>
        /// <param name="maxHold">Longest key-down time to simulate.</param>
        /// <param name="minHold">Shortest key-down time (shows the sustain level).</param>
        /// <param name="maxRelease">Longest release to simulate.</param>
        public static List<Point> Operator(DX7Operator op, int note, out float releaseTime, float maxHold = 6f, float minHold = 0.25f, float maxRelease = 4f)
        {
            var points = new List<Point>(512);
            var target = new float[4];
            var speed = new float[4];
            var rsq = DX7Tables.RateScalingQ(note, op.RateScaling);
            for (var s = 0; s < 4; s++)
            {
                target[s] = DX7Tables.LevelToAttenuationDb(op.Levels[s]);
                speed[s] = (float)DX7Tables.EgDbPerSecond(DX7Tables.RateToQ(op.Rates[s]) + rsq);
            }

            var att = target[3];
            var stage = 0;
            var holding = false;
            var t = 0f;
            const float dt = 0.001f;
            var sustainReachedAt = -1f;
            releaseTime = -1f;
            var lastAdded = -1f;

            while (true)
            {
                var released = releaseTime >= 0f;
                if (!released)
                {
                    var holdDone = holding && stage == 2 && t >= minHold && (sustainReachedAt >= 0f && t - sustainReachedAt >= minHold * 0.5f);
                    if (holdDone || t >= maxHold)
                    {
                        releaseTime = t;
                        stage = 3;
                        holding = false;
                    }
                }
                else if (t - releaseTime >= maxRelease || (holding && t - releaseTime > 0.05f)) break;

                // advance (same rules as DX7Synthesizer.UpdateEnvelope)
                if (!holding)
                {
                    var tg = target[stage];
                    var sp = speed[stage];
                    if (att > tg)
                    {
                        if (att > DX7Tables.AttackJumpDb) att = DX7Tables.AttackJumpDb;
                        const float c = DX7Tables.AttackCurveDb;
                        var x1 = (1f + att / c) * (float)Math.Exp(-sp / c * dt);
                        var a1 = (x1 - 1f) * c;
                        att = a1 > tg ? a1 : tg;
                    }
                    else if (att < tg)
                    {
                        att = Math.Min(tg, att + sp * dt);
                    }
                    if (Math.Abs(att - tg) < 1e-4f)
                    {
                        if (stage >= 2) { holding = true; if (stage == 2 && sustainReachedAt < 0f) sustainReachedAt = t; }
                        else stage++;
                    }
                }

                var value = DX7Tables.DbToGain(att);
                if (t - lastAdded >= 0.004f || stage != (points.Count > 0 ? points[points.Count - 1].Stage : -1))
                {
                    points.Add(new Point { Time = t, Value = value, Stage = stage });
                    lastAdded = t;
                }
                t += dt;
                if (t > maxHold + maxRelease + 1f) break;
            }
            return points;
        }

        /// <summary>Simulates the pitch envelope of a patch; values are semitones.</summary>
        public static List<Point> Pitch(DX7Patch patch, out float releaseTime, float maxHold = 4f, float minHold = 0.25f, float maxRelease = 3f)
        {
            var points = new List<Point>(256);
            var level = (float)patch.PitchLevels[3];
            var stage = 0;
            var holding = false;
            var t = 0f;
            const float dt = 0.002f;
            releaseTime = -1f;
            float sustainAt = -1f;
            while (true)
            {
                if (releaseTime < 0f)
                {
                    if ((holding && t - sustainAt >= minHold) || t >= maxHold) { releaseTime = t; stage = 3; holding = false; }
                }
                else if (holding || t - releaseTime >= maxRelease) { points.Add(new Point { Time = t, Value = DX7Tables.PitchEgSemitones(level), Stage = 3 }); break; }

                if (!holding)
                {
                    var tg = patch.PitchLevels[stage];
                    var step = DX7Tables.PitchEgLevelsPerSecond(patch.PitchRates[stage]) * dt;
                    var d = tg - level;
                    if (Math.Abs(d) <= step)
                    {
                        level = tg;
                        if (stage >= 2) { holding = true; if (sustainAt < 0f) sustainAt = t; }
                        else stage++;
                    }
                    else level += d > 0 ? step : -step;
                }
                points.Add(new Point { Time = t, Value = DX7Tables.PitchEgSemitones(level), Stage = stage });
                t += dt;
            }
            return points;
        }
    }
}
