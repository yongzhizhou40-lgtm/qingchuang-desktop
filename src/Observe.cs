using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Globalization;

namespace QingChuang
{
    sealed class Capture
    {
        internal sealed class Item
        {
            public string Name;
            public long Time, Start;
            public long Memory;
        }

        public Dictionary<int, Item> Items = new Dictionary<int, Item>();
        public long At, Timer;
        public ulong Total, Idle;
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out ulong idle, out ulong k, out ulong u);
        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int dataClass, IntPtr buffer, int size, out int count);
        // SYSTEM_PROCESS_INFORMATION on the 64-bit build. One kernel snapshot gives the whole
        // process set without opening 200+ handles. Reject unexpected layouts, then use .NET.
        static bool Snapshot(Dictionary<int, Item> bag)
        {
            if (IntPtr.Size != 8)
                return false;
            int capacity = 1024 * 1024;
            for (int retry = 0; retry < 3 && capacity > 0 && capacity <= 32 * 1024 * 1024; retry++)
            {
                var block = Marshal.AllocHGlobal(capacity);
                try
                {
                    int bound;
                    int code = NtQuerySystemInformation(5, block, capacity, out bound);
                    if (code == unchecked((int)0xc0000004))
                    {
                        capacity = Math.Max(capacity * 2, bound + 131072);
                        continue;
                    }

                    if (code != 0 || bound <= 0 || bound > capacity)
                        return false;
                    int pos = 0;
                    long lo = block.ToInt64(), hi = lo + bound;
                    bool found = false;
                    int self;
                    using (var current = Process.GetCurrentProcess())
                        self = current.Id;
                    while (pos >= 0 && pos <= bound - 160)
                    {
                        IntPtr item = IntPtr.Add(block, pos);
                        int size = Marshal.ReadInt32(item, 0), id = Marshal.ReadInt32(item, 80);
                        if (size != 0 && (size < 160 || size > bound - pos))
                            return false;
                        if (id > 0)
                        {
                            int len = (ushort)Marshal.ReadInt16(item, 56);
                            var ptr = Marshal.ReadIntPtr(item, 64);
                            long address = ptr.ToInt64();
                            if (address >= lo && address <= hi - len && len > 0 && (len & 1) == 0 && len <= 2048)
                            {
                                string name = Marshal.PtrToStringUni(ptr, len / 2);
                                long start = Marshal.ReadInt64(item, 32), cpu = Marshal.ReadInt64(item, 40) + Marshal.ReadInt64(item, 48);
                                long mem = Marshal.ReadInt64(item, 144);
                                if (mem < 0 || cpu < 0 || start < 0)
                                    return false;
                                if (id == self)
                                    found = true;
                                bag[id] = new Item
                                {
                                    Name = Ledger.NetName(name),
                                    Start = start,
                                    Time = cpu,
                                    Memory = mem
                                };
                            }
                        }

                        if (size == 0)
                            return found && bag.Count > 1;
                        pos += size;
                    }

                    return false;
                }
                finally
                {
                    Marshal.FreeHGlobal(block);
                }
            }

            return false;
        }

        public static Capture Take()
        {
            ulong k, u;
            var c = new Capture
            {
                At = Clock.Stamp(),
                Timer = Stopwatch.GetTimestamp()
            };
            if (!GetSystemTimes(out c.Idle, out k, out u))
                throw new IOException();
            c.Total = k + u;
            try
            {
                if (Snapshot(c.Items))
                    return c;
            }
            catch
            {
            }

            c.Items.Clear();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        int id = p.Id;
                        if (id <= 0)
                            continue;
                        string name = Ledger.NetName(p.ProcessName);
                        var item = new Item
                        {
                            Name = name,
                            Memory = p.WorkingSet64
                        };
                        item.Start = p.StartTime.ToFileTimeUtc();
                        item.Time = p.TotalProcessorTime.Ticks;
                        c.Items[id] = item;
                    }
                    catch
                    { /* Protected, transient, or exiting processes have no reliable time pair. */
                    }
                }

            return c;
        }

        public double Gap(Capture a)
        {
            return (Timer - a.Timer) / (double)Stopwatch.Frequency;
        }

        public bool Usable(Capture a)
        {
            if (a == null || At < a.At || At - a.At > 65 || Clock.Local(At).Date != Clock.Local(a.At).Date || a.Total >= Total || Idle < a.Idle)
                return false;
            double seconds = Gap(a);
            return seconds >= 0.3 && seconds < 65 && Math.Abs(At - a.At - seconds) < 3;
        }

        public void Add(Capture before, LoadDay d, double memory, double temp)
        {
            if (!Usable(before) || memory < 0)
                return;
            double dt = Gap(before);
            double cpu = Math.Max(0, Math.Min(100, 100 - 100.0 * (Idle - before.Idle) / (Total - before.Total)));
            var piece = new LoadBin
            {
                Seconds = dt,
                Cpu = cpu * dt,
                Peak = cpu,
                High = memory,
                Ram = memory * dt
            };
            if (temp > 0)
            {
                piece.TSeconds = dt;
                piece.MaxT = temp;
                piece.Therm = temp * dt;
            }

            if (d.Start == 0)
                d.Start = before.At;
            d.End = At;
            d.All.Add(piece);
            var hour = Clock.Local(At).Hour.ToString("00");
            LoadBin h;
            if (!d.Hours.TryGetValue(hour, out h))
                d.Hours[hour] = h = new LoadBin();
            h.Add(piece);
            var part = new Dictionary<string, ProcessUse>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in Items)
            {
                var p = pair.Value;
                Item prev;
                if (!before.Items.TryGetValue(pair.Key, out prev) || prev.Start != p.Start || p.Time < prev.Time)
                    continue;
                double raw = (p.Time - prev.Time) / 10000000d;
                ProcessUse val;
                if (!part.TryGetValue(p.Name, out val))
                    part[p.Name] = val = new ProcessUse
                    {
                        First = before.At,
                        Last = At,
                        Seen = dt
                    };
                val.Raw += raw;
                val.Busy += raw / Math.Max(1, Environment.ProcessorCount);
                val.High += p.Memory / 1048576d;
            }

            foreach (var pair in part)
            {
                var p = pair.Value;
                p.Peak = Math.Min(100, p.Average(dt));
                p.Mem = p.High * dt;
                ProcessUse sum;
                if (!d.Apps.TryGetValue(pair.Key, out sum))
                    d.Apps[pair.Key] = sum = new ProcessUse();
                sum.Add(p);
            }
        }
    }

    sealed partial class Ledger
    {
        public static string NetName(string id)
        {
            string v = (id ?? "").Trim().Replace('/', '\\');
            v = v.Substring(v.LastIndexOf('\\') + 1);
            if (v.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                v = v.Substring(0, v.Length - 4);
            if (v.Length == 0 || v.Length > 130 || v.Contains("://") || v.Contains("@"))
                return "未识别程序";
            string lower = v.ToLowerInvariant();
            if (lower == "chatgpt.exe (codex)" || lower == "chatgpt" || lower.StartsWith("openai.codex_") || lower == "codex" || lower.StartsWith("openai.chatgpt_"))
                return "Codex / ChatGPT";
            if (lower == "chrome")
                return "Chrome";
            if (lower == "msedge")
                return "Edge";
            if (lower == "xray")
                return "Xray";
            if (lower == "qingchuang.usage")
                return "晴窗 · 流量计量";
            if (lower == "system")
                return "Windows 内核";
            if (lower == "memory compression")
                return "内存压缩";
            if (lower == "explorer")
                return "资源管理器";
            if (lower == "wechat" || lower == "weixin")
                return "微信";
            if (lower == "wechatapp")
                return "微信小程序";
            if (lower == "v2rayn")
                return "v2rayN";
            if (lower == "firefox")
                return "Firefox";
            if (lower == "msedgewebview2")
                return "Edge WebView2";
            if (lower == "svchost")
                return "Windows 服务";
            if (lower == "dwm")
                return "桌面窗口管理器";
            return v;
        }

        public void Record(Traffic net)
        {
            if (net == null || !net.Valid() || !net.Today())
                return;
            CheckDay();
            for (int i = 0; i < net.Days.Count; i++)
            {
                if (net.Days[i] == null)
                    continue;
                DateTime d = DateTime.Today.AddDays(-i);
                var apps = net.Software != null && i < net.Software.Length ? net.Software[i] : null;
                NetDay v;
                lock (gate)
                {
                    v = Get(d).Flow;
                    var changed = v.Exit == null || v.Exit.Up != net.Days[i].Up || v.Exit.Down != net.Days[i].Down;
                    if (!changed && apps == null)
                        continue;
                    if (!changed && i > 0 && v.Win != null && v.Win.Count == apps.Count && apps.All(x => v.Win.ContainsKey(x.Key) && v.Win[x.Key].Up == x.Value.Up && v.Win[x.Key].Down == x.Value.Down))
                        continue;
                    if (!changed && i == 0 && net.Time - v.When < 50 && v.Win != null)
                        continue;
                    v.Exit = net.Days[i];
                    v.When = net.Time;
                    if (apps != null)
                    {
                        v.Win = apps;
                        v.WinTime = net.Time;
                    }

                    Version++;
                }

                Write(d, "net.json", v);
            }
        }

        Capture previous;
        long saved, checkAt;
        bool dirty;
        public void FlushLoad()
        {
            if (!dirty || anchor == DateTime.MinValue)
                return;
            LoadDay d;
            lock (gate)
                d = Get(anchor).Load;
            if (d != null)
                Write(anchor, "load.json", d);
            dirty = false;
            saved = Clock.Stamp();
        }

        public void Sample(double ram, double temp)
        {
            CheckDay();
            var curr = Capture.Take();
            var old = previous;
            previous = curr;
            if (curr.Usable(old) && ram >= 0)
            {
                lock (gate)
                {
                    var d = Get(anchor);
                    if (d.Load == null)
                        d.Load = new LoadDay();
                    curr.Add(old, d.Load, ram, temp);
                    dirty = true;
                    Version++;
                }

                if (curr.At - saved >= 60 || saved > curr.At)
                    FlushLoad();
            }
        }

        // A single short-lived worker queue keeps process inspection and disk writes off the UI thread.
        Task tail = Task.FromResult(0);
        readonly object chain = new object ();
        volatile bool closing;
        int sampling;
        public void Send(Action fn)
        {
            lock (chain)
            {
                if (closing)
                    return;
                tail = tail.ContinueWith(t =>
                {
                    try
                    {
                        fn();
                    }
                    catch (Exception ex)
                    {
                        Error("ledger-job", ex);
                    }
                }, TaskScheduler.Default);
            }
        }

        public void Wake(Allowance quota, Traffic net)
        {
            Send(() =>
            {
                Begin();
                Record(quota);
                Record(net);
                Notify();
            });
        }

        int scanned;
        public void Earlier()
        {
            if (Interlocked.Exchange(ref scanned, 1) != 0)
                return;
            Task.Run(delegate
            {
                DateTime basis = DateTime.Today;
                int misses = 0;
                for (int age = 7; age < 30 && !closing; age++)
                {
                    DateTime date = basis.AddDays(-age);
                    lock (gate)
                    {
                        LedgerDay previousDay;
                        if (days.TryGetValue(date, out previousDay) && previousDay.Flow.Win != null)
                            continue;
                    }

                    try
                    {
                        var net = NetworkRead.Historical(date);
                        if (net == null)
                            continue;
                        Send(() =>
                        {
                            lock (gate)
                            {
                                var day = Get(date);
                                if (day.Flow.Win != null)
                                    return;
                                day.Flow = net;
                                Version++;
                            }

                            Write(date, "net.json", net);
                            Notify();
                        });
                    }
                    catch
                    {
                        if (++misses >= 2)
                            return;
                    }

                    Thread.Sleep(180);
                }
            });
        }

        public void Collect(double ram, double temperature)
        {
            long now = Clock.Stamp();
            if ((now < checkAt && checkAt - now <= 10) || Interlocked.CompareExchange(ref sampling, 1, 0) != 0)
                return;
            checkAt = now + 10;
            Send(() =>
            {
                try
                {
                    Sample(ram, temperature);
                    Notify();
                }
                finally
                {
                    Interlocked.Exchange(ref sampling, 0);
                }
            });
        }

        public void Stop()
        {
            lock (chain)
            {
                if (closing)
                    return;
                Send(FlushLoad);
                closing = true;
            }

            try
            {
                tail.Wait(1800);
            }
            catch
            {
            }
        }
    }
}
