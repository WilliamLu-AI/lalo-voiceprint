// Copyright (c) 2012, 2018, 2019 The WebRTC project authors. All Rights Reserved.
// Adapted for Lalo Voiceprint from WebRTC modules/audio_processing/ns.
// See third_party/webrtc/LICENSE and PATENTS for license and patent terms.
using System;

namespace Lalo.Voiceprint.WebRtc
{
    internal sealed class SpeechModel
    {
        private const int Bins = Transform.Bins;
        private const int Window = 500;
        private const float Average = 1f / Bins;
        private readonly float[] logLikelihood = new float[Bins];
        private readonly int[] likelihoodHistogram = new int[1000];
        private readonly int[] flatnessHistogram = new int[1000], differenceHistogram = new int[1000];
        private float normalization, energySum;
        private float likelihood = .5f, flatness = .5f, difference = .5f;
        private float likelihoodThreshold = .5f, flatThreshold = .5f, diffThreshold = .5f;
        private bool useFlatness, useDifference;
        public readonly float[] Probability = new float[Bins];
        public float Prior { get; private set; }

        public SpeechModel()
        {
            Prior = .5f;
            for (int i = 0; i < Bins; ++i) logLikelihood[i] = .5f;
        }

        public void Update(int frame, float[] priorSnr, float[] postSnr, float[] noise,
                           float[] spectrum, float sum, float energy)
        {
            if (frame < NoiseSuppressor.LongStartup)
                normalization = (normalization * frame + energy) / (frame + 1);
            float logSum = 0, noiseSum = 0;
            for (int i = 1; i < Bins; ++i) logSum += FastMath.Log(spectrum[i]);
            for (int i = 0; i < Bins; ++i) noiseSum += noise[i];
            float ratio = FastMath.Exp(logSum * Average) / ((sum - spectrum[0]) * Average);
            flatness += .3f * (ratio - flatness);

            float covariance = 0, noiseVariance = 0, variance = 0;
            for (int i = 0; i < Bins; ++i)
            {
                float x = spectrum[i] - sum * Average;
                float y = noise[i] - noiseSum * Average;
                covariance += x * y;
                variance += x * x;
                noiseVariance += y * y;
            }
            covariance *= Average;
            float residual = variance * Average - covariance * covariance / (noiseVariance * Average + .0001f);
            difference += .3f * (residual / (normalization + .0001f) - difference);
            energySum += energy;
            if ((frame + 1) % Window == 0)
            {
                LearnThresholds();
                normalization = .5f * (energySum / Window + normalization);
                energySum = 0;
            }
            else
            {
                Count(likelihoodHistogram, likelihood * 10);
                Count(flatnessHistogram, flatness * 20);
                Count(differenceHistogram, difference * 10);
            }

            float total = 0;
            for (int i = 0; i < Bins; ++i)
            {
                float v = 1 + 2 * priorSnr[i];
                float evidence = (1 + postSnr[i]) * (2 * priorSnr[i] / (v + .0001f));
                logLikelihood[i] += .5f * (evidence - FastMath.Log(v) - logLikelihood[i]);
                total += logLikelihood[i];
            }
            likelihood = total * Average;
            float score = Indicator(likelihood - likelihoodThreshold);
            if (useFlatness) score += Indicator(flatThreshold - flatness);
            if (useDifference) score += Indicator(difference - diffThreshold);
            score /= 1 + (useFlatness ? 1 : 0) + (useDifference ? 1 : 0);
            Prior = Math.Max(.01f, Math.Min(1, Prior + .1f * (score - Prior)));
            float odds = (1 - Prior) / (Prior + .0001f);
            for (int i = 0; i < Bins; ++i)
                Probability[i] = 1 / (1 + odds * FastMath.Exp(-logLikelihood[i]));
        }

        private static float Indicator(float x)
        {
            return .5f * ((float)Math.Tanh((x < 0 ? 8 : 4) * x) + 1);
        }

        private static void Count(int[] histogram, float bin)
        {
            if (bin >= 0 && bin < histogram.Length) histogram[(int)bin]++;
        }

        private static float FindPeak(int[] histogram, float width, out int weight)
        {
            weight = 0;
            float position = 0, secondPosition = 0;
            int secondWeight = 0;
            for (int i = 0; i < histogram.Length; ++i)
            {
                int n = histogram[i];
                float center = (i + .5f) * width;
                if (n > weight)
                {
                    secondPosition = position;
                    secondWeight = weight;
                    position = center;
                    weight = n;
                }
                else if (n > secondWeight)
                {
                    secondPosition = center;
                    secondWeight = n;
                }
            }
            if (Math.Abs(position - secondPosition) < 2 * width && secondWeight > .5f * weight)
            {
                weight += secondWeight;
                position = .5f * (position + secondPosition);
            }
            return position;
        }

        private void LearnThresholds()
        {
            float lowMean = 0, total = 0, squared = 0;
            int lowCount = 0;
            for (int i = 0; i < likelihoodHistogram.Length; ++i)
            {
                float x = (i + .5f) * .1f;
                int n = likelihoodHistogram[i];
                if (i < 10) { lowMean += n * x; lowCount += n; }
                total += n * x;
                squared += n * x * x;
            }
            if (lowCount > 0) lowMean /= lowCount;
            bool stable = squared / Window - lowMean * (total / Window) < .05f;
            likelihoodThreshold = stable ? 1 : Math.Min(1, Math.Max(.2f, 1.2f * lowMean));
            int flatWeight, diffWeight;
            float flatPeak = FindPeak(flatnessHistogram, .05f, out flatWeight);
            float diffPeak = FindPeak(differenceHistogram, .1f, out diffWeight);
            useFlatness = flatWeight >= .3f * Window && flatPeak >= .6f;
            useDifference = diffWeight >= .3f * Window && !stable;
            flatThreshold = Math.Min(.95f, Math.Max(.1f, .9f * flatPeak));
            diffThreshold = Math.Min(1, Math.Max(.16f, 1.2f * diffPeak));
            Array.Clear(likelihoodHistogram, 0, likelihoodHistogram.Length);
            Array.Clear(flatnessHistogram, 0, flatnessHistogram.Length);
            Array.Clear(differenceHistogram, 0, differenceHistogram.Length);
        }
    }
}
