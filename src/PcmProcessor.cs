using System;
using Lalo.Voiceprint.WebRtc;

namespace Lalo.Voiceprint
{
    // Input and output are little-endian PCM16. Buffer only the 10 ms NS frame
    // and account for the overlap delay so stopping never removes the last syllable.
    internal sealed class PcmProcessor
    {
        private readonly Action<byte[], int> output;
        private readonly NoiseSuppressor suppressor;
        private readonly short[] samples = new short[NoiseSuppressor.Frame];
        private readonly byte[] processed = new byte[NoiseSuppressor.Frame * 2];
        private int filled;
        private int owed;
        private int skip = NoiseSuppressor.Delay;

        public PcmProcessor(int targetDb, Action<byte[], int> output)
        {
            this.output = output;
            if (targetDb != 0) suppressor = new NoiseSuppressor(targetDb);
        }

        public void Write(byte[] pcm, int count)
        {
            if (suppressor == null)
            {
                output(pcm, count);
                return;
            }
            int offset = 0;
            while (offset < count)
            {
                int bytes = Math.Min(count - offset, processed.Length - filled);
                Buffer.BlockCopy(pcm, offset, samples, filled, bytes);
                offset += bytes;
                filled += bytes;
                owed += bytes;
                if (filled == processed.Length) Emit();
            }
        }

        public void Finish()
        {
            while (owed > 0)
            {
                Array.Clear(samples, filled / 2, samples.Length - filled / 2);
                Emit();
            }
        }

        private void Emit()
        {
            suppressor.Process(samples);
            int bytes = Math.Min(owed, processed.Length - skip * 2);
            Buffer.BlockCopy(samples, skip * 2, processed, 0, bytes);
            skip = 0;
            filled = 0;
            owed -= bytes;
            output(processed, bytes);
        }
    }
}
