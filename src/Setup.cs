using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Linq;
using System.Collections.Generic;

namespace QingChuang
{
    sealed partial class Board
    {
        int SearchVersion, Offset;
        bool Searching;
        List<City> Rows = new List<City>();
        string Query = "", Note = "";
        DispatcherTimer debounce;
        public void SetupSearch()
        {
            debounce = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(165)
            };
            debounce.Tick += delegate
            {
                debounce.Stop();
                if (Current == Page.City)
                    LocalCities();
            };
            Host.Edit.TextChanged += delegate
            {
                SearchVersion++;
                Searching = false;
                debounce.Stop();
                if (Current == Page.City)
                    debounce.Start();
                InvalidateVisual();
            };
            Host.Edit.PreviewKeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    debounce.Stop();
                    if (Query != Host.Edit.Text.Trim())
                        LocalCities();
                    if (Rows.Count > 0 && Query != "")
                        Choose(Rows[0]);
                    else if (Query != "")
                        GlobalCities();
                    e.Handled = true;
                }
            };
        }

        void InitCity()
        {
            Host.Edit.Visibility = Visibility.Visible;
            Host.Edit.Text = "";
            Host.Edit.Foreground = PenBox.B(S.Ink);
            Host.Edit.CaretBrush = PenBox.B(S.Accent);
            System.Windows.Automation.AutomationProperties.SetName(Host.Edit, "搜索城市、区县或拼音");
            debounce.Stop();
            LocalCities();
        }

        void Choose(City c)
        {
            if (!O.WeatherEnabled || !O.City.Same(c))
            {
                L.Select(c);
            }

            Go(returnPage == Page.Weather ? Page.Weather : Page.Home);
            Message("已切换到 " + c.Name);
        }

        void LocalCities()
        {
            Query = Host.Edit.Text.Trim();
            Offset = 0;
            Searching = false;
            if (Query.Length == 0)
            {
                Rows = new List<City>(O.Recent);
                foreach (var name in new[]
                {
                    "北京",
                    "上海",
                    "广州",
                    "深圳",
                    "成都",
                    "杭州",
                    "重庆",
                    "西安",
                    "南京",
                    "武汉",
                    "苏州",
                    "天津"
                }

                )
                {
                    var c = Places.Find(name, 1).FirstOrDefault();
                    if (c != null && (!O.WeatherEnabled || !O.City.Same(c)) && !Rows.Any(x => x.Same(c)))
                        Rows.Add(c);
                    if (Rows.Count >= 7)
                        break;
                }

                Note = O.Recent.Count > 0 ? "最近使用和常用城市" : "常用城市";
            }
            else
            {
                Rows = Places.Find(Query, 200);
                Note = Rows.Count == 0 ? "本地未匹配" : "本地匹配  " + (Rows.Count == 200 ? "200+" : Rows.Count.ToString()) + "  个";
            }

            InvalidateVisual();
        }

        void GlobalCities()
        {
            if (Searching)
                return;
            debounce.Stop();
            if (Host.Edit.Text.Trim() != Query)
                LocalCities();
            if (Query.Length == 0)
            {
                Host.Edit.Focus();
                Message("先输入城市名称");
                return;
            }

            int generation = ++SearchVersion;
            string q = Query;
            Searching = true;
            Note = "正在查找…";
            InvalidateVisual();
            L.Run("cities", () => Places.World(q), delegate (List<City> cities)
            {
                if (generation != SearchVersion || Current != Page.City)
                    return;
                Offset = 0;
                Searching = false;
                if (cities == null)
                {
                    Note = "联网失败，仍可本地查找";
                    InvalidateVisual();
                    return;
                }

                Rows = cities;
                Note = Rows.Count > 0 ? "全球匹配  " + Rows.Count + "  个" : "未找到匹配城市";
                InvalidateVisual();
            });
        }

        void CitiesView(PenBox b)
        {
            Header(b, "选择城市", O.WeatherEnabled ? "当前 · " + O.City.Name : "按需开启", false, false);
            b.Box(16, 60, 234, 37, 11, S.Wash);
            b.Glyph("find", 33, 78, 16, S.Muted);
            if (Host.Edit.Text.Length == 0)
                b.T("城市、区县或拼音", 51, 78, 13, S.Muted);
            else
                Icon(b, "clear", "清空", "close", 233, 78, 13, S.Muted, delegate
                {
                    Host.Edit.Text = "";
                    Host.Edit.Focus();
                }, 25);
            Pill(b, "world", Searching ? "查找中" : "全球搜索", 257, 60, 86, 37, GlobalCities, true);
            b.T(Note, 19, 116, 12, S.Muted, 1, 206);
            if (Rows.Count > 7)
            {
                b.R((Offset + 1) + "–" + Math.Min(Offset + 7, Rows.Count), 278, 116, 12, S.Muted);
                Icon(b, "prevPage", "上一页", "prev", 298, 116, 14, S.Muted, delegate
                {
                    Offset = Math.Max(0, Offset - 7);
                    InvalidateVisual();
                }, 27);
                Icon(b, "nextPage", "下一页", "next", 329, 116, 14, S.Muted, delegate
                {
                    Offset = Math.Min(Rows.Count - 7, Offset + 7);
                    InvalidateVisual();
                }, 27);
            }
            else if (O.Recent.Count > 0 && Query == "")
            {
                b.R("清空最近", 339, 116, 11.8, S.Muted);
                Add("forget", "只清空最近使用的城市", 270, 104, 75, 25, delegate
                {
                    O.Recent.Clear();
                    O.Save();
                    LocalCities();
                });
            }

            if (Rows.Count == 0)
            {
                b.C("试试城市简称或拼音", 180, 214, 15.2, S.Ink, 1);
                b.C("海外城市可输入英文名，再点「全球搜索」", 180, 246, 12.5, S.Muted);
            }

            for (int i = 0; i < Math.Min(7, Rows.Count - Offset); i++)
            {
                var c = Rows[Offset + i];
                double y = 149 + i * 35.2;
                string id = "choice" + i;
                if (Hot(id))
                    b.Box(13, y - 16.5, 334, 33, 8, S.Wash);
                bool same = O.WeatherEnabled && O.City.Same(c);
                b.T(c.Name, 22, y, 14.2, same ? S.Accent : S.Ink, 1, 128);
                b.R(c.Region, 315, y, 12.2, S.Muted, 0, 158);
                b.Glyph(same ? "check" : "next", 333, y, 13, same ? S.Accent : S.Muted);
                Add(id, c.Name + " · " + c.Region, 14, y - 17, 330, 34, () => Choose(c));
            }

            b.Rule(385);
            b.C("选定城市后，将用城市坐标向 Open-Meteo 查天气", 180, 400, 11.7, S.Muted);
            if (O.WeatherEnabled)
            {
                b.C("停用天气", 180, 419, 11.8, S.Accent, 1);
                Add("off-weather", "停止自动获取天气", 108, 408, 144, 25, delegate
                {
                    O.WeatherEnabled = false;
                    O.Save();
                    L.DisableWeather();
                    Go(Page.Home);
                });
            }
            else
                b.C("全球搜索使用 Open-Meteo / GeoNames", 180, 418, 10.8, S.Muted);
        }

        void ThemesView(PenBox b)
        {
            Header(b, "更换外壳", "点击立即预览", false, false);
            for (int i = 0; i < Skin.All.Length; i++)
            {
                var skin = Skin.All[i];
                double x = 17 + (i % 2) * 166, y = 63 + 104 * (i / 2);
                bool on = i == O.Skin;
                string id = "skin" + i;
                double r = Math.Min(14, skin.Radius * .66);
                b.G.PushClip(new RectangleGeometry(new Rect(x, y, 158, 92), r, r));
                b.Box(x, y, 158, 92, 0, skin.Body);
                b.G.PushTransform(new TranslateTransform(x - 62, y - 15));
                Landscape.Draw(new PenBox(b.G, skin), 0, 0, 223, 83, true, 0, 1);
                b.G.Pop();
                b.T(skin.Name, x + 12, y + 77, 13.2, skin.Ink, 1);
                if (on)
                    b.Glyph("check", x + 139, y + 77, 16, skin.Accent, 2.4);
                b.G.Pop();
                b.Rim(x, y, 158, 92, r, on ? S.Accent : Hot(id) ? S.Muted : S.Line, on ? 2.2 : 1.1);
                Add(id, skin.Name, x, y, 158, 92, delegate
                {
                    O.Skin = skin.Id;
                    O.Save();
                    InvalidateVisual();
                });
            }

            b.T("窗口大小", 198, 285, 13, S.Muted);
            b.C(Host.SizeTitle(), 263, 324, 15, S.Ink, 1);
            Icon(b, "smaller", "缩小浮窗", "minus", 207, 324, 18, S.Accent, () => Host.Adjust(-1), 34);
            Icon(b, "larger", "放大浮窗", "plus", 321, 324, 18, S.Accent, () => Host.Adjust(1), 34);
            Pill(b, "done", "返回查看", 17, 383, 326, 35, Back, true);
        }

        void Switch(PenBox b, string id, double y, string title, string hint, bool active, Action fn)
        {
            if (Hot(id))
                b.Box(10, y - 23, 340, 50, 10, S.Wash);
            b.T(title, 20, y - 5.8, 14, S.Ink, 1);
            b.T(hint, 20, y + 13, 11.8, S.Muted, 0, 249);
            b.Box(299, y - 10, 39, 22, 11, active ? S.Accent : S.Line);
            b.Orb(active ? 327 : 310, y + 1, 8, 8, active ? S.Body : S.Muted);
            Add(id, hint, 11, y - 22, 338, 49, fn);
        }

        public void StartupToggle()
        {
            try
            {
                Host.ChangeStartup(!Host.StartupOn);
                Message(Host.StartupOn ? "已开启登录自启" : "已关闭登录自启");
            }
            catch (Exception e)
            {
                Store.Fault("startup", e);
                Message("未能修改自启，请检查启动目录");
            }

            InvalidateVisual();
        }

        void Preferences(PenBox b)
        {
            Header(b, "晴窗设置", "社区版 1.0", false, false);
            Switch(b, "startup", 78, "开机自动启动", "登录 Windows 后显示浮窗", Host.StartupOn, StartupToggle);
            Switch(b, "top", 131, "始终置顶", "在其他普通窗口上方显示", O.Top, Pin);
            Switch(b, "auto", 184, "全屏时自动避让", "播放影片或全屏创作时暂时隐藏", O.AutoHide, delegate
            {
                O.AutoHide = !O.AutoHide;
                O.Save();
            });
            b.Rule(217);
            b.T("外观与城市", 20, 241, 12.5, S.Muted);
            Pill(b, "skins", S.Name + "  ›", 96, 226, 113, 31, () => Go(Page.Themes));
            Pill(b, "places", (O.WeatherEnabled ? O.City.Name : "选城市") + "  ›", 216, 226, 124, 31, () => Go(Page.City));
            b.T("大小", 20, 281, 13.5, S.Muted);
            Icon(b, "shrink", "缩小", "minus", 100, 281, 18, S.Accent, () => Host.Adjust(-1), 30);
            b.C(Host.SizeTitle(), 145, 281, 13.6, S.Ink, 1);
            Icon(b, "grow", "放大", "plus", 190, 281, 18, S.Accent, () => Host.Adjust(1), 30);
            Pill(b, "reset", "回到主屏", 224, 266, 116, 30, Host.Recenter);
            b.T("不透明度", 20, 320, 13, S.Muted);
            for (int i = 0; i < 4; i++)
            {
                int a = 70 + i * 10;
                Pill(b, "opacity" + a, a + "%", 96 + i * 62, 305, 57, 30, delegate
                {
                    O.Opacity = a;
                    Host.Opacity = O.Opacity / 100.0;
                    O.Save();
                    InvalidateVisual();
                }, O.Opacity == a);
            }

            b.Rule(349);
            b.C("拖动顶部移动  ·  右键菜单  ·  双击托盘图标找回", 180, 368, 11.8, S.Muted);
            Pill(b, "tray", "收进托盘", 18, 386, 156, 29, Host.Shelve);
            Pill(b, "exit", "退出晴窗", 186, 386, 156, 29, Host.Quit);
        }
    }
}
