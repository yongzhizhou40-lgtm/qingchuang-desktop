using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Management;
using System.Threading;
using Microsoft.Win32;
using Windows.Networking.Connectivity;

namespace QingChuang
{
    static class NetworkRead
    {
        static readonly string[] bins =
        {
            "xray.exe",
            "sing-box.exe",
            "v2ray.exe",
            "mihomo.exe",
            "clash.exe",
            "clash-meta.exe"
        };
        public static string Running()
        {
            try
            {
                var active = new List<string>();
                foreach (string n in bins)
                {
                    foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(n)))
                    {
                        p.Dispose();
                        if (!active.Contains(n))
                            active.Add(n);
                    }
                }

                return string.Join(" + ", active.Select(n => n == "xray.exe" ? "Xray" : Path.GetFileNameWithoutExtension(n)));
            }
            catch
            {
                return "";
            }
        }

        static Flow Range(List<ConnectionProfile> profiles, DateTime start, DateTime end, Dictionary<string, Flow> apps = null)
        {
            var value = new Flow();
            if (end <= start)
                return value;
            int samples = 0;
            bool lost = false;
            foreach (var p in profiles)
            {
                try
                {
                    var op = p.GetAttributedNetworkUsageAsync(new DateTimeOffset(start), new DateTimeOffset(end), new NetworkUsageStates { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare });
                    try
                    {
                        for (int i = 0; i < 240 && op.Status == Windows.Foundation.AsyncStatus.Started; i++)
                            Thread.Sleep(16);
                        if (op.Status == Windows.Foundation.AsyncStatus.Started)
                        {
                            op.Cancel();
                            throw new TimeoutException();
                        }

                        var result = op.GetResults();
                        foreach (var a in result)
                        {
                            string id = (a.AttributionId ?? "").Replace('/', '\\');
                            string name = id.Substring(id.LastIndexOf('\\') + 1);
                            if (apps != null)
                            {
                                string k = Ledger.NetName(name);
                                Flow item;
                                if (!apps.TryGetValue(k, out item))
                                    apps[k] = item = new Flow();
                                checked
                                {
                                    item.Up += (long)a.BytesSent;
                                    item.Down += (long)a.BytesReceived;
                                }
                            }

                            if (!bins.Contains(name, StringComparer.OrdinalIgnoreCase))
                                continue;
                            checked
                            {
                                value.Up += (long)a.BytesSent;
                                value.Down += (long)a.BytesReceived;
                            }
                        }

                        samples++;
                    }
                    finally
                    {
                        try
                        {
                            op.Close();
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                    lost = true;
                }
            }

            if (samples == 0 || lost)
                throw new IOException("Incomplete Windows network usage");
            return value;
        }

        public static Traffic Get(Traffic old, bool force)
        {
            var now = DateTime.Now;
            var day = now.Date;
            var result = new Traffic
            {
                Time = Clock.Stamp(),
                Date = day.ToString("yyyy-MM-dd"),
                Days = new List<Flow>()
            };
            var profiles = NetworkInformation.GetConnectionProfiles().ToList();
            bool reuse = !force && old != null && old.Valid() && old.Date == result.Date && old.Days.Count == 7;
            result.Software = new Dictionary<string, Flow>[7];
            result.Software[0] = new Dictionary<string, Flow>(StringComparer.OrdinalIgnoreCase);
            result.Days.Add(Range(profiles, day, now, result.Software[0]));
            for (int i = 1; i < 7; i++)
            {
                try
                {
                    if (reuse && old.Days[i] != null)
                        result.Days.Add(old.Days[i]);
                    else
                    {
                        result.Software[i] = new Dictionary<string, Flow>(StringComparer.OrdinalIgnoreCase);
                        result.Days.Add(Range(profiles, day.AddDays(-i), day.AddDays(1 - i), result.Software[i]));
                    }
                }
                catch
                {
                    result.Days.Add(null);
                }
            }

            try
            {
                var monthStart = day.AddDays(1 - day.Day);
                var backlog = Range(profiles, monthStart, now);
                if (backlog.Sum() >= result.Days[0].Sum())
                    result.Month = backlog;
            }
            catch
            {
            }

            return result;
        }

        // On first use, recover only dates for which Windows still has application samples.
        public static NetDay Historical(DateTime d)
        {
            var group = new Dictionary<string, Flow>(StringComparer.OrdinalIgnoreCase);
            var f = Range(NetworkInformation.GetConnectionProfiles().ToList(), d, d.AddDays(1), group);
            if (group.Count == 0 || !group.Any(x => x.Value.Sum() > 0))
                return null;
            return new NetDay
            {
                Exit = f,
                When = Clock.Stamp(),
                WinTime = Clock.Stamp(),
                Win = group
            };
        }
    }

    public class Therm
    {
        public double Celsius;
        public string Sensor;
        public bool Package;
        public long Time;
        public string Text()
        {
            return Celsius.ToString("0") + "°C";
        }

        public bool Current()
        {
            return Clock.Stamp() - Time < 50;
        }
    }

    class Machine
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Mem
        {
            public uint Length, Load;
            public ulong Total, Avail, Page, FreePage, Virtual, FreeVirtual, Extended;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Power
        {
            public byte Plugged, Flag, Percent, Save;
            public uint Lifetime, MaxLifetime;
        }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out ulong idle, out ulong k, out ulong u);
        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Mem data);
        [DllImport("kernel32.dll")]
        static extern bool GetSystemPowerStatus(out Power data);
        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string src, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW", ExactSpelling = true)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr ctr, uint format, IntPtr type, out CounterValue val);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);
        [StructLayout(LayoutKind.Explicit)]
        struct CounterValue
        {
            [FieldOffset(0)]
            public uint Status;
            [FieldOffset(8)]
            public double Value;
        }

        static Therm Counter()
        {
            IntPtr q, ctr;
            CounterValue val;
            if (PdhOpenQuery(null, IntPtr.Zero, out q) != 0)
                return null;
            try
            {
                if (PdhAddEnglishCounter(q, @"\Thermal Zone Information(\_TZ.THM0)\High Precision Temperature", IntPtr.Zero, out ctr) != 0)
                    return null;
                if (PdhCollectQueryData(q) != 0 || PdhGetFormattedCounterValue(ctr, 0x200, IntPtr.Zero, out val) != 0 || val.Status > 1)
                    return null;
                return Zone(val.Value, "THM0");
            }
            finally
            {
                PdhCloseQuery(q);
            }
        }

        static Therm Zone(double t, string name)
        {
            double c = t > 1500 ? (t - 2732) / 10 : t - 273;
            if (c < 1 || c > 120)
                return null;
            return new Therm
            {
                Celsius = c,
                Sensor = name,
                Package = false,
                Time = Clock.Stamp()
            };
        }

        static bool Exists(string proc)
        {
            var ps = Process.GetProcessesByName(proc);
            foreach (var p in ps)
                p.Dispose();
            return ps.Length > 0;
        }

        static string[] activeMonitors = new string[0];
        static long checkedAt;
        public static Therm Temperature()
        {
            if (Clock.Stamp() - checkedAt > 150)
            {
                try
                {
                    activeMonitors = new[]
                    {
                        "LibreHardwareMonitor",
                        "OpenHardwareMonitor"
                    }.Where(Exists).ToArray();
                }
                catch
                {
                }

                checkedAt = Clock.Stamp();
            }

            foreach (var s in activeMonitors)
            {
                try
                {
                    if (!Exists(s))
                        continue;
                    using (var search = new ManagementObjectSearcher(@"root\" + s, "SELECT Identifier, Name, Value FROM Sensor WHERE SensorType='Temperature'"))
                    using (var values = search.Get())
                    {
                        foreach (ManagementObject m in values)
                            using (m)
                            {
                                string id = Convert.ToString(m["Identifier"]), name = Convert.ToString(m["Name"]);
                                if (!id.ToLowerInvariant().Contains("cpu") || name.ToLowerInvariant().IndexOf("package") < 0)
                                    continue;
                                double v = Convert.ToDouble(m["Value"]);
                                if (v > 1 && v < 125)
                                    return new Therm
                                    {
                                        Package = true,
                                        Sensor = s,
                                        Celsius = v,
                                        Time = Clock.Stamp()
                                    };
                            }
                    }
                }
                catch
                {
                }
            }

            try
            {
                var quick = Counter();
                if (quick != null)
                    return quick;
            }
            catch
            {
            }

            try
            {
                using (var query = new ManagementObjectSearcher("SELECT Name, HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                using (var results = query.Get())
                {
                    Therm first = null;
                    foreach (ManagementObject row in results)
                        using (row)
                        {
                            string zone = Convert.ToString(row["Name"]).Split('.').Last();
                            double hp = Convert.ToDouble(row["HighPrecisionTemperature"]);
                            var v = Zone(hp > 1500 ? hp : Convert.ToDouble(row["Temperature"]), zone);
                            if (v == null)
                                continue;
                            if (zone == "THM0")
                                return v;
                            if (first == null)
                                first = v;
                        }

                    return first;
                }
            }
            catch
            {
                return null;
            }
        }

        public string CpuName;
        public double Cpu = -1, Ram = -1, Total, Used;
        public int Battery = -1;
        public bool Charging;
        public string Uptime = "";
        public List<double> Loads = new List<double>();
        public Dictionary<string, string> Disk = new Dictionary<string, string>();
        ulong lastIdle, lastTime;
        public Machine()
        {
            try
            {
                CpuName = (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "CPU") ?? "CPU").ToString().Replace("(R)", "").Replace("(TM)", "").Replace(" CPU", "").Split('@')[0].Trim();
            }
            catch
            {
                CpuName = "CPU";
            }

            Sample();
        }

        public void Sample()
        {
            ulong id, k, u;
            if (GetSystemTimes(out id, out k, out u))
            {
                ulong t = k + u;
                if (lastTime > 0 && t > lastTime && t - lastTime >= 1000000UL * (ulong)Environment.ProcessorCount && id >= lastIdle)
                {
                    Cpu = Math.Min(100, Math.Max(0, 100 - 100.0 * (id - lastIdle) / (t - lastTime)));
                    Loads.Add(Cpu);
                    if (Loads.Count > 60)
                        Loads.RemoveAt(0);
                }

                if (lastTime == 0 || t < lastTime || t - lastTime >= 1000000UL * (ulong)Environment.ProcessorCount)
                {
                    lastTime = t;
                    lastIdle = id;
                }
            }

            var mem = new Mem();
            mem.Length = (uint)Marshal.SizeOf(typeof(Mem));
            if (GlobalMemoryStatusEx(ref mem) && mem.Total > 0)
            {
                Total = mem.Total / 1073741824.0;
                Used = (mem.Total - mem.Avail) / 1073741824.0;
                Ram = 100 * Used / Total;
            }

            Power v;
            if (GetSystemPowerStatus(out v))
            {
                Battery = v.Percent <= 100 ? v.Percent : -1;
                Charging = v.Plugged == 1;
            }

            var ts = TimeSpan.FromMilliseconds(GetTickCount64());
            Uptime = (ts.Days > 0 ? ts.Days + " 天 " : "") + ts.Hours + " 小时 " + ts.Minutes + " 分";
        }

        public void Storage()
        {
            Disk.Clear();
            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch
            {
                return;
            }

            foreach (var drive in drives)
                try
                {
                    string k = drive.Name.Substring(0, 1);
                    var d = new DriveInfo(k);
                    if (d.DriveType == DriveType.Fixed && d.IsReady)
                        Disk[k] = Traffic.Bytes(d.AvailableFreeSpace) + " 可用";
                }
                catch
                {
                }
        }
    }
}
