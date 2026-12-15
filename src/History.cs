using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace TicketWatch
{
    /// <summary>One status event: first seen (From = null), a change, or gone (To = null).</summary>
    public sealed class HistoryEvent
    {
        public DateTime Time;
        public string Watch = "", Ticket = "", From, To;
    }

    /// <summary>Per-ticket status timeline, stored in %APPDATA%\TicketWatch\ticket-history.json (newest 2000 events).</summary>
    public static class History
    {
        const int Max = 2000;

        public static List<HistoryEvent> Load(string path)
        {
            var list = new List<HistoryEvent>();
            try
            {
                if (!File.Exists(path)) return list;
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var arr = js.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(path, Encoding.UTF8));
                if (arr == null) return list;
                foreach (var d in arr)
                {
                    DateTime t;
                    if (!DateTime.TryParse(Get(d, "Time"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) continue;
                    list.Add(new HistoryEvent { Time = t, Watch = Get(d, "Watch") ?? "", Ticket = Get(d, "Ticket") ?? "", From = Get(d, "From"), To = Get(d, "To") });
                }
            }
            catch { }
            return list;
        }

        static string Get(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
        }

        public static void Save(string path, List<HistoryEvent> events)
        {
            try
            {
                var keep = events.OrderBy(e => e.Time).Skip(Math.Max(0, events.Count - Max)).Select(e => new Dictionary<string, object>
                {
                    { "Time", e.Time.ToString("o", CultureInfo.InvariantCulture) }, { "Watch", e.Watch }, { "Ticket", e.Ticket },
                    { "From", e.From }, { "To", e.To }
                }).ToList();
                File.WriteAllText(path, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(keep), new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>Keeps a watch's history together when it's renamed (a pointed-at status is stored under the watch's name).</summary>
        public static void RenameWatch(string path, string oldName, string newName, bool picked)
        {
            if (!File.Exists(path)) return;
            var ev = Load(path);
            bool any = false;
            foreach (var e in ev)
            {
                if (e.Watch != oldName) continue;
                e.Watch = newName;
                if (picked && e.Ticket == oldName) e.Ticket = newName;
                any = true;
            }
            if (any) Save(path, ev);
        }

        /// <summary>When a watch's tickets are renamed (old name -> new name), moves their history to the new names.</summary>
        public static void RenameTickets(string path, string watch, IDictionary<string, string> renames)
        {
            if (!File.Exists(path) || renames == null || renames.Count == 0) return;
            var ev = Load(path);
            bool any = false;
            foreach (var e in ev)
            {
                string to;
                if (e.Watch == watch && e.Ticket != null && renames.TryGetValue(e.Ticket, out to)) { e.Ticket = to; any = true; }
            }
            if (any) Save(path, ev);
        }

        public static void Append(string path, IEnumerable<HistoryEvent> add)
        {
            var list = Load(path);
            list.AddRange(add);
            Save(path, list);
        }

        /// <summary>Rebuilds history from an older history.log (TicketWatch 1.x/2.0/3.0 log lines). Best effort.</summary>
        public static List<HistoryEvent> ImportFromLog(IEnumerable<string> logLines, string defaultWatch)
        {
            var events = new List<HistoryEvent>();
            var line = new Regex(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\s+(.*)$");
            var watching2 = new Regex(@"^(?:Started watching|Watching)\. Status: (.+)$");          // 1.x / 2.0
            var watching3 = new Regex(@"^(.+?): watching\. (.+)$");                                 // 3.0
            var changed = new Regex(@"^STATUS CHANGED: (.+)$");
            var pair = new Regex(@"^(.+?): (.+?) -> (.+)$");
            foreach (var raw in logLines)
            {
                var m = line.Match(raw ?? "");
                if (!m.Success) continue;
                DateTime t;
                if (!DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t)) continue;
                string msg = m.Groups[2].Value;
                if (msg.StartsWith("TEST", StringComparison.Ordinal)) continue;

                Match w;
                string watch = defaultWatch, statuses = null;
                if ((w = watching2.Match(msg)).Success) statuses = w.Groups[1].Value;
                else if ((w = watching3.Match(msg)).Success) { watch = w.Groups[1].Value; statuses = w.Groups[2].Value; }
                if (statuses != null)
                {
                    foreach (var part in statuses.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int c = part.IndexOf(": ", StringComparison.Ordinal);
                        if (c <= 0) continue;
                        string ticket = part.Substring(0, c);
                        if (ticket == "Status") ticket = watch;   // pointed-at statuses
                        events.Add(new HistoryEvent { Time = t, Watch = watch, Ticket = ticket, From = null, To = part.Substring(c + 2) });
                    }
                    continue;
                }
                if ((w = changed.Match(msg)).Success)
                {
                    foreach (var part in w.Groups[1].Value.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string p = part, wname = defaultWatch;
                        int dash = p.IndexOf(" - ", StringComparison.Ordinal);
                        if (dash > 0 && p.IndexOf(" -> ", StringComparison.Ordinal) > dash) { wname = p.Substring(0, dash); p = p.Substring(dash + 3); }
                        var pm = pair.Match(p);
                        if (pm.Success)
                        {
                            string ticket = pm.Groups[1].Value == "Status" ? wname : pm.Groups[1].Value;   // pointed-at statuses
                            events.Add(new HistoryEvent { Time = t, Watch = wname, Ticket = ticket, From = pm.Groups[2].Value, To = pm.Groups[3].Value });
                        }
                    }
                }
            }
            return events;
        }

        /// <summary>Human timeline per ticket, newest activity first:
        /// "EU107708348 (Blizzard): Opened (first seen Sun 14 Dec 00:13) → Answered (Mon 14 Dec 09:12)"</summary>
        const string ReplyNote = " (new reply or update)";   // saved in English; shown in the chosen language

        static string Shown(string to)
        {
            return to != null && to.EndsWith(ReplyNote, StringComparison.Ordinal)
                ? to.Substring(0, to.Length - ReplyNote.Length) + " (" + L.T("new reply or update") + ")" : to;
        }

        public static List<string> Timelines(List<HistoryEvent> events)
        {
            var lines = new List<string>();
            foreach (var g in events.GroupBy(e => e.Watch + "\u0001" + e.Ticket)
                                    .OrderByDescending(g => g.Max(e => e.Time)))
            {
                var evs = g.OrderBy(e => e.Time).ToList();
                var sb = new StringBuilder();
                sb.Append(evs[0].Ticket).Append(" (").Append(evs[0].Watch).Append("): ");
                string last = null;
                bool first = true;
                if (!string.IsNullOrEmpty(evs[0].From) && evs[0].To != null) { sb.Append(evs[0].From).Append(" → "); }
                foreach (var e in evs)
                {
                    if (e.To == null)
                    {
                        sb.Append(" → ").Append(L.F("no longer listed ({0})", When(e.Time)));
                        last = null;
                        continue;
                    }
                    if (e.To == last) continue;   // repeated "first seen" after a restart
                    if (!first) sb.Append(" → ");
                    sb.Append(Shown(e.To)).Append(" (").Append(e.From == null && first ? L.F("first seen {0}", When(e.Time)) : When(e.Time)).Append(")");
                    last = e.To;
                    first = false;
                }
                lines.Add(sb.ToString());
            }
            return lines;
        }

        static string When(DateTime t)
        {
            if (t.Kind == DateTimeKind.Utc) t = t.ToLocalTime();
            return t.ToString("ddd d MMM HH:mm", L.Culture);
        }
    }
}
