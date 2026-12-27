using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;

namespace QingChuang
{
    sealed partial class Board
    {
        CodexWatch Tracker
        {
            get
            {
                return Host.Watch;
            }
        }

        const int PerRow = 6, PerPage = 12;
        const double FacePitch = 60;
        public double FaceHeight
        {
            get
            {
                int n = Tracker.List.Count;
                return n == 0 ? 52 : n <= 3 ? 65 : n <= PerRow ? 96 : 156;
            }
        }

        // Keep icons, captions, hover areas and double-clicks on the same grid.
        internal static double FaceWidth(int count)
        {
            if (count <= 3)
                return count == 3 ? 68 : 74;
            return 344.0 / Math.Min(count, PerRow);
        }

        internal static double FaceX(int j, int n)
        {
            return 8 + ((j % PerRow) + .5) * FaceWidth(n);
        }

        internal static double LabelSize(string label, int n)
        {
            double preferred = label.Length >= 5 ? 11.8 : 12.5;
            return Math.Min(preferred, (FaceWidth(n) - 6.5) / Math.Max(1, label.Length));
        }

        int facePage, detailPage;
        string firstFace = "", pendingFace = "", pressedFace = "";
        int firstAt;
        void ResetFacePress()
        {
            firstFace = pressedFace = pendingFace = "";
        }

        internal void FaceDown(string id, int count, int now)
        {
            pendingFace = "";
            pressedFace = "";
            if (count == 2 && id == firstFace && unchecked((uint)(now - firstAt)) <= System.Windows.Forms.SystemInformation.DoubleClickTime)
            {
                pendingFace = id;
                firstFace = "";
            }
            else
            {
                firstFace = "";
                if (count == 1)
                {
                    pressedFace = id;
                    firstAt = now;
                }
            }
        }

        internal void FaceClick(string id)
        {
            if (id == pendingFace)
            {
                ResetFacePress();
                Tracker.Open(id.Substring(5));
                return;
            }

            if (id == pressedFace)
            {
                firstFace = id;
                pressedFace = "";
            }
            else
                ResetFacePress();
        }

        readonly DrawingGroup faceArt = new DrawingGroup();
        int tick;
        int LastMain
        {
            get
            {
                return Math.Max(0, (Tracker.List.Count - 1) / PerPage);
            }
        }

        readonly HashSet<string> shownAlerts = new HashSet<string>();
        public void UpdateTasks()
        {
            var alerts = Tracker.List.Where(a => CodexWatch.Priority(a) < 2).Select(a => a.Id + "/" + a.State).ToArray();
            if ((facePage != 0 || detailPage != 0) && alerts.Any(x => !shownAlerts.Contains(x)))
            {
                facePage = detailPage = 0;
                ResetFacePress();
            }

            shownAlerts.Clear();
            shownAlerts.UnionWith(alerts);
            facePage = Math.Min(facePage, LastMain);
            detailPage = Math.Min(detailPage, Math.Max(0, (Tracker.List.Count - 1) / 5));
            if (Current == Page.Home && Math.Abs(Height - H - Pad * 2) > .5)
                Host.Resize(false);
            if (Current == Page.Notices || Current == Page.Home)
                InvalidateVisual();
        }

        string Tone(WorkState state)
        {
            if (state == WorkState.Question || state == WorkState.Fault)
                return S.Paper ? "CA2640" : "FF807C";
            if (state == WorkState.Busy)
                return S.Paper ? "107549" : "61E5A7";
            return S.Paper ? "2867AB" : "86C6FF";
        }

