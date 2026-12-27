using System;
using System.Windows.Threading;

namespace QingChuang
{
    public sealed class Routine
    {
        public int TaskVolume = 45, TaskCues = 7, Work = 25, Break = 5;
        public bool AutoBreak = false;
        public static int Bound(int x, int a, int b)
        {
            return Math.Max(a, Math.Min(x, b));
        }

        public static Routine Load()
        {
            var v = Store.Read<Routine>("focus") ?? new Routine();
            v.Work = Bound(v.Work, 1, 120);
            v.Break = Bound(v.Break, 1, 60);
            v.TaskVolume = Bound(v.TaskVolume, 0, 100);
            v.TaskCues &= 7;
            return v;
        }

        public void Save()
        {
            Store.Write("focus", this);
        }
    }

    sealed class RestTimer
    {
        public readonly Routine Prefs = Routine.Load();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(300)
        };
        readonly LocalChannel sound = new LocalChannel();
        public Action Update = delegate
        {
        };
        public Action<string, string> Notice = delegate
        {
        };
        public bool Active { get; private set; }
        public bool Paused { get; private set; }
        public bool OnBreak { get; private set; }

        public bool Visible
        {
            get
            {
                return Active;
            }
        }

        public long Due { get; private set; }
        public int Remaining { get; private set; }
        public int Duration { get; private set; }

        public string ClockText
        {
            get
            {
                return String.Format("{0:00}:{1:00}", Remaining / 60, Remaining % 60);
            }
        }

        public string Short
        {
            get
            {
                return (Paused ? "暂停" : OnBreak ? "休息" : "专注") + " " + ClockText;
            }
        }

        public RestTimer()
        {
            timer.Tick += delegate
            {
                Tick(Clock.Stamp());
            };
        }

        public void Start(int mode)
        {
            Begin(mode == 2, Clock.Stamp());
            timer.Start();
            Update();
        }

        void Begin(bool rest, long now)
        {
            OnBreak = rest;
            Active = true;
            Paused = false;
            Remaining = Duration = 60 * (rest ? Prefs.Break : Prefs.Work);
            Due = now + Duration;
        }

        public void Toggle()
        {
            if (!Active)
                return;
            if (Paused)
            {
                Due = Clock.Stamp() + Remaining;
                Paused = false;
                timer.Start();
            }
            else
            {
                Paused = true;
                timer.Stop();
            }

            Update();
        }

        public void Tick(long now)
        {
            if (Paused || !Active)
                return;
            int n = (int)Math.Min(Duration, Math.Max(0L, Due - now));
            if (n == Remaining)
                return;
            Remaining = n;
            if (n == 0)
            {
                Begin(!OnBreak, now);
                if (Prefs.TaskVolume > 0)
                    sound.Play("cue:complete", Prefs.TaskVolume * .01);
                Notice(OnBreak ? "休息一下" : "开始专注", Short);
            }

            Update();
        }

        public void Reset()
        {
            timer.Stop();
            sound.Stop();
            Active = Paused = OnBreak = false;
            Remaining = 0;
            Update();
        }

        public void Close()
        {
            timer.Stop();
            sound.Stop();
        }
    }

    sealed partial class Board
    {
        void AdjustTime(bool rest, int delta)
        {
            if (rest)
                P.Break = Routine.Bound(P.Break + delta, 1, 60);
            else
                P.Work = Routine.Bound(P.Work + delta, 1, 120);
            P.Save();
            InvalidateVisual();
        }

        void FocusView(PenBox b)
        {
            var t = L.Rest;
            Header(b, "专注与休息", "循环计时", false, false);
            b.Box(16, 65, 328, 155, 16, S.Wash);
            b.C(!t.Active ? "准备好了吗" : t.Paused ? "已暂停" : t.OnBreak ? "休息中" : "专注中", 180, 94, 15, S.Accent, 1);
            b.C(t.Active ? t.ClockText : String.Format("{0:00}:00", P.Work), 180, 142, 48, S.Ink, 2);
            b.Bar(49, 191, 262, 5, t.Active ? 1 - t.Remaining / (double)t.Duration : 0, S.Accent, S.Line);
            if (t.Active)
            {
                Pill(b, "pause", t.Paused ? "继续" : "暂停", 16, 234, 159, 36, t.Toggle, true);
                Pill(b, "end", "结束计时", 185, 234, 159, 36, t.Reset);
            }
            else
            {
                Pill(b, "start", "开始专注", 16, 234, 159, 36, () => t.Start(1), true);
                Pill(b, "rest", "先休息", 185, 234, 159, 36, () => t.Start(2));
            }

            for (int i = 0; i < 2; ++i)
            {
                bool rest = i == 1;
                int y = 308 + i * 47;
                b.T(rest ? "休息时长" : "专注时长", 21, y, 14, S.Ink, 1);
                Pill(b, "less" + i, "－", 150, y - 15, 37, 30, () => AdjustTime(rest, -1));
                b.C((rest ? P.Break : P.Work) + " 分钟", 244, y, 14, S.Ink, 1);
                Pill(b, "more" + i, "＋", 304, y - 15, 37, 30, () => AdjustTime(rest, 1));
            }

            b.Rule(385);
            b.T("打开晴窗就开始专注", 21, 416, 13.6, S.Ink, 1);
            Pill(b, "auto", P.AutoBreak ? "已开启" : "已关闭", 249, 401, 92, 30, () =>
            {
                P.AutoBreak = !P.AutoBreak;
                P.Save();
                InvalidateVisual();
            }, P.AutoBreak);
            b.C("专注与休息自动交替，时长修改从下一段生效", 180, 466, 12.2, S.Muted);
        }
    }
}
