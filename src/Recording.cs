using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Lalo.Voiceprint
{
    internal sealed class Recording
    {
        public string FilePath { get; private set; }
        public string Warning { get; private set; }
        public long SampleCount { get; private set; }
        private int maxPeak;

        public void Capture(int device, string desktop, int targetDb, CancellationToken stop, Action<long, int> onFrame)
        {
            if (!Directory.Exists(desktop)) throw new DirectoryNotFoundException("没有找到 Windows 桌面目录。");
            string stem = "lalo-voiceprint_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string temp = Path.Combine(desktop, stem + "_" + Guid.NewGuid().ToString("N") + ".partial");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream))
            {
                WriteHeader(writer, 0);
                try
                {
                    int peak = 0;
                    var processor = new PcmProcessor(targetDb, (buffer, count) =>
                    {
                        if (SampleCount * 2 + count > uint.MaxValue - 36)
                            throw new InvalidOperationException("录音已达到 WAV 文件的大小上限。");
                        writer.Write(buffer, 0, count);
                        SampleCount += count / 2;
                        for (int i = 0; i < count; i += 2)
                            peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(buffer, i)));
                        maxPeak = Math.Max(maxPeak, peak);
                    });
                    try
                    {
                        using (var input = new AudioInput())
                            input.Record(device, stop, (buffer, count) =>
                            {
                                peak = 0;
                                processor.Write(buffer, count);
                                onFrame(SampleCount, peak);
                            });
                    }
                    finally
                    {
                        processor.Finish();
                    }
                }
                catch (Exception error)
                {
                    Warning = error.Message;
                }
                if (SampleCount > 0)
                {
                    stream.Position = 0;
                    WriteHeader(writer, (uint)(SampleCount * 2));
                    stream.Flush(true);
                }
            }

            if (SampleCount == 0)
            {
                File.Delete(temp);
                throw new InvalidOperationException(Warning ?? "录音太短，未采集到音频。请重新录制。");
            }

            // Publish only a complete WAV. Concurrent recordings never replace one another.
            FilePath = Publish(temp, desktop, stem);
            if (maxPeak == 0 && Warning == null)
                Warning = "录音中没有声音，请检查麦克风是否静音。";
        }

        internal static string Publish(string temp, string folder, string stem)
        {
            for (int n = 0; ; n++)
            {
                string target = Path.Combine(folder, stem + (n == 0 ? "" : "_" + n) + ".wav");
                try
                {
                    File.Move(temp, target);
                    return target;
                }
                catch (IOException)
                {
                    if (!File.Exists(target)) throw;
                }
            }
        }

        internal static void WriteHeader(BinaryWriter writer, uint bytes)
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36u + bytes);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((ushort)1); // PCM
            writer.Write((ushort)1); // mono
            writer.Write(AudioInput.Rate);
            writer.Write(AudioInput.Rate * 2);
            writer.Write((ushort)2);
            writer.Write((ushort)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(bytes);
        }
    }
}
