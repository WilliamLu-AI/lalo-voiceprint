// Copyright (c) 2012, 2018, 2019 The WebRTC project authors. All Rights Reserved.
// Adapted for Lalo Voiceprint from WebRTC modules/audio_processing/ns.
// See third_party/webrtc/LICENSE and PATENTS for license and patent terms.
using System;
using System.Runtime.InteropServices;

namespace Lalo.Voiceprint.WebRtc
{
    // Match the approximations used by WebRTC's noise and speech estimators.
    internal static class FastMath
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct Word
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        private static float Log2(float x)
        {
            var word = new Word { Value = x };
            return word.Bits * 1.1920929e-7f - 126.942695f;
        }

        public static float Log(float x) { return Log2(x) * 0.69314718f; }
        public static float Pow(float x, float p) { return (float)Math.Pow(2, p * Log2(x)); }
        public static float Exp(float x) { return Pow(10, x * 0.43429448f); }
    }

    internal sealed class NoiseModel
    {
        private const int Bins = Transform.Bins;
        private const int Startup = NoiseSuppressor.Startup;
        private const int LongStartup = NoiseSuppressor.LongStartup;
        private readonly float[] logs = new float[Bins], quantile = new float[Bins];
        private readonly float[] density = new float[3 * Bins], logQuantile = new float[3 * Bins];
        private readonly int[] ages = { LongStartup / 3, 2 * LongStartup / 3, LongStartup };
        private int updates = 1;
        private float whiteLevel, pinkNumerator, pinkExponent;

        public readonly float[] Current = new float[Bins], Previous = new float[Bins];
        public readonly float[] Conservative = new float[Bins], Parametric = new float[Bins];

        public NoiseModel()
        {
            for (int j = 0; j < density.Length; ++j)
            {
                density[j] = .3f;
                logQuantile[j] = 8;
            }
        }

        // Three staggered quantile estimates prevent abrupt changes at window boundaries.
        private void EstimateQuantile(float[] spectrum)
        {
            for (int i = 0; i < Bins; ++i) logs[i] = FastMath.Log(spectrum[i]);
            int selected = -1;
            for (int s = 0; s < ages.Length; ++s)
            {
                float step = 1f / (ages[s] + 1);
                for (int i = 0, j = s * Bins; i < Bins; ++i, ++j)
                {
                    float multiplier = 40f / Math.Max(density[j], 1f) * step;
                    logQuantile[j] += (logs[i] > logQuantile[j] ? .25f : -.75f) * multiplier;
                    if (Math.Abs(logs[i] - logQuantile[j]) < .01f)
                        density[j] = (ages[s] * density[j] + 50f) * step;
                }
                if (ages[s] >= LongStartup)
                {
                    ages[s] = 0;
                    if (updates >= LongStartup) selected = s * Bins;
                }
                ++ages[s];
            }
            if (updates < LongStartup)
            {
                selected = 2 * Bins;
                ++updates;
            }
            if (selected >= 0)
                for (int i = 0; i < Bins; ++i) quantile[i] = FastMath.Exp(logQuantile[selected + i]);
            Array.Copy(quantile, Current, Bins);
        }

        public void Estimate(int frame, float[] spectrum, float sum, float subtraction)
        {
            EstimateQuantile(spectrum);
            if (frame >= Startup) return;

            // Fit the startup noise slope in log-frequency space, excluding the lowest bins.
            const int Start = 5, Count = Bins - Start;
            float xx = 0, x = 0, y = 0, xy = 0;
            for (int i = Start; i < Bins; ++i)
            {
                float f = (float)Math.Log(i);
                x += f;
                xx += f * f;
                y += logs[i];
                xy += f * logs[i];
            }
            whiteLevel += sum * (1f / Bins) * subtraction;
            float denominator = xx * Count - x * x;
            pinkNumerator += Math.Max((xx * y - x * xy) / denominator, 0);
            pinkExponent += Math.Max(0, Math.Min(1, (x * y - Count * xy) / denominator));
            float inv = 1f / (frame + 1);
            float numerator = FastMath.Exp(pinkNumerator * inv) * (frame + 1);
            for (int i = 0; i < Bins; ++i)
            {
                Parametric[i] = pinkExponent == 0 ? whiteLevel
                    : numerator / FastMath.Pow(Math.Max(Start, i), pinkExponent * inv);
                Current[i] = (Current[i] * frame + Parametric[i] * (Startup - frame) * inv) * (1f / Startup);
            }
        }

        public void Refine(float[] speech, float[] spectrum)
        {
            float gamma = .9f;
            for (int i = 0; i < Bins; ++i)
            {
                float p = speech[i];
                float estimate = (1 - p) * spectrum[i] + p * Previous[i];
                float first = gamma * Previous[i] + (1 - gamma) * estimate;
                gamma = p > .2f ? .99f : .9f;
                if (p < .2f) Conservative[i] += .05f * (spectrum[i] - Conservative[i]);
                Current[i] = Math.Min(first, gamma * Previous[i] + (1 - gamma) * estimate);
            }
        }
    }
}
