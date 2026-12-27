using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Globalization;
using System.Windows.Media;

namespace QingChuang
{
    sealed partial class Board
    {
        Page kind = Page.Quota;
        DateTime focusDate = DateTime.Today, monthPage = DateTime.Today;
        int unit, mode, limit = 10080, listAt, listMax, detailsAt, detailsMax, stamp = -1;
        string selectedApp = "";
        bool condensed;
        DateTime heldToday = DateTime.Today;
        bool follow = true;
        readonly Dictionary<string, Report> reports = new Dictionary<string, Report>();
        void MoreBar(PenBox b)
        {
            if (Current == Page.Weather)
            {
                Pill(b, "life", "分时预报 · 出行", 17, 414, 184, 32, () => OpenLife(0), true);
                Pill(b, "walk", L.Rest.Visible ? L.Rest.Short : "专注与休息", 208, 414, 135, 32, () => OpenLife(3));
                return;
            }

            string text = Current == Page.Quota ? "历史记录    ·    日 / 周 / 月" : Current == Page.Pc ? "软件占用排行    ·    历史统计" : (selectedDay == 0 ? "今日" : DateTime.Today.AddDays(-selectedDay).ToString("M月d日")) + "软件流量明细";
            Pill(b, "history", text, 17, 362, 326, 33, () => OpenStats(Current), true);
            b.Glyph("next", 324, 379, 14, S.Body, 1.9);
        }

        public void OpenStats(Page p)
        {
            kind = p;
            unit = mode = listAt = detailsAt = 0;
            selectedApp = "";
            condensed = false;
            if (p == Page.Traffic)
                mode = 1;
            focusDate = DateTime.Today.AddDays(p == Page.Traffic && Current == Page.Traffic ? -selectedDay : 0);
            heldToday = DateTime.Today;
            follow = focusDate == heldToday;
            var w = L.Book.Windows();
            limit = L.QuotaData != null && L.QuotaData.Slots.Any(t => t.Minutes == 10080) ? 10080 : L.QuotaData != null && L.QuotaData.Valid() ? L.QuotaData.Slots[0].Minutes : w.Length > 0 ? w[0] : 10080;
            reports.Clear();
            Go(Page.History);
        }

        Report Read(DateTime d, int u)
        {
            int version = L.Book.Version;
            if (stamp != version || reports.Count > 85)
            {
                stamp = version;
                reports.Clear();
            }

            var date = Ledger.Start(d, u);
            string key = (int)kind + "-" + date.Ticks + "-" + u + "-" + limit;
            Report item;
            if (!reports.TryGetValue(key, out item))
                reports[key] = item = L.Book.Query(date, u, (int)kind, limit);
            return item;
        }

        public static string Pretty(double x)
        {
            return x.ToString("0.#");
        }

        static string Cover(double seconds)
        {
            if (seconds < 1)
                return seconds > 0 ? "不足 1 秒" : "0 秒";
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1)
                return ((long)t.TotalHours) + " 小时 " + t.Minutes + " 分";
            return t.TotalMinutes >= 1 ? t.Minutes + " 分 " + t.Seconds + " 秒" : t.Seconds + " 秒";
        }

        static string Mem(double mb)
        {
            return Traffic.Bytes((long)(mb * 1048576));
        }

        static string ValPct(double p)
        {
            return p > 0 && p < .1 ? "<0.1%" : Pretty(p) + "%";
        }

        string Heading()
        {
            return kind == Page.Quota ? "额度历史" : kind == Page.Pc ? "性能历史" : "流量明细";
        }

        string Label(DateTime d, int u)
        {
            var v = Ledger.Start(d, u);
            var end = Ledger.Move(v, u, 1).AddDays(-1);
            if (u == 2)
                return v.ToString("yyyy 年 M 月");
            if (u == 1)
                return v.ToString("yyyy · M/d") + " – " + end.ToString(v.Year == end.Year ? "M/d" : "yy/M/d");
            return v.ToString("yyyy 年 M 月 d 日") + "  " + Clock.Week(v);
        }

