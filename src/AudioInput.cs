using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Lalo.Voiceprint
{
    internal sealed class AudioInput : IDisposable
    {
        public const int Rate = 16000;
        private const int BufferBytes = Rate * 2 / 25; // 40 ms of mono PCM16
        private const int BufferCount = 25;
        private const int CallbackEvent = 0x50000;
        private const int HeaderDone = 1;
        private static readonly int HeaderSize = Marshal.SizeOf(typeof(WaveHeader));

        public sealed class Device
        {
            public int Id;
            public string Name;
            public override string ToString() { return Name; }
        }

        public static IEnumerable<Device> Devices()
        {
            yield return new Device { Id = -1, Name = "系统默认麦克风" };
            int count = waveInGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                Caps caps;
                if (waveInGetDevCapsW(new IntPtr(i), out caps, Marshal.SizeOf(typeof(Caps))) == 0)
                    yield return new Device { Id = i, Name = caps.Name };
            }
        }

        private IntPtr handle;
        private readonly AutoResetEvent ready = new AutoResetEvent(false);
        private readonly List<IntPtr> buffers = new List<IntPtr>();
        private readonly byte[] samples = new byte[BufferBytes];
        private int next;

        // A single worker owns the device, its native buffers and the WAV writer.
        public void Record(int device, CancellationToken stop, Action<byte[], int> write)
        {
            var format = new WaveFormat {
                Format = 1, Channels = 1, SampleRate = Rate, BytesPerSecond = Rate * 2,
                BlockAlign = 2, BitsPerSample = 16
            };
            Check(waveInOpen(out handle, device, ref format, ready.SafeWaitHandle.DangerousGetHandle(),
                             IntPtr.Zero, CallbackEvent));
            for (int i = 0; i < BufferCount; i++)
            {
                IntPtr address = Marshal.AllocHGlobal(HeaderSize + BufferBytes);
                var header = new WaveHeader { Data = IntPtr.Add(address, HeaderSize), Length = BufferBytes };
                Marshal.StructureToPtr(header, address, false);
                int error = waveInPrepareHeader(handle, address, HeaderSize);
                if (error != 0) Marshal.FreeHGlobal(address);
                Check(error);
                buffers.Add(address);
                Check(waveInAddBuffer(handle, address, HeaderSize));
            }
            if (stop.IsCancellationRequested) return;
            Check(waveInStart(handle));
            var signals = new WaitHandle[] { stop.WaitHandle, ready };
            while (true)
            {
                int signal = WaitHandle.WaitAny(signals, 5000);
                if (signal == 0) break;
                if (signal == WaitHandle.WaitTimeout)
                    throw new InvalidOperationException("麦克风没有返回音频，请检查设备连接。");
                Drain(write, true);
            }
            // Reset returns the partially filled last buffer as well as full ones.
            Check(waveInReset(handle));
            Drain(write, false);
        }

        private void Drain(Action<byte[], int> write, bool requeue)
        {
            for (int i = 0; i < buffers.Count; i++)
            {
                IntPtr address = buffers[next];
                var header = (WaveHeader)Marshal.PtrToStructure(address, typeof(WaveHeader));
                if ((header.Flags & HeaderDone) == 0) break;
                if (header.Recorded > 0)
                {
                    Marshal.Copy(header.Data, samples, 0, header.Recorded);
                    write(samples, header.Recorded);
                }
                if (requeue) Check(waveInAddBuffer(handle, address, HeaderSize));
                next = (next + 1) % buffers.Count;
            }
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero)
            {
                waveInReset(handle);
                foreach (IntPtr address in buffers)
                {
                    if (waveInUnprepareHeader(handle, address, HeaderSize) == 0)
                        Marshal.FreeHGlobal(address);
                }
                waveInClose(handle);
                handle = IntPtr.Zero;
            }
            ready.Dispose();
        }

        private static void Check(int code)
        {
            if (code == 0) return;
            var detail = new StringBuilder(256);
            waveInGetErrorTextW(code, detail, detail.Capacity);
            throw new InvalidOperationException("无法使用麦克风。请检查输入设备和 Windows 麦克风权限。\n" +
                                                detail + " (" + code + ")");
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort Format, Channels;
            public int SampleRate, BytesPerSecond;
            public ushort BlockAlign, BitsPerSample, Extra;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Caps
        {
            public ushort Manufacturer, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public int Length, Recorded;
            public IntPtr User;
            public int Flags, Loops;
            public IntPtr Next, Reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int waveInGetDevCapsW(IntPtr id, out Caps caps, int size);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int waveInGetErrorTextW(int code, StringBuilder text, int size);
        [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr input, int id,
            ref WaveFormat format, IntPtr callback, IntPtr context, int flags);
        [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr input);
        [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr input);
        [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr input);
    }
}
