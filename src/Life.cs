using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Diagnostics;
using System.Windows;

namespace QingChuang
{
    sealed partial class Board
    {
        int lifeTab, block;
        string lifeDate = "";
        bool directLife;
        Routine P
        {
            get
            {
                return L.Rest.Prefs;
            }
        }

        DayForecast Chosen()
        {
            var f = L.Sky;
            if (f == null)
                return null;
            var day = f.Days.FirstOrDefault(d => d.Date == lifeDate);
            return day ?? f.Today();
        }

        List<HourForecast> DayHours()
        {
            var f = L.Sky;
            var d = Chosen();
            if (d == null)
                return new List<HourForecast>();
            return f.Hours.Where(h => h.Time.StartsWith(d.Date + "T", StringComparison.Ordinal)).ToList();
        }

        void DayChoice(string key)
        {
            lifeDate = key;
            block = 0;
            if (L.Sky != null && L.Sky.Today() == Chosen())
                block = L.Sky.Now().Hour / 6;
            InvalidateVisual();
        }

        public void OpenLife(int t)
        {
            directLife = Current != Page.Weather;
            lifeTab = t;
            DayChoice(Current == Page.Weather ? weatherDate : null);
            Go(Page.Life);
        }

        void HoursPage(int delta)
        {
            block = Math.Max(0, Math.Min(Math.Max(0, (DayHours().Count - 1) / 6), block + delta));
            InvalidateVisual();
        }

        void OpenBreaks()
        {
            OpenLife(3);
        }

        void TimerTag(PenBox b)
        {
            var t = L.Rest;
            if (Tiny)
            {
                b.Box(171, 9, 74, 31, 10, S.Paper ? "FC" + S.Body : "F2" + S.Dark);
                b.C(t.Active ? t.ClockText : "专注", 208, 24.5, 12, S.Ink, 1, 69);
                Add("returnTimer", "专注与休息", 171, 9, 74, 31, OpenBreaks);
                return;
            }

            b.Box(211, 89, 135, 34, 12, Hot("returnTimer") ? S.Body : "F5" + S.Body);
            b.Glyph("clock", 229, 106, 16, S.Accent);
            b.C(t.Active ? t.Short : "专注计时", 284, 105.5, 13, S.Ink, 1, 99);
            Add("returnTimer", "专注与休息", 211, 89, 135, 34, OpenBreaks);
        }

