using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Globalization;

namespace QingChuang
{
    // All sounds belong to this window. Never touch the Windows mixer.
    sealed class WorkSounds
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Input
        {
            public uint size, stamp;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref Input i);
        static uint InputTick()
        {
#if LAB
            // The test desktop shares GetLastInputInfo with the user's desktop.
            // Test changes in input explicitly with Tick instead.
            if(Store.Testing)return 0;
#endif
            var x = new Input
            {
                size = 8
            };
            return GetLastInputInfo(ref x) ? x.stamp : 0u;
        }

        readonly LocalChannel audio = new LocalChannel();
        readonly DispatcherTimer watch = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(115)
        };
        readonly Stopwatch elapsed = new Stopwatch();
        uint input;
        double limit;
        public string Key = "";
        public bool Preview;
        public int Priority;
        public bool Playing
        {
            get
            {
                return audio.Exists;
            }
        }

        public Action Update = delegate
        {
        };
        public WorkSounds()
        {
            watch.Tick += delegate
            {
                Tick(InputTick());
            };
            audio.Failed = delegate
            {
                Stop();
                Failed = true;
                Update();
            };
        }

        public bool Failed;
        public static string FileFor(WorkState state)
        {
            string kind = state == WorkState.Fault ? "error" : state == WorkState.Question ? "confirm" : "complete";
            return "cue:" + kind;
        }

        public void Tick(uint t)
        {
            if (!Preview && t != input || elapsed.Elapsed.TotalSeconds >= limit || !audio.Exists)
                Stop();
        }

        public static int Rank(WorkState s)
        {
            return s == WorkState.Fault ? 3 : s == WorkState.Question ? 2 : s == WorkState.Done ? 1 : 0;
        }

        public void Play(WorkItem a, int level, bool preview = false)
        {
            int rank = Rank(a.State);
            if (rank == 0 || (!preview && Playing && !Preview && Priority > rank))
                return;
            string file = FileFor(a.State);
            Stop();
            Failed = false;
            Preview = preview;
            Priority = rank;
            Key = a.Id;
            input = InputTick();
            limit = 1.5;
            elapsed.Restart();
            watch.Start();
            audio.Play(file, level * .01 * (a.State == WorkState.Fault ? .49 : 1), false, false, Stop);
            Update();
        }

        public void Stop()
        {
            if (!watch.IsEnabled && !audio.Exists && Key.Length == 0)
                return;
            watch.Stop();
            elapsed.Reset();
            audio.Stop();
            Preview = false;
            Priority = 0;
            Key = "";
            Update();
        }

        public void Close()
        {
            Stop();
        }
    }

    sealed class CodexWatch
    {
        readonly WorkScanner scanner = new WorkScanner();
        readonly DispatcherTimer read = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1400)
        };
        readonly DispatcherTimer animation = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(270)
        };
        readonly Routine pref;
        readonly Dispatcher ui;
        readonly Dictionary<string, string> seen = new Dictionary<string, string>();
        readonly CompletionBook completed;
        public readonly List<WorkItem> List = new List<WorkItem>();
        public readonly WorkSounds Sounds = new WorkSounds();
        public bool Ready, Offline;
        bool polling, closed;
        int errors;
        public Action Changed = delegate
        {
        }, Animate = delegate
        {
        };
        public Action<string, string> Notify = delegate
        {
        };
        public Action<string> LinkFail = delegate
        {
        };
        public int Working
        {
            get
            {
                return List.Count(a => a.State == WorkState.Busy);
            }
        }

        public int Alerts
        {
            get
            {
                return List.Count(a => a.State == WorkState.Question || a.State == WorkState.Fault);
            }
        }

        public int Finished
        {
            get
            {
                return List.Count(a => a.HasPending);
            }
        }

        public CodexWatch(Routine routine, string receiptKey = "codex-results")
        {
            completed = new CompletionBook(receiptKey);
            pref = routine;
            ui = Dispatcher.CurrentDispatcher;
            read.Tick += delegate
            {
                Poll();
            };
            animation.Tick += delegate
            {
                Animate();
            };
            Sounds.Update = delegate
            {
                Changed();
            };
        }

        public void Start()
        {
            read.Start();
            animation.Start();
            Poll();
        }

        public void Stop()
        {
            closed = true;
            read.Stop();
            animation.Stop();
            Sounds.Close();
            completed.Save();
        }

        void Poll()
        {
            if (closed || polling)
                return;
            polling = true;
            Task.Run(delegate
            {
                List<WorkItem> result = null;
                try
                {
                    result = scanner.Read();
                }
                catch (Exception e)
                {
                    if (errors == 0)
                        Store.Fault("status", e);
                }

                if (!closed && !ui.HasShutdownStarted)
                    ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                    {
                        polling = false;
                        if (closed)
                            return;
                        if (result == null)
                        {
                            if (++errors >= 3 && !Offline)
                            {
                                Offline = true;
                                Changed();
                            }

                            return;
                        }

                        errors = 0;
                        Accept(result, WorkStream.Seconds());
                    }));
            });
        }

        // Presentation order only. The saved slot remains the stable order inside a group.
        public static int Priority(WorkItem a)
        {
            if (a.State == WorkState.Fault)
                return 0;
            if (a.State == WorkState.Question)
                return 1;
            return a.HasPending || a.State == WorkState.Done ? 2 : 3;
        }

        void SortAndName()
        {
            List.Sort(delegate (WorkItem a, WorkItem b)
            {
                int priority = Priority(a).CompareTo(Priority(b));
                if (priority != 0)
                    return priority;
                int bySlot = completed.OrderOf(a.Id).CompareTo(completed.OrderOf(b.Id));
                return bySlot != 0 ? bySlot : StringComparer.Ordinal.Compare(a.Id, b.Id);
            });
            ShortNames = ChatLabels.For(List);
        }

        public string[] ShortNames = new string[0];
        static string Code(WorkItem a)
        {
            return a.Turn + "/" + a.State;
        }

        public void Accept(List<WorkItem> incoming, long now)
        {
            bool first = !Ready, dirty = Offline || !Ready;
            Offline = false;
            Ready = true;
            WorkItem alert = null;
            completed.Start(now);
            var ids = new HashSet<string>(incoming.Select(x => x.Id));
            var removed = List.Where(a => !ids.Contains(a.Id)).ToList();
            foreach (var a in removed)
                if (List.Remove(a))
                    dirty = true;
            foreach (var item in incoming)
            {
                var a = item.Copy();
                if (!WorkItem.ValidId(a.Id))
                    continue;
                int index = List.FindIndex(old => old.Id == a.Id);
                completed.Apply(a, now, first);
                if (!a.Available && index < 0)
                    continue;
                string oldCode;
                bool known = seen.TryGetValue(a.Id, out oldCode);
                bool changed = !known || oldCode != Code(a);
                if (a.Available)
                    seen[a.Id] = Code(a);
                if (a.State == WorkState.Off)
                {
                    if (index >= 0)
                    {
                        List.RemoveAt(index);
                        dirty = true;
                    }

                    if (Sounds.Key == a.Id && a.State != WorkState.Done)
                        Sounds.Stop();
                    continue;
                }

                if (index >= 0)
                {
                    var old = List[index];
                    if (old.Hint != a.Hint || old.Turn != a.Turn || old.State != a.State || old.PendingTurn != a.PendingTurn)
                        dirty = true;
                    List[index] = a;
                }
                else
                {
                    List.Add(a);
                    dirty = true;
                }

                if (a.State == WorkState.Busy && a.Available && Sounds.Key == a.Id)
                    Sounds.Stop();
                int rank = WorkSounds.Rank(a.State);
                if (!first && a.Available && changed && rank > 0 && a.Changed >= now - 45 && (alert == null || rank > WorkSounds.Rank(alert.State)))
                    alert = a;
            }

            if (first || dirty)
                SortAndName();
            if (!completed.Save())
                dirty = true;
            foreach (string k in seen.Keys.Where(x => !ids.Contains(x)).ToList())
                seen.Remove(k);
            if (dirty)
                Changed();
            if (alert != null)
            {
                int bit = 1 << (WorkSounds.Rank(alert.State) - 1);
                if ((pref.TaskCues & bit) != 0 && pref.TaskVolume > 0)
                    Sounds.Play(alert, pref.TaskVolume);
                if (alert.State == WorkState.Fault)
                    Notify("Codex 任务异常", alert.Title + " · " + alert.Caption);
                else if (alert.State == WorkState.Question)
                    Notify("Codex 等你确认", alert.Title);
            }
        }

        public string LastTestLink;