        string SlotName()
        {
            return new WindowLimit
            {
                Minutes = limit
            }.Label();
        }

        void SelectDate(DateTime d, int u)
        {
            var today = DateTime.Today;
            var min = Ledger.Cut(today);
            focusDate = d < min ? min : d > today ? today : d;
            follow = focusDate == today;
            heldToday = today;
            unit = u;
            listAt = detailsAt = 0;
            InvalidateVisual();
        }

        bool Can(DateTime d, int u)
        {
            return d <= DateTime.Today && Ledger.Move(Ledger.Start(d, u), u, 1) > Ledger.Cut(DateTime.Today);
        }

        void ShiftDate(int delta)
        {
            int u = Current == Page.Calendar ? 2 : unit;
            var d = Ledger.Move(Ledger.Start(Current == Page.Calendar ? monthPage : focusDate, u), u, delta);
            if (!Can(d, u))
                return;
            if (Current == Page.Calendar)
                monthPage = d;
            else
                SelectDate(d, u);
            InvalidateVisual();
        }

        void StatsWheel(int delta, double y)
        {
            if (Current == Page.Detail && kind == Page.Quota)
                detailsAt = Math.Max(0, Math.Min(detailsMax, detailsAt + delta));
            else if (Current == Page.History && kind != Page.Quota && y >= 228 && !condensed)
                listAt = Math.Max(0, Math.Min(listMax, listAt + delta));
            else if (Current != Page.Detail)
                ShiftDate(delta);
            else
                SelectDate(Ledger.Move(Ledger.Start(focusDate, unit), unit, delta), unit);
        }

        void ChooseDateBar(PenBox b, bool calendar)
        {
            double y = calendar ? 78 : 109;
            int u = calendar ? 2 : unit;
            var d = Ledger.Start(calendar ? monthPage : focusDate, u);
            if (Can(Ledger.Move(d, u, -1), u))
                Icon(b, "older", "上一" + (u == 2 ? "个月" : u == 1 ? "周" : "天"), "prev", 32, y, 15, S.Ink, () => ShiftDate(-1), 32);
            if (Can(Ledger.Move(d, u, 1), u))
                Icon(b, "newer", "下一" + (u == 2 ? "个月" : u == 1 ? "周" : "天"), "next", 328, y, 15, S.Ink, () => ShiftDate(1), 32);
            else
                b.Glyph("next", 328, y, 15, S.Line);
            if (calendar)
            {
                b.C(Label(d, 2), 180, y, 16, S.Ink, 1);
                return;
            }

            b.C(Label(d, u), 172, y, 14, Hot("dates") ? S.Accent : S.Ink, 1, 222);
            b.Glyph("fold", 286, y, 12, S.Accent);
            Add("dates", "点开日历，跳到指定日期", 53, y - 17, 254, 34, () =>
            {
                monthPage = Ledger.Start(focusDate, 2);
                Go(Page.Calendar);
            });
        }

        void HistoryView(PenBox b)
        {
            if (heldToday != DateTime.Today)
            {
                if (follow)
                    SelectDate(DateTime.Today, unit);
                heldToday = DateTime.Today;
                reports.Clear();
            }

            bool quota = kind == Page.Quota;
            string info = L.Book.Issue ? "记录可能不全" : !L.Book.Ready ? "读取记录中" : quota ? "近一年 · 本机时间" : "";
            Header(b, Heading(), quota ? info : "", false, L.Book.Issue);
            if (!quota)
            {
                if (info != "")
                    b.R(info, 211, 25, 11.3, L.Book.Issue ? S.Warn : S.Muted, 1, 86);
                Pill(b, "compact", condensed ? "展开明细" : "迷你", 225, 11, 78, 27, () =>
                {
                    condensed = !condensed;
                    Host.Resize(false);
                    InvalidateVisual();
                });
            }

            for (int i = 0; i < 3; i++)
            {
                int j = i;
                Pill(b, "unit" + i, new[] { "按天", "按周", "按月" }[i], 16 + i * 77, 58, 71, 29, () => SelectDate(focusDate, j), i == unit);
            }

            Pill(b, "today", unit == 0 ? "今天" : unit == 1 ? "本周" : "本月", 257, 58, 87, 29, () => SelectDate(DateTime.Today, unit));
            ChooseDateBar(b, false);
            var report = Read(focusDate, unit);
            if (quota)
                QuotaHistory(b, report);
            else
                SoftwareHistory(b, report);
        }

