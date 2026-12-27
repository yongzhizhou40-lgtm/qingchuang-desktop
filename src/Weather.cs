using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Net;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace QingChuang
{
    static class Places
    {
        class Entry
        {
            public City City;
            public string Pinyin;
            public string Full;
            public string Simple;
            public string Short;
            public bool Capital;
        }

        static readonly Lazy<List<Entry>> towns = new Lazy<List<Entry>>(Read);
        public static City DefaultCity()
        {
            return new City("北京", "北京市", 39.90, 116.41);
        }

        static string Fold(string text)
        {
            return Regex.Replace((text ?? "").Trim().ToLowerInvariant(), @"[\s'’·，,。-]", "");
        }

        static string Strip(string s)
        {
            return Regex.Replace(s, "自治区|自治州|特别行政区|省|市|县|区", "");
        }

        static List<Entry> Read()
        {
            var list = new List<Entry>();
            using (var sr = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("cities"), Encoding.UTF8))
            {
                while (!sr.EndOfStream)
                {
                    string[] t = (sr.ReadLine() ?? "").Split('|');
                    if (t.Length != 6)
                        continue;
                    string r = t[1] == t[2] ? t[1] : t[1] + " · " + t[2];
                    var c = new City(t[0], r, double.Parse(t[4], CultureInfo.InvariantCulture), double.Parse(t[5], CultureInfo.InvariantCulture));
                    if (!c.Valid())
                        continue;
                    bool main = Strip(t[0]) == Strip(t[2]);
                    list.Add(new Entry { City = c, Full = Fold(t[1] + (t[1] == t[2] ? "" : t[2]) + t[0]), Simple = Strip(t[1]) + (t[1] == t[2] ? "" : Strip(t[2])) + Strip(t[0]), Short = Strip(t[0]), Pinyin = Fold(t[3]), Capital = main });
                }
            }

            return list;
        }

        static int Match(Entry e, string q, string shortQ)
        {
            bool main = e.Capital;
            if (e.City.Name == q || e.Pinyin == q)
                return main ? 0 : 1;
            if (shortQ.Length > 0 && e.Short == shortQ)
                return main ? 2 : 3;
            if (e.City.Name.StartsWith(q, StringComparison.Ordinal) || e.Pinyin.StartsWith(q, StringComparison.Ordinal))
                return main ? 4 : 5;
            if (e.Full.Contains(q) || shortQ.Length > 1 && e.Simple.Contains(shortQ))
                return main ? 6 : 7;
            return 100;
        }

        public static List<City> Find(string s, int max)
        {
            var q = Fold(s);
            var sq = Strip(q);
            if (q.Length == 0)
                return new List<City>();
            return towns.Value.Select(e => new { E = e, Score = Match(e, q, sq) }).Where(x => x.Score < 100).OrderBy(x => x.Score).ThenBy(x => x.E.City.Name).Select(x => x.E.City).Take(max).ToList();
        }

        public static List<City> World(string s)
        {
            string q = s.Trim();
            // The search is explicitly requested. Do not send local history or location.
            var aliases = new Dictionary<string, string>
            {
                {
                    "纽约",
                    "New York"
                },
                {
                    "伦敦",
                    "London"
                },
                {
                    "东京",
                    "Tokyo"
                },
                {
                    "巴黎",
                    "Paris"
                },
                {
                    "洛杉矶",
                    "Los Angeles"
                },
                {
                    "悉尼",
                    "Sydney"
                },
                {
                    "大阪",
                    "Osaka"
                },
                {
                    "新加坡",
                    "Singapore"
                },
                {
                    "多伦多",
                    "Toronto"
                },
                {
                    "温哥华",
                    "Vancouver"
                },
                {
                    "首尔",
                    "Seoul"
                },
                {
                    "莫斯科",
                    "Moscow"
                },
                {
                    "旧金山",
                    "San Francisco"
                },
                {
                    "惠灵顿",
                    "Wellington"
                }
            };
            bool translated = aliases.ContainsKey(q);
            if (translated)
                q = aliases[q];
            var d = Weather.Fetch("https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(q) + "&count=18&language=zh&format=json");
            var list = new List<City>();
            foreach (object x in Json.A(d, "results"))
            {
                var z = x as Dictionary<string, object>;
                if (z == null)
                    continue;
                string name = Json.S(z, "name");
                if (translated && list.Count == 0)
                    name = s.Trim();
                string sub = string.Join(" · ", new[] { Json.S(z, "country"), Json.S(z, "admin1"), Json.S(z, "admin2") }.Where(k => k != "" && k != name).Distinct().Take(2));
                var c = new City(name, sub, Json.Required(z, "latitude"), Json.Required(z, "longitude"));
                if (c.Valid() && !list.Any(j => j.Same(c)))
                    list.Add(c);
            }

            return list;
        }
    }

    static class Weather
    {
        public static Dictionary<string, object> Fetch(string url)
        {
            for (int n = 0;; n++)
            {
                var r = (HttpWebRequest)WebRequest.Create(url);
                if (n == 0)
                    r.Proxy = null;
                r.UserAgent = "QingChuang/1.0 (personal desktop weather)";
                r.Timeout = n == 0 ? 7000 : 9000;
                r.ReadWriteTimeout = 7500;
                r.KeepAlive = false;
                r.AutomaticDecompression = DecompressionMethods.GZip;
                r.AllowAutoRedirect = false;
                try
                {
                    using (var response = (HttpWebResponse)r.GetResponse())
                    {
                        if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > 1048576)
                            throw new IOException();
                        using (var sr = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        {
                            return Json.Read(sr.ReadToEnd());
                        }
                    }
                }
                catch (WebException e)
                {
                    if (e.Response != null)
                    {
                        e.Response.Close();
                        throw;
                    }

                    if (n != 0)
                        throw;
                }
            }
        }

        public static string Describe(int code)
        {
            if (code == 0)
                return "晴";
            if (code == 1)
                return "晴间多云";
            if (code == 2)
                return "多云";
            if (code == 3)
                return "阴";
            if (code == 45 || code == 48)
                return "雾";
            if (code == 56 || code == 57 || code == 66 || code == 67)
                return "冻雨";
            if (code >= 51 && code <= 55)
                return "毛毛雨";
            if (code == 61)
                return "小雨";
            if (code == 63)
                return "中雨";
            if (code == 65)
                return "大雨";
            if (code == 71)
                return "小雪";
            if (code == 73)
                return "中雪";
            if (code == 75)
                return "大雪";
            if (code == 77)
                return "雪粒";
            if (code >= 80 && code <= 82)
                return "阵雨";
            if (code == 85 || code == 86)
                return "阵雪";
            if (code == 95)
                return "雷雨";
            if (code > 95)
                return "雷暴冰雹";
            return "天气";
        }

        public static Forecast Get(City c)
        {
            string url = "https://api.open-meteo.com/v1/forecast?latitude=" + c.Lat.ToString("0.####", CultureInfo.InvariantCulture) + "&longitude=" + c.Lon.ToString("0.####", CultureInfo.InvariantCulture) + "&timezone=auto&wind_speed_unit=ms&forecast_days=7" + "&current=temperature_2m,apparent_temperature,weather_code,is_day,relative_humidity_2m,wind_speed_10m" + "&hourly=temperature_2m,weather_code,is_day,apparent_temperature,wind_speed_10m,precipitation_probability" + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset";
            var d = Fetch(url);
            var current = Json.D(d, "current");
            var days = Json.D(d, "daily");
            var hours = Json.D(d, "hourly");
            var data = new Forecast
            {
                Key = c.Key(),
                Time = Clock.Stamp(),
                Offset = (int)Json.Required(d, "utc_offset_seconds"),
                Temp = Json.Required(current, "temperature_2m"),
                Feel = Json.Required(current, "apparent_temperature"),
                Code = (int)Json.Required(current, "weather_code"),
                IsDay = Json.I(current, "is_day", 1),
                Humidity = Json.I(current, "relative_humidity_2m", -1),
                Wind = Json.Required(current, "wind_speed_10m"),
                Days = new List<DayForecast>(),
                Hours = new List<HourForecast>()
            };
            for (int i = 0; i < Json.A(days, "time").Length; i++)
            {
                double high = Json.At(days, "temperature_2m_max", i, 1000), low = Json.At(days, "temperature_2m_min", i, 1000);
                if (high > 100 || low > 100)
                    continue;
                data.Days.Add(new DayForecast { Date = Json.StrAt(days, "time", i), High = high, Low = low, Code = (int)Json.At(days, "weather_code", i, -1), Rain = (int)Json.At(days, "precipitation_probability_max", i, -1), Sunrise = Json.StrAt(days, "sunrise", i), Sunset = Json.StrAt(days, "sunset", i) });
            }

            for (int i = 0; i < Json.A(hours, "time").Length; i++)
            {
                double temp = Json.At(hours, "temperature_2m", i, 1000);
                if (temp > 100)
                    continue;
                double feels = Json.At(hours, "apparent_temperature", i, -200), wind = Json.At(hours, "wind_speed_10m", i, -1), rain = Json.At(hours, "precipitation_probability", i, -1);
                data.Hours.Add(new HourForecast { Time = Json.StrAt(hours, "time", i), Temp = temp, Code = (int)Json.At(hours, "weather_code", i, -1), IsDay = (int)Json.At(hours, "is_day", i, 1), Feels = feels > -100 ? (double? )feels : null, Breeze = wind >= 0 ? (double? )wind : null, Rain = rain >= 0 ? (int? )rain : null });
            }

            if (!data.Valid(c) || data.Today() == null)
                throw new InvalidDataException();
            return data;
        }
    }
}
