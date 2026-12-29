using System;

namespace Lalo.Voiceprint.WebRtc
{
    // In-place radix-2 FFT. The mono NS path uses the same spectrum for analysis and filtering.
    internal sealed class Transform
    {
        public const int Size = 256;
        public const int Bins = Size / 2 + 1;
        private readonly double[] real = new double[Size], imag = new double[Size];
        private readonly double[] cos = new double[Size / 2], sin = new double[Size / 2];
        private readonly int[] reversed = new int[Size];

        public Transform()
        {
            for (int i = 0; i < Size / 2; ++i)
            {
                cos[i] = Math.Cos(2 * Math.PI * i / Size);
                sin[i] = Math.Sin(2 * Math.PI * i / Size);
            }
            for (int i = 1; i < Size; ++i)
                reversed[i] = (reversed[i >> 1] >> 1) | ((i & 1) * (Size / 2));
        }

        public float Analyze(float[] input, float[] spectrum)
        {
            for (int i = 0; i < Size; i++) real[i] = input[i];
            Array.Clear(imag, 0, Size);
            Run(false);
            float power = 0;
            for (int i = 0; i < Bins; ++i)
            {
                float bin = (float)(real[i] * real[i] + imag[i] * imag[i]);
                spectrum[i] = (float)Math.Sqrt(bin) + 1;
                power += bin;
            }
            return power / Bins;
        }

        public void Synthesize(float[] gain, float[] output)
        {
            for (int i = 0; i < Size; i++)
            {
                float g = gain[i < Bins ? i : Size - i];
                real[i] *= g;
                imag[i] *= g;
            }
            Run(true);
            for (int i = 0; i < Size; i++) output[i] = (float)(real[i] / Size);
        }

        private void Run(bool inverse)
        {
            for (int i = 1; i < Size; ++i)
            {
                int j = reversed[i];
                if (j <= i) continue;
                double r = real[i], s = imag[i];
                real[i] = real[j]; imag[i] = imag[j];
                real[j] = r; imag[j] = s;
            }
            for (int length = 2; length <= Size; length *= 2)
            {
                int half = length / 2;
                for (int k = 0; k < half; ++k)
                {
                    int phase = k * (Size / length);
                    double c = cos[phase], s = inverse ? sin[phase] : -sin[phase];
                    for (int i = k; i < Size; i += length)
                    {
                        int j = i + half;
                        double x = c * real[j] - s * imag[j];
                        double y = s * real[j] + c * imag[j];
                        real[j] = real[i] - x; imag[j] = imag[i] - y;
                        real[i] += x; imag[i] += y;
                    }
                }
            }
        }
    }
}
