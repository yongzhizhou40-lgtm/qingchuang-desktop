using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using F = System.Windows.Forms;
using D = System.Drawing;

namespace QingChuang
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RectPx
        {
            public int L, T, R, B;
        }

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr h, out RectPx rect);
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(D.Point p, uint mode);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hwnd, StringBuilder buf, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowLong(IntPtr h, int idx, int value);
        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr h, int kind, out uint x, out uint y);
        public static double MonitorScale(F.Screen s)
        {
            try
            {
                uint a, b;
                var r = s.Bounds;
                var h = MonitorFromPoint(new D.Point(r.Left + r.Width / 2, r.Top + r.Height / 2), 2);
                if (GetDpiForMonitor(h, 0, out a, out b) == 0 && a >= 72)
                    return a / 96.0;
            }
            catch
            {
            }

            return 1;
        }

        public static void Tool(IntPtr hwnd)
        {
            SetWindowLong(hwnd, -20, (GetWindowLong(hwnd, -20) | 0x80) & ~0x40000);
        }

        public static bool Covers(IntPtr own, F.Screen screen)
        {
            return CoversWindow(own, screen, GetForegroundWindow());
        }

        public static bool CoversWindow(IntPtr own, F.Screen screen, IntPtr other)
        {
            RectPx r;
            var b = screen.Bounds;
            if (other == IntPtr.Zero || other == own || !IsWindowVisible(other) || IsIconic(other) || !GetWindowRect(other, out r))
                return false;
            if (r.L > b.Left + 2 || r.T > b.Top + 2 || r.R < b.Right - 2 || r.B < b.Bottom - 2)
                return false;
            var name = new StringBuilder(160);
            GetClassName(other, name, 160);
            return !new[]
            {
                "WorkerW",
                "Progman",
                "Shell_TrayWnd",
                "Shell_SecondaryTrayWnd",
                "Windows.UI.Core.CoreWindow"
            }.Contains(name.ToString());
        }
    }

    sealed class PanelWindow : Window
    {
        public readonly Options O;
        public readonly Board B;
        public readonly Live L;
        public readonly CodexWatch Watch;
        public readonly TextBox Edit;
        readonly Canvas inner;
        readonly DispatcherTimer timer;
        readonly bool lab;
        IntPtr hwnd;
        public IntPtr Handle
        {
            get
            {
                return hwnd;
            }
        }

        F.NotifyIcon tray;
        F.ContextMenuStrip menu;
        D.Icon icon;
        bool quitting, dragging, snapQueued, shelved, veiled;
        public bool StartupOn;
        long forceUntil;
        int ticks;
        static readonly double[] scales =
        {
            .78,
            .9,
            1,
            1.12,
            1.26
        };
        public PanelWindow(bool testing)
        {
            lab = testing;
            O = Options.Load();
            L = new Live(O);
            Title = "晴窗";
            ShowActivated = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = O.Top;
            Opacity = O.Opacity / 100.0;
            Watch = new CodexWatch(L.Rest.Prefs);
            B = new Board(this, L);
            Watch.Changed = delegate
            {
                if (!quitting)
                    B.UpdateTasks();
            };
            Watch.Animate = delegate
            {
                if (!quitting && IsVisible && B.Current == Page.Home)
                    B.AnimateFaces();
            };
            Watch.LinkFail = delegate (string text)
            {
                B.Message(text, 4);
            };
            Watch.Notify = delegate (string title, string detail)
            {
                if (tray != null && !lab)
                    try
                    {
                        tray.ShowBalloonTip(4500, title, detail, F.ToolTipIcon.None);
                    }
                    catch
                    {
                    }
            };
            inner = new Canvas
            {
                Background = null
            };
            inner.Children.Add(B);
            Edit = new TextBox
            {
                Width = 168,
                Height = 30,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13.4,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed,
                MaxLength = 60,
                VerticalContentAlignment = VerticalAlignment.Center,
                SelectionBrush = Brushes.SkyBlue,
                AcceptsReturn = false,
                ToolTip = "用中文或拼音查找内置城市，全球搜索可用英文"
            };
            Canvas.SetLeft(Edit, Board.Pad + 49);
            Canvas.SetTop(Edit, Board.Pad + 63);
            inner.Children.Add(Edit);
            B.SetupSearch();
            Content = inner;
            try
            {
                StartupOn = Program.Auto(null);
            }
            catch
            {
            }

            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.Tool(hwnd);
                HwndSource.FromHwnd(hwnd).AddHook(HandleMessage);
            };
            Loaded += delegate
            {
                Resize(false);
            };
            Closing += delegate (object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!quitting && !lab)
                {
                    e.Cancel = true;
                    Shelve();
                }
            };
            Closed += delegate
            {
                Clean();
            };
            L.Update = delegate (string section)
            {
                if (IsVisible && B.Uses(section))
                    B.InvalidateVisual();
            };
            L.Rest.Notice = delegate (string title, string detail)
            {
                if (IsVisible && B.Current != Page.Life)
                    B.Message(title, 4);
                if (tray != null && !lab)
                    try
                    {
                        tray.ShowBalloonTip(3500, title, detail, F.ToolTipIcon.None);
                    }
                    catch
                    {
                    }
            };
            L.Rest.Update = delegate
            {
                if (IsVisible && B.Uses("timer"))
                    B.InvalidateVisual();
                if (tray != null)
                    tray.Text = L.Rest.Visible ? "晴窗  ·  " + L.Rest.Short : "晴窗  ·  双击显示浮窗，右键打开菜单";
            };
            timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            timer.Tick += delegate
            {
                Pulse();
            };
            PreviewKeyDown += delegate (object _, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (B.Current != Page.Home)
                        B.Back();
                    else
                        Shelve();
                    e.Handled = true;
                }

                if (e.Key == Key.F5)
                {
                    L.Refresh((int)B.ParentTab());
                    e.Handled = true;
                }
            };
            StateChanged += delegate
            {
                if (WindowState == WindowState.Minimized && !quitting)
                {
                    Shelve();
                    WindowState = WindowState.Normal;
                }
            };
            if (!lab)
            {
                SystemEvents.DisplaySettingsChanged += ScreenChange;
                SystemEvents.PowerModeChanged += PowerChange;
                SystemEvents.UserPreferenceChanged += PrefsChange;
                Application.Current.SessionEnding += delegate
                {
                    quitting = true;
                    Clean();
                };
            }

            Resize(true);
        }

        IntPtr HandleMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if ((msg == 0x02E0 || msg == 0x007E) && !dragging && !lab)
                LaterSize();
            if (msg == 0x0011 || msg == 0x0016)
                quitting = true;
            return IntPtr.Zero;
        }

        void ScreenChange(object _, EventArgs ev)
        {
            if (!quitting)
                Dispatcher.BeginInvoke(new Action(LaterSize));
        }

        void PrefsChange(object _, UserPreferenceChangedEventArgs ev)
        {
            if (ev.Category == UserPreferenceCategory.Desktop || ev.Category == UserPreferenceCategory.General)
                ScreenChange(null, null);
        }

        void PowerChange(object _, PowerModeChangedEventArgs ev)
        {
            if (ev.Mode == PowerModes.Resume && !quitting)
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    LaterSize();
                    L.Refresh(0);
                }));
        }

        void LaterSize()
        {
            if (snapQueued || dragging || quitting)
                return;
            snapQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate
            {
                snapQueued = false;
                if (!dragging && !quitting)
                    Resize(false);
            }));
        }

        public void Launch()
        {
            if (!lab)
            {
                InitTray();
                timer.Start();
                if (L.Rest.Prefs.AutoBreak)
                    L.Rest.Start(1);
                Watch.Start();
                L.Refresh(0, false);
                if (O.AutoHide && Native.Covers(IntPtr.Zero, Screen()))
                {
                    veiled = true;
                    return;
                }
            }

            Show();
            Resize(false);
            if (!lab)
            {
                O.Save();
                Dispatcher.BeginInvoke(new Action(() => B.InvalidateVisual()), DispatcherPriority.Loaded);
            }
        }

        void Pulse()
        {
            if (quitting)
                return;
            ticks++;
            if (O.AutoHide && !shelved && Clock.Stamp() > forceUntil)
            {
                Avoid(Native.Covers(hwnd, Screen()));
            }

            if (IsVisible || ticks % 5 == 1)
                L.Tick();
            if (!IsVisible)
                return;
            if (ticks % 15 == 0 && B.Current == Page.Pc)
                L.Pc.Storage();
            if (B.NeedPaint())
                B.InvalidateVisual();
        }

        public void Avoid(bool full)
        {
            if (full)
            {
                if (!veiled && IsVisible && !dragging && !shelved)
                {
                    veiled = true;
                    Hide();
                }
            }
            else if (veiled)
            {
                veiled = false;
                ShowActivated = false;
                Show();
                Resize(false);
            }
        }

        public F.Screen Screen()
        {
            return F.Screen.AllScreens.FirstOrDefault(e => string.Equals(e.DeviceName, O.Screen, StringComparison.OrdinalIgnoreCase)) ?? F.Screen.PrimaryScreen;
        }

        public double ActualScale;
        public void Resize(bool initial)
        {
            F.Screen screen = Screen();
            var area = screen.WorkingArea;
            double dpi = Native.MonitorScale(screen);
            double contentW = Board.W + 2 * Board.Pad, contentH = B.H + 2 * Board.Pad;
            double scale = Math.Min(scales[O.Size], Math.Min((area.Width - 6) / (dpi * contentW), (area.Height - 6) / (dpi * contentH)));
            ActualScale = Math.Max(.25, scale);
            inner.Width = B.Width = contentW;
            inner.Height = B.Height = contentH;
            inner.LayoutTransform = new ScaleTransform(ActualScale, ActualScale);
            Width = contentW * ActualScale;
            Height = contentH * ActualScale;
            int w = (int)Math.Ceiling(Width * dpi), h = (int)Math.Ceiling(Height * dpi);
            int x = area.Left + (int)Math.Round(Math.Max(0, area.Width - w) * O.X);
            int y = area.Top + (int)Math.Round(Math.Min(Math.Max(0, area.Height - h), area.Height * O.Y));
            if (initial || hwnd == IntPtr.Zero)
            {
                double primary = Native.MonitorScale(F.Screen.PrimaryScreen);
                Left = x / primary;
                Top = y / primary;
            }
            else
            {
                Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, 0x0014);
                B.InvalidateVisual();
            }
        }

        public string SizeTitle()
        {
            return new[]
            {
                "小号",
                "适中",
                "标准",
                "大号",
                "特大"
            }[O.Size];
        }

        public void Adjust(int by)
        {
            O.Size = Math.Max(0, Math.Min(4, O.Size + by));
            O.Save();
            Resize(false);
            B.InvalidateVisual();
        }

        public void Remember()
        {
            Native.RectPx r;
            if (!Native.GetWindowRect(hwnd, out r))
                return;
            var sc = F.Screen.FromHandle(hwnd);
            var area = sc.WorkingArea;
            O.Screen = sc.DeviceName;
            O.X = Math.Max(0, Math.Min(1, (r.L - area.Left) / (double)Math.Max(1, area.Width - r.R + r.L)));
            O.Y = Math.Max(0, Math.Min(1, (r.T - area.Top) / (double)Math.Max(1, area.Height)));
            O.Save();
        }

        public void MoveByMouse()
        {
            if (dragging || !IsVisible)
                return;
            dragging = true;
            try
            {
                DragMove();
                Remember();
            }
            catch (InvalidOperationException)
            {
            }
            finally
            {
                dragging = false;
                LaterSize();
            }
        }

        public void Recenter()
        {
            O.Screen = F.Screen.PrimaryScreen.DeviceName;
            O.X = .985;
            O.Y = .14;
            O.Save();
            if (!IsVisible)
                Reveal();
            Resize(false);
            B.Message("已放回主屏右侧");
        }

        public void Reveal()
        {
            if (quitting)
                return;
            forceUntil = Clock.Stamp() + 15;
            veiled = shelved = false;
            if (!IsVisible)
            {
                ShowActivated = false;
                Show();
            }

            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            B.Go(Page.Home);
            Resize(false);
            Native.SetWindowPos(hwnd, O.Top ? new IntPtr(-1) : IntPtr.Zero, 0, 0, 0, 0, 0x13);
            if (!lab)
            {
                L.Pc.Sample();
                L.Refresh(0, false);
            }
        }

        public void Shelve()
        {
            if (!lab && tray == null)
            {
                B.Message("托盘不可用，可在设置中退出");
                return;
            }

            shelved = true;
            veiled = false;
            Hide();
        }

        void InitTray()
        {
            try
            {
                icon = D.Icon.ExtractAssociatedIcon(Program.Exe);
                tray = new F.NotifyIcon
                {
                    Icon = icon,
                    Text = "晴窗  ·  双击显示浮窗，右键打开菜单"
                };
                tray.MouseDoubleClick += delegate (object _, F.MouseEventArgs e)
                {
                    if (e.Button == F.MouseButtons.Left)
                        Reveal();
                };
                tray.MouseClick += delegate (object _, F.MouseEventArgs e)
                {
                    if (e.Button == F.MouseButtons.Right)
                        ShowMenu();
                    else if (e.Button == F.MouseButtons.Left && !IsVisible)
                        Reveal();
                };
                tray.Visible = true;
            }
            catch (Exception e)
            {
                Store.Fault("tray", e);
            }
        }

        public void ShowMenu()
        {
            if (menu != null)
            {
                menu.Close();
                menu.Dispose();
            }

            menu = new F.ContextMenuStrip
            {
                ShowImageMargin = false,
                Font = new D.Font("Microsoft YaHei UI", 10F)
            };
            Action<string, Action> item = (text, action) =>
            {
                var m = new F.ToolStripMenuItem(text);
                m.Padding = new F.Padding(7, 4, 7, 4);
                m.Click += delegate
                {
                    Dispatcher.BeginInvoke(action);
                };
                menu.Items.Add(m);
            };
            item("显示晴窗", Reveal);
            item("移回主屏", Recenter);
            item(O.Mini ? "恢复完整模式" : "切换迷你模式", delegate
            {
                Reveal();
                B.Mini();
            });
            item(O.Top ? "取消置顶" : "始终置顶", B.Pin);
            menu.Items.Add(new F.ToolStripSeparator());
            item("切换城市", delegate
            {
                Reveal();
                B.Go(Page.City);
                Activate();
                Edit.Focus();
            });
            item(L.Rest.Visible ? L.Rest.Short : "专注与休息", delegate
            {
                Reveal();
                B.OpenLife(3);
            });
            if (L.Rest.Active)
                item(L.Rest.Paused ? "继续计时" : "暂停计时", L.Rest.Toggle);
            if (L.Rest.Active)
                item("结束本次计时", L.Rest.Reset);
            item("Codex 对话与提醒", delegate
            {
                Reveal();
                B.Go(Page.Notices);
            });
            item("Codex 历史记录", delegate
            {
                Reveal();
                B.OpenStats(Page.Quota);
            });
            item("联网软件明细", delegate
            {
                Reveal();
                B.OpenStats(Page.Traffic);
            });
            item("性能占用排行", delegate
            {
                Reveal();
                B.OpenStats(Page.Pc);
            });
            item("更换外壳", delegate
            {
                Reveal();
                B.Go(Page.Themes);
            });
            item("刷新数据", delegate
            {
                L.Refresh(0);
                B.Message("已请求更新");
            });
            item("设置", delegate
            {
                Reveal();
                B.Go(Page.Settings);
            });
            menu.Items.Add(new F.ToolStripSeparator());
            if (IsVisible)
                item("收进托盘", Shelve);
            item("退出晴窗", Quit);
            menu.Show(F.Cursor.Position);
        }

        public void OpenWeather()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://open-meteo.com/") { UseShellExecute = true });
            }
            catch
            {
                B.Message("无法打开浏览器");
            }
        }

        public void ChangeStartup(bool enabled)
        {
            StartupOn = Program.Auto(enabled);
        }

        void Clean()
        {
            if (L.Closed)
                return;
            L.Closed = true;
            timer.Stop();
            Watch.Stop();
            L.Rest.Close();
            L.Book.Stop();
            if (!lab)
            {
                SystemEvents.DisplaySettingsChanged -= ScreenChange;
                SystemEvents.PowerModeChanged -= PowerChange;
                SystemEvents.UserPreferenceChanged -= PrefsChange;
            }

            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }

            if (menu != null)
                menu.Dispose();
            if (icon != null)
                icon.Dispose();
        }

        public void Quit()
        {
            quitting = true;
            Clean();
            Close();
            if (!lab)
                Application.Current.Shutdown();
        }
    }
}