        // Each token is anchored to its thread. Only the small drawing is animated.
        void Portrait(PenBox b, WorkState state, double x, double y, int index, bool dim = false)
        {
            int f = (tick + index * 5) % 24;
            bool warning = state == WorkState.Question || state == WorkState.Fault, work = state == WorkState.Busy;
            bool asleep = !work && !warning, done = state == WorkState.Done;
            double offset = warning ? (f % 4 == 0 ? -1.35 : 0) : asleep ? 1.12 * Math.Sin(f * Math.PI / 12) : .84 * Math.Sin(f * Math.PI / 6);
            b.G.PushTransform(new TranslateTransform(x, y + offset));
            string ink = warning ? "660F20" : work ? "0E4133" : "163B68";
            string light = warning ? "FFF3EB" : work ? "DEFFF2" : "E6F6FF";
            string shell = dim ? "A6BBC5" : warning ? "FF545B" : work ? "4FDD94" : "72B4FF";
            string edge = dim ? "8899A2" : warning ? "CF273C" : work ? "169F63" : "488CD8";
            if (warning)
                b.Orb(0, 0, f % 4 == 0 ? 19 : 17, f % 4 == 0 ? 18.5 : 16.5, (f % 4 == 0 ? "59" : "28") + shell);
            b.Box(-16, -4, 32, 10, 4, edge);
            b.Box(-13.7, -10.7, 27.4, 24, 9, edge);
            b.Box(-13.7, -12.1, 27.4, 23.3, 9, shell);
            b.Seg(-6.6, -10, 2, -10, "79FFFFFF", 1);
            if (work)
            {
                b.Seg(0, -12, 0, -15, edge, 1.9);
                b.Orb(0, -16, 2.4, 2.4, shell);
                if (f == 16)
                {
                    b.Seg(-8, -2, -3, -2, ink, 2.2);
                    b.Seg(3, -2, 8, -2, ink, 2.2);
                }
                else
                    foreach (int s in new[]
                    {
                        -1,
                        1
                    }

                    )
                    {
                        double eye = s * 5.2;
                        b.Orb(eye, -2, 3.55, 4.35, light);
                        b.Orb(eye + (f <= 7 ? .7 : f >= 19 ? -.7 : 0), -1.6, 2.15, 3.1, ink);
                        b.Orb(eye + .65, -3.1, .72, .72, "FFFFFF");
                    }

                b.Shape("M-3.1,4.3 Q0,7.9 3.1,4.3", null, ink, 1.7);
            }
            else if (warning)
            {
                b.Seg(-8, -7, -3.4, -5.7, ink, 1.6);
                b.Seg(2.5, -5.7, 7, -7, ink, 1.6);
                b.Orb(-5.4, -2, 1.9, 2.6, light);
                b.Orb(4.5, -2, 1.9, 2.6, light);
                for (int j = -2; j <= 2; j++)
                {
                    double a = 1 + 1.6 * Math.Abs(Math.Sin((j + f) * 1.3));
                    b.Seg(j * 2.35, 5 - a, j * 2.35, 5 + a, ink, 1.54);
                }

                b.Orb(11, -11, 6.65, 6.65, S.Body);
                b.Orb(11, -11, 5.55, 5.55, "D71331");
                b.C(state == WorkState.Question ? "?" : "!", 11, -11.2, 10.3, "FFFFFF", 1);
            }
            else
            {
                b.Shape("M-8,-2.5 Q-5.3,0.8 -2.7,-2.5 M2.7,-2.5 Q5.3,0.8 8,-2.5", null, ink, 1.8);
                b.Orb(-8.1, 2.25, 2.2, 1.12, "98E0EEFF");
                b.Orb(8.1, 2.25, 2.2, 1.12, "98E0EEFF");
                if (done)
                {
                    b.Shape("M-3,3.9 Q0,7.5 3,3.9", null, ink, 1.55);
                    b.Orb(10.5, -10.5, 7.75, 7.75, S.Body);
                    b.Orb(10.5, -10.5, 6.6, 6.6, "2674D3");
                    b.Shape("M7,-10.5 L9.5,-8 L14,-13", null, "FFFFFF", 1.9);
                }
                else
                {
                    b.Orb(0, 4.6, 1.7, 1.55 + (f < 12 ? .65 : 0), ink);
                    b.C("Z", 4, -11, 7.6, ink, 1);
                    b.C("Z", 10, -14.5, 8.5, Tone(state), 1);
                    b.C("Z", 17, -17 + (f > 11 ? 1 : 0), 10.4, Tone(state), 1);
                }
            }

            b.G.Pop();
        }

        void PendingCheck(PenBox b, double x, double y)
        {
            b.G.PushTransform(new TranslateTransform(x, y));
            b.Orb(10.5, 9.5, 7.6, 7.6, S.Body);
            b.Orb(10.5, 9.5, 6.6, 6.6, "2674D3");
            b.Shape("M7,9.5 L9.5,12 L14,7", null, "FFFFFF", 1.9);
            b.G.Pop();
        }