        bool Has(Report r)
        {
            if (kind == Page.Quota || kind == Page.Pc)
                return r.Days > 0;
            return r.AllDays > 0;
        }

        void CalendarView(PenBox b)
        {
            Header(b, "选择日期", kind == Page.Quota ? SlotName() : kind == Page.Pc ? "按采样日期" : "按统计日期", false, false);
            ChooseDateBar(b, true);
            int start = ((int)monthPage.DayOfWeek + 6) % 7;
            for (int i = 0; i < 7; i++)
                b.C("一二三四五六日"[i].ToString(), 39 + i * 47, 115, 12.5, i >= 5 ? S.Gold : S.Muted, 1);
            for (int i = 0; i < DateTime.DaysInMonth(monthPage.Year, monthPage.Month); i++)
            {
                DateTime date = monthPage.AddDays(i);
                int ix = i + start;
                double x = 39 + (ix % 7) * 47, y = 149 + (ix / 7) * 38;
                string id = "cal" + date.Day;
                bool ok = Can(date, 0);
                bool on = Ledger.Start(date, unit) == Ledger.Start(focusDate, unit);
                if (on || Hot(id))
                    b.Box(x - 20, y - 16, 40, 34, 9, on ? S.Accent : S.Wash);
                b.C((i + 1).ToString(), x, y - 1, 14, on ? S.Body : ok ? S.Ink : S.Line, 1);
                if (!ok)
                    continue;
                bool has = Has(Read(date, 0));
                if (has)
                    b.Orb(x, y + 11, 2, 2, on ? S.Body : S.Accent);
                Add(id, date.ToString("yyyy年M月d日") + (has ? " 有记录" : " 无明细"), x - 22, y - 18, 44, 37, () =>
                {
                    SelectDate(date, unit);
                    Go(Page.History);
                });
            }

            b.Orb(38, 368, 2.4, 2.4, S.Accent);
            b.T("有记录", 48, 368, 12, S.Muted);
            b.R("仅显示最近一年", 338, 368, 12, S.Muted);
            Pill(b, "first", "最早记录", 17, 394, 154, 33, () =>
            {
                SelectDate(L.Book.First((int)kind, mode, limit), unit);
                Go(Page.History);
            });
            Pill(b, "now", "回到今天", 179, 394, 164, 33, () =>
            {
                SelectDate(DateTime.Today, unit);
                Go(Page.History);
            }, true);
        }

        string DateTick(DateTime d, int u)
        {
            return d.ToString(u == 2 ? "M月" : "M/d");
        }

