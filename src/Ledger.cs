using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QingChuang
{
    // All dates in the ledger are the local computer's natural days.
    public sealed class Mark
    {
        public long At, Reset;
        public int Window;
        public double Used;
        public string Row()
        {
            return At + "\t" + Window + "\t" + Reset + "\t" + Used.ToString("0.####", CultureInfo.InvariantCulture);
        }

        public static Mark Parse(string line, DateTime day)
        {
            var a = line.TrimStart('\ufeff').Split('\t');
            var m = new Mark();
            if (a.Length != 4 || !long.TryParse(a[0], out m.At) || !int.TryParse(a[1], out m.Window) || !long.TryParse(a[2], out m.Reset) || !double.TryParse(a[3], NumberStyles.Float, CultureInfo.InvariantCulture, out m.Used) || m.At < 0 || m.At >= 4102444800L || Clock.Local(m.At).Date != day || m.Window <= 0 || m.Window > 527040 || m.Reset <= m.At || m.Reset >= 4102444800L || double.IsNaN(m.Used) || m.Used < 0 || m.Used > 100)
                return null;
            return m;
        }
    }

    sealed class UseStep
    {
        public long At;
        public double Amount, Before, After;
        public bool NewCycle;
        public string Description()
        {
            return (NewCycle ? "新周期  " : "") + Before.ToString("0.#") + "%  →  " + After.ToString("0.#") + "%";
        }
    }

    sealed class DailyUse
    {
        public int Count, Cycles;
        public double Total;
        public Mark First, Last;
        public List<UseStep> Steps = new List<UseStep>();
    }

    public sealed class ProcessUse
    {
        public double Raw, Busy, Peak, Seen, Mem, High;
        public long First, Last;
        public void Add(ProcessUse a)
        {
            Raw += a.Raw;
            Busy += a.Busy;
            Seen += a.Seen;
            Mem += a.Mem;
            Peak = Math.Max(Peak, a.Peak);
            High = Math.Max(High, a.High);
            if (First == 0 || a.First < First)
                First = a.First;
            Last = Math.Max(Last, a.Last);
        }

        public double Average(double observed)
        {
            return observed <= 0 ? 0 : 100 * Busy / observed;
        }
    }

    public sealed class LoadBin
    {
        public double Seconds, Cpu, Ram, Peak, High, Therm, TSeconds, MaxT;
        public void Add(LoadBin b)
        {
            if (b == null)
                return;
            Seconds += b.Seconds;
            Cpu += b.Cpu;
            Ram += b.Ram;
            Therm += b.Therm;
            TSeconds += b.TSeconds;
            Peak = Math.Max(Peak, b.Peak);
            High = Math.Max(High, b.High);
            MaxT = Math.Max(MaxT, b.MaxT);
        }

        public double Average(bool mem)
        {
            return Seconds > 0 ? (mem ? Ram : Cpu) / Seconds : 0;
        }
    }

    public sealed class LoadDay
    {
        public LoadBin All = new LoadBin();
        public Dictionary<string, LoadBin> Hours = new Dictionary<string, LoadBin>();
        public Dictionary<string, ProcessUse> Apps = new Dictionary<string, ProcessUse>(StringComparer.OrdinalIgnoreCase);
        public long Start, End;
        public void Merge(LoadDay d)
        {
            if (d == null || d.All == null || d.All.Seconds <= 0 || d.Apps == null)
                return;
            All.Add(d.All);
            if (Start == 0 || d.Start < Start)
                Start = d.Start;
            End = Math.Max(d.End, End);
            foreach (var pair in d.Apps)
            {
                ProcessUse p;
                if (!Apps.TryGetValue(pair.Key, out p))
                    Apps[pair.Key] = p = new ProcessUse();
                if (pair.Value != null)
                    p.Add(pair.Value);
            }
        }
    }

    public sealed class NetDay
    {
        public Flow Exit;
        public long When, WinTime;
        public Dictionary<string, Flow> Win;
        public static void Merge(Dictionary<string, Flow> d, Dictionary<string, Flow> source)
        {
            if (source == null)
                return;
            foreach (var x in source)
            {
                Flow s;
                if (!d.TryGetValue(x.Key, out s))
                    d[x.Key] = s = new Flow();
                s.Add(x.Value);
            }
        }
    }

    sealed class LedgerDay
    {
        public Dictionary<int, DailyUse> Use = new Dictionary<int, DailyUse>();
        public NetDay Flow = new NetDay();
        public LoadDay Load;
    }

    sealed class Report
    {
        public DateTime From, Until;
        public DailyUse Quota = new DailyUse();
        public int Days, AllDays, ExitDays;
        public Flow Exit = new Flow(), Internet = new Flow();
        public Dictionary<string, Flow> Win = new Dictionary<string, Flow>(StringComparer.OrdinalIgnoreCase);
        public LoadDay Load = new LoadDay();
    }

    sealed partial class Ledger
    {
        public static DateTime Cut(DateTime today)
        {
            return today.Date.AddYears(-1).AddDays(1);
        }

        public static string DateKey(DateTime day)
        {
            return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        static string Root
        {
            get
            {
                return Path.Combine(Store.Data, "history");
            }
        }

        static string FileFor(DateTime d, string name)
        {
            return Path.Combine(Root, DateKey(d), name);
        }

        static readonly string[] files =
        {
            "quota.tsv",
            "load.json",
            "net.json"
        };
        static readonly UTF8Encoding utf8 = new UTF8Encoding(false);
        readonly object gate = new object ();
        readonly SortedDictionary<DateTime, LedgerDay> days = new SortedDictionary<DateTime, LedgerDay>();
        readonly Dictionary<int, Mark> high = new Dictionary<int, Mark>();
        DateTime anchor = DateTime.MinValue;
        public volatile bool Ready, Issue;
        public int Version;
        public Action Notify = delegate
        {
        };
        public static DateTime Start(DateTime d, int scale)
        {
            return scale == 2 ? d.Date.AddDays(1 - d.Day) : scale == 1 ? d.Date.AddDays(-((int)d.DayOfWeek + 6) % 7) : d.Date;
        }

        public static DateTime Move(DateTime d, int scale, int delta)
        {
            return scale == 2 ? d.AddMonths(delta) : d.AddDays(delta * (scale == 1 ? 7 : 1));
        }

        static bool RealDir(string name)
        {
            return Directory.Exists(name) && (File.GetAttributes(name) & FileAttributes.ReparsePoint) == 0;
        }

        static T Load<T>(DateTime d, string file)
            where T : class
        {
            foreach (string suffix in new[]
            {
                "",
                ".bak"
            }

            )
                try
                {
                    string p = FileFor(d, file) + suffix;
                    if (File.Exists(p) && new FileInfo(p).Length < 4000000)
                    {
                        var v = Json.Unpack<T>(File.ReadAllText(p, Encoding.UTF8));
                        if (v != null)
                            return v;
                    }
                }
                catch (Exception e)
                {
                    Store.Fault("ledger-read", e);
                }

            return null;
        }

        void Error(string tag, Exception e)
        {
            Issue = true;
            Store.Fault(tag, e);
        }

        void Write(DateTime d, string part, object value)
        {
            try
            {
                string s = FileFor(d, part);
                Directory.CreateDirectory(Path.GetDirectoryName(s));
                if (!RealDir(Root) || !RealDir(Path.GetDirectoryName(s)))
                    throw new IOException();
                var tmp = s + ".new";
                File.WriteAllText(tmp, Json.Pack(value), utf8);
                if (File.Exists(s))
                    File.Replace(tmp, s, s + ".bak", true);
                else
                    File.Move(tmp, s);
            }
            catch (Exception e)
            {
                Error("ledger-save", e);
            }
        }

        static bool DayPath(string path, out DateTime day)
        {
            return DateTime.TryParseExact(Path.GetFileName(path), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
        }

        public static void Prune(DateTime today)
        {
            if (!RealDir(Root))
                return;
            foreach (var dir in Directory.GetDirectories(Root))
            {
                DateTime day;
                if (!DayPath(dir, out day) || day >= Cut(today) || !RealDir(dir))
                    continue;
                // Never recurse, only delete files owned by this app.
                foreach (var n in files)
                    foreach (var ext in new[]
                    {
                        "",
                        ".bak",
                        ".new"
                    }

                    )
                    {
                        var f = Path.Combine(dir, n + ext);
                        if (File.Exists(f) && (File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0)
                            File.Delete(f);
                    }

                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir, false);
            }
        }

        void CheckDay()
        {
            DateTime d = DateTime.Today;
            if (anchor == d)
                return;
            if (anchor != DateTime.MinValue)
                FlushLoad();
            anchor = d;
            lock (gate)
            {
                foreach (var old in days.Keys.Where(t => t < Cut(d)).ToList())
                    days.Remove(old);
                Version++;
            }

            try
            {
                Directory.CreateDirectory(Root);
                Prune(d);
            }
            catch (Exception ex)
            {
                Error("ledger-retain", ex);
            }
        }

        LedgerDay Get(DateTime d)
        {
            LedgerDay rec;
            if (!days.TryGetValue(d, out rec))
                days[d] = rec = new LedgerDay();
            return rec;
        }

        public void Begin()
        {
            CheckDay();
            try
            {
                if (!RealDir(Root))
                    throw new IOException();
                foreach (var folder in Directory.GetDirectories(Root).OrderBy(a => a))
                {
                    DateTime day;
                    if (!DayPath(folder, out day) || day < Cut(anchor) || day > anchor || !RealDir(folder))
                        continue;
                    var rec = new LedgerDay();
                    rec.Flow = Load<NetDay>(day, "net.json") ?? new NetDay();
                    rec.Load = Load<LoadDay>(day, "load.json");
                    if (rec.Load != null && (rec.Load.All == null || rec.Load.Apps == null || rec.Load.Hours == null))
                        rec.Load = null;
                    var f = FileFor(day, "quota.tsv");
                    lock (gate)
                        days[day] = rec;
                    if (File.Exists(f) && new FileInfo(f).Length < 8000000)
                    {
                        var rows = File.ReadLines(f).Select(line => Mark.Parse(line, day)).Where(a => a != null).OrderBy(a => a.At).ToList();
                        lock (gate)
                            foreach (var row in rows)
                                ReadMark(day, row);
                    }
                }
            }
            catch (Exception e)
            {
                Error("ledger-init", e);
            }

            Ready = true;
            Interlocked.Increment(ref Version);
        }

        // Quota is observed as a percentage. Count forward movement just once inside a reset window.
        internal void ReadMark(DateTime day, Mark m)
        {
            var record = Get(day);
            DailyUse row;
            if (!record.Use.TryGetValue(m.Window, out row))
                record.Use[m.Window] = row = new DailyUse();
            Mark prev;
            bool known = high.TryGetValue(m.Window, out prev);
            if (known && m.At < prev.At)
                return;
            bool reset = known && Math.Abs(prev.Reset - m.Reset) > 300;
            if (reset && m.Reset < prev.Reset && prev.Reset > m.At)
                return; // late responses from the previous window
            double from = known ? prev.Used : m.Used;
            if (reset)
            {
                row.Cycles++;
                long start = m.Reset - m.Window * 60L;
                // Only credit the first post-reset reading to this day if this window started on it.
                from = start > 0 && start <= m.At + 300 && Clock.Local(start).Date == day ? 0 : m.Used;
            }
            else if (known && Clock.Local(prev.At).Date < day && m.At - prev.At > 1800)
            {
                // If overnight observation is missing, never charge the gap to the morning.
                from = Math.Max(m.Used, prev.Used);
            }

            if (row.First == null)
                row.First = m;
            row.Last = m;
            row.Count++;
            if (reset || m.Used > from)
            {
                double inc = Math.Max(0, m.Used - from);
                row.Total += inc;
                row.Steps.Add(new UseStep { At = m.At, Amount = inc, Before = from, After = m.Used, NewCycle = reset });
            }

            high[m.Window] = new Mark
            {
                Window = m.Window,
                Reset = m.Reset,
                Used = Math.Max(from, m.Used),
                At = m.At
            };
        }

        public void Record(Allowance value)
        {
            if (value == null || !value.Valid())
                return;
            CheckDay();
            var d = Clock.Local(value.Time).Date;
            if (d < Cut(anchor) || d > anchor)
                return;
            var text = new StringBuilder();
            lock (gate)
            {
                foreach (var w in value.Slots)
                {
                    if (w.Minutes <= 0 || w.Reset <= value.Time)
                        continue;
                    Mark old;
                    if (high.TryGetValue(w.Minutes, out old) && old.At >= value.Time)
                        continue;
                    var m = new Mark
                    {
                        Window = w.Minutes,
                        Reset = w.Reset,
                        At = value.Time,
                        Used = w.Used
                    };
                    ReadMark(d, m);
                    text.AppendLine(m.Row());
                }

                if (text.Length == 0)
                    return;
                Version++;
            }

            try
            {
                string file = FileFor(d, "quota.tsv");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                if (!RealDir(Root) || !RealDir(Path.GetDirectoryName(file)))
                    throw new IOException();
                File.AppendAllText(file, text.ToString(), utf8);
            }
            catch (Exception e)
            {
                Error("quota-log", e);
            }
        }

        public int[] Windows()
        {
            lock (gate)
                return days.Values.SelectMany(a => a.Use.Keys).Distinct().OrderByDescending(n => n == 10080).ThenBy(n => n).ToArray();
        }

        public DateTime First(int kind, int mode, int slot)
        {
            lock (gate)
            {
                foreach (var kv in days)
                {
                    var v = kv.Value;
                    if (kind == 2 ? v.Use.ContainsKey(slot) : kind == 3 ? v.Flow.Win != null : v.Load != null && v.Load.All.Seconds > 0)
                        return kv.Key;
                }
            }

            return DateTime.Today;
        }

        public Report Query(DateTime from, int scale, int kind, int slot = 10080)
        {
            var r = new Report
            {
                From = Start(from, scale)
            };
            r.Until = Move(r.From, scale, 1);
            lock (gate)
            {
                for (DateTime d = r.From; d < r.Until && d <= DateTime.Today; d = d.AddDays(1))
                {
                    LedgerDay v;
                    if (!days.TryGetValue(d, out v))
                        continue;
                    if (kind == 2)
                    {
                        DailyUse q;
                        if (!v.Use.TryGetValue(slot, out q) || q.Count == 0)
                            continue;
                        var a = r.Quota;
                        a.Total += q.Total;
                        a.Cycles += q.Cycles;
                        a.Count += q.Count;
                        if (a.First == null)
                            a.First = q.First;
                        a.Last = q.Last;
                        a.Steps.AddRange(q.Steps);
                        r.Days++;
                    }
                    else if (kind == 3)
                    {
                        if (v.Flow.Exit != null)
                        {
                            r.ExitDays++;
                            r.Exit.Add(v.Flow.Exit);
                        }

                        if (v.Flow.Win != null)
                        {
                            r.AllDays++;
                            NetDay.Merge(r.Win, v.Flow.Win);
                        }
                    }
                    else if (v.Load != null && v.Load.All.Seconds > 0)
                    {
                        r.Load.Merge(v.Load);
                        r.Days++;
                        if (scale == 0)
                            foreach (var hr in v.Load.Hours)
                            {
                                if (hr.Value == null)
                                    continue;
                                var h = new LoadBin();
                                h.Add(hr.Value);
                                r.Load.Hours[hr.Key] = h;
                            }
                    }
                }
            }

            foreach (var s in r.Win.Values)
                r.Internet.Add(s);
            return r;
        }
    }
}
