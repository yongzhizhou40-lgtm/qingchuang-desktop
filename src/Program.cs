using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("晴窗")]
[assembly: AssemblyProduct("晴窗")]
[assembly: AssemblyDescription("Codex 任务与额度 · 专注计时 · 天气与电脑性能")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
namespace QingChuang
{
    static class Program
    {
        public const string AppName = "晴窗";
        static Mutex single;
        static EventWaitHandle restore;
        static RegisteredWaitHandle registration;
        public static string Exe
        {
            get
            {
                return Assembly.GetExecutingAssembly().Location;
            }
        }

        public static string AutoLink
        {
            get
            {
                string folder = Store.Testing ? Path.Combine(Store.Home, "fake-start") : Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                return Path.Combine(folder, "晴窗社区版.lnk");
            }
        }

        public static bool Auto(bool? edit)
        {
            string link = AutoLink;
            if (edit == null && !File.Exists(link))
                return false;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut = null;
            try
            {
                if (edit == true)
                    Directory.CreateDirectory(Path.GetDirectoryName(link));
                shortcut = shell.CreateShortcut(link);
                bool present = File.Exists(link);
                if (present && !String.Equals(shortcut.TargetPath, Exe, StringComparison.OrdinalIgnoreCase))
                {
                    if (edit != null)
                        throw new IOException();
                    return false;
                }

                if (edit == true)
                {
                    shortcut.TargetPath = Exe;
                    shortcut.WorkingDirectory = Path.GetDirectoryName(Exe);
                    shortcut.Arguments = "--startup";
                    shortcut.IconLocation = Exe + ",0";
                    shortcut.Description = "登录时显示晴窗";
                    shortcut.WindowStyle = 1;
                    shortcut.Save();
                    return File.Exists(link);
                }

                if (edit == false && present)
                {
                    string backup = Path.Combine(Store.Data, "startup-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".lnk");
                    Directory.CreateDirectory(Store.Data);
                    File.Copy(link, backup, false);
                    File.Delete(link);
                    return false;
                }

                return present;
            }
            finally
            {
                if (shortcut != null)
                    Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("zh-CN");
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            try
            {
                string identity = @"Local\QingChuang.Community.1";
                bool fresh;
                single = new Mutex(true, identity, out fresh);
                if (!fresh)
                {
                    if (!args.Contains("--startup"))
                        try
                        {
                            using (var h = EventWaitHandle.OpenExisting(identity + ".Restore"))
                                h.Set();
                        }
                        catch
                        {
                        }

                    single.Dispose();
                    single = null;
                    return 0;
                }

                restore = new EventWaitHandle(false, EventResetMode.AutoReset, identity + ".Restore");
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
                var w = new PanelWindow(false);
                app.DispatcherUnhandledException += delegate (object sender, DispatcherUnhandledExceptionEventArgs e)
                {
                    Store.Fault("window", e.Exception);
                };
                registration = ThreadPool.RegisterWaitForSingleObject(restore, delegate
                {
                    if (!app.Dispatcher.HasShutdownStarted)
                        app.Dispatcher.BeginInvoke(new Action(w.Reveal));
                }, null, -1, false);
                app.MainWindow = w;
                w.Launch();
                return app.Run();
            }
            catch (Exception e)
            {
                Store.Fault("start", e);
                return 1;
            }
            finally
            {
                if (registration != null)
                    registration.Unregister(null);
                if (restore != null)
                    restore.Dispose();
                if (single != null)
                {
                    single.ReleaseMutex();
                    single.Dispose();
                }
            }
        }
    }
}