#if LAB
        public bool TestDenied;
#endif
        public int Opens;
        bool launching;
        public async void Open(string id)
        {
            if (launching || closed)
                return;
            var i = List.FirstOrDefault(x => x.Id == id);
            if (i == null)
                return;
            string link = WorkItem.Address(i.Id);
            if (link == null)
                return;
            try
            {
                launching = true;
                Sounds.Stop();
                if (Store.Testing)
                {
#if LAB
                    if(TestDenied){LinkFail("模拟未打开");return;}
#endif
                    LastTestLink = link;
                }
                else
                {
                    bool sent;
                    Windows.Foundation.IAsyncOperation<bool> start = null;
                    try
                    {
                        start = Windows.System.Launcher.LaunchUriAsync(new Uri(link));
                    }
                    catch
                    {
                    }

                    if (start == null)
                    {
                        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
                        sent = true;
                    }
                    else
                    {
                        int attempts = 0;
                        while (start.Status == Windows.Foundation.AsyncStatus.Started && attempts++ < 200)
                            await Task.Delay(60);
                        sent = start.Status == Windows.Foundation.AsyncStatus.Completed && start.GetResults();
                    }

                    if (!sent)
                    {
                        LinkFail("未能打开对话，请检查 Codex");
                        return;
                    }
                }

                Opens++;
                if (!closed && i.HasPending)
                {
                    var current = List.FirstOrDefault(x => x.Id == id);
                    if (current == null || current.PendingTurn != i.PendingTurn)
                        return;
                    bool busy = current.State != WorkState.Done;
                    if (!completed.Acknowledge(id, i.PendingTurn, busy))
                    {
                        LinkFail("没能保存查看记录，头像已保留");
                        return;
                    }

                    if (busy)
                    {
                        current.PendingTurn = "";
                        current.PendingAt = 0;
                    }
                    else
                        List.Remove(current);
                    SortAndName();
                    Changed();
                }
            }
            catch
            {
                LinkFail("未能打开对话，请检查 Codex");
            }
            finally
            {
                launching = false;
            }
        }
    }
}
