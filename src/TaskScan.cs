using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using IOPath = System.IO.Path;

namespace QingChuang
{
    sealed class ReadDb : IDisposable
    {
        const string lib = "winsqlite3.dll";
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_close(IntPtr db);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_prepare16_v2(IntPtr db, [MarshalAs(UnmanagedType.LPWStr)] string sql, int size, out IntPtr stmt, IntPtr end);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_step(IntPtr stmt);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(lib, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_column_text16(IntPtr stmt, int pos);
        IntPtr ptr;
        public ReadDb(string n)
        {
            var file = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", n);
            if (!File.Exists(file))
                throw new IOException("找不到本机对话索引");
            int rc = sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out ptr, 1, IntPtr.Zero);
            if (rc != 0)
            {
                Dispose();
                throw new IOException("打开只读索引失败 " + rc);
            }

            sqlite3_busy_timeout(ptr, 90);
        }

        public List<string[]> Query(string cmd)
        {
            IntPtr s;
            int rc = sqlite3_prepare16_v2(ptr, cmd, -1, out s, IntPtr.Zero);
            if (rc != 0)
                throw new IOException("读取索引失败 " + rc);
            try
            {
                var rows = new List<string[]>();
                int cnt = sqlite3_column_count(s);
                while ((rc = sqlite3_step(s)) == 100)
                {
                    var x = new string[cnt];
                    for (int i = 0; i < cnt; i++)
                    {
                        IntPtr v = sqlite3_column_text16(s, i);
                        x[i] = v == IntPtr.Zero ? "" : Marshal.PtrToStringUni(v);
                    }

                    rows.Add(x);
                }

                if (rc != 101)
                    throw new IOException("索引正忙 " + rc);
                return rows;
            }
            finally
            {
                sqlite3_finalize(s);
            }
        }

        public void Dispose()
        {
            if (ptr != IntPtr.Zero)
            {
                sqlite3_close(ptr);
                ptr = IntPtr.Zero;
            }
        }
    }

    enum WorkState
    {
        Off,
        Busy,
        Question,
        Fault,
        Done
    }

    sealed class WorkItem
    {
        public string Id, Title, Turn, Folder, Reason = "";
        public string Published = "", PendingTurn = "";
        public long Updated, PendingAt, UpdatedMs, CompletedMs, ViewedMs;
        public bool HasPending
        {
            get
            {
                return ValidId(PendingTurn);
            }
        }

        public string PendingText
        {
            get
            {
                if (!HasPending || PendingAt < 1 || PendingAt > 253402300799)
                    return "";
                DateTime d = DateTimeOffset.FromUnixTimeSeconds(PendingAt).LocalDateTime;
                return d.ToString(d.Date == DateTime.Today ? "HH:mm" : "M月d日 HH:mm") + " 完成，待查看";
            }
        }

        public WorkState State;
        public long Changed;
        public bool Available = true;
        public WorkItem Copy()
        {
            return (WorkItem)MemberwiseClone();
        }

        public string Caption
        {
            get
            {
                if (!Available && State != WorkState.Done)
                    return "状态待更新";
                switch (State)
                {
                    case WorkState.Question:
                        return "等你确认";
                    case WorkState.Fault:
                        return Reason == "retry" ? "连接正在重试" : "任务异常";
                    case WorkState.Done:
                        return "已完成";
                    case WorkState.Busy:
                        return "工作中";
                    default:
                        return "空闲";
                }
            }
        }

        public string Hint
        {
            get
            {
                return Title + "\n" + Caption + (String.IsNullOrEmpty(Folder) ? "" : "  ·  " + Folder) + (HasPending ? "\n" + PendingText : "") + "\n双击打开原对话";
            }
        }

        public static bool ValidId(string s)
        {
            Guid g;
            return Guid.TryParseExact(s, "D", out g) && s.Length == 36 && g != Guid.Empty;
        }

        public static string Address(string id)
        {
            return ValidId(id) ? "codex://threads/" + id : null;
        }
    }

