using System;
using System.Collections.Generic;
using System.Linq;

namespace QingChuang
{
    // One durable receipt per local conversation. No titles, prompts, project paths
    // or account data are written. A newer result replaces an older unread result
    // from the same chat. A double-click or a confirmed foreground Codex visit can acknowledge it.
    public sealed class CompletionMark
    {
        public string Id = "", Published = "", Result = "", Waiting = "", Before = "";
        public long At, Slot, AtMs;
    }

    public sealed class CompletionFile
    {
        public int Format = 1;
        public long Since;
        public List<CompletionMark> Items = new List<CompletionMark>();
    }

    sealed class CompletionBook
    {
        readonly string key;
        readonly Dictionary<string, CompletionMark> data = new Dictionary<string, CompletionMark>();
        long since, slot;
        bool dirty;
        public CompletionBook(string filename)
        {
            key = filename;
            var file = Store.Read<CompletionFile>(key);
            if (file == null || file.Format != 1 || file.Items == null)
                return;
            since = file.Since;
            foreach (var r in file.Items)
            {
                if (r == null || !WorkItem.ValidId(r.Id))
                    continue;
                data[r.Id] = r;
                slot = Math.Max(slot, r.Slot);
            }
        }

        public void Start(long now)
        {
            if (since != 0)
                return;
            since = now;
            dirty = true;
        }

        public long OrderOf(string id)
        {
            CompletionMark r;
            return data.TryGetValue(id, out r) && r.Slot > 0 ? r.Slot : long.MaxValue;
        }

        void Record(CompletionMark r, string turn, long time, long exact)
        {
            if (!WorkItem.ValidId(turn) || turn == r.Result)
                return;
            r.Before = r.Result;
            r.Result = turn;
            r.Waiting = turn;
            r.At = time;
            r.AtMs = exact > 0 && exact / 1000 == time ? exact : time * 1000 + 999;
            if (r.Slot <= 0)
                r.Slot = ++slot;
            dirty = true;
        }

        public void Apply(WorkItem a, long now, bool first)
        {
            CompletionMark r;
            string pub = WorkItem.ValidId(a.Published) ? a.Published : "";
            bool validDone = a.State == WorkState.Done && WorkItem.ValidId(a.Turn);
            bool live = a.State == WorkState.Busy || a.State == WorkState.Fault || a.State == WorkState.Question;
            if (!data.TryGetValue(a.Id, out r))
            {
                data[a.Id] = r = new CompletionMark
                {
                    Id = a.Id,
                    Published = pub
                };
                dirty = true;
                if (pub != "")
                {
                    bool current = pub == a.Turn;
                    if (a.Updated >= since && (!live || current))
                        Record(r, pub, a.Updated, a.UpdatedMs);
                    else
                        r.Result = pub;
                }
            }
            else if (pub != "" && pub != r.Published)
            {
                r.Published = pub;
                dirty = true;
                // The DB may trail the stream by one event. An old receipt
                // arriving after the live event must never restore the old badge.
                if (pub != r.Before && (!validDone || pub == a.Turn))
                    Record(r, pub, a.Updated > 0 ? a.Updated : now, a.UpdatedMs);
            }

            if (validDone && a.Turn != r.Result && a.Turn != r.Before)
            {
                if (a.Changed >= since || !first && a.Changed >= now - 30)
                    Record(r, a.Turn, a.Changed, a.CompletedMs);
                else if (String.IsNullOrEmpty(r.Result))
                {
                    r.Result = a.Turn;
                    dirty = true;
                }
            }

            // A read receipt can change while the user is away. Only actual foreground visits count.
            // Use the completion event over mutable thread metadata. Old books have whole seconds.
            if (validDone && r.Waiting == a.Turn && a.CompletedMs > 0 && a.CompletedMs / 1000 == a.Changed && a.CompletedMs != r.AtMs)
            {
                r.AtMs = a.CompletedMs;
                r.At = a.Changed;
                dirty = true;
            }

            long finished = r.AtMs > 0 ? r.AtMs : r.At * 1000 + 999;
            if (r.At > 0 && a.ViewedMs > finished && a.ViewedMs <= now * 1000 + 999 && WorkItem.ValidId(r.Waiting))
            {
                // Keep a live green or red face and its slot. A failed disk write preserves the check.
                Acknowledge(a.Id, r.Waiting, live);
            }

            if (live && r.Slot <= 0)
            {
                r.Slot = ++slot;
                dirty = true;
            }

            a.PendingTurn = r.Waiting;
            a.PendingAt = r.At;
            if (!live)
            {
                if (a.HasPending)
                {
                    a.State = WorkState.Done;
                    a.Turn = r.Waiting;
                    a.Changed = r.At;
                    a.Available = true;
                }
                else
                {
                    a.State = WorkState.Off;
                    if (r.Slot > 0)
                    {
                        r.Slot = 0;
                        dirty = true;
                    }
                }
            }
        }

        public bool Save()
        {
            if (!dirty)
                return true;
            bool ok = Store.Write(key, new CompletionFile { Since = since, Items = data.Values.ToList() });
            if (ok)
                dirty = false;
            return ok;
        }

        public bool Acknowledge(string id, string turn, bool live)
        {
            CompletionMark r;
            if (!WorkItem.ValidId(turn) || !data.TryGetValue(id, out r) || r.Waiting != turn)
                return false;
            long old = r.Slot;
            r.Waiting = "";
            if (!live)
                r.Slot = 0;
            dirty = true;
            if (Save())
                return true;
            r.Waiting = turn;
            r.Slot = old;
            dirty = true;
            return false;
        }
    }
}
