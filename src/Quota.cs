using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace QingChuang
{
    using Obj = Dictionary<string, object>;

    static class Quota
    {
        static string ClientPath()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
            string file = Directory.GetDirectories(root).Select(d => Path.Combine(d, "codex.exe")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (file == null)
                throw new FileNotFoundException();
            return file;
        }

        static void SetEnv(ProcessStartInfo si)
        {
            var env = si.EnvironmentVariables;
            foreach (string k in env.Keys.Cast<string>().ToArray())
                if (k.StartsWith("CODEX_", StringComparison.OrdinalIgnoreCase) || k.Equals("OPENAI_API_KEY", StringComparison.OrdinalIgnoreCase))
                    env.Remove(k);
            try
            {
                using (var reg = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    string proxy = reg.GetValue("ProxyServer") as string;
                    if (Convert.ToString(reg.GetValue("ProxyEnable")) == "1" && Regex.IsMatch(proxy ?? "", @"^127\.0\.0\.1:\d{1,5}$"))
                    {
                        env["HTTPS_PROXY"] = env["HTTP_PROXY"] = "http://" + proxy;
                        env["NO_PROXY"] = "localhost,127.0.0.1";
                    }
                }
            }
            catch
            {
            }
        }

        internal static Allowance Parse(Obj result)
        {
            var codex = Json.D(Json.D(result, "rateLimitsByLimitId"), "codex") ?? Json.D(result, "rateLimits");
            var list = new List<WindowLimit>();
            foreach (string k in new[]
            {
                "primary",
                "secondary"
            }

            )
            {
                Obj d = Json.D(codex, k);
                if (d == null)
                    continue;
                int used = Json.I(d, "usedPercent", -1);
                if (used < 0 || used > 100)
                    continue;
                long reset = (long)Json.N(Json.V(d, "resetsAt"), 0);
                list.Add(new WindowLimit { Used = used, Minutes = Json.I(d, "windowDurationMins", 0), Reset = reset });
            }

            var value = new Allowance
            {
                Time = Clock.Stamp(),
                Slots = list.OrderByDescending(x => x.Used).ThenBy(x => x.Minutes).ToList()
            };
            if (!value.Valid())
                throw new InvalidDataException();
            return value;
        }

        static Obj Call(Process p, Stopwatch sw, int id, string method, object args)
        {
            p.StandardInput.WriteLine(Json.Pack(new { id = id, method = method, @params = args }));
            p.StandardInput.Flush();
            while (sw.ElapsedMilliseconds < 18000)
            {
                Task<string> t = p.StandardOutput.ReadLineAsync();
                if (!t.Wait(Math.Max(1, 18000 - (int)sw.ElapsedMilliseconds)))
                    break;
                if (t.Result == null)
                    throw new EndOfStreamException();
                var d = Json.Read(t.Result);
                if (Json.I(d, "id", -1) == id)
                {
                    var r = Json.D(d, "result");
                    if (r == null)
                        throw new InvalidOperationException();
                    return r;
                }
            }

            throw new TimeoutException();
        }

        public static Allowance Get()
        {
            var client = ClientPath();
            var si = new ProcessStartInfo(client, "app-server --stdio --disable plugins --disable apps --disable hooks --disable computer_use -c mcp_servers={}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                WorkingDirectory = Path.GetDirectoryName(client)
            };
            SetEnv(si);
            using (var p = new Process
            {
                StartInfo = si
            }

            )
            {
                p.Start();
                var sw = Stopwatch.StartNew();
                try
                {
                    p.ErrorDataReceived += delegate
                    {
                    };
                    p.BeginErrorReadLine();
                    Call(p, sw, 1, "initialize", new { clientInfo = new { name = "qing_chuang", title = "QingChuang", version = "1.0" }, capabilities = new { experimentalApi = true } });
                    p.StandardInput.WriteLine(Json.Pack(new { method = "initialized", @params = new { } }));
                    p.StandardInput.Flush();
                    return Parse(Call(p, sw, 2, "account/rateLimits/read", new { }));
                }
                finally
                {
                    try
                    {
                        p.StandardInput.Close();
                    }
                    catch
                    {
                    }

                    try
                    {
                        if (!p.WaitForExit(1700))
                            p.Kill();
                    }
                    catch
                    {
                    }
                }
            }
        }
    }
}