    // Only keep the beginning of each structured record. Skip large media/response bodies.
    sealed class EventCursor
    {
        public long Position = -1;
        byte[] carry = new byte[0];
        bool skip;
        public void Advance(Stream f, int cap, int prefix, bool startAtEnd, Action<string> line)
        {
            long end = f.Length;
            if (Position == end)
                return;
            if (Position < 0 && startAtEnd)
            {
                Position = end;
                return;
            }

            if (Position < 0 || Position > end || end - Position > cap)
            {
                Position = Math.Max(0, end - cap);
                carry = new byte[0];
                skip = Position > 0;
            }

            if (end <= Position)
                return;
            f.Position = Position;
            byte[] buf = new byte[16384];
            while (Position < end)
            {
                int n = f.Read(buf, 0, (int)Math.Min(end - Position, buf.Length));
                if (n == 0)
                    break;
                Position += n;
                int i = 0;
                while (i < n)
                {
                    int j = Array.IndexOf(buf, (byte)10, i, n - i);
                    int take = Math.Min((j < 0 ? n : j) - i, prefix - carry.Length);
                    if (!skip && take > 0)
                    {
                        var tmp = new byte[carry.Length + take];
                        Buffer.BlockCopy(carry, 0, tmp, 0, carry.Length);
                        Buffer.BlockCopy(buf, i, tmp, carry.Length, take);
                        carry = tmp;
                    }

                    if (j < 0)
                        break;
                    if (!skip && carry.Length > 0)
                        line(Encoding.UTF8.GetString(carry));
                    carry = new byte[0];
                    skip = false;
                    i = j + 1;
                }
            }
        }

