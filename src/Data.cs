using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace QingChuang
{
    using Obj = Dictionary<string, object>;

    static class Json
    {
        static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer
            {
                MaxJsonLength = 4194304,
                RecursionLimit = 48
            };
        }

        internal static string Pack(object value)
        {
            return Serializer().Serialize(value);
        }

        internal static Obj Read(string value)
        {
            return Serializer().DeserializeObject(value) as Obj;
        }

        internal static T Unpack<T>(string value)
        {
            return Serializer().Deserialize<T>(value);
        }

        internal static object V(Obj d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) ? v : null;
        }

        internal static Obj D(Obj d, string k)
        {
            return V(d, k) as Obj;
        }

        internal static object[] A(Obj d, string k)
        {
            return V(d, k) as object[] ?? new object[0];
        }

        internal static string S(Obj d, string k)
        {
            return (V(d, k) as string) ?? "";
        }

        internal static double N(object value, double fallback)
        {
            double n;
            return value != null && double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && !Double.IsInfinity(n) && !double.IsNaN(n) ? n : fallback;
        }

        internal static int I(Obj d, string k, int fallback)
        {
            return (int)N(V(d, k), fallback);
        }

        internal static double Required(Obj d, string k)
        {
            double n = N(V(d, k), double.NaN);
            if (double.IsNaN(n))
                throw new InvalidDataException(k);
            return n;
        }

        internal static double At(Obj d, string k, int i, double f)
        {
            var a = A(d, k);
            return i >= 0 && i < a.Length ? N(a[i], f) : f;
        }

        internal static string StrAt(Obj d, string k, int i)
        {
            var a = A(d, k);
            return i >= 0 && i < a.Length ? a[i] as string : null;
        }
    }

    static class Store
    {
        public static string Home = AppDomain.CurrentDomain.BaseDirectory;
        public static string Data
        {
            get
            {
                return Testing ? Path.Combine(Home, "data") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Qingchuang", "Community");
            }
        }

        public static bool Testing = false;
        static readonly object gate = new object ();
        public static bool WriteFailed;
        public static T Read<T>(string key)
            where T : class
        {
            lock (gate)
                foreach (string tail in new[]
                {
                    ".json",
                    ".json.bak"
                }

                )
                    try
                    {
                        string file = Path.Combine(Data, key + tail);
                        if (File.Exists(file) && new FileInfo(file).Length <= 2097152)
                        {
                            var r = Json.Unpack<T>(File.ReadAllText(file, Encoding.UTF8));
                            if (r != null)
                                return r;
                        }
                    }
                    catch
                    {
                    }

            return null;
        }

        public static bool Write(string key, object value)
        {
            lock (gate)
                try
                {
                    Directory.CreateDirectory(Data);
                    string file = Path.Combine(Data, key + ".json");
                    string staging = file + ".new";
                    File.WriteAllText(staging, Json.Pack(value), new UTF8Encoding(false));
                    if (File.Exists(file))
                        File.Replace(staging, file, file + ".bak", true);
                    else
                        File.Move(staging, file);
                    WriteFailed = false;
                    return true;
                }
                catch
                {
                    WriteFailed = true;
                    return false;
                }
        }

        public static void Fault(string source, Exception ex)
        {
            lock (gate)
                try
                {
                    Directory.CreateDirectory(Data);
                    string f = Path.Combine(Data, "status.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 65536)
                        File.WriteAllText(f, "");
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + source + " " + ex.GetBaseException().GetType().Name + " " + ex.GetBaseException().HResult.ToString("X") + "\r\n");
                }
                catch
                {
                }
        }
    }

    public class Options
    {
        public City City { get; set; }
        public List<City> Recent { get; set; }
        public int Skin { get; set; }
        public int Size { get; set; }
        public bool Top { get; set; }
        public bool Mini { get; set; }
        public bool AutoHide { get; set; }
        public int Opacity { get; set; }
        public string Screen { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public bool WeatherEnabled { get; set; }

        public Options()
        {
            City = Places.DefaultCity();
            Recent = new List<City>();
            Skin = 0;
            Size = 1;
            Top = true;
            Mini = false;
            AutoHide = true;
            Opacity = 100;
            X = .98;
            Y = .14;
        }

        public static Options Load()
        {
            var s = Store.Read<Options>("settings") ?? new Options();
            if (s.City == null || !s.City.Valid())
                s.City = Places.DefaultCity();
            s.Recent = (s.Recent ?? new List<City>()).Where(c => c != null && c.Valid()).Take(6).ToList();
            if (s.Size < 0 || s.Size > 4)
                s.Size = 1;
            if (s.Skin < 0 || s.Skin > 4)
                s.Skin = 0;
            if (s.Opacity < 70 || s.Opacity > 100)
                s.Opacity = 100;
            s.X = Math.Max(0, Math.Min(1, s.X));
            s.Y = Math.Max(0, Math.Min(1, s.Y));
            return s;
        }

        public void Choose(City c)
        {
            if (c == null || !c.Valid())
                return;
            Recent.RemoveAll(u => u.Same(City) || u.Same(c));
            if (WeatherEnabled && !City.Same(c))
                Recent.Insert(0, City);
            WeatherEnabled = true;
            Recent = Recent.Take(6).ToList();
            City = c;
            Save();
        }

        public void Save()
        {
            Store.Write("settings", this);
        }
    }

    public class City
    {
        public string Name { get; set; }
        public string Region { get; set; }
        public double Lat { get; set; }
        public double Lon { get; set; }

        public City()
        {
        }

        public City(string name, string region, double lat, double lon)
        {
            Name = name;
            Region = region;
            Lat = lat;
            Lon = lon;
        }

        public bool Valid()
        {
            return !string.IsNullOrWhiteSpace(Name) && Name.Length <= 90 && Math.Abs(Lat) <= 90 && Math.Abs(Lon) <= 180;
        }

        public bool Same(City c)
        {
            return c != null && Math.Abs(Lat - c.Lat) < .03 && Math.Abs(Lon - c.Lon) < .03;
        }

        public string Key()
        {
            return "weather_" + Lat.ToString("0.000", CultureInfo.InvariantCulture) + "_" + Lon.ToString("0.000", CultureInfo.InvariantCulture);
        }
    }

    public class DayForecast
    {
        public string Date { get; set; }
        public int Code { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        public int Rain { get; set; }
        public string Sunrise { get; set; }
        public string Sunset { get; set; }
    }

    public class HourForecast
    {
        public double? Feels { get; set; }
        public double? Breeze { get; set; }
        public int? Rain { get; set; }
        public string Time { get; set; }
        public int Code { get; set; }
        public double Temp { get; set; }
        public int IsDay { get; set; }
    }

    public class Forecast
    {
        public long Time { get; set; }
        public string Key { get; set; }
        public int Offset { get; set; }
        public double Temp { get; set; }
        public int IsDay { get; set; }
        public double Feel { get; set; }
        public int Code { get; set; }
        public int Humidity { get; set; }
        public double Wind { get; set; }
        public List<DayForecast> Days { get; set; }
        public List<HourForecast> Hours { get; set; }

        public DateTime Now()
        {
            return DateTime.UtcNow.AddSeconds(Offset);
        }

        public DayForecast Today()
        {
            return Days == null ? null : Days.FirstOrDefault(d => d != null && d.Date == Now().ToString("yyyy-MM-dd"));
        }

        public bool Valid(City c)
        {
            return Key == c.Key() && Math.Abs(Offset) <= 54000 && Time > 0 && Days != null && Days.Count > 0 && Hours != null && Math.Abs(Temp) < 100 && Days.All(d => d != null && d.Date != null && d.Date.Length == 10) && Hours.All(h => h != null && h.Time != null && h.Time.Length >= 16);
        }
    }

    public class WindowLimit
    {
        public int Used { get; set; }
        public int Minutes { get; set; }
        public long Reset { get; set; }

        public int Left()
        {
            return 100 - Used;
        }

        public string Label()
        {
            return Minutes == 10080 ? "周额度" : Minutes == 1440 ? "日额度" : Minutes == 43200 ? "30 天额度" : Minutes > 0 && Minutes % 60 == 0 ? (Minutes / 60) + " 小时额度" : Minutes > 0 ? Minutes + " 分钟额度" : "当前额度";
        }

        public bool Expired()
        {
            return Reset > 0 && Reset <= Clock.Stamp();
        }

        public string ResetText()
        {
            if (Reset <= 0)
                return "暂无重置时间";
            if (Expired())
                return "等待额度更新";
            var t = Clock.Local(Reset);
            int d = (t.Date - DateTime.Today).Days;
            return (d == 0 ? "今天 " : d == 1 ? "明天 " : t.ToString("M月d日 ")) + t.ToString("HH:mm") + " 重置";
        }
    }

    public class Allowance
    {
        public long Time { get; set; }
        public List<WindowLimit> Slots { get; set; }

        public bool Valid()
        {
            return Time > 0 && Slots != null && Slots.Count > 0 && Slots.Count <= 2 && Slots.All(x => x != null && x.Used >= 0 && x.Used <= 100 && x.Reset >= 0 && x.Reset < 4102444800L);
        }
    }

    public class Flow
    {
        public long Up { get; set; }
        public long Down { get; set; }

        public long Sum()
        {
            return Up + Down;
        }

        public void Add(Flow f)
        {
            if (f != null)
            {
                Up += f.Up;
                Down += f.Down;
            }
        }
    }

    public class Traffic
    {
        [System.Web.Script.Serialization.ScriptIgnore]
        public Dictionary<string, Flow>[] Software;
        public long Time { get; set; }
        public string Date { get; set; }
        public List<Flow> Days { get; set; }
        public Flow Month { get; set; }

        public bool Valid()
        {
            return Date != null && Time > 0 && Days != null && Days.Count > 0 && Days[0] != null;
        }

        public bool Today()
        {
            return Date == DateTime.Today.ToString("yyyy-MM-dd");
        }

        public static string Bytes(long n)
        {
            double b = Math.Max(0, n);
            string[] units =
            {
                "B",
                "KB",
                "MB",
                "GB",
                "TB"
            };
            int i = 0;
            while (b >= 1024 && i < 4)
            {
                i++;
                b /= 1024;
            }

            return b.ToString(i == 0 ? "0" : b >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + " " + units[i];
        }
    }

    static class Clock
    {
        public static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static long Stamp()
        {
            return (long)(DateTime.UtcNow - Epoch).TotalSeconds;
        }

        public static DateTime Local(long t)
        {
            return Epoch.AddSeconds(t).ToLocalTime();
        }

        public static string Short(long t)
        {
            return Local(t).ToString(Local(t).Date == DateTime.Today ? "HH:mm" : "M/d HH:mm");
        }

        public static string Week(DateTime t)
        {
            return "周" + "日一二三四五六"[(int)t.DayOfWeek];
        }

        public static string Remain(long secs)
        {
            if (secs <= 0)
                return "等待刷新";
            var t = TimeSpan.FromSeconds(secs);
            if (t.TotalDays >= 1)
                return t.Days + " 天 " + t.Hours + " 小时 " + t.Minutes + " 分";
            if (t.TotalHours >= 1)
                return t.Hours + " 小时 " + t.Minutes + " 分";
            return t.Minutes + " 分 " + t.Seconds + " 秒";
        }
    }
}