        public void AnimateFaces()
        {
            tick = (tick + 1) % 24;
            if (Current != Page.Home || faceArt.IsFrozen)
                return;
            using (var g = faceArt.Open())
            {
                var b = new PenBox(g, S);
                double y = (Tiny ? 48 : 134) + (Tracker.List.Count > 0 ? 23 : 25);
                var m = Tracker;
                var tasks = m.List;
                if (tasks.Count == 0)
                    Portrait(b, WorkState.Off, 34, y + 1, 0, m.Offline || !m.Ready);
                for (int j = 0; j < PerPage && j + facePage * PerPage < tasks.Count; j++)
                {
                    var a = tasks[j + facePage * PerPage];
                    bool stale = m.Offline || !a.Available;
                    double x = FaceX(j, tasks.Count), cy = y + (j / PerRow) * FacePitch;
                    Portrait(b, stale && !a.HasPending ? WorkState.Off : a.State, x, cy, j, stale && !a.HasPending);
                    if (a.HasPending && a.State != WorkState.Done)
                        PendingCheck(b, x, cy);
                }
            }
        }

        string SummaryHint()
        {
            var m = Tracker;
            return (m.Offline ? "状态暂时未更新" : !m.Ready ? "读取本机对话…" : m.List.Count == 0 ? "Codex 空闲" : m.Alerts + " 个待处理  ·  " + m.Finished + " 个完成待看  ·  " + m.Working + " 个工作中\n" + String.Join("\n", m.List.Take(18).Select(a => a.Caption + "  ·  " + a.Title + (a.HasPending && a.State != WorkState.Done ? "（还有完成项）" : "")))) + "\n查看全部对话与提醒设置";
        }

        void FaceRow(PenBox b, double top)
        {
            var m = Tracker;
            int n = m.List.Count;
            facePage = Math.Min(facePage, LastMain);
            var labels = m.ShortNames;
            double width = FaceWidth(n);
            for (int j = 0; j < PerPage && facePage * PerPage + j < n; j++)
            {
                int index = facePage * PerPage + j;
                var a = m.List[index];
                string id = "face-" + a.Id;
                double x = FaceX(j, n), cy = top + 23 + (j / PerRow) * FacePitch;
                string label = labels[index];
                if (Hot(id))
                    b.Box(x - width / 2 + 1.5, cy - 20, width - 3, 56, 10, "27" + Tone(a.State));
                b.C(label, x, cy + 25.8, LabelSize(label, n), Hot(id) ? Tone(a.State) : S.Ink, 1, width - 4);
                Add(id, (m.Offline ? "上次状态 · " : "") + a.Hint, x - width / 2 + .5, cy - 20, width - 1, 57, delegate
                {
                });
            }

            AnimateFaces();
            b.G.DrawDrawing(faceArt);
            bool more = n > PerPage, below = n > 3;
            double edge = below ? 10 : n == 0 ? 55 : 8 + width * n;
            double y = top + (below ? FaceHeight - 17 : n == 0 ? 25 : 32);
            double statusTop = below ? top + FaceHeight - 34 : top + 3;
            double statusHeight = below ? 32 : FaceHeight - 6;
            double right = more ? 249 : 350;
            if (Hot("work-status"))
                b.Box(edge + 1, statusTop, right - edge - 2, statusHeight, 10, S.Wash);
            if (!m.Ready || m.Offline || n == 0)
            {
                if (n == 0)
                    b.T("Codex", 62, y, 14, S.Ink, 1, 112);
                if (below)
                    b.T("状态暂未更新", 20, y, 12, S.Warn, 1, right - 55);
                else
                {
                    b.R(m.Offline ? "暂未更新" : !m.Ready ? "正在读取" : "空闲", 323, y - 8, 12.5, m.Offline ? S.Warn : Tone(WorkState.Done), 1);
                    b.R(P.TaskCues == 0 || P.TaskVolume == 0 ? "提醒已静音" : "提醒设置", 323, y + 9, 11.6, S.Muted, 0, 85);
                }
            }
            else
            {
                string[] text =
                {
                    "待处理",
                    "已完成",
                    "工作中"
                };
                int[] num =
                {
                    m.Alerts,
                    m.Finished,
                    m.Working
                };
                var states = new[]
                {
                    WorkState.Fault,
                    WorkState.Done,
                    WorkState.Busy
                };
                int from = m.Alerts > 0 ? 0 : 1, cols = 3 - from;
                if (below)
                {
                    double cw = (right - 23 - edge) / cols;
                    for (int i = from; i < 3; i++)
                    {
                        double x = edge + (i - from + .5) * cw;
                        if (i > from)
                            b.Seg(x - cw / 2, y - 7, x - cw / 2, y + 7, S.Line, .85);
                        b.C(text[i], x - 9, y, 11.8, S.Muted, 0, 42);
                        b.T(num[i].ToString(), x + 14, y - .4, 13.4, num[i] > 0 ? Tone(states[i]) : S.Muted, 1, Math.Max(21, cw / 2 - 14));
                    }
                }
                else if (n == 3 && cols == 3)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        double row = y + (i - 1) * 16.4;
                        b.T(text[i], 240, row, 12, S.Muted, 0, 47);
                        b.R(num[i].ToString(), 318, row, 13.4, num[i] > 0 ? Tone(states[i]) : S.Muted, 1, 30);
                    }
                }
                else
                {
                    double start = n == 3 ? 215 : n == 2 ? 161 : 165;
                    if (n == 1)
                        b.T("Codex", 91, y, 13.5, S.Ink, 1, 70);
                    double cw = (327 - start) / cols;
                    for (int i = from; i < 3; i++)
                    {
                        double x = start + (i - from + .5) * cw;
                        if (i > from)
                            b.Seg(x - cw / 2, y - 14, x - cw / 2, y + 14, S.Line, .85);
                        b.C(num[i].ToString(), x, y - 8, 17.1, num[i] > 0 ? Tone(states[i]) : S.Muted, 1, cw - 2);
                        b.C(text[i], x, y + 11, 11.7, S.Muted, 0, cw - 2);
                    }
                }
            }

