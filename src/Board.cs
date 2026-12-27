using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace QingChuang
{
    enum Page
    {
        Home = 0,
        Weather = 1,
        Quota = 2,
        Traffic = 3,
        Pc = 4,
        City = 5,
        Themes = 6,
        Settings = 7,
        History = 8,
        Detail = 9,
        Life = 10,
        Calendar = 11,
        Notices = 12
    }

    sealed class Hit
    {
        public string Id, Hint;
        public Rect R;
        public Action Click;
        public Hit(string id, string hint, double x, double y, double w, double h, Action click)
        {
            Id = id;
            Hint = hint;
            R = new Rect(x, y, w, h);
            Click = click;
        }
    }

    sealed partial class Board : Canvas
    {
        public readonly Options O;
        public readonly Live L;
        public readonly PanelWindow Host;
        public readonly List<Hit> Hits = new List<Hit>();
        public Page Current;
        Page returnPage;
        public double H
        {
            get
            {
                switch (Current)
                {
                    case Page.Home:
                        return (O.Mini ? 110 : 350) + FaceHeight;
                    case Page.Notices:
                        return 476;
                    case Page.Weather:
                        return 500;
                    case Page.History:
                        return condensed && kind != Page.Quota ? 296 : 502;
                    case Page.Detail:
                        return 478;
                    case Page.Life:
                        return 500;
                    case Page.Calendar:
                        return 446;
                    case Page.City:
                        return 434;
                    case Page.Themes:
                        return 434;
                    case Page.Settings:
                        return 424;
                    case Page.Quota:
                    case Page.Pc:
                    case Page.Traffic:
                        return 450;
                    default:
                        return 350;
                }
            }
        }

        public Skin S
        {
            get
            {
                return Skin.All[O.Skin];
            }
        }

        public const int W = 360;
        public const double Pad = 9;
        public bool Tiny
        {
            get
            {
                return Current == Page.Home && O.Mini;
            }
        }

        string hover = "", pressed = "", focusId = "", toast = "";
        long messageUntil;
        // The performance samples and collection schedule are independent of screen repaints.
        // Only redraw the visible section when a value it actually displays can have changed.
        long minute = -1;
        public bool NeedPaint()
        {
            long now = Clock.Stamp();
            if (!string.IsNullOrEmpty(toast) && messageUntil < now)
                return true;
            if (Current == Page.Home || Current == Page.Pc)
                return true;
            if (Current == Page.Quota && L.QuotaData != null)
            {
                foreach (var slot in L.QuotaData.Slots)
                    if (slot.Reset > now - 3 && slot.Reset <= now + 3602)
                        return true;
            }

            if (minute == now / 60)
                return false;
            return Current == Page.Quota || Current == Page.Weather || Current == Page.Traffic || Current == Page.Life || ((Current == Page.History || Current == Page.Detail || Current == Page.Calendar) && heldToday != DateTime.Today);
        }

        public bool Uses(string source)
        {
            switch (source)
            {
                case "history":
                    return Current == Page.History || Current == Page.Detail || Current == Page.Calendar;
                case "thermal":
                    return Current == Page.Pc || Current == Page.Home;
                case "timer":
                    return Current == Page.Home || Current == Page.Weather || (Current == Page.Life && lifeTab == 3);
                case "forecast":
                    return Current == Page.Home || Current == Page.Weather || Current == Page.Life;
                case "quota":
                    return Current == Page.Home || Current == Page.Quota;
                case "network":
                    return Current == Page.Home || Current == Page.Traffic;
                case "cities":
                    return Current == Page.City;
                default:
                    return true;
            }
        }

        bool canDrag;
        Point anchor;
        DrawingGroup art;
        string artKey = "";
        public Board(PanelWindow parent, Live live)
        {
            Host = parent;
            L = live;
            O = live.O;
            Focusable = true;
            FocusVisualStyle = null;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            ToolTipService.SetInitialShowDelay(this, 570);
            ToolTipService.SetShowDuration(this, 5000);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        }

        public void Go(Page p)
        {
            if (Current == Page.Notices && p != Page.Notices && Host.Watch.Sounds.Preview)
                Host.Watch.Sounds.Stop();
            if (p == Page.Weather && !O.WeatherEnabled)
                p = Page.City;
            if (p == Page.City || p == Page.Settings || p == Page.Themes)
            {
                if (Current != Page.Themes && Current != Page.Settings && Current != Page.City)
                    returnPage = Current;
            }

            if (p != Page.City && Current == Page.City)
            {
                SearchVersion++;
                Host.Edit.Visibility = Visibility.Collapsed;
            }

            Current = p;
            ResetMouse();
            focusId = "";
            toast = "";
            if (p == Page.Pc)
                L.Pc.Storage();
            if (p == Page.Weather)
                weatherDate = null;
            if (p == Page.Traffic)
                selectedDay = 0;
            if (p == Page.Weather && L.Sky == null && !L.WBusy)
                L.Refresh(1);
            if (p == Page.City)
                InitCity();
            Host.Resize(false);
            if (p == Page.City)
                Host.Edit.Focus();
            else if (Host.IsActive)
                Focus();
            if (p == Page.Quota && (L.QuotaData == null || Clock.Stamp() - L.QuotaData.Time > 75))
                L.Refresh(2);
            if (p == Page.Traffic && (L.Net == null || Clock.Stamp() - L.Net.Time > 25))
                L.Refresh(3);
            InvalidateVisual();
        }

        public Page ParentTab()
        {
            if (Current == Page.History || Current == Page.Detail || Current == Page.Calendar)
                return kind;
            if (Current == Page.Life)
                return Page.Weather;
            return Current;
        }

        public void Back()
        {
            if (Current == Page.Notices)
            {
                Go(Page.Home);
                return;
            }

            if (Current == Page.Calendar || Current == Page.Detail)
            {
                Go(Page.History);
                return;
            }

            if (Current == Page.History)
            {
                var k = kind;
                Go(k);
                if (k == Page.Traffic && unit == 0)
                    selectedDay = Math.Max(0, Math.Min(6, (DateTime.Today - focusDate).Days));
                return;
            }

            if (Current == Page.Life && directLife)
            {
                Go(Page.Home);
                return;
            }

            if (Current == Page.Life)
            {
                var date = lifeDate;
                Go(Page.Weather);
                weatherDate = date;
                return;
            }

            Go(Current >= Page.City ? returnPage : Page.Home);
        }

        public void Message(string s, int seconds = 2)
        {
            toast = s;
            messageUntil = Clock.Stamp() + seconds;
            InvalidateVisual();
        }

        public void Mini()
        {
            O.Mini = !O.Mini;
            O.Save();
            Go(Page.Home);
        }

        public void Pin()
        {
            O.Top = !O.Top;
            O.Save();
            Host.Topmost = O.Top;
            Message(O.Top ? "已置顶" : "已取消置顶");
        }

        void Add(string id, string hint, double x, double y, double w, double h, Action click)
        {
            Hits.Add(new Hit(id, hint, x, y, w, h, click));
        }

        bool Hot(string id)
        {
            return hover == id || focusId == id;
        }

        void Icon(PenBox b, string id, string tip, string glyph, double x, double y, double size, string color, Action fn, double w = 30)
        {
            Add(id, tip, x - w / 2, y - w / 2, w, w, fn);
            if (Hot(id))
                b.Box(x - w * .45, y - w * .45, w * .9, w * .9, 8, "27" + color);
            b.Glyph(glyph, x, y, size, color, 1.8);
        }

        void Pill(PenBox b, string id, string text, double x, double y, double w, double h, Action action, bool on = false)
        {
            b.Box(x, y, w, h, Math.Min(10, h / 2), on ? S.Accent : Hot(id) ? "30" + S.Accent : S.Wash);
            b.C(text, x + w / 2, y + h / 2 - .2, 13, on ? S.Body : S.Ink, 1, w - 6);
            Add(id, text, x, y, w, h, action);
        }

        void ResetMouse()
        {
            hover = pressed = "";
            canDrag = false;
            ToolTip = null;
            Cursor = Cursors.Arrow;
        }

        public Hit Find(string id)
        {
            return Hits.LastOrDefault(s => s.Id == id);
        }

        Hit Under(Point p)
        {
            return Hits.LastOrDefault(a => a.R.Contains(p));
        }

        Point Local(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            return new Point(p.X - Pad, p.Y - Pad);
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters value)
        {
            var p = value.HitPoint;
            if (p.X < Pad || p.Y < Pad || p.X > Pad + W || p.Y > Pad + H)
                return null;
            return new PointHitTestResult(this, p);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = Local(e);
            if (canDrag && e.LeftButton == MouseButtonState.Pressed && (p - anchor).Length > 4)
            {
                canDrag = false;
                pressed = "";
                ReleaseMouseCapture();
                ResetMouse();
                Host.MoveByMouse();
                e.Handled = true;
                return;
            }

            var h = Under(p);
            var next = h == null ? "" : h.Id;
            if (hover != next)
            {
                hover = next;
                InvalidateVisual();
            }

            Cursor = h != null ? Cursors.Hand : (p.Y < 54 ? Cursors.SizeAll : Cursors.Arrow);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            hover = "";
            ToolTip = null;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            focusId = "";
            anchor = Local(e);
            Hit h = Under(anchor);
            pressed = h == null ? "" : h.Id;
            canDrag = anchor.Y < 50 || Current == Page.Home;
            if (e.ClickCount == 2 && h == null && Current == Page.Home)
            {
                Mini();
                return;
            }

            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            canDrag = false;
            ReleaseMouseCapture();
            var h = Under(Local(e));
            string id = pressed;
            pressed = "";
            if (h != null && h.Id == id)
                h.Click();
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            Host.ShowMenu();
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Current == Page.History || Current == Page.Detail || Current == Page.Calendar)
            {
                StatsWheel(e.Delta > 0 ? -1 : 1, Local(e).Y);
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            if (Current == Page.Life && lifeTab == 0)
            {
                HoursPage(e.Delta > 0 ? -1 : 1);
                e.Handled = true;
                return;
            }

            if (Current == Page.City && Rows.Count > 7)
            {
                Offset = Math.Max(0, Math.Min(Rows.Count - 7, Offset + (e.Delta > 0 ? -4 : 4)));
                InvalidateVisual();
                e.Handled = true;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Right || e.Key == Key.Left || e.Key == Key.Up || e.Key == Key.Down)
            {
                int dir = (e.Key == Key.Left || e.Key == Key.Up || (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) ? -1 : 1;
                int index = Hits.FindIndex(h => h.Id == focusId);
                if (Hits.Count > 0)
                {
                    focusId = Hits[(index + dir + Hits.Count) % Hits.Count].Id;
                    FocusButton(focusId);
                }

                InvalidateVisual();
                e.Handled = true;
            }

            if ((e.Key == Key.Enter || e.Key == Key.Space) && IsKeyboardFocused)
            {
                Hit h = Find(focusId);
                if (h != null)
                {
                    h.Click();
                    e.Handled = true;
                }
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            minute = Clock.Stamp() / 60;
            PenBox.Density = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var b = new PenBox(dc, S);
            Hits.Clear();
            dc.PushTransform(new TranslateTransform(Pad, Pad));
            double r = Tiny ? Math.Min(S.Radius, 15) : S.Radius;
            for (int j = 8; j >= 1; j--)
                b.Box(-j * .96, 1 - j * .94, W + j * 1.92, H + j * 1.95, r + j, j > 5 ? "03030B11" : j > 2 ? "08030D16" : "11030C13");
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), r, r));
            b.Box(0, 0, W, H, 0, S.Body);
            switch (Current)
            {
                case Page.Home:
                    if (O.Mini)
                        Compact(b);
                    else
                        Overview(b);
                    break;
                case Page.Weather:
                    WeatherView(b);
                    break;
                case Page.Quota:
                    QuotaView(b);
                    break;
                case Page.Traffic:
                    TrafficView(b);
                    break;
                case Page.Pc:
                    PcView(b);
                    break;
                case Page.City:
                    CitiesView(b);
                    break;
                case Page.Themes:
                    ThemesView(b);
                    break;
                case Page.Settings:
                    Preferences(b);
                    break;
                case Page.History:
                    HistoryView(b);
                    break;
                case Page.Detail:
                    DrillView(b);
                    break;
                case Page.Calendar:
                    CalendarView(b);
                    break;
                case Page.Life:
                    LifeView(b);
                    break;
                case Page.Notices:
                    NoticeView(b);
                    break;
            }

            if (Current > 0 && Current < Page.City)
            {
                MoreBar(b);
                TabBar(b);
            }

            if (Current == Page.Home)
                TimerTag(b);
            QueueButtons();
            if (!string.IsNullOrEmpty(focusId))
            {
                var hit = Find(focusId);
                if (hit != null)
                    b.Rim(hit.R.X + 2, hit.R.Y + 2, hit.R.Width - 4, hit.R.Height - 4, 7, S.Accent, 1.1);
            }

            if (Store.WriteFailed)
            {
                toast = "未能保存，检查存储空间与权限";
                messageUntil = Clock.Stamp() + 2;
            }

            if (messageUntil < Clock.Stamp())
                toast = "";
            if (toast != "")
            {
                double y = Tiny ? H - 38 : H - 45, w = Math.Min(334, Math.Max(115, toast.Length * 14.5 + 25));
                b.Box((360 - w) / 2, y, w, 31, 15, S.Ink);
                b.C(toast, 180, y + 15, 13, S.Body, 1, w - 14);
            }

            dc.Pop();
            b.Rim(.55, .55, W - 1.1, H - 1.1, r - .5, "B5" + S.Rim, 1);
            dc.Pop();
        }

        void Scenic(PenBox b, double h)
        {
            var f = L.Sky;
            bool night = f == null ? (DateTime.Now.Hour < 6 || DateTime.Now.Hour >= 19) : f.IsDay == 0;
            int code = f == null ? 0 : f.Code;
            string k = O.Skin + "." + h + "." + night + "." + code;
            if (art == null || artKey != k)
            {
                art = new DrawingGroup();
                using (var q = art.Open())
                {
                    if (h < 55)
                    {
                        q.PushClip(new RectangleGeometry(new Rect(0, 0, W, h)));
                        q.PushTransform(new TranslateTransform(0, -23));
                        Landscape.Draw(new PenBox(q, S), 0, 0, W, 84, night, code);
                        q.Pop();
                        q.DrawRectangle(PenBox.Fade("DF" + S.Sky, "7A" + S.Sky, true), null, new Rect(0, 0, W, h));
                        q.Pop();
                    }
                    else
                        Landscape.Draw(new PenBox(q, S), 0, 0, W, h, night, code);
                }

                art.Freeze();
                artKey = k;
            }

            b.G.DrawDrawing(art);
        }

        internal static string Deg(double value)
        {
            return Math.Round(value, MidpointRounding.AwayFromZero).ToString("0") + "°";
        }

        internal static string Pct(double value)
        {
            return value < 0 ? "—" : value.ToString("0") + "%";
        }

        string Thermal()
        {
            return L.Sensor != null && L.Sensor.Current() ? L.Sensor.Text() : "—";
        }

        string TempTitle()
        {
            return L.Sensor != null && L.Sensor.Package ? "CPU 温度" : "热区温度";
        }

        string ThermalHint()
        {
            return L.Sensor == null || !L.Sensor.Current() ? "尚未读到可用温度" : L.Sensor.Package ? "CPU 封装传感器 · " + L.Sensor.Sensor : "Windows " + L.Sensor.Sensor + " 热区参考值，未提供逐核心温度";
        }

        string CpuColor()
        {
            return L.Pc.Cpu >= 90 ? S.Warn : S.Ink;
        }

        string ThermColor()
        {
            return L.Sensor != null && L.Sensor.Celsius >= 85 ? S.Warn : S.Ink;
        }

        string QuotaColor(WindowLimit w)
        {
            return w != null && w.Left() <= 10 ? S.Warn : S.Accent;
        }

        bool WeatherOld()
        {
            return L.WError || L.Sky != null && Clock.Stamp() - L.Sky.Time > 2700;
        }

        bool QuotaOld()
        {
            return L.QError || L.QuotaData != null && Clock.Stamp() - L.QuotaData.Time > 660;
        }

        bool NetOld()
        {
            return L.NError || L.Net != null && Clock.Stamp() - L.Net.Time > 200;
        }

        string Missing(bool busy, bool error)
        {
            return busy ? "更新中…" : error ? "暂未读到 · 点此重试" : "读取中…";
        }

        string Status(bool busy, bool err, long time)
        {
            return busy ? "正在刷新" : err ? (time > 0 ? "缓存 " + Clock.Short(time) : "暂不可用") : time > 0 ? Clock.Short(time) + " 更新" : "";
        }

        void Header(PenBox b, string title, string hint, bool busy, bool error)
        {
            Icon(b, "back", "返回", "prev", 23, 25, 20, S.Ink, Back, 36);
            b.T(title, 47, 24, 17, S.Ink, 1, 153);
            b.R(hint, 299, 25, 11.8, error ? S.Warn : S.Muted, 0, 124);
            int index = (int)Current;
            if (index < 5)
                Icon(b, "refresh", "重新读取", "refresh", 325, 25, 17, busy ? S.Muted : S.Accent, () =>
                {
                    L.Refresh(index);
                    InvalidateVisual();
                }, 33);
            else
                Icon(b, "home", "回到总览", "home", 330, 25, 18, S.Muted, () => Go(Page.Home), 32);
            b.Rule(49);
        }

        void TabBar(PenBox b)
        {
            double y = H - 47;
            b.Rule(y);
            string[] labels =
            {
                "天气",
                "额度",
                "流量",
                "性能"
            };
            for (int i = 0; i < 4; i++)
            {
                Page p = (Page)(i + 1);
                double left = 12 + i * 84;
                bool on = ParentTab() == p;
                string id = "tab" + i;
                if (on || Hot(id))
                    b.Box(left + 4, y + 7, 76, 32, 10, S.Wash);
                b.Glyph(new[] { "sun", "quota", "vpn", "pc" }[i], left + 23, y + 23, 16, on ? S.Accent : S.Muted, 1.8);
                b.C(labels[i], left + 51, y + 22.5, 13, on ? S.Accent : S.Muted, 1);
                Add(id, labels[i], left, y + 3, 84, 38, () => Go(p));
            }
        }

        void Row(PenBox b, string id, string hint, Page p, double y, double h)
        {
            if (Hot(id))
                b.Box(7, y + 3, 346, h - 6, 11, "12" + S.Accent);
            Add(id, hint, 0, y + FaceHeight, W, h, () => Go(p));
        }

        void Overview(PenBox b)
        {
            Scenic(b, 134);
            var f = L.Sky;
            string name = O.WeatherEnabled ? O.City.Name : "选城市";
            double arrow = Math.Min(126, 42 + Math.Min(5.5, name.Length) * 15);
            if (Hot("city"))
                b.Box(12, 9, arrow + 4, 29, 8, "21" + S.Title);
            b.Glyph("location", 25, 23.5, 15, S.Title, 1.9);
            b.T(name, 38, 22.8, 15.2, S.Title, 1, arrow - 39);
            b.Glyph("fold", arrow + 2, 24, 12, S.Title);
            Add("city", "选定城市后启用天气", 8, 6, arrow + 14, 34, () => Go(Page.City));
            DateTime d = f == null ? DateTime.Now : f.Now();
            if (arrow < 113)
                b.T(d.ToString("M月d日 ") + Clock.Week(d), arrow + 17, 23.5, 12, S.Sub, 0, 197 - arrow);
            Icon(b, "pin", O.Top ? "取消置顶" : "窗口置顶", O.Top ? "pinned" : "pin", 220, 23, 16, O.Top ? (S.Paper ? S.Accent : S.Light) : S.Title, Pin);
            Icon(b, "skin", "更换外壳", "theme", 251, 23, 17, S.Title, () => Go(Page.Themes));
            Icon(b, "mini", "切换迷你浮窗", "mini", 282, 23, 17, S.Title, Mini);
            Icon(b, "settings", "设置与退出", "settings", 313, 23, 16, S.Title, () => Go(Page.Settings));
            Icon(b, "hide", "收进托盘 · 双击托盘图标可找回", "minus", 341, 23, 16, S.Title, Host.Shelve, 26);
            Add("weather", "天气详情 · 分时和七天预报", 0, 41, 360, 93, () => Go(Page.Weather));
            if (f != null)
            {
                var today = f.Today();
                string temp = Deg(f.Temp);
                b.T(temp, 17, 70, 50, S.Title, 2, 112);
                double wx = 20 + (temp.Length >= 4 ? 103 : temp.Length >= 3 ? 82 : 59);
                b.SkyIcon(f.Code, f.IsDay != 0, wx + 11, 71, 22, S.Paper ? S.Gold : S.Light, S.Title);
                b.T(Weather.Describe(f.Code), wx + 27, 71, 14.4, S.Title, 1, 69);
                if (WeatherOld())
                    b.T("缓存于 " + Clock.Short(f.Time), 21, 111, 12.5, S.Title);
                else if (today != null)
                    b.T("最低 " + Deg(today.Low) + "   /   最高 " + Deg(today.High), 21, 110, 13.2, S.Sub, 0, 181);
                b.Glyph("next", Hot("weather") ? 188 : 181, 111, 11, S.Sub);
            }
            else
            {
                b.T(O.WeatherEnabled ? Missing(L.WBusy, L.WError) : "添加城市", 20, 73, 18, S.Title, 1, 190);
                b.T(O.WeatherEnabled ? "查看七天预报  ›" : "开启天气预报  ›", 20, 108, 13, S.Sub);
            }

            FaceRow(b, 134);
            b.G.PushTransform(new TranslateTransform(0, FaceHeight));
            var q = L.QuotaData;
            var w = q != null ? q.Slots[0] : null;
            Row(b, "quota", "查看 Codex 额度与重置倒计时", Page.Quota, 134, 85);
            b.Glyph("quota", 29, 158, 20, S.Accent, 1.8);
            b.T("Codex", 47, 157.5, 16, S.Ink, 1);
            b.T(w == null ? "额度" : w.Label(), 102, 158.5, 12.5, S.Muted, 0, 94);
            b.Glyph("next", 335, 159, 12, S.Muted);
            if (w != null && !w.Expired())
            {
                b.R("剩余 " + w.Left() + "%", 317, 157, 15.5, QuotaColor(w), 1, 112);
                b.Bar(21, 179, 318, 5.5, w.Left() / 100.0, QuotaColor(w), S.Line);
                string cache = QuotaOld() ? Clock.Short(q.Time) + " 缓存 · " : "";
                b.T(cache + "已用 " + w.Used + "%", 21, 201.5, 12.8, QuotaOld() ? S.Warn : S.Muted, 0, 168);
                b.R(w.ResetText(), 339, 201.5, 12.8, S.Muted);
            }
            else
                b.T(w != null ? "重置时间已到，正在重新核实" : Missing(L.QBusy, L.QError), 21, 194, 13, S.Muted);
            b.Rule(219);
            Row(b, "net", "查看代理上传、下载和最近七天用量", Page.Traffic, 219, 66);
            b.Glyph("vpn", 29, 239.5, 19, S.Blue, 1.9);
            b.T("代理流量", 47, 239.5, 15.5, S.Ink, 1);
            b.T(NetOld() && L.Net != null ? "缓存" : "今天", 125, 240.5, 12.3, NetOld() && L.Net != null ? S.Warn : S.Muted);
            b.Glyph("next", 335, 240, 12, S.Muted);
            if (L.Net != null && L.Net.Today())
            {
                var flow = L.Net.Days[0];
                b.R(Traffic.Bytes(flow.Sum()), 317, 239.5, 17, S.Ink, 1);
                b.Glyph("arrowup", 28, 264, 16, S.Gold, 2.1);
                b.T("上传  " + Traffic.Bytes(flow.Up), 43, 264, 13.1, S.Muted, 0, 144);
                b.Glyph("arrowdown", 198, 264, 16, S.Blue, 2.1);
                b.T("下载  " + Traffic.Bytes(flow.Down), 213, 264, 13.1, S.Muted, 0, 130);
            }
            else
                b.T(Missing(L.NBusy, L.NError), 21, 264, 13, S.Muted);
            b.Rule(285);
            Row(b, "pc", ThermalHint(), Page.Pc, 285, 65);
            b.Glyph("pc", 29, 305, 19, S.Gold, 1.95);
            b.T("CPU", 46, 305, 12.6, S.Muted, 1);
            b.Trend(L.Pc.Loads.Skip(Math.Max(0, L.Pc.Loads.Count - 16)).ToList(), 82, 298, 31, 13, S.Gold, 100);
            b.T(Pct(L.Pc.Cpu), 22, 328, 18.3, CpuColor(), 1);
            b.Seg(129, 301, 129, 334, S.Line, .9);
            b.T(TempTitle(), 147, 305, 12.6, S.Muted);
            b.T(Thermal(), 147, 328, 18.3, ThermColor(), 1);
            b.Seg(238, 301, 238, 334, S.Line, .9);
            b.T("内存", 257, 305, 12.6, S.Muted);
            b.T(Pct(L.Pc.Ram), 257, 328, 18.3, S.Ink, 1);
            b.Glyph("next", 335, 318, 12, S.Muted);
            b.G.Pop();
        }

        void Compact(PenBox b)
        {
            Scenic(b, 49);
            var f = L.Sky;
            b.Glyph("location", 18, 24, 14, S.Title);
            b.T(O.WeatherEnabled ? O.City.Name : "选城市", 30, 24, 13.5, S.Title, 1, 62);
            if (f != null)
            {
                b.SkyIcon(f.Code, f.IsDay != 0, 106, 24, 20, S.Paper ? S.Gold : S.Light, S.Title);
                b.T(Deg(f.Temp), 122, 23, 18, S.Title, 1, 48);
            }

            b.Box(248, 7, 106, 34, 11, S.Paper ? "B8" + S.Body : "B8" + S.Dark);
            Add("city", "切换城市", 0, 0, 93, 48, () => Go(Page.City));
            Add("weather", "天气预报", 93, 0, 77, 48, () => Go(Page.Weather));
            Icon(b, "expand", "恢复完整浮窗", "expand", 267, 24, 16, S.Title, Mini, 32);
            Icon(b, "settings", "设置与换肤", "settings", 303, 24, 16, S.Title, () => Go(Page.Settings), 32);
            Icon(b, "hide", "隐藏到托盘", "minus", 338, 24, 16, S.Title, Host.Shelve, 30);
            FaceRow(b, 48);
            b.G.PushTransform(new TranslateTransform(0, FaceHeight));
            var w = L.QuotaData == null ? null : L.QuotaData.Slots.FirstOrDefault();
            string[] labels =
            {
                "Codex 剩余",
                "代理今日",
                "CPU",
                TempTitle()
            };
            string[] values =
            {
                w == null || w.Expired() ? "—" : w.Left() + "%",
                L.Net == null || !L.Net.Today() ? "—" : Traffic.Bytes(L.Net.Days[0].Sum()),
                Pct(L.Pc.Cpu),
                Thermal()
            };
            string[] hues =
            {
                QuotaColor(w),
                S.Blue,
                CpuColor(),
                ThermColor()
            };
            for (int i = 0; i < 4; i++)
            {
                Page page = i == 0 ? Page.Quota : i == 1 ? Page.Traffic : Page.Pc;
                double x = 46 + i * 89;
                string id = "short" + i;
                if (Hot(id))
                    b.Box(x - 42, 54, 84, 51, 9, S.Wash);
                if (i != 0)
                    b.Seg(x - 44.5, 63, x - 44.5, 96, S.Line, .8);
                bool old = i == 0 && QuotaOld() || i == 1 && NetOld();
                b.C(old ? "缓存 · " + (i == 0 ? "剩余" : "代理") : labels[i], x, 67, 11.4, old ? S.Warn : S.Muted, 0, 87);
                b.C(values[i], x, 89, i == 1 ? 14 : 16, hues[i], 1, 85);
                Add(id, i == 0 && w != null ? w.ResetText() : labels[i], x - 44, 49 + FaceHeight, 89, 61, () => Go(page));
            }

            b.G.Pop();
        }
    }
}
