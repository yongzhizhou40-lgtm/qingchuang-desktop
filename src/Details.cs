using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace QingChuang
{
    sealed partial class Board
    {
        void Empty(PenBox b, string kind, bool busy, int id)
        {
            b.Glyph("refresh", 180, 150, 29, S.Accent);
            b.C(busy ? "正在获取" + kind : kind + "暂时无法读取", 180, 195, 17, S.Ink, 1);
            string reason = id == 1 ? "可更换城市，或稍后刷新" : id == 2 ? "请确认电脑端 Codex 已登录" : "需要 Windows 提供按应用统计的流量";
            b.C(busy ? "更新完成后会自动显示" : reason, 180, 222, 13, S.Muted);
            if (!busy)
                Pill(b, "retry", "重新读取", 119, 251, 122, 34, () =>
                {
                    L.Refresh(id);
                    Message("正在检查更新");
                }, true);
        }

        string weatherDate;
        void WeatherView(PenBox b)
        {
            var f = L.Sky;
            Header(b, "天气预报", Status(L.WBusy, WeatherOld(), f == null ? 0 : f.Time), L.WBusy, WeatherOld());
            if (f == null)
            {
                Pill(b, "city", "换城市 · " + O.City.Name, 20, 64, 195, 35, () => Go(Page.City));
                Empty(b, "天气", L.WBusy, 1);
                return;
            }

            var today = f.Today();
            var active = f.Days.FirstOrDefault(d => d.Date == weatherDate) ?? today;
            bool future = active != null && today != null && active.Date != today.Date;
            b.Glyph("location", 25, 70, 16, S.Accent);
            b.T(O.City.Name, 40, 69.5, 15, S.Ink, 1, 86);
            b.Glyph("fold", 132, 71, 13, S.Accent);
            Add("city", "选择城市 · " + O.City.Region, 8, 51, 140, 41, () => Go(Page.City));
            b.R(f.Now().ToString("M月d日 HH:mm") + " 当地", 338, 70, 12, S.Muted);
            if (future)
            {
                b.T(active.Date.Substring(5).Replace("-", "/"), 20, 107, 22, S.Ink, 1, 83);
                b.SkyIcon(active.Code, true, 104, 107, 23, S.Gold, S.Blue);
                b.T(Weather.Describe(active.Code), 123, 107, 14.4, S.Ink, 1, 73);
                b.R("最低 " + Deg(active.Low) + "  最高 " + Deg(active.High), 338, 107, 12.7, S.Muted);
            }
            else
            {
                b.T(Deg(f.Temp), 18, 107, 37, S.Ink, 2, 88);
                b.SkyIcon(f.Code, f.IsDay != 0, 110, 107, 24, S.Gold, S.Blue);
                b.T(Weather.Describe(f.Code), 127, 107, 14.2, S.Ink, 1, 65);
                b.R("体感 " + Deg(f.Feel) + "   湿度 " + (f.Humidity < 0 ? "—" : f.Humidity + "%"), 340, 107, 12.2, S.Muted);
            }

            b.Box(16, 138, 328, 66, 13, S.Wash);
            string start = future ? active.Date + "T03:00" : f.Now().ToString("yyyy-MM-dd'T'HH") + ":00";
            var hours = f.Hours.Where(e => string.CompareOrdinal(e.Time, start) >= 0).Where((v, i) => i % 3 == 0).Take(7).ToList();
            for (int i = 0; i < hours.Count; i++)
            {
                var a = hours[i];
                double x = 40 + i * 46.5;
                b.C(i == 0 && a.Time == start && !future ? "现在" : a.Time.Substring(11, 2) + "时", x, 150, 11.3, S.Muted);
                b.SkyIcon(a.Code, a.IsDay != 0, x, 171, 17, S.Gold, S.Blue);
                b.C(Deg(a.Temp), x, 191, 12.3, S.Ink, 1);
            }

            if (hours.Count == 0)
                b.C("缓存已过期，请刷新", 180, 170, 13, S.Muted);
            var ds = f.Days.Where(a => string.CompareOrdinal(a.Date, f.Now().ToString("yyyy-MM-dd")) >= 0).Take(7).ToList();
            double min = ds.Count == 0 ? 0 : ds.Min(d => d.Low), max = ds.Count == 0 ? 1 : ds.Max(d => d.High);
            for (int i = 0; i < ds.Count; i++)
            {
                var d = ds[i];
                var date = f.Now().Date.AddDays(i);
                double y = 221 + i * 21.6;
                bool selected = active == d;
                if (Hot("day" + i) || selected && i != 0)
                    b.Box(13, y - 10.2, 334, 20.4, 6, S.Wash);
                b.T(i == 0 ? "今天" : i == 1 ? "明天" : Clock.Week(date), 20, y, 12.5, selected ? S.Accent : S.Ink, selected ? 1 : 0);
                b.SkyIcon(d.Code, true, 68, y, 15, S.Gold, S.Blue);
                b.T(Weather.Describe(d.Code), 83, y, 12.1, S.Ink, 0, 53);
                if (d.Rain >= 0)
                    b.R(d.Rain + "%", 168, y, 11.8, d.Rain >= 40 ? S.Blue : S.Muted);
                b.R(Deg(d.Low), 210, y, 12.3, S.Muted);
                b.Bar(220, y - 1.8, 79, 3.8, 0, S.Accent, S.Line);
                double scale = 79 / Math.Max(max - min, 1);
                var rect = new Rect(220 + (d.Low - min) * scale, y - 2, Math.Max(3, (d.High - d.Low) * scale), 4.3);
                b.G.DrawRoundedRectangle(PenBox.Fade(S.Blue, S.Gold, true), null, rect, 2.1, 2.1);
                b.R(Deg(d.High), 339, y, 12.5, S.Ink, 1);
                Add("day" + i, d.Date + "  点击查看分时预报", 14, y - 10, 332, 20, delegate
                {
                    weatherDate = d.Date;
                    InvalidateVisual();
                });
            }

            b.Rule(365);
            string rise = active != null && active.Sunrise != null && active.Sunrise.Length >= 16 ? active.Sunrise.Substring(11, 5) : "—";
            string set = active != null && active.Sunset != null && active.Sunset.Length >= 16 ? active.Sunset.Substring(11, 5) : "—";
            b.T("日出 " + rise + "    日落 " + set + (future ? "    点击今天返回实况" : "    风速 " + f.Wind.ToString("0.#") + " m/s"), 20, 379, 11.7, S.Muted);
            b.T("天气  Open-Meteo  ·  CC BY 4.0", 20, 398, 11.2, Hot("meteo") ? S.Accent : S.Muted);
            b.R("百分比为降水概率", 339, 398, 11.2, S.Muted);
            Add("meteo", "查看 Open-Meteo 数据来源", 12, 389, 183, 20, () => Host.OpenWeather());
        }

        void QuotaView(PenBox b)
        {
            var q = L.QuotaData;
            Header(b, "Codex 额度", Status(L.QBusy, QuotaOld(), q == null ? 0 : q.Time), L.QBusy, QuotaOld());
            if (q == null)
            {
                Empty(b, "额度", L.QBusy, 2);
                return;
            }

            bool one = q.Slots.Count == 1;
            for (int i = 0; i < q.Slots.Count; i++)
            {
                var w = q.Slots[i];
                var hue = QuotaColor(w);
                double y = one ? 77 : 71 + 139 * i;
                b.T(w.Label(), 20, y, 14.4, S.Ink, 1);
                b.R(w.ResetText(), 338, y, 12.8, S.Muted);
                if (w.Expired())
                {
                    b.T("已到重置时间，等待读取新额度", 20, y + 59, 15, S.Muted);
                    continue;
                }

                if (one)
                {
                    double x = 91, cy = 176, rad = 57;
                    b.Ring(x, cy, rad, S.Line, 9);
                    if (w.Left() >= 100)
                        b.Ring(x, cy, rad, hue, 9);
                    else if (w.Left() > 0)
                    {
                        double a = w.Left() * .02 * Math.PI;
                        var path = new StreamGeometry();
                        using (var g = path.Open())
                        {
                            g.BeginFigure(new Point(x, cy - rad), false, false);
                            g.ArcTo(new Point(x + rad * Math.Sin(a), cy - rad * Math.Cos(a)), new Size(rad, rad), 0, a > Math.PI, SweepDirection.Clockwise, true, false);
                        }

                        b.G.DrawGeometry(null, PenBox.P(hue, 9), path);
                    }

                    b.C(w.Left() + "%", x, 165, 27, hue, 1);
                    b.C("剩余", x, 194, 13, S.Muted);
                    b.T("已使用", 179, 130, 13.3, S.Muted);
                    b.R(w.Used + "%", 334, 130, 19, S.Ink, 1);
                    b.Bar(179, 152, 155, 6, w.Used / 100.0, hue, S.Line);
                    b.T("距离重置", 179, 187, 13.4, S.Muted);
                    b.T(w.Reset > 0 ? Clock.Remain(w.Reset - Clock.Stamp()) : "暂无时间", 179, 212, 15, S.Ink, 1, 159);
                }
                else
                {
                    b.T("剩余 " + w.Left() + "%", 20, y + 31, 19, hue, 1);
                    b.R("已用 " + w.Used + "%", 338, y + 31, 13, S.Muted);
                    b.Bar(21, y + 53, 318, 6, w.Left() * .01, hue, S.Line);
                    b.T("距离重置", 21, y + 82, 13, S.Muted);
                    b.R(w.Reset > 0 ? Clock.Remain(w.Reset - Clock.Stamp()) : "暂无时间", 339, y + 82, 14, S.Ink, 1);
                    if (i == 0)
                        b.Rule(y + 109);
                }
            }

            if (one)
            {
                b.Box(18, 266, 324, 49, 11, S.Wash);
                b.Glyph("clock", 40, 290, 18, S.Accent);
                var w = q.Slots[0];
                b.T(w.Reset > 0 ? "下次重置  " + Clock.Local(w.Reset).ToString("yyyy年M月d日  HH:mm") : "暂未提供下次重置时间", 59, 289, 13.1, S.Ink, 0, 265);
            }

            b.C(QuotaOld() ? "未能取得最新额度，保留上次读数" : "本机 Codex 账户  ·  每 5 分钟更新  ·  电脑当地时间", 180, 341, 11.9, QuotaOld() ? S.Warn : S.Muted);
        }

        void TrafficView(PenBox b)
        {
            var n = L.Net;
            Header(b, "代理流量", Status(L.NBusy, NetOld(), n == null ? 0 : n.Time), L.NBusy, NetOld());
            if (n == null || !n.Today())
            {
                Empty(b, "代理统计", L.NBusy, 3);
                return;
            }

            var f = n.Days[0];
            b.T("今日合计", 20, 74, 13.2, S.Muted);
            b.T(Traffic.Bytes(f.Sum()), 19, 105, 29, S.Ink, 1, 203);
            b.R(L.Core == "" ? "未检测到代理进程" : L.Core + " 运行中", 338, 74, 12, L.Core == "" ? S.Muted : S.Accent, 0, 180);
            b.R("本月 " + (n.Month == null ? "—" : Traffic.Bytes(n.Month.Sum())), 338, 105, 13, S.Muted, 0, 138);
            b.Glyph("arrowup", 28, 141, 16, S.Gold, 2.1);
            b.T("上传  " + Traffic.Bytes(f.Up), 43, 141, 13.2, S.Ink, 1, 139);
            b.Glyph("arrowdown", 197, 141, 16, S.Blue, 2.1);
            b.T("下载  " + Traffic.Bytes(f.Down), 212, 141, 13.2, S.Ink, 1, 130);
            b.Rule(159);
            int k = Math.Min(Math.Max(0, selectedDay), n.Days.Count - 1);
            var chosen = n.Days[k];
            bool now = k == 0;
            b.T(now ? "近七天" : DateTime.Today.AddDays(-k).ToString("M月d日"), 20, 181, 13.1, S.Ink, 1);
            if (!now && chosen != null)
                b.R("↑ " + Traffic.Bytes(chosen.Up) + "    ↓ " + Traffic.Bytes(chosen.Down), 338, 181, 12, S.Muted);
            else
                b.R("点柱形看当天明细", 338, 181, 11.8, S.Muted);
            double peak = Math.Max(1L, n.Days.Where(v => v != null).Max(v => v.Sum()));
            for (int i = 0; i < n.Days.Count; i++)
            {
                int day = i;
                double x = 316 - i * 45.4, y = 285;
                var a = n.Days[i];
                string id = "d" + i;
                if (k == i || Hot(id))
                    b.Box(x - 21, 199, 42, 110, 8, S.Wash);
                if (a != null)
                {
                    double up = a.Up / peak * 64, down = a.Down / peak * 64;
                    if (a.Up > 0)
                        up = Math.Max(2, up);
                    if (a.Down > 0)
                        down = Math.Max(2, down);
                    b.Box(x - 9, y - up, 18, up, 1.8, S.Gold);
                    b.Box(x - 9, y - up - down - (up > 0 ? 1 : 0), 18, down, 1.8, S.Blue);
                    b.C(ShortFlow(a.Sum()), x, y - up - down - 11, 10.6, k == i ? S.Ink : S.Muted, 1, 42);
                }
                else
                    b.C("—", x, 255, 12, S.Muted);
                b.C(i == 0 ? "今天" : DateTime.Today.AddDays(-i).ToString("M/d"), x, 298, 11.3, k == i ? S.Accent : S.Muted);
                Add(id, a == null ? "缺少统计" : Traffic.Bytes(a.Sum()), x - 22, 198, 44, 114, () =>
                {
                    selectedDay = day;
                    InvalidateVisual();
                });
            }

            b.C("Windows 按代理进程统计，更新可能延迟", 180, 326, 11.7, S.Muted);
            b.C("按本地自然日汇总，与服务商账单可能有差异", 180, 344, 11.7, S.Muted);
        }

        int selectedDay;
        static string ShortFlow(long n)
        {
            if (n == 0)
                return "0";
            if (n < 1048576)
                return "<1M";
            return n < 1073741824 ? (n / 1048576.0).ToString("0") + "M" : (n / 1073741824.0).ToString("0.#") + "G";
        }

        void Pair(PenBox b, double y, string a, string v, string col = null)
        {
            b.T(a, 21, y, 13.3, S.Muted);
            b.R(v, 338, y, 13.5, col ?? S.Ink, 1, 217);
        }

        void PcView(PenBox b)
        {
            var m = L.Pc;
            Header(b, "电脑性能", m.CpuName, false, false);
            b.T("CPU 占用", 20, 74, 13, S.Muted);
            b.T(Pct(m.Cpu), 19, 102, 25.5, CpuColor(), 1);
            b.T(TempTitle(), 139, 74, 13, S.Muted);
            b.T(Thermal(), 138, 102, 23, ThermColor(), 1);
            b.T("内存占用", 258, 74, 13, S.Muted);
            b.T(Pct(m.Ram), 257, 102, 23, S.Ink, 1);
            b.Box(17, 130, 326, 71, 12, S.Wash);
            for (int i = 0; i < 3; i++)
                b.Seg(26, 144 + 22 * i, 333, 144 + 22 * i, S.Line, .7);
            b.Trend(m.Loads, 26, 142, 307, 47, S.Accent, 100);
            b.T("CPU 走势", 20, 217, 12, S.Muted);
            b.R("最近 " + m.Loads.Count + " 次采样", 338, 217, 12, S.Muted);
            string charge = m.Battery < 0 ? "" : (m.Charging ? "已接电源  " : "电池  ") + m.Battery + "%";
            Pair(b, 244, "已用内存", m.Used.ToString("0.0") + " / " + m.Total.ToString("0.0") + " GB");
            b.Bar(21, 258, 318, 4, m.Ram * .01, S.Blue, S.Line);
            b.T("开机 " + m.Uptime, 20, 282, 12.7, S.Ink, 0, 166);
            b.R(charge, 339, 282, 12.7, S.Ink);
            var disks = m.Disk.OrderByDescending(x => Environment.SystemDirectory.StartsWith(x.Key + ":", StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.Key).Take(2).ToList();
            if (disks.Count > 0)
                b.T(disks[0].Key + " 盘  " + disks[0].Value, 20, 307, 12.4, S.Ink, 0, 160);
            if (disks.Count > 1)
                b.R(disks[1].Key + " 盘  " + disks[1].Value, 338, 307, 12.4, S.Ink, 0, 160);
            b.C(ThermalHint(), 180, 339, 11.7, S.Muted, 0, 326);
        }
    }
}