            b.Glyph("next", right - 13, y, 11, S.Muted);
            Add("work-status", SummaryHint(), edge, statusTop, right - edge, statusHeight, () => Go(Page.Notices));
            if (more)
            {
                Icon(b, "face-prev", "上一组", "prev", 264, y, 14, S.Muted, delegate
                {
                    facePage = facePage == 0 ? LastMain : facePage - 1;
                    ResetFacePress();
                    InvalidateVisual();
                }, 27);
                b.C((facePage + 1) + "/" + (LastMain + 1), 301, y, 11.6, S.Ink, 1, 43);
                Icon(b, "face-next", "下一组", "next", 337, y, 14, S.Muted, delegate
                {
                    facePage = (facePage + 1) % (LastMain + 1);
                    ResetFacePress();
                    InvalidateVisual();
                }, 27);
            }

            b.Rule(top + FaceHeight - .1);
        }

        void NoticeView(PenBox b)
        {
            var m = Tracker;
            Header(b, "Codex 对话", m.Offline ? "上次状态" : "双击头像打开", false, m.Offline);
            int n = m.List.Count, pages = Math.Max(1, (n + 4) / 5);
            detailPage = Math.Min(detailPage, pages - 1);
            b.T(m.Offline ? "暂时读不到本机对话" : m.Alerts + " 个待处理    " + m.Finished + " 个完成    " + m.Working + " 个工作中", 19, 68, 12, S.Muted, 1, 236);
            if (pages > 1)
            {
                Icon(b, "list-prev", "上一页", "prev", 263, 68, 13, S.Muted, delegate
                {
                    detailPage = (detailPage + pages - 1) % pages;
                    InvalidateVisual();
                }, 27);
                b.C((detailPage + 1) + "/" + pages, 298, 68, 12, S.Ink, 1);
                Icon(b, "list-next", "下一页", "next", 332, 68, 13, S.Muted, delegate
                {
                    detailPage = (detailPage + 1) % pages;
                    InvalidateVisual();
                }, 27);
            }

            b.Box(14, 86, 332, 184, 12, S.Wash);
            if (n == 0)
            {
                Portrait(b, WorkState.Off, 178, 146, 0);
                b.C(m.Offline ? "状态暂未更新" : "暂时没有工作中的对话", 180, 182, 14, S.Ink, 1);
                b.C("有任务时，每个对话显示一个头像", 180, 208, 12, S.Muted);
            }

            for (int j = 0; j < 5 && j + detailPage * 5 < n; j++)
            {
                var a = m.List[j + detailPage * 5];
                double cy = 105 + j * 36;
                string id = "face-" + a.Id;
                if (Hot(id))
                    b.Box(18, cy - 16, 324, 32, 9, "26" + Tone(a.State));
                Portrait(b, a.State, 40, cy, 0, (m.Offline || !a.Available) && !a.HasPending);
                if (a.HasPending && a.State != WorkState.Done)
                    PendingCheck(b, 40, cy);
                b.T(a.Title, 65, cy, 13.25, S.Ink, 1, 185);
                if (a.State == WorkState.Done && a.PendingAt > 0)
                {
                    var stamp = DateTimeOffset.FromUnixTimeSeconds(a.PendingAt).LocalDateTime;
                    b.R(stamp.ToString(stamp.Date == DateTime.Today ? "HH:mm" : "M月d日") + " 完成", 336, cy, 11.6, Tone(a.State), 1, 87);
                }
                else
                    b.R(m.Offline ? "待更新" : a.Caption, 336, cy, 12.1, Tone(a.State), 1, 81);
                Add(id, a.Hint, 18, cy - 17, 324, 34, delegate
                {
                });
            }

            b.T("声音提醒", 19, 293, 14.2, S.Ink, 1);
            if (m.Finished > 0)
                b.R("看过自动收起", 340, 293, 11.4, S.Muted, 0, 120);
            if (m.Sounds.Playing)
                Pill(b, "notice-stop", "停止声音", 130, 280, 82, 27, m.Sounds.Stop);
            string[] name =
            {
                "完成 · 轻铃",
                "待确认 · 轻敲",
                "异常 · 提示音"
            };
            var states = new[]
            {
                WorkState.Done,
                WorkState.Question,
                WorkState.Fault
            };
            for (int j = 0; j < 3; j++)
            {
                int bit = 1 << j;
                double cy = 326 + j * 36;
                var state = states[j];
                bool on = (P.TaskCues & bit) != 0;
                b.Orb(25, cy, 4.2, 4.2, Tone(state));
                b.T(name[j], 39, cy, 13, S.Ink, 1);
                bool sample = m.Sounds.Key == "preview" + bit;
                Pill(b, "cue-demo" + j, sample ? "停止" : "试听", 204, cy - 14, 62, 28, delegate
                {
                    if (sample)
                    {
                        m.Sounds.Stop();
                        return;
                    }

                    if (P.TaskVolume == 0)
                    {
                        Message("先调高提醒音量");
                        return;
                    }

                    m.Sounds.Play(new WorkItem { Id = "preview" + bit, State = state }, P.TaskVolume, true);
                    if (m.Sounds.Failed)
                        Message("声音暂不可用");
                });
                Pill(b, "cue-toggle" + j, on ? "已开" : "已关", 274, cy - 14, 67, 28, delegate
                {
                    P.TaskCues ^= bit;
                    P.Save();
                    if (on)
                        m.Sounds.Stop();
                    InvalidateVisual();
                }, on);
            }

            b.Rule(419);
            b.T("提醒音量", 19, 445, 13, S.Ink, 1);
            b.Bar(88, 442, 97, 5, P.TaskVolume / 100.0, S.Accent, S.Line);
            b.C(P.TaskVolume + "%", 217, 445, 12.8, S.Ink, 1);
            Pill(b, "cue-quieter", "−", 254, 429, 40, 31, () => CueVolume(-10));
            Pill(b, "cue-louder", "＋", 302, 429, 40, 31, () => CueVolume(10));
        }

        void CueVolume(int step)
        {
            P.TaskVolume = Routine.Bound(P.TaskVolume + step, 0, 100);
            P.Save();
            Tracker.Sounds.Stop();
            InvalidateVisual();
        }
    }
}