        public void Read(string path, int cap, int prefix, bool end, Action<string> line)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 8192, FileOptions.SequentialScan))
                Advance(f, cap, prefix, end, line);
        }
    }

    sealed class WorkStream
    {
        public WorkItem Now = new WorkItem();
        public EventCursor Cursor = new EventCursor();
        public string Path, Terminal = "";
        public long Last, ApproveAt, RetryAt;
        public string Pending = "";
        public bool Live
        {
            get
            {
                return Now.State == WorkState.Busy || Now.State == WorkState.Fault || Now.State == WorkState.Question;
            }
        }

        static readonly Regex Record = new Regex("^\\{\"timestamp\":\"([^\"]{15,40})\",(?:\"ordinal\":[0-9]+,)?\"type\":\"(event_msg|response_item|turn_context|token_usage_record)\",\"payload\":\\{(?:\"type\":\"([a-z_]+)\")?", RegexOptions.Compiled);
        static readonly Regex TurnField = new Regex("\"turn_id\":\"([0-9a-f-]{36})\"", RegexOptions.Compiled);
        static readonly Regex Question = new Regex("\"name\":\"(?:request_user_input(?:_async)?|functions\\.request_user_input(?:_async)?)\"", RegexOptions.Compiled);
        static readonly Regex Reply = new Regex("^\\{\"type\":\"message\",(?:\"id\":[^,]+,)?\"role\":\"user\",\"content\":\\[\\{\"type\":\"input_text\",\"text\":\"(?:<send_user_message_question_reply>|<user_input_response>)");
        public static long Seconds()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        public void Set(WorkState state, long t, string reason = "")
        {
            if (Now.State != state || Now.Reason != reason)
            {
                Now.State = state;
                Now.Changed = t;
                Now.Reason = reason;
            }

            if (state != WorkState.Question)
            {
                ApproveAt = 0;
                Pending = "";
            }

            if (state != WorkState.Fault)
                RetryAt = 0;
        }

        public void Begin(string turn, long t)
        {
            if (String.IsNullOrEmpty(turn) || turn == Terminal)
                return;
            if (Now.Turn != turn)
            {
                Now.Turn = turn;
                Now.CompletedMs = 0;
                Now.Changed = t;
                Set(WorkState.Busy, t);
            }
        }

        public void OnEvent(string line)
        {
            Match m = Record.Match(line);
            if (!m.Success)
                return;
            string type = m.Groups[2].Value, k = m.Groups[3].Value;
            if (type == "event_msg" && k != "task_started" && k != "task_complete" && k != "turn_aborted" && k != "error" && k != "stream_error" && k != "item_completed" && k != "user_message")
                return;
            if (type == "response_item" && k != "function_call" && k != "message" && k != "function_call_output" && k != "custom_tool_call_output")
                return;
            DateTimeOffset dt;
            if (!DateTimeOffset.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dt))
                return;
            long ts = dt.ToUnixTimeSeconds();
            int begin = m.Index + m.Length;
            var tg = type == "response_item" ? null : TurnField.Match(line, begin, Math.Min(380, line.Length - begin));
            string turn = tg != null && tg.Success ? tg.Groups[1].Value : "";
            if (type == "turn_context" && turn == "")
                turn = TurnField.Match(line).Groups[1].Value;
            if (type == "event_msg" && k == "task_started")
            {
                if (ts >= Last && (Last != 0 || Now.Turn == null || turn == Now.Turn))
                {
                    Begin(turn, ts);
                    Last = ts;
                }

                return;
            }

            if (turn != "" && Now.Turn != null && turn != Now.Turn)
                return;
            if (ts + 1 < Last)
                return;
            if (type == "event_msg" && (k == "task_complete" || k == "turn_aborted"))
            {
                if (turn.Length == 0)
                    turn = Now.Turn;
                Now.Turn = turn;
                Terminal = turn;
                Last = ts;
                Now.CompletedMs = k == "task_complete" ? dt.ToUnixTimeMilliseconds() : 0;
                Set(k == "task_complete" ? WorkState.Done : WorkState.Off, ts);
                return;
            }

            if (!Live && turn != "" && turn != Terminal && (type == "turn_context" || k == "item_completed" || type == "token_usage_record"))
                Begin(turn, ts);
            if (!Live)
                return;
            Last = ts;
            if (type == "event_msg" && k == "error")
            {
                Set(WorkState.Fault, ts, "error");
                return;
            }

            if (type == "response_item" && k == "function_call" && Question.IsMatch(line, begin))
            {
                Set(WorkState.Question, ts, "question");
                return;
            }

            if (Now.State == WorkState.Question)
            {
                bool answer = type == "response_item" && k == "message" && Reply.IsMatch(line.Substring(line.IndexOf("\"payload\":", StringComparison.Ordinal) + 10));
                if (answer || (Now.Reason == "permission" && ts >= ApproveAt && (k == "function_call_output" || k == "custom_tool_call_output" || k == "function_call")))
                    Set(WorkState.Busy, ts);
            }
            else if (Now.State == WorkState.Fault && ts >= Now.Changed && (k == "item_completed" || k == "function_call" || k == "function_call_output" || k == "custom_tool_call_output"))
                Set(WorkState.Busy, ts);
        }

        public void Request(long time, string kind, string request)
        {
            if (!Live || time + 2 < Last || time < Now.Changed)
                return;
            if (kind == "permission" && Now.State == WorkState.Question && Now.Reason == "question")
                return;
            Set(WorkState.Question, time, kind);
            ApproveAt = time;
            Pending = request;
        }

        public void Retry(string turn, long time, int count)
        {
            if (Now.Turn != turn || Now.State != WorkState.Busy || Last > time || count < 4)
                return;
            Set(WorkState.Fault, time, "retry");
            RetryAt = time;
        }
    }

    sealed class WorkScanner
    {
        readonly Dictionary<string, WorkStream> rows = new Dictionary<string, WorkStream>();
        readonly Dictionary<string, EventCursor> logs = new Dictionary<string, EventCursor>();
        long logId = -1;
        bool started;
        readonly DesktopVisits visits = new DesktopVisits();
        DateTime scannedDate;
        static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "sessions") + Path.DirectorySeparatorChar;
        static readonly Regex Approval = new Regex(@"\[desktop-notifications\] received approval conversationId=([0-9a-f-]{36})\b");
        static readonly Regex RetryData = new Regex(@"\bturn_id=([0-9a-f-]{36}) .*?retries=(\d+)\b");
        static readonly Regex Rid = new Regex(@"\brequestId=(\d+)\b");
        static readonly Regex DesktopQuestion = new Regex(@"kind=question notificationId=async-question-.*?""local"",""([0-9a-f-]{36})"",""([0-9a-f-]{36})""");
        static string Normal(string p, string id)
        {
            if (p.StartsWith(@"\\?\", StringComparison.Ordinal))
                p = p.Substring(4);
            p = Path.GetFullPath(p);
            return p.StartsWith(Root, StringComparison.OrdinalIgnoreCase) && p.EndsWith("-" + id + ".jsonl", StringComparison.OrdinalIgnoreCase) ? p : null;
        }

        void Notice(string line)
        {
            if (line.Length < 25 || !line.Contains("[desktop-notifications]"))
                return;
            DateTimeOffset time;
            if (!DateTimeOffset.TryParse(line.Substring(0, 24), out time))
                return;
            long ts = time.ToUnixTimeSeconds();
            if (Math.Abs(WorkStream.Seconds() - ts) > 65)
                return;
            WorkStream r;
            var a = Approval.Match(line);
            if (a.Success && rows.TryGetValue(a.Groups[1].Value, out r))
            {
                r.Request(ts, "permission", Rid.Match(line).Groups[1].Value);
                return;
            }

            var b = DesktopQuestion.Match(line);
            if (b.Success && rows.TryGetValue(b.Groups[1].Value, out r) && r.Now.Turn == b.Groups[2].Value)
                r.Request(ts, "question", "");
        }

        void ReadNotices()
        {
            var files = new HashSet<string>();
            DateTime utc = DateTime.UtcNow.Date, local = DateTime.Now.Date;
            // A launch or midnight can fall between a route and its completion.
            var days = new HashSet<DateTime>
            {
                utc,
                local
            };
            if (!started || scannedDate != local)
            {
                days.Add(utc.AddDays(-1));
                days.Add(local.AddDays(-1));
            }

            foreach (var day in days.OrderBy(day => day))
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Codex", "Logs", day.ToString("yyyy"), day.ToString("MM"), day.ToString("dd"));
                if (!Directory.Exists(folder))
                    continue;
                foreach (string file in Directory.GetFiles(folder, "codex-desktop-*-t0-*.log").OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
                {
                    files.Add(file);
                    EventCursor c;
                    if (!logs.TryGetValue(file, out c))
                        logs[file] = c = new EventCursor();
                    try
                    {
                        string source = DesktopVisits.Source(file);
                        // Only the two view records and the existing alert headers are used.
                        c.Read(file, c.Position < 0 ? 8 * 1024 * 1024 : 1048576, 1900, false, delegate (string line)
                        {
                            if (line.IndexOf("ownerRoutePath=", StringComparison.Ordinal) >= 0 || line.IndexOf(" name=thread_navigation ", StringComparison.Ordinal) >= 0)
                                visits.Observe(source, line);
                            else if (line.IndexOf("[desktop-notifications]", StringComparison.Ordinal) >= 0)
                                Notice(line);
                        });
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }

            scannedDate = local;
            foreach (string k in logs.Keys.Except(files).ToArray())
                logs.Remove(k);
        }

        void ReadRetry()
        {
            using (var data = new ReadDb("logs_2.sqlite"))
            {
                long high = long.Parse(data.Query("SELECT ifnull(max(id),0) FROM logs")[0][0]);
                long low = logId < 0 ? high - 2500 : Math.Max(logId, high - 6000);
                if (high > low)
                    foreach (var x in data.Query("SELECT ts,thread_id,substr(feedback_log_body,-420) FROM logs WHERE id>" + low + " AND id<=" + high + " AND target='codex_core::responses_retry' ORDER BY id"))
                    {
                        WorkStream row;
                        long when;
                        if (!rows.TryGetValue(x[1], out row) || !long.TryParse(x[0], out when) || when < WorkStream.Seconds() - 45)
                            continue;
                        var m = RetryData.Match(x[2]);
                        int count;
                        if (m.Success && int.TryParse(m.Groups[2].Value, out count))
                            row.Retry(m.Groups[1].Value, when, count);
                    }

                logId = high;
            }
        }

        public List<WorkItem> Read()
        {
            long now = WorkStream.Seconds();
            var active = new Dictionary<string, string>();
            bool haveMetadata = false;
            try
            {
                using (var data = new ReadDb("turn_metadata_1.sqlite"))
                {
                    foreach (var x in data.Query("SELECT rollout,turn_id FROM turns WHERE position=-1 AND final_agent_ordinal IS NULL AND id IN (SELECT max(id) FROM turns GROUP BY rollout)"))
                        if (WorkItem.ValidId(x[0]) && WorkItem.ValidId(x[1]))
                            active[x[0]] = x[1];
                }

                haveMetadata = true;
            }
            catch (IOException)
            {
            }

            string filter = "archived=0 AND source='vscode' AND attached_thread_parent_id IS NULL";
            string sel = "SELECT id,substr(coalesce(nullif(name,''),title),1,88),rollout_path,updated_at,cwd FROM threads WHERE " + filter + " AND creator_user_id IS (SELECT creator_user_id FROM threads WHERE " + filter + " AND creator_user_id IS NOT NULL ORDER BY updated_at DESC LIMIT 1)" + " AND creator_account_id IS (SELECT creator_account_id FROM threads WHERE " + filter + " AND creator_user_id IS NOT NULL ORDER BY updated_at DESC LIMIT 1)" + " ORDER BY updated_at DESC,id";
            List<string[]> list;
            using (var data = new ReadDb("state_5.sqlite"))
            {
                try
                {
                    list = data.Query(sel.Replace("cwd FROM threads", "cwd,(SELECT last_published_turn FROM thread_read_receipts WHERE thread_id=threads.id),updated_at_ms FROM threads"));
                }
                catch (IOException)
                {
                    try
                    {
                        list = data.Query(sel.Replace("cwd FROM threads", "cwd,(SELECT last_published_turn FROM thread_read_receipts WHERE thread_id=threads.id) FROM threads"));
                    }
                    catch (IOException)
                    {
                        list = data.Query(sel);
                    }
                }
            }

            // Metadata for all local chats is cheap. Only tail live or recently changed files.
            var result = new List<WorkItem>();
            var ids = new HashSet<string>();
            foreach (var x in list)
            {
                string id = x[0];
                if (!WorkItem.ValidId(id))
                    continue;
                WorkStream w;
                string turn;
                bool current = active.TryGetValue(id, out turn);
                bool known = rows.TryGetValue(id, out w);
                long updated = long.Parse(x[3]);
                string published = x.Length > 5 && WorkItem.ValidId(x[5]) ? x[5] : "";
                var meta = new WorkItem
                {
                    Id = id,
                    Updated = updated,
                    Published = published,
                    Title = Regex.Replace(x[1], @"[\p{C}\s]+", " ").Trim()
                };
                long millis;
                if (x.Length > 6 && long.TryParse(x[6], out millis) && millis / 1000 == updated)
                    meta.UpdatedMs = millis;
                meta.Title = ChatLabels.Clean(meta.Title);
                try
                {
                    meta.Folder = Path.GetFileName(x[4].TrimEnd('\\', '/'));
                }
                catch
                {
                    meta.Folder = "";
                }

                if (meta.Title.Length == 0)
                    meta.Title = String.IsNullOrEmpty(meta.Folder) ? "对话" : ChatLabels.Clean(meta.Folder);
                if (meta.Title.Length == 0)
                    meta.Title = "对话";
                if (!current && updated < now - 120 && (!known || !w.Live) && haveMetadata)
                {
                    result.Add(meta);
                    continue;
                }

                string path = null;
                try
                {
                    path = Normal(x[2], id);
                }
                catch (ArgumentException)
                {
                }
                catch (NotSupportedException)
                {
                }
                catch (IOException)
                {
                }

                if (path == null)
                {
                    meta.Available = false;
                    result.Add(meta);
                    continue;
                }

                ids.Add(id);
                bool cold = !known || w.Path != path;
                if (cold)
                {
                    rows[id] = w = new WorkStream
                    {
                        Path = path
                    };
                    w.Now.Id = id;
                    if (current)
                        w.Begin(turn, 0);
                }

                w.Now.Title = meta.Title;
                w.Now.Folder = meta.Folder;
                w.Now.Published = published;
                w.Now.Updated = updated;
                w.Now.UpdatedMs = meta.UpdatedMs;
                try
                {
                    if (!cold && current && turn != w.Now.Turn && turn != w.Terminal && w.Cursor.Position >= 0)
                        w.Begin(turn, now);
                    bool opening = w.Cursor.Position < 0;
                    w.Cursor.Read(path, opening ? 524288 : 1048576, 2200, false, w.OnEvent);
                    if (w.Live && w.Last == 0)
                    {
                        w.Last = long.Parse(x[3]);
                        if (w.Now.Changed == 0)
                            w.Now.Changed = w.Last;
                    }

                    if (w.Live && w.Now.Changed == 0)
                        w.Now.Changed = w.Last;
                    if (w.Live && !current && w.Last < now - 3600 * 12)
                        w.Set(WorkState.Off, now);
                    if (opening && !current && haveMetadata && w.Live && w.Last < now - 45)
                        w.Set(WorkState.Off, now);
                    w.Now.Available = true;
                }
                catch (IOException)
                {
                    w.Now.Available = false;
                }
                catch (UnauthorizedAccessException)
                {
                    w.Now.Available = false;
                }
            }

            foreach (string id in rows.Keys.Except(ids).ToArray())
                rows.Remove(id);
            try
            {
                ReadNotices();
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            try
            {
                if (rows.Values.Any(w => w.Live))
                    ReadRetry();
            }
            catch (IOException)
            {
            }

            started = true;
            result.AddRange(rows.Values.Select(w => w.Now.Copy()));
            foreach (var item in result)
                item.ViewedMs = visits.Last(item.Id);
            return result.OrderByDescending(a => a.Updated).ToList();
        }
    }
}
