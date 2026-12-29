// Copyright (c) 2012, 2018, 2019 The WebRTC project authors. All Rights Reserved.
// Adapted for Lalo Voiceprint from WebRTC modules/audio_processing/ns.
// See third_party/webrtc/LICENSE and PATENTS for license and patent terms.
using System;

namespace Lalo.Voiceprint.WebRtc
{
    // WebRTC NS, 16 kHz mono, shared analysis/processing input, no AEC or AGC.
    internal sealed class NoiseSuppressor
    {
        public const int Frame = 160, Delay = Transform.Size - Frame;
        internal const int Startup = 50, LongStartup = 200;
        private const int Size = Transform.Size, Bins = Transform.Bins;
        private readonly float floor, subtraction;
        private readonly Transform transform = new Transform();
        private readonly NoiseModel noise = new NoiseModel();
        private readonly SpeechModel speech = new SpeechModel();
        private readonly float[] window = new float[Size], data = new float[Size];
        private readonly float[] history = new float[Delay], overlap = new float[Delay];
        private readonly float[] spectrum = new float[Bins], previousAnalysis = new float[Bins];
        private readonly float[] previousProcess = new float[Bins], gain = new float[Bins];
        private readonly float[] prior = new float[Bins], post = new float[Bins], initial = new float[Bins];
        private int frame = -1;

        public NoiseSuppressor(int targetDb)
        {
            switch (targetDb)
            {
                case 6:  floor = .5f;   subtraction = 1; break;
                case 12: floor = .25f;  subtraction = 1; break;
                case 18: floor = .125f; subtraction = 1.1f; break;
                case 21: floor = .09f;  subtraction = 1.25f; break;
                default: throw new ArgumentOutOfRangeException("targetDb");
            }
            for (int i = 0; i < Bins; ++i) previousAnalysis[i] = gain[i] = 1;
            for (int i = 0; i < Size; ++i)
            {
                int distance = Math.Min(i, Size - i);
                window[i] = distance < Delay ? (float)Math.Sin(Math.PI * distance / (2 * Delay)) : 1;
            }
        }

        public void Process(short[] samples)
        {
            Array.Copy(history, data, Delay);
            for (int i = 0; i < Frame; ++i) data[Delay + i] = samples[i];
            Array.Copy(data, Frame, history, 0, Delay);
            bool silent = true;
            float before = 0;
            for (int i = 0; i < Size; ++i)
            {
                if (data[i] != 0) silent = false;
                data[i] *= window[i];
                before += data[i] * data[i];
            }
            float energy = transform.Analyze(data, spectrum);
            Array.Copy(noise.Current, noise.Previous, Bins);
            if (!silent)
            {
                ++frame;
                float sum = 0;
                for (int i = 0; i < Bins; ++i) sum += spectrum[i];
                noise.Estimate(frame, spectrum, sum, subtraction);
                for (int i = 0; i < Bins; ++i)
                {
                    post[i] = Posterior(i);
                    prior[i] = Prior(i, previousAnalysis[i], post[i]);
                }
                speech.Update(frame, prior, post, noise.Conservative, spectrum, sum, energy);
                noise.Refine(speech.Probability, spectrum);
                Array.Copy(spectrum, previousAnalysis, Bins);
            }
            UpdateWienerFilter();
            transform.Synthesize(gain, data);
            float after = 0;
            for (int i = 0; i < Size; ++i) after += data[i] * data[i];
            float scale = Scaling(before, after);
            for (int i = 0; i < Size; ++i) data[i] *= window[i] * scale;
            for (int i = 0; i < Frame; ++i)
            {
                float value = data[i] + (i < Delay ? overlap[i] : 0);
                samples[i] = (short)Math.Round(Math.Max(-32768, Math.Min(32767, value)));
            }
            Array.Copy(data, Frame, overlap, 0, Delay);
        }

        private float Posterior(int i)
        {
            return spectrum[i] > noise.Current[i] ? spectrum[i] / (noise.Current[i] + .0001f) - 1 : 0;
        }

        private float Prior(int i, float previous, float posterior)
        {
            float estimate = previous / (noise.Previous[i] + .0001f) * gain[i];
            return .98f * estimate + (1f - .98f) * posterior;
        }

        private void UpdateWienerFilter()
        {
            for (int i = 0; i < Bins; ++i)
            {
                float snr = Prior(i, previousProcess[i], Posterior(i));
                gain[i] = Math.Max(floor, Math.Min(1, snr / (subtraction + snr)));
                if (frame < Startup)
                {
                    initial[i] += spectrum[i];
                    float first = (initial[i] - subtraction * noise.Parametric[i]) / (initial[i] + .0001f);
                    first = Math.Max(floor, Math.Min(1, first));
                    gain[i] = (gain[i] * frame + first * (Startup - frame)) * (1f / Startup);
                }
                previousProcess[i] = spectrum[i];
            }
        }

        private float Scaling(float before, float after)
        {
            if (floor == .5f || frame <= LongStartup) return 1;
            float ratio = (float)Math.Sqrt(after / (before + 1));
            float voice = ratio > .5f ? Math.Min(1f / ratio, 1 + 1.3f * (ratio - .5f)) : 1;
            float background = ratio < .5f ? 1 - .3f * (.5f - Math.Max(floor, ratio)) : 1;
            return speech.Prior * voice + (1 - speech.Prior) * background;
        }
    }
}