        void LifeView(PenBox b)
        {
            var f = L.Sky;
            if (lifeTab == 3)
            {
                FocusView(b);
                return;
            }

            Header(b, "分时预报", O.City.Name + (WeatherOld() ? " · 缓存" : ""), false, WeatherOld());
            b.C("选择日期，查看当天的天气变化", 180, 74, 13, S.Muted);
            var d = Chosen();
            if (f == null || d == null)
            {
                b.C("暂时没有这座城市的预报", 180, 219, 16, S.Ink, 1);
                Pill(b, "retry", "重新读取", 111, 256, 138, 33, () =>
                {
                    L.Refresh(1);
                    Message("正在读取天气");
                }, true);
                return;
            }

            int n = 0;
            foreach (var day in f.Days.Where(a => string.CompareOrdinal(a.Date, f.Now().ToString("yyyy-MM-dd")) >= 0).Take(7))
            {
                int i = n++;
                double x = 40 + i * 46.55;
                bool selected = d == day;
                string id = "lifeDay" + i;
                if (selected || Hot(id))
                    b.Box(x - 21, 101, 42, 66, 11, selected ? S.Wash : "1E" + S.Blue);
                DateTime t;
                if (!DateTime.TryParseExact(day.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                    continue;
                b.C(day == f.Today() ? "今天" : t.ToString("M/d"), x, 114, 11.8, selected ? S.Accent : S.Ink, selected ? 1 : 0, 41);
                b.SkyIcon(day.Code, true, x, 134, 17, S.Gold, S.Blue);
                b.C(Deg(day.High), x, 155, 12, selected ? S.Accent : S.Muted, 1, 40);
                Add(id, day.Date + " " + Weather.Describe(day.Code) + " " + Deg(day.Low) + " 至 " + Deg(day.High), x - 22, 97, 44, 74, () => DayChoice(day.Date));
            }

            Outside(b, d, f);
        }

        string DayRain(DayForecast d)
        {
            return d.Rain >= 0 ? "降水 " + d.Rain + "%" : "降水概率未知";
        }

        static double Feel(HourForecast h)
        {
            return h.Feels ?? h.Temp;
        }

        void Outside(PenBox b, DayForecast d, Forecast f)
        {
            var hrs = DayHours();
            var onward = hrs.Where(h => string.CompareOrdinal(h.Time, f.Now().ToString("yyyy-MM-dd'T'HH") + ":00") >= 0).ToArray();
            var avoid = onward.FirstOrDefault(h => h.Code >= 95 || h.Code == 56 || h.Code == 57 || h.Code == 66 || h.Code == 67);
            var suggested = onward.Where(h => h.IsDay == 1 && h.Code >= 0 && h.Code <= 3 && h.Rain.HasValue && h.Rain < 40 && (h.Breeze ?? 0) < 7).OrderBy(h => Math.Abs(Feel(h) - 18)).FirstOrDefault();
            b.T(Weather.Describe(d.Code) + "  " + Deg(d.Low) + " 至 " + Deg(d.High), 20, 186, 14.2, S.Ink, 1, 182);
            b.R(DayRain(d), 338, 186, 12.5, S.Blue, 1, 142);
            b.Box(16, 204, 328, 52, 10, S.Wash);
            string line = avoid != null ? avoid.Time.Substring(11, 5) + " 前后可能有" + Weather.Describe(avoid.Code) + "，留意预警" : suggested != null ? suggested.Time.Substring(11, 5) + " 前后较晴朗，体感约 " + Deg(Feel(suggested)) : onward.Length == 0 ? "今日预报时段已结束" : onward.All(h => h.IsDay == 0) ? "天已黑，注意照明和路面" : "外出前请留意临近天气和路况";
            b.T(WeatherOld() ? "当前为缓存，出门前请更新天气" : line, 27, 219, 13, S.Accent, 1, 305);
            string tip = avoid != null ? "优先调整行程，避免雷暴或结冰时段。" : onward.Any(h => h.Code >= 71 && h.Code <= 77 || h.Code == 85 || h.Code == 86) ? "路面可能积雪，穿防滑鞋，慢走。" : onward.Any(h => h.Code == 45 || h.Code == 48) ? "雾天能见度低，注意交通安全。" : onward.Any(h => (h.Rain ?? 0) >= 45 || h.Code >= 51) ? "随身带伞，给路上多留些时间。" : onward.Any(h => Feel(h) < 5) ? "早晚偏冷，出门前添衣，活动优先选室内。" : onward.Any(h => Feel(h) >= 30) ? "避开高温时段，留意遮阳与通风。" : "选择熟悉的平路，穿舒适的鞋。";
            b.T(tip, 27, 241, 12.2, S.Ink, 0, 305);
            string[] titles =
            {
                "当地时间",
                "天气",
                "气温",
                "体感",
                "降水",
                "风速"
            };
            double[] xpos =
            {
                48,
                103,
                158,
                207,
                259,
                315
            };
            for (int j = 0; j < 6; j++)
                b.C(titles[j], xpos[j], 275, 11.7, S.Muted, 1);
            block = Math.Min(block, Math.Max(0, (hrs.Count - 1) / 6));
            int i = 0;
            foreach (var h in hrs.Skip(block * 6).Take(6))
            {
                double y = 300 + i * 23.5;
                bool now = f.Now().ToString("yyyy-MM-dd'T'HH") == h.Time.Substring(0, 13);
                if (now)
                    b.Box(16, y - 11, 328, 22, 6, "22" + S.Accent);
                b.C(h.Time.Substring(11, 5), 48, y, 12, now ? S.Accent : S.Ink, 1);
                b.SkyIcon(h.Code, h.IsDay != 0, 103, y, 16, S.Gold, S.Blue);
                b.C(Deg(h.Temp), 158, y, 12.6, S.Ink);
                b.C(h.Feels.HasValue ? Deg(h.Feels.Value) : "—", 207, y, 12.6, S.Ink);
                b.C(h.Rain.HasValue ? h.Rain + "%" : "—", 259, y, 12.2, S.Blue);
                b.C(h.Breeze.HasValue ? Pretty(h.Breeze.Value) : "—", 315, y, 12.2, S.Ink);
                i++;
            }

            if (hrs.Count == 0)
                b.C("缺少逐小时预报", 180, 357, 14, S.Muted);
            if (block > 0)
                Icon(b, "hoursPrev", "前六小时", "prev", 32, 449, 15, S.Ink, () => HoursPage(-1), 32);
            if ((block + 1) * 6 < hrs.Count)
                Icon(b, "hoursNext", "后六小时", "next", 328, 449, 15, S.Ink, () => HoursPage(1), 32);
            b.C("分时预报    " + (block + 1) + " / " + Math.Max(1, (hrs.Count + 5) / 6) + "    ·    滚轮可翻页", 180, 449, 12.6, S.Muted);
            b.C("风速单位为米/秒  ·  数据来自 Open-Meteo", 180, 480, 11.5, S.Muted);
        }
    }
}
