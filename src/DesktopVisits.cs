using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace QingChuang
{
    // Match a local route and the following successful foreground navigation in
    // the same renderer. Requests, read receipts and route sync alone are not views.
    sealed class DesktopVisits
    {
        sealed class Route
        {
            public string Id;
            public long Time;
        }

        readonly Dictionary<string, Route> routes = new Dictionary<string, Route>();
        readonly Dictionary<string, long> viewed = new Dictionary<string, long>();
        static readonly Regex fields = new Regex(@"(?:^| )(ownerRoutePath|windowId|originWebContentsId|rendererWindowId|rendererWebContentsId|rendererWindowFocused|rendererWindowVisible|durationMs|wallDurationMs|navigationReason|outcome|threadKind)=(\S+)", RegexOptions.Compiled);
        const string routeTag = "IAB_LIFECYCLE received browser sidebar owner sync ";
        public long Last(string id)
        {
            long t;
            return viewed.TryGetValue(id, out t) ? t : 0;
        }

        static string ReadField(Dictionary<string, string> values, string key)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : "";
        }

        // Split files in the same process have a numeric -0.log/-1.log suffix.
        public static string Source(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            int i = name.LastIndexOf('-'), num;
            return i > 0 && int.TryParse(name.Substring(i + 1), out num) ? name.Substring(0, i) : name;
        }

        public void Observe(string source, string line)
        {
            if (line.Length < 60 || line.IndexOf(" [electron-message-handler] ", StringComparison.Ordinal) < 0)
                return;
            bool route = line.IndexOf(routeTag, StringComparison.Ordinal) >= 0;
            if (!route && (line.IndexOf("client.performance.span ", StringComparison.Ordinal) < 0 || line.IndexOf(" name=thread_navigation ", StringComparison.Ordinal) < 0))
                return;
            DateTimeOffset iso;
            if (!DateTimeOffset.TryParseExact(line.Substring(0, 24), "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out iso))
                return;
            long ts = iso.ToUnixTimeMilliseconds();
            var data = new Dictionary<string, string>();
            foreach (Match m in fields.Matches(line))
                data[m.Groups[1].Value] = m.Groups[2].Value;
            int window, content;
            if (!int.TryParse(ReadField(data, route ? "windowId" : "rendererWindowId"), out window) || window < 1 || !int.TryParse(ReadField(data, route ? "originWebContentsId" : "rendererWebContentsId"), out content) || content < 1)
                return;
            string key = source + "#" + window + "#" + content;
            Route prior;
            routes.TryGetValue(key, out prior);
            if (route)
            {
                const string prefix = "/local/";
                string path = ReadField(data, "ownerRoutePath");
                if (!path.StartsWith(prefix, StringComparison.Ordinal) || !WorkItem.ValidId(path.Substring(prefix.Length)))
                {
                    routes.Remove(key);
                    return;
                }

                string id = path.Substring(prefix.Length).ToLowerInvariant();
                if (prior != null && ts < prior.Time)
                    return;
                if (prior != null && id == prior.Id && ts - prior.Time < 2200)
                    return;
                routes[key] = new Route
                {
                    Id = id,
                    Time = ts
                };
                return;
            }

            if (prior == null || ts < prior.Time)
                return;
            double duration;
            if (!double.TryParse(ReadField(data, "wallDurationMs"), NumberStyles.Float, CultureInfo.InvariantCulture, out duration) && !double.TryParse(ReadField(data, "durationMs"), NumberStyles.Float, CultureInfo.InvariantCulture, out duration))
                return;
            if (!(duration >= 0 && duration <= 120000))
                return;
            long start = ts - (long)Math.Round(duration);
            if (prior.Time < start - 1400 || prior.Time > ts)
                return;
            if (ReadField(data, "outcome") != "success")
            {
                // A superseded span can end after the next route has already arrived.
                if (prior.Time <= start + 125)
                    routes.Remove(key);
                return;
            }

            routes.Remove(key);
            if (ReadField(data, "threadKind") != "local" || ReadField(data, "rendererWindowFocused") != "true" || ReadField(data, "rendererWindowVisible") != "true")
                return;
            string reason = ReadField(data, "navigationReason");
            if (reason.IndexOf("restore", StringComparison.OrdinalIgnoreCase) >= 0 || reason.IndexOf("preload", StringComparison.OrdinalIgnoreCase) >= 0 || reason.IndexOf("background", StringComparison.OrdinalIgnoreCase) >= 0)
                return;
            // Do not acknowledge a result that arrived during loading or later.
            long entered = Math.Min(start, prior.Time);
            if (entered > Last(prior.Id))
                viewed[prior.Id] = entered;
        }
    }
}
