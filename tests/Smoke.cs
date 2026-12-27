using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QingChuang
{
    // Integration tests run without displaying a window or loading any account or city.
    static class Smoke
    {
        static int checks;
        static void Check(bool success, string label)
        {
            if (!success)
                throw new InvalidOperationException(label);
            checks++;
        }

        static DrawingGroup Paint(Board view)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                typeof(Board).GetMethod("OnRender", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, new object[] { dc });
            }

            Check(group.Bounds.Width >= Board.W && group.Bounds.Height >= view.H, "empty drawing");
            return group;
        }

        static void Click(Board v, string id)
        {
            Paint(v);
            var hit = v.Hits.FirstOrDefault(b => b.Id == id);
            Check(hit != null, "missing " + id);
            hit.Click();
        }

        static WorkItem Task(string title, WorkState state, long now)
        {
            string id = Guid.NewGuid().ToString(), turn = Guid.NewGuid().ToString();
            return new WorkItem
            {
                Id = id,
                Title = title,
                Folder = "示例项目",
                State = state,
                Turn = turn,
                Updated = now,
                Changed = now,
                PendingTurn = state == WorkState.Done ? turn : "",
                PendingAt = state == WorkState.Done ? now - 90 : 0
            };
        }

        static void Populate(PanelWindow window)
        {
            var live = window.L;
            var now = Clock.Stamp();
            live.O.WeatherEnabled = true;
            live.O.City = Places.Find("杭州", 1).First();
            var weather = new Forecast
            {
                Time = now,
                Temp = 24,
                Feel = 25,
                Humidity = 56,
                IsDay = 1,
                Code = 1,
                Wind = 2.3,
                Offset = 28800,
                Key = live.O.City.Key(),
                Days = new List<DayForecast>(),
                Hours = new List<HourForecast>()
            };
            int[] codes =
            {
                1,
                0,
                2,
                61,
                3,
                1,
                0
            };
            for (int i = 0; i < 7; i++)
            {
                string date = weather.Now().AddDays(i).ToString("yyyy-MM-dd");
                weather.Days.Add(new DayForecast { Date = date, Code = codes[i], High = 27 - i % 3, Low = 17 + i % 4, Rain = i == 3 ? 77 : 10, Sunrise = date + "T06:02", Sunset = date + "T18:20" });
                for (int j = 0; j < 24; j++)
                    weather.Hours.Add(new HourForecast { Time = date + "T" + j.ToString("00") + ":00", Code = codes[i], Temp = 21 + j % 4, IsDay = j >= 6 && j < 18 ? 1 : 0, Rain = 10 });
            }

            live.Sky = weather;
            live.QuotaData = new Allowance
            {
                Time = now,
                Slots = new List<WindowLimit>
                {
                    new WindowLimit
                    {
                        Used = 32,
                        Minutes = 300,
                        Reset = now + 8100
                    },
                    new WindowLimit
                    {
                        Used = 19,
                        Minutes = 10080,
                        Reset = now + 267900
                    }
                }
            };
            live.Pc.Cpu = 17;
            live.Pc.Ram = 46;
            live.Pc.CpuName = "示例处理器";
            live.Pc.Battery = 87;
            live.Pc.Uptime = "3 小时 12 分";
            live.Pc.Total = 16;
            live.Pc.Used = 7.36;
            live.Pc.Loads = new List<double>
            {
                3,
                25,
                46,
                16,
                19,
                15,
                12,
                23,
                11,
                45,
                19,
                17
            };
            live.Sensor = new Therm
            {
                Time = now,
                Sensor = "CPU",
                Celsius = 53,
                Package = true
            };
            live.Net = new Traffic
            {
                Time = now,
                Date = DateTime.Today.ToString("yyyy-MM-dd"),
                Month = new Flow(),
                Days = Enumerable.Range(1, 7).Select(i => new Flow { Up = i * 66060288L, Down = i * 318767104L }).ToList()
            };
            var m = window.Watch;
            m.List.Clear();
            m.List.AddRange(new[] { Task("导出动画", WorkState.Fault, now), Task("发布文章", WorkState.Question, now), Task("整理表格", WorkState.Done, now), Task("绘本分镜", WorkState.Busy, now), Task("检查配音", WorkState.Busy, now) });
            m.ShortNames = ChatLabels.For(m.List);
            m.Ready = true;
        }

        static void Run(string[] args)
        {
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            var w = new PanelWindow(true);
            var b = w.B;
            var l = w.L;
            Check(!l.O.WeatherEnabled && l.Sky == null, "network opt-in");
            Check(!l.Rest.Active && !l.Rest.Prefs.AutoBreak, "timer opt-in");
            Check(Places.Find("chengdu", 1).First().Name == "成都", "city");
            Check(!WorkItem.ValidId("file:///example"), "invalid link");
            Check(!Program.Auto(null), "no startup change");
            Check(Program.Auto(true) && Program.Auto(null), "startup sandbox");
            Check(!Program.Auto(false) && !Program.Auto(null), "restore sandbox");
            Paint(b);
            Click(b, "weather");
            Check(b.Current == Page.City, "city picker");
            Paint(b);
            b.Go(Page.Home);
            Click(b, "returnTimer");
            Check(b.Current == Page.Life, "timer");
            Click(b, "start");
            Check(l.Rest.Active && !l.Rest.OnBreak, "start");
            Click(b, "pause");
            Check(l.Rest.Paused, "pause");
            Click(b, "pause");
            l.Rest.Tick(l.Rest.Due);
            Check(l.Rest.OnBreak && l.Rest.Remaining == 300, "break");
            l.Rest.Tick(l.Rest.Due);
            Check(!l.Rest.OnBreak && l.Rest.Remaining == 1500, "resume");
            Click(b, "end");
            Check(!l.Rest.Active, "stop");
            b.Back();
            Check(b.Current == Page.Home, "back");
            Populate(w);
            Check(w.Watch.Working == 2 && w.Watch.Alerts == 2 && w.Watch.Finished == 1, "task counts");
            Check(l.Sky.Valid(l.O.City) && l.QuotaData.Valid() && l.Net.Valid(), "fixtures");
            Check(l.QuotaData.Slots.First().Left() == 68, "quota math");
            var target = w.Watch.List.First(i => i.State == WorkState.Question);
            w.Watch.Open(target.Id);
            Check(w.Watch.LastTestLink == "codex://threads/" + target.Id, "simulated deep link");
            var parsed = Quota.Parse(Json.Read("{\"rateLimits\":{\"primary\":{\"usedPercent\":19,\"windowDurationMins\":10080},\"secondary\":{\"usedPercent\":32,\"windowDurationMins\":300}}}"));
            Check(parsed.Slots.Count == 2 && parsed.Slots[0].Minutes == 300, "most depleted first");
            foreach (var state in new[]
            {
                WorkState.Done,
                WorkState.Question,
                WorkState.Fault
            }

            )
            {
                int rate;
                var buf = LocalPcm.Samples(WorkSounds.FileFor(state), out rate);
                Check(rate == 44100 && buf.Length > 30000 && buf.Any(x => x != 0), "cue");
            }

            Click(b, "work-status");
            Check(b.Current == Page.Notices, "notifications");
            Click(b, "cue-toggle0");
            Check(Routine.Load().TaskCues == 6, "sound preferences");
            Click(b, "cue-toggle0");
            b.Back();
            Click(b, "quota");
            Check(b.Current == Page.Quota, "quota");
            Paint(b);
            b.Back();
            Click(b, "mini");
            Check(b.Tiny, "mini");
            Paint(b);
            b.Mini();
            foreach (var page in new[]
            {
                Page.Home,
                Page.Settings,
                Page.Themes,
                Page.Weather,
                Page.Quota,
                Page.Pc,
                Page.Traffic,
                Page.Notices
            }

            )
            {
                b.Go(page);
                Paint(b);
            }

            foreach (var page in new[]
            {
                Page.Quota,
                Page.Pc,
                Page.Traffic
            }

            )
            {
                b.OpenStats(page);
                Paint(b);
            }

            b.Go(Page.Weather);
            b.OpenLife(0);
            Paint(b);
            b.Go(Page.Home);
            l.O.Skin = 0;
            l.O.Mini = false;
            Click(b, "city");
            Click(b, "off-weather");
            Check(!l.O.WeatherEnabled && l.Sky == null && !Options.Load().WeatherEnabled, "disabled weather");
            Click(b, "city");
            Click(b, "choice0");
            Check(l.O.WeatherEnabled && Options.Load().WeatherEnabled, "enabled weather");
            Populate(w);
            b.Go(Page.Home);
            Check(!Store.WriteFailed, "test data");
            Export(w, args);
            w.Watch.Stop();
            l.Rest.Close();
            l.Book.Stop();
            app.Shutdown();
        }

        static void Picture(string name, int width, int height, Action<DrawingContext, PenBox> art)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
                art(dc, new PenBox(dc, Skin.All[1]));
            var bmp = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            bmp.Render(v);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            Directory.CreateDirectory("docs");
            using (var file = File.Create(Path.Combine("docs", name + ".png")))
                encoder.Save(file);
        }

        static void Place(DrawingContext dc, Board b, double x, double y, double zoom)
        {
            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new ScaleTransform(zoom, zoom));
            dc.DrawDrawing(Paint(b));
            dc.Pop();
            dc.Pop();
        }

        static void Export(PanelWindow w, string[] args)
        {
            if (!args.Contains("docs"))
                return;
            var b = w.B;
            Picture("overview", 1000, 528, delegate (DrawingContext g, PenBox p)
            {
                g.DrawRectangle(PenBox.Fade("F6F4E9", "CFE7DB", true), null, new Rect(0, 0, 1000, 528));
                Landscape.Draw(new PenBox(g, Skin.All[1]), 0, 136, 1040, 392, false, 1, 1);
                g.DrawRectangle(new LinearGradientBrush(PenBox.ColorOf("F3F5E9"), PenBox.ColorOf("00F3F5E9"), 90), null, new Rect(0, 0, 1000, 232));
                g.DrawRectangle(PenBox.Fade("FFF3F5E9", "00F3F5E9", true), null, new Rect(0, 0, 1000, 528));
                g.PushTransform(new TranslateTransform(51, 46));
                Landscape.Logo(g, 50);
                g.Pop();
                p.T("晴窗", 117, 70, 31, "153E36", 1);
                p.Seg(201, 57, 201, 84, "8EADA1", 1.3);
                p.T("Windows   /   Codex 桌面浮窗", 222, 71, 16, "355F56", 1);
                p.T("开了五个对话，", 52, 170, 54, "113A32", 1);
                p.T("哪个在等我？", 52, 242, 54, "0B695B", 1);
                p.T("看一眼头像，双击回到原对话。", 55, 320, 23, "204D42", 0);
                p.Box(54, 415, 268, 46, 23, "EB163E38");
                p.C("免费使用     /     MIT 开源", 188, 438, 17, "FAF9E9", 1);
                Place(g, b, 552, 21, 1.04);
            });
            b.Go(Page.Notices);
            b.O.Skin = 1;
            Picture("notices", 378, 494, delegate (DrawingContext g, PenBox p)
            {
                Place(g, b, 0, 0, 1);
            });
            b.Go(Page.Quota);
            b.O.Skin = 3;
            Picture("quota", 378, 468, delegate (DrawingContext g, PenBox p)
            {
                Place(g, b, 0, 0, 1);
            });
            b.Go(Page.Home);
            b.O.Skin = 2;
            b.OpenLife(3);
            w.L.Rest.Start(1);
            w.L.Rest.Tick(w.L.Rest.Due - 988);
            Picture("focus", 378, 518, delegate (DrawingContext g, PenBox p)
            {
                Place(g, b, 0, 0, 1);
            });
            b.Go(Page.Home);
            b.O.Mini = true;
            b.O.Skin = 1;
            Picture("mini", 378, (int)b.H + 18, delegate (DrawingContext g, PenBox p)
            {
                Place(g, b, 0, 0, 1);
            });
            w.L.Rest.Reset();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("zh-CN");
            Store.Testing = true;
            Store.Home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Run(args);
                Console.WriteLine("OK: " + checks + " checks");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
            finally
            {
                var root = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
                var folder = Path.GetFullPath(Store.Home);
                if (Directory.Exists(folder) && folder.StartsWith(Path.Combine(root, "test-"), StringComparison.OrdinalIgnoreCase) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(folder, true);
            }
        }
    }
}