        // No segments span a missing date, zero stays distinct from a missing observation.
        void TrendPanel(PenBox b, double top, Func<Report, double?> number, Func<double, string> display, string caption, int fixedMax = 0)
        {
            int u = unit;
            DateTime end = Ledger.Start(focusDate, u);
            var values = new List<double?>();
            var dates = new List<DateTime>();
            for (int i = 6; i >= 0; i--)
            {
                var d = Ledger.Move(end, u, -i);
                dates.Add(d);
                values.Add(Can(d, u) ? number(Read(d, u)) : null);
            }

            b.T(caption, 19, top, 13.4, S.Ink, 1, 193);
            b.R(u == 1 ? "横轴为周一日期" : "点数值查看该期", 340, top, 11.5, S.Muted);
            double max = Math.Max(1, Math.Max(fixedMax, values.Max() ?? 1));
            double baseY = top + 99;
            double low = baseY - 52;
            for (int i = 0; i < 3; i++)
                b.Seg(19, low + i * 26, 340, low + i * 26, S.Line, .7);
            double lastX = 0, lastY = 0;
            for (int i = 0; i < 7; i++)
            {
                double x = 40 + 46.6 * i;
                var d = dates[i];
                var v = values[i];
                string id = "point" + i;
                if (i == 6 || Hot(id))
                    b.Box(x - 22, top + 19, 44, 113, 9, "21" + S.Accent);
                if (v.HasValue)
                {
                    double y = baseY - 52 * v.Value / max;
                    if (lastX > 0)
                        b.Seg(lastX, lastY, x, y, S.Accent, 2);
                    lastX = x;
                    lastY = y;
                }
                else
                    lastX = 0;
            }

            for (int i = 0; i < 7; i++)
            {
                double x = 40 + 46.6 * i;
                var d = dates[i];
                var v = values[i];
                string id = "point" + i;
                double y = v.HasValue ? baseY - 52 * v.Value / max : baseY - 26;
                if (v.HasValue)
                {
                    b.Orb(x, y, 5.3, 5.3, S.Body);
                    b.Orb(x, y, 3.8, 3.8, i == 6 ? S.Gold : S.Accent);
                    b.C(display(v.Value), x, y - 15, 11.6, i == 6 ? S.Accent : S.Ink, 1, 45);
                }
                else
                    b.C("—", x, y, 13, S.Muted);
                b.C(DateTick(d, u), x, baseY + 19, 11.3, i == 6 ? S.Accent : S.Muted, i == 6 ? 1 : 0, 44);
                if (Can(d, u))
                    Add(id, Label(d, u) + (v.HasValue ? "  " + display(v.Value) : "  无记录"), x - 22, top + 16, 44, 120, () =>
                    {
                        SelectDate(d, u);
                        if (Current == Page.Detail)
                            detailsAt = 0;
                    });
            }
        }

        void QuotaHistory(PenBox b, Report r)
        {
            var a = r.Quota;
            bool valid = a.Count > 0;
            var options = L.Book.Windows();
            b.Box(16, 134, 328, 84, 14, S.Wash);
            b.T(unit == 0 ? "当天用量估算" : unit == 1 ? "本周用量估算" : "当月用量估算", 29, 155, 12.5, S.Muted);
            b.T(valid ? Pretty(a.Total) + " 个百分点" : "无记录", 28, 187, 21.5, valid ? S.Accent : S.Muted, 1, 184);
            if (options.Length >= 2)
            {
                Pill(b, "cycle", SlotName() + " ▾", 211, 145, 120, 29, () =>
                {
                    limit = options[(Array.IndexOf(options, limit) + 1) % options.Length];
                    reports.Clear();
                    InvalidateVisual();
                });
            }
            else
                b.R(SlotName(), 330, 156, 13, S.Ink, 1);
            b.R(unit == 0 ? (valid ? (a.Cycles > 0 ? "换周期 " + a.Cycles + " 次" : "已记录") : "暂无读数") : "有读数 " + r.Days + " 天", 330, 190, 12, S.Muted);
            TrendPanel(b, 239, x => x.Quota.Count > 0 ? (double? )x.Quota.Total : null, Pretty, unit == 0 ? "近七天 · 百分点" : unit == 1 ? "近七周 · 百分点" : "近七个月 · 百分点");
            b.T(valid ? "最后读数  " + Clock.Local(a.Last.At).ToString("M/d HH:mm") : "这段时间未采到额度", 20, 393, 12.6, S.Muted);
            if (valid)
                b.R("已用 " + Pretty(a.Last.Used) + "% · 剩余 " + Pretty(100 - a.Last.Used) + "%", 339, 393, 12.6, S.Ink, 1, 173);
            b.T(unit == 0 ? "按已观察到的增量累加，重置分开算。" : "每期 100 点，跨周期合计可能超过 100。", 20, 417, 12, S.Muted);
            b.T("缺测显示 —，小于显示精度的消耗可能记为 0。", 20, 437, 12, S.Muted);
            Pill(b, "changes", "查看用量变化与重置记录", 17, 455, 326, 33, () =>
            {
                detailsAt = 0;
                Go(Page.Detail);
            }, true);
        }

