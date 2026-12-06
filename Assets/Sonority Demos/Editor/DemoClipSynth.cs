// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;

namespace Sonority.Demos.Editor
{
    /// <summary>
    /// Procedural generators for the demo's ambience beds and one-shots (wind, stream, birds, machine hum,
    /// bells, drones). Deterministic (fixed seeds) so re-running the builder produces identical WAV files.
    /// Loops are made seamless by cross-fading the tail into the head.
    /// </summary>
    internal static class DemoClipSynth
    {
        public const int Rate = 44100;

        private sealed class Rng
        {
            private uint _s;
            public Rng(uint seed) { _s = seed * 2654435761u + 0x9E3779B9u; if (_s == 0) _s = 1; }
            public float Next() { _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5; return (_s >> 8) * (1f / 16777216f); }
            public float Signed() => Next() * 2f - 1f;
            public float Range(float a, float b) => a + (b - a) * Next();
        }

        private static float[] MakeLoop(float[] raw, int fade)
        {
            var len = raw.Length - fade;
            var o = new float[len];
            Array.Copy(raw, o, len);
            for (var i = 0; i < fade; i++)
            {
                var t = i / (float)fade;
                var a = (float)Math.Sqrt(t);
                var b = (float)Math.Sqrt(1f - t);
                o[i] = raw[i] * a + raw[len + i] * b;
            }
            return o;
        }

        private static void Normalize(float[] x, float peak)
        {
            float m = 0f;
            foreach (var v in x) m = Math.Max(m, Math.Abs(v));
            if (m < 1e-6f) return;
            var g = peak / m;
            for (var i = 0; i < x.Length; i++) x[i] *= g;
        }

        /// <summary>Gusting wind: pink-ish noise through a slowly wandering resonant low-pass.</summary>
        public static float[] Wind(float seconds = 12f)
        {
            var fade = Rate * 2;
            var n = (int)(seconds * Rate) + fade;
            var r = new Rng(11);
            var x = new float[n];
            float b0 = 0, b1 = 0, b2 = 0, lp = 0, bp = 0, gust = 0.5f, gustTarget = 0.5f;
            for (var i = 0; i < n; i++)
            {
                if (i % 4410 == 0) gustTarget = r.Range(0.15f, 1f);
                gust += (gustTarget - gust) * 0.00012f;
                var w = r.Signed();
                b0 = 0.99765f * b0 + w * 0.0990460f;
                b1 = 0.96300f * b1 + w * 0.2965164f;
                b2 = 0.57000f * b2 + w * 1.0526913f;
                var pink = (b0 + b1 + b2 + w * 0.1848f) * 0.2f;
                var f = 0.004f + gust * 0.03f;
                // State-variable filter for a whistling resonance.
                lp += f * bp;
                var hp = pink - lp - 0.6f * bp;
                bp += f * hp;
                x[i] = (lp * 0.8f + bp * 0.5f) * (0.35f + gust * 0.9f);
            }
            Normalize(x, 0.6f);
            return MakeLoop(x, fade);
        }

        /// <summary>Babbling brook: filtered noise plus random bubbling sine blips.</summary>
        public static float[] Stream(float seconds = 10f)
        {
            var fade = Rate;
            var n = (int)(seconds * Rate) + fade;
            var r = new Rng(23);
            var x = new float[n];
            float lp = 0, hp = 0, prev = 0;
            for (var i = 0; i < n; i++)
            {
                var w = r.Signed();
                lp += (w - lp) * 0.25f;
                hp = 0.97f * (hp + lp - prev);
                prev = lp;
                x[i] = hp * 0.25f;
            }
            var bubbles = (int)(seconds * 45);
            for (var k = 0; k < bubbles; k++)
            {
                var start = (int)(r.Next() * (n - Rate / 4));
                var f0 = r.Range(500f, 1600f);
                var len = (int)(r.Range(0.02f, 0.07f) * Rate);
                var amp = r.Range(0.05f, 0.22f);
                double ph = 0;
                for (var i = 0; i < len; i++)
                {
                    var t = i / (float)len;
                    var f = f0 * (1f + t * 0.8f);
                    ph += 2 * Math.PI * f / Rate;
                    x[start + i] += (float)Math.Sin(ph) * amp * (float)Math.Sin(Math.PI * t);
                }
            }
            Normalize(x, 0.5f);
            return MakeLoop(x, fade);
        }

        /// <summary>A bird call: a few fast FM chirps.</summary>
        public static float[] Bird(int variant)
        {
            var r = new Rng((uint)(100 + variant));
            var chirps = 2 + variant % 3 + (int)(r.Next() * 3);
            var gap = r.Range(0.05f, 0.12f);
            var chirpLen = r.Range(0.06f, 0.14f);
            var total = (int)((chirps * (chirpLen + gap) + 0.2f) * Rate);
            var x = new float[total];
            var baseF = r.Range(2200f, 3800f);
            for (var c = 0; c < chirps; c++)
            {
                var start = (int)(c * (chirpLen + gap) * Rate);
                var len = (int)(chirpLen * Rate * r.Range(0.7f, 1.2f));
                var up = r.Next() < 0.5f;
                var sweep = r.Range(0.25f, 0.6f);
                double ph = 0;
                for (var i = 0; i < len && start + i < total; i++)
                {
                    var t = i / (float)len;
                    var f = baseF * (up ? 1f - sweep + sweep * t * 2f : 1f + sweep - sweep * t * 2f);
                    f += (float)Math.Sin(i * 2 * Math.PI * 38 / Rate) * 180f;
                    ph += 2 * Math.PI * f / Rate;
                    var env = (float)Math.Sin(Math.PI * t);
                    x[start + i] += (float)Math.Sin(ph) * env * env * 0.8f;
                }
            }
            Normalize(x, 0.7f);
            return x;
        }

