using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QingChuang
{
    sealed partial class Board
    {
        int flowSort;
        void Drill(string name)
        {
            selectedApp = name;
            detailsAt = 0;
            Go(Page.Detail);
        }

        void Mode(int value)
        {
            mode = value;
            listAt = 0;
            InvalidateVisual();
        }

        string NetCaption(Report r)
        {
            return "Windows 按应用计，含直连及代理出口";
        }

        static string SlimTime(double seconds)
        {
            if (seconds < 60)
                return seconds < 1 && seconds > 0 ? "<1 秒" : Math.Floor(seconds) + " 秒";
            return seconds < 3600 ? Math.Floor(seconds / 60) + " 分" : (seconds / 3600).ToString("0.#") + " 小时";
        }

        double Rank(ProcessUse p, LoadBin all)
        {
            return mode == 0 ? p.Average(all.Seconds) : p.High;
        }

        long NetRank(Flow f)
        {
            return flowSort == 1 ? f.Up : flowSort == 2 ? f.Down : f.Sum();
        }

        string PName(string name)
        {
            return name == "Codex / ChatGPT" ? "Codex / ChatGPT" : name;
        }

        void SoftwareHistory(PenBox b, Report r)
        {
            bool cpu = kind == Page.Pc;
            bool valid = Has(r);
            var a = r.Load.All;
            var app = r.Win;
            Flow net = r.Internet;
            var applications = app.Where(x => x.Value.Sum() > 0).OrderByDescending(x => NetRank(x.Value)).ThenBy(x => x.Key).ToList();
            var loads = r.Load.Apps.Where(x => x.Value.Seen > 0).OrderByDescending(x => Rank(x.Value, a)).ThenBy(x => x.Key).ToList();
            int total = cpu ? loads.Count : applications.Count;
            string lab = cpu ? (mode == 0 ? "平均 CPU" : "平均内存") : ("全机联网");
            string value = cpu ? (valid ? ValPct(a.Average(mode == 1)) : "未采样") : (valid ? Traffic.Bytes(net.Sum()) : "无记录");
            string second = cpu ? "峰值 " + (valid ? ValPct(mode == 0 ? a.Peak : a.High) : "—") : r.AllDays + " 天有统计";
            if (cpu)
            {
                Pill(b, "mode0", "CPU 占用", 16, 132, 161, 28, () => Mode(0), mode == 0);
                Pill(b, "mode1", "内存占用", 183, 132, 161, 28, () => Mode(1), mode == 1);
            }
            else
                b.C("按应用统计 · 全机联网", 180, 146, 13, S.Muted);
            if (condensed)
            {
                b.T(lab + "  " + value, 19, 182, 14.4, S.Ink, 1, 199);
                b.R(second, 340, 182, 12.5, S.Muted, 0, 124);
            }
            else
            {
                b.Box(16, 171, 328, 66, 12, S.Wash);
                b.T(lab, 29, 188, 12, S.Muted);
                b.T(value, 28, 214, 21, S.Accent, 1, 151);
                b.R(second, 327, 189, 12.3, S.Ink, 1, 164);
                b.R(cpu ? "采样 " + SlimTime(a.Seconds) : valid ? "↑ " + Traffic.Bytes(net.Up) + "  ↓ " + Traffic.Bytes(net.Down) : "暂无软件读数", 327, 214, 12, S.Muted, 0, 175);
                b.Glyph("next", 336, 202, 10, S.Accent);
                Add("totalTrend", "查看总量走势与统计范围", 16, 171, 328, 66, () => Drill(""));
                b.T(cpu ? "软件" : "软件 · " + new[] { "按总量", "按上传", "按下载" }[flowSort], 20, 259, 12, S.Muted);
                if (cpu)
                {
                    b.R(mode == 0 ? "平均 CPU" : "峰值内存", 248, 259, 12, S.Muted);
                    b.R(mode == 0 ? "峰值" : "运行均值", 329, 259, 12, S.Muted);
                }
                else
                {
                    Add("byTotal", "按总量从高到低", 12, 243, 133, 30, () =>
                    {
                        flowSort = 0;
                        listAt = 0;
                        InvalidateVisual();
                    });
                    b.R("上传" + (flowSort == 1 ? " ↓" : ""), 240, 259, 12, flowSort == 1 ? S.Accent : S.Muted, 1);
                    b.R("下载" + (flowSort == 2 ? " ↓" : ""), 327, 259, 12, flowSort == 2 ? S.Accent : S.Muted, 1);
                    Add("byUp", "按上传量从高到低", 155, 243, 89, 30, () =>
                    {
                        flowSort = 1;
                        listAt = 0;
                        InvalidateVisual();
                    });
                    Add("byDown", "按下载量从高到低", 246, 243, 97, 30, () =>
                    {
                        flowSort = 2;
                        listAt = 0;
                        InvalidateVisual();
                    });
                }

                Pager(b, total, 5, false, 439);
            }

            int from = condensed ? 0 : listAt * 5;
            int rows = condensed ? 3 : 5;
            if (total == 0)
            {
                string line = !L.Book.Ready ? "正在载入本机记录" : cpu ? (focusDate == DateTime.Today ? "等待连续两次性能采样" : "当天未采集性能数据") : "Windows 未返回软件用量";
                b.C(line, 180, condensed ? 226 : 326, 13.2, S.Muted, 0, 325);
            }

            double peak = total == 0 ? 1 : cpu ? Math.Max(.000001, Rank(loads[0].Value, a)) : Math.Max(1L, NetRank(applications[0].Value));
            for (int i = 0; i < rows && i + from < total; i++)
            {
                int idx = i + from;
                double y = (condensed ? 208 : 286) + i * (condensed ? 31 : 30);
                string name = cpu ? loads[idx].Key : applications[idx].Key;
                var p = cpu ? loads[idx].Value : null;
                var f = cpu ? null : applications[idx].Value;
                string v1 = cpu ? mode == 0 ? ValPct(p.Average(a.Seconds)) : Mem(p.High) : Traffic.Bytes(f.Up);
                string v2 = cpu ? mode == 0 ? ValPct(p.Peak) : Mem(p.Mem / p.Seen) : Traffic.Bytes(f.Down);
                string key = "app" + i;
                if (Hot(key))
                    b.Box(13, y - 13, 334, 28, 7, S.Wash);
                double portion = (cpu ? Rank(p, a) : NetRank(f)) / peak;
                b.T(PName(name), 20, y, 12.7, S.Ink, idx < 3 ? 1 : 0, 145);
                b.Bar(20, y + 10, 118, 2.1, portion, cpu ? S.Accent : S.Blue, S.Line);
                if (condensed)
                {
                    b.R(cpu ? v1 : Traffic.Bytes(f.Sum()), 322, y, 12.7, S.Accent, 1, 148);
                }
                else
                {
                    b.R(v1, cpu ? 248 : 240, y, 12.6, cpu ? S.Accent : S.Gold, 1, cpu ? 82 : 75);
                    b.R(v2, 327, y, 12.6, cpu ? S.Ink : S.Blue, 0, 78);
                }

                b.Glyph("next", 338, y, 10, S.Muted);
                Add(key, name + (cpu ? "  详情" : "  合计 " + Traffic.Bytes(f.Sum())), 14, y - 13, 330, 28, () => Drill(name));
            }

            if (condensed)
                return;
            b.C(cpu ? "按程序名合并。点击软件看趋势和累计占用。" : NetCaption(r), 180, 466, 11.8, S.Muted, 0, 327);
            b.C(cpu ? "采样时长只计开机并运行晴窗的时间。" : "全机联网量包含代理进程，请勿重复相加。", 180, 485, 11.5, S.Muted, 0, 332);
        }

        double? Series(Report r)
        {
            if (!Has(r))
                return null;
            if (kind == Page.Pc)
            {
                if (selectedApp == "")
                    return r.Load.All.Average(mode == 1);
                ProcessUse p;
                if (!r.Load.Apps.TryGetValue(selectedApp, out p))
                    return null;
                return Rank(p, r.Load.All);
            }

            if (selectedApp == "")
                return (r.Internet).Sum();
            Flow f;
            if (!(r.Win).TryGetValue(selectedApp, out f))
                return null;
            return f.Sum();
        }

        void DrillView(PenBox b)
        {
            var r = Read(focusDate, unit);
            if (kind == Page.Quota)
            {
                QuotaSteps(b, r);
                return;
            }

            bool cpu = kind == Page.Pc;
            bool whole = selectedApp == "";
            var a = r.Load.All;
            double? amount = Series(r);
            string h = whole ? (cpu ? "整机性能" : "全机联网") : selectedApp;
            Header(b, h, cpu ? mode == 0 ? "CPU" : "内存" : "全机联网", false, false);
            if (Can(Ledger.Move(r.From, unit, -1), unit))
                Icon(b, "older", "上一期", "prev", 32, 74, 15, S.Ink, () => ShiftDate(-1), 32);
            b.C(Label(focusDate, unit), 180, 74, 14, S.Ink, 1);
            if (Can(Ledger.Move(r.From, unit, 1), unit))
                Icon(b, "newer", "下一期", "next", 328, 74, 15, S.Ink, () => ShiftDate(1), 32);
            bool memory = cpu && mode == 1 && !whole;
            b.Box(16, 98, 328, 86, 13, S.Wash);
            string metric = cpu ? memory ? "内存峰值" : mode == 1 ? "平均内存" : "平均 CPU" : whole && mode == 0 ? "各软件合计" : "上传与下载合计";
            b.T(metric, 29, 119, 12, S.Muted);
            b.T(!amount.HasValue ? "未记录" : cpu ? memory ? Mem(amount.Value) : ValPct(amount.Value) : Traffic.Bytes((long)amount.Value), 28, 150, 22, S.Accent, 1, 158);
            var app = r.Win;
            Flow f = r.Internet;
            ProcessUse p = null;
            if (!whole)
            {
                if (cpu)
                    r.Load.Apps.TryGetValue(selectedApp, out p);
                else
                    app.TryGetValue(selectedApp, out f);
            }

            if (amount.HasValue)
            {
                if (cpu)
                {
                    b.R(whole ? "峰值 " + ValPct(mode == 0 ? a.Peak : a.High) : mode == 0 ? "峰值 " + ValPct(p.Peak) : "运行均值 " + Mem(p.Mem / p.Seen), 330, 123, 12.2, S.Ink, 1, 143);
                    b.R("采样 " + SlimTime(whole ? a.Seconds : p.Seen), 330, 153, 12.1, S.Muted, 0, 145);
                }
                else
                {
                    b.R("上传  " + Traffic.Bytes(f.Up), 330, 123, 13, S.Gold, 1, 145);
                    b.R("下载  " + Traffic.Bytes(f.Down), 330, 153, 13, S.Blue, 1, 145);
                }
            }

            TrendPanel(b, 205, Series, z => cpu ? memory ? ShortFlow((long)(z * 1048576)) : ValPct(z) : ShortFlow((long)z), metric + "走势");
            if (cpu)
            {
                if (whole)
                {
                    Pair(b, 360, "平均 CPU / 内存", amount.HasValue ? ValPct(a.Average(false)) + " / " + ValPct(a.Average(true)) : "—");
                    Pair(b, 386, "平均 / 最高温度", a.TSeconds > 0 ? Deg(a.Therm / a.TSeconds) + " / " + Deg(a.MaxT) : "—");
                    if (unit == 0 && r.Load.Hours.Count > 0)
                    {
                        var top = r.Load.Hours.OrderByDescending(x => x.Value.Average(mode == 1)).First();
                        int hour;
                        if (int.TryParse(top.Key, out hour))
                            Pair(b, 412, "最高均值时段", top.Key + ":00 – " + (hour + 1).ToString("00") + ":00 · " + ValPct(top.Value.Average(mode == 1)));
                    }
                    else
                        Pair(b, 412, "记录天数", r.Days + " 天");
                }
                else
                {
                    Pair(b, 360, "累计 CPU 时间", p == null ? "—" : Cover(p.Raw));
                    Pair(b, 386, "运行平均 / 峰值内存", p == null ? "—" : Mem(p.Mem / p.Seen) + " / " + Mem(p.High));
                    Pair(b, 412, "最后采到", p == null ? "—" : Clock.Local(p.Last).ToString("M月d日 HH:mm"));
                }

                b.C("按约 10 秒间隔采样，短时进程和受保护进程可能漏记。", 180, 441, 11.4, S.Muted, 0, 333);
                b.C(whole ? "温度为本机传感器读数。" : "CPU 均值按整段观测时间计算，内存按工作集相加。", 180, 459, 11.4, S.Muted, 0, 334);
            }
            else
            {
                var total = r.Internet;
                Pair(b, 360, whole ? "明细覆盖" : "占联网总量", whole ? (r.AllDays) + " 天" : f == null || total.Sum() == 0 ? "—" : ValPct(100.0 * f.Sum() / total.Sum()));
                Pair(b, 386, "全机合计", r.AllDays == 0 ? "—" : Traffic.Bytes(total.Sum()));
                Pair(b, 412, "联网软件数", app.Count(x => x.Value.Sum() > 0) + " 项");
                b.C(selectedApp == "Codex / ChatGPT" ? "Codex 与 ChatGPT 共享的桌面进程合并显示。" : "按 Windows 记录的联网程序统计。", 180, 441, 11.6, S.Muted, 0, 331);
                b.C("走本机代理的部分可能只记到代理程序名下。", 180, 459, 11.6, S.Muted, 0, 331);
            }
        }
    }
}