        void Pager(PenBox b, int n, int pageSize, bool details, double y)
        {
            int val = details ? detailsAt : listAt;
            int last = Math.Max(0, (n - 1) / pageSize);
            if (details)
                detailsMax = last;
            else
                listMax = last;
            if (val > last)
            {
                val = last;
                if (details)
                    detailsAt = last;
                else
                    listAt = last;
            }

            if (val > 0)
                Icon(b, "prevPage", "上一页", "prev", 91, y, 15, S.Accent, () =>
                {
                    if (details)
                        detailsAt--;
                    else
                        listAt--;
                    InvalidateVisual();
                }, 30);
            b.C(n == 0 ? "暂无明细" : (val + 1) + " / " + (last + 1) + " 页" + "  ·  " + n + (details ? " 条" : " 项"), 180, y, 12, S.Muted, 0, 144);
            if (val < last)
                Icon(b, "nextPage", "下一页", "next", 269, y, 15, S.Accent, () =>
                {
                    if (details)
                        detailsAt++;
                    else
                        listAt++;
                    InvalidateVisual();
                }, 30);
        }

        void QuotaSteps(PenBox b, Report r)
        {
            var a = r.Quota;
            Header(b, "用量变化", SlotName(), false, false);
            b.T(Label(r.From, unit), 20, 73, 14, S.Ink, 1, 215);
            b.R(a.Count > 0 ? Pretty(a.Total) + " 个百分点" : "未记录", 339, 73, 14, S.Accent, 1, 121);
            b.Box(16, 96, 328, 57, 12, S.Wash);
            if (a.First != null)
            {
                b.T("首条  " + Clock.Local(a.First.At).ToString("M/d HH:mm") + "    已用 " + Pretty(a.First.Used) + "%", 29, 113, 12.5, S.Ink);
                b.T("末条  " + Clock.Local(a.Last.At).ToString("M/d HH:mm") + "    已用 " + Pretty(a.Last.Used) + "%", 29, 135, 12.5, S.Ink);
                b.R("换周期 " + a.Cycles + " 次", 331, 124, 11.8, S.Muted, 0, 94);
            }
            else
                b.C("这一时段没有有效快照", 180, 124, 14, S.Muted);
            var rows = a.Steps.AsEnumerable().Reverse().ToArray();
            b.T("时间", 20, 175, 12, S.Muted);
            b.T("周期内已用", 126, 175, 12, S.Muted);
            b.R("增加", 338, 175, 12, S.Muted);
            if (rows.Length == 0)
                b.C(a.Count == 0 ? "可返回查看其他日期" : "已记录的读数里没有变化", 180, 272, 14, S.Muted);
            Pager(b, rows.Length, 7, true, 408);
            int i = 0;
            foreach (var s in rows.Skip(detailsAt * 7).Take(7))
            {
                double y = 204 + i++ * 28.5;
                b.T(Clock.Local(s.At).ToString("M/d HH:mm"), 20, y, 12.4, S.Ink);
                b.T(s.Description(), 115, y, 12.2, s.NewCycle ? S.Gold : S.Ink, 0, 158);
                b.R(s.NewCycle && s.Amount == 0 ? "换周期" : "+" + Pretty(s.Amount), 338, y, 12.6, s.NewCycle ? S.Gold : S.Accent, 1);
            }

            b.C("增量按百分点计算，每个周期最多计 100 点。", 180, 437, 11.7, S.Muted);
            b.C("首次读数作基线，长时间离线可能少计。", 180, 456, 11.7, S.Muted);
        }
    }
}