        /// <summary>Electrical machine hum (seamless: whole number of cycles).</summary>
        public static float[] MachineHum(float seconds = 4f)
        {
            var n = (int)(seconds * Rate);
            var r = new Rng(41);
            var x = new float[n];
            float lp = 0;
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)Rate;
                var v = 0.0;
                v += Math.Sin(2 * Math.PI * 55 * t) * 0.5;
                v += Math.Sin(2 * Math.PI * 110 * t) * 0.35;
                v += Math.Sin(2 * Math.PI * 165 * t) * 0.18;
                v += Math.Sin(2 * Math.PI * 220 * t + 0.4) * 0.12;
                v += Math.Sin(2 * Math.PI * 330 * t) * 0.06;
                v *= 0.8 + 0.2 * Math.Sin(2 * Math.PI * 1.0 * t);
                lp += (r.Signed() - lp) * 0.05f;
                x[i] = (float)v + lp * 0.12f;
            }
            Normalize(x, 0.5f);
            return x;
        }

        /// <summary>A metallic clank: inharmonic decaying partials plus a noise transient.</summary>
        public static float[] Clank(int variant)
        {
            var r = new Rng((uint)(200 + variant));
            var n = (int)(0.9f * Rate);
            var x = new float[n];
            var f0 = r.Range(180f, 420f);
            float[] ratios = { 1f, 2.76f, 5.4f, 8.93f, 13.3f };
            for (var p = 0; p < ratios.Length; p++)
            {
                var f = f0 * ratios[p] * r.Range(0.97f, 1.03f);
                var decay = r.Range(5f, 14f) * (1f + p * 0.6f);
                var amp = 0.5f / (1f + p * 0.7f);
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)Rate;
                    x[i] += (float)(Math.Sin(2 * Math.PI * f * t) * Math.Exp(-decay * t)) * amp;
                }
            }
            for (var i = 0; i < Rate / 50; i++) x[i] += r.Signed() * (1f - i / (Rate / 50f)) * 0.6f;
            Normalize(x, 0.75f);
            return x;
        }

        /// <summary>A struck bell: inharmonic partials with long decays.</summary>
        public static float[] Bell(float f0, float seconds)
        {
            var n = (int)(seconds * Rate);
            var x = new float[n];
            float[] ratios = { 0.5f, 1f, 1.19f, 1.56f, 2f, 2.51f, 2.66f, 3.01f, 4.1f };
            float[] amps = { 0.35f, 0.5f, 0.3f, 0.25f, 0.3f, 0.12f, 0.1f, 0.08f, 0.05f };
            for (var p = 0; p < ratios.Length; p++)
            {
                var f = f0 * ratios[p];
                var decay = 0.6f + p * 0.55f;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)Rate;
                    var attack = Math.Min(1f, t * 400f);
                    x[i] += (float)(Math.Sin(2 * Math.PI * f * t) * Math.Exp(-decay * t)) * amps[p] * attack;
                }
            }
            var tail = Rate / 20;
            for (var i = 0; i < tail; i++) x[n - 1 - i] *= i / (float)tail;
            Normalize(x, 0.8f);
            return x;
        }

        /// <summary>A gong: low, slowly blooming inharmonic partials.</summary>
        public static float[] Gong(float seconds = 4.5f)
        {
            var n = (int)(seconds * Rate);
            var x = new float[n];
            var r = new Rng(77);
            for (var p = 0; p < 24; p++)
            {
                var f = 70f * (1f + p * r.Range(0.35f, 0.75f));
                var decay = 0.5f + p * 0.12f;
                var bloom = r.Range(0.05f, 0.5f);
                var amp = 0.4f / (1f + p * 0.25f);
                var ph = r.Next() * 6.28f;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (float)Rate;
                    var env = (float)((1 - Math.Exp(-t / bloom)) * Math.Exp(-decay * t));
                    x[i] += (float)Math.Sin(2 * Math.PI * f * t + ph) * env * amp;
                }
            }
            for (var i = 0; i < Rate / 30; i++) x[i] += r.Signed() * (1f - i / (Rate / 30f)) * 0.4f;
            var tail = Rate / 10;
            for (var i = 0; i < tail; i++) x[n - 1 - i] *= i / (float)tail;
            Normalize(x, 0.8f);
            return x;
        }

        /// <summary>A seamless sci-fi drone: detuned saws through a low-pass with an integer-period wobble.</summary>
        public static float[] Drone(float f0, float seconds = 2f)
        {
            var n = (int)(seconds * Rate);
            var x = new float[n];
            // Round frequencies to whole cycles per loop.
            var cycles = Math.Round(f0 * seconds);
            var fa = cycles / seconds;
            var fb = (cycles + 1) / seconds;
            var fc = (cycles * 2 - 1) / seconds;
            float lp = 0;
            for (var pass = 0; pass < 2; pass++)
                for (var i = 0; i < n; i++)
                {
                    var t = i / (double)Rate;
                    var saw = Frac(fa * t) + Frac(fb * t) + 0.5 * Frac(fc * t) - 1.25;
                    var wob = 0.5 + 0.5 * Math.Sin(2 * Math.PI * (2 / seconds) * t);
                    var k = (float)(0.02 + 0.06 * wob);
                    lp += ((float)saw - lp) * k;
                    if (pass == 1) x[i] = lp;
                }
            Normalize(x, 0.6f);
            return x;
        }

        private static double Frac(double v) => v - Math.Floor(v);
    }
}
