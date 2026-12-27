using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace QingChuang
{
    // Synthesized notification sounds, mixed locally without changing system volume.
    sealed class LocalPcm : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat
        {
            public ushort format, channels;
            public uint rate, average;
            public ushort align, bits, extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Block
        {
            public IntPtr data;
            public uint len, used;
            public UIntPtr user;
            public uint flags, loops;
            public IntPtr next, reserved;
        }

        [DllImport("winmm.dll")]
        static extern uint waveOutOpen(out IntPtr h, uint device, ref WaveFormat fmt, IntPtr callback, IntPtr caller, uint flags);
        [DllImport("winmm.dll")]
        static extern uint waveOutPrepareHeader(IntPtr h, IntPtr packet, uint size);
        [DllImport("winmm.dll")]
        static extern uint waveOutUnprepareHeader(IntPtr h, IntPtr packet, uint size);
        [DllImport("winmm.dll")]
        static extern uint waveOutWrite(IntPtr h, IntPtr packet, uint size);
        [DllImport("winmm.dll")]
        static extern uint waveOutReset(IntPtr h);
        [DllImport("winmm.dll")]
        static extern uint waveOutClose(IntPtr h);
        [DllImport("winmm.dll")]
        static extern uint waveOutPause(IntPtr h);
        [DllImport("winmm.dll")]
        static extern uint waveOutRestart(IntPtr h);
        static readonly uint sz = (uint)Marshal.SizeOf(typeof(Block));
        static readonly int flagsOffset = Marshal.OffsetOf(typeof(Block), "flags").ToInt32();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(35)
        };
        IntPtr device, packet, data;
        bool prepared;
        static void Check(uint result)
        {
            if (result != 0)
                throw new IOException("Audio device " + result);
        }

        public static bool Available(string path)
        {
            return path.StartsWith("cue:", StringComparison.Ordinal);
        }

        public static byte[] Samples(string path, out int rate)
        {
            rate = 44100;
            bool tap = path == "cue:confirm", fault = path == "cue:error";
            int n = (int)(rate * (tap ? .40 : fault ? .66 : 1.04));
            var output = new byte[2 * n];
            for (int i = 0; i < n; ++i)
            {
                double t = i / (double)rate;
                double f = tap ? 202 : fault ? 342 : 733;
                double phase = 2 * Math.PI * f * t;
                double envelope = Math.Min(1, t / .005) * Math.Min(1, (n - i) / 500.0) * Math.Exp(-t * (tap ? 16 : fault ? 7 : 4.7));
                double tone = Math.Sin(phase) + .23 * Math.Sin(phase * (tap ? 1.52 : fault ? 1.09 : 2.012));
                short sample = (short)(21000 * envelope * tone);
                output[2 * i] = (byte)(sample & 255);
                output[2 * i + 1] = (byte)(sample >> 8);
            }

            return output;
        }

        public void Play(string path, double level, bool paused, Action end)
        {
            int rate;
            var bytes = Samples(path, out rate);
            if ((bytes.Length & 1) != 0)
                throw new InvalidDataException();
            if (Store.Testing || level <= 0)
                Array.Clear(bytes, 0, bytes.Length);
            else
            {
                int factor = (int)Math.Round(Math.Min(1, level) * 32768);
                for (int i = 0; i < bytes.Length; i += 2)
                {
                    int v = (short)(bytes[i] | (bytes[i + 1] << 8));
                    v = (v * factor) >> 15;
                    bytes[i] = (byte)(v & 255);
                    bytes[i + 1] = (byte)(v >> 8);
                }
            }

            var fmt = new WaveFormat
            {
                format = 1,
                channels = 1,
                rate = (uint)rate,
                average = (uint)(rate * 2),
                align = 2,
                bits = 16
            };
            Check(waveOutOpen(out device, 0xffffffff, ref fmt, IntPtr.Zero, IntPtr.Zero, 0));
            data = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, data, bytes.Length);
            packet = Marshal.AllocHGlobal((int)sz);
            Marshal.StructureToPtr(new Block { data = data, len = (uint)bytes.Length }, packet, false);
            Check(waveOutPrepareHeader(device, packet, sz));
            prepared = true;
            if (paused)
                SetPaused(true);
            Check(waveOutWrite(device, packet, sz));
            timer.Tick += delegate
            {
                if (packet != IntPtr.Zero && (Marshal.ReadInt32(packet, flagsOffset) & 1) != 0)
                {
                    Dispose();
                    end();
                }
            };
            timer.Start();
        }

        public void SetPaused(bool pause)
        {
            if (device != IntPtr.Zero)
            {
                if (pause)
                    waveOutPause(device);
                else
                    waveOutRestart(device);
            }
        }

        public void Dispose()
        {
            timer.Stop();
            if (device != IntPtr.Zero)
            {
                if (prepared)
                {
                    if ((Marshal.ReadInt32(packet, flagsOffset) & 1) == 0)
                        waveOutReset(device);
                    if (waveOutUnprepareHeader(device, packet, sz) == 33)
                    {
                        var release = new DispatcherTimer()
                        {
                            Interval = TimeSpan.FromMilliseconds(100)
                        };
                        release.Tick += delegate
                        {
                            release.Stop();
                            Dispose();
                        };
                        release.Start();
                        return;
                    }

                    prepared = false;
                }

                waveOutClose(device);
                device = IntPtr.Zero;
            }

            if (packet != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(packet);
                packet = IntPtr.Zero;
            }

            if (data != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(data);
                data = IntPtr.Zero;
            }
        }
    }
}
