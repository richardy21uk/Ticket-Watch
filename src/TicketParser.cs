// Pure logic (no Windows APIs) so it can be unit-tested anywhere.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace TicketWatch
{
    /// <summary>Ticket key -> status, in page order.</summary>
    public sealed class Tickets
    {
        readonly List<string> ids = new List<string>();
        readonly Dictionary<string, string> status = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count { get { return ids.Count; } }
        public IList<string> Ids { get { return ids.AsReadOnly(); } }
        public bool Contains(string id) { return status.ContainsKey(id); }
        public string this[string id] { get { return status[id]; } }

        public void Set(string id, string value)
        {
            id = Sanitize(id);
            value = Sanitize(value);
            if (id.Length == 0) return;
            if (!status.ContainsKey(id)) ids.Add(id);
            status[id] = value.Length == 0 ? "Unknown" : value;
        }

        /// <summary>';' and '=' separate entries in the saved form, so keep them out of keys/values.</summary>
        static string Sanitize(string s)
        {
            return Regex.Replace((s ?? "").Replace(';', ',').Replace('=', '-'), @"\s+", " ").Trim();
        }

        public string Join(string separator)
        {
            return string.Join(separator, ids.Select(i => i + ": " + status[i]).ToArray());
        }

        public string ToStatusString()
        {
            return string.Join(";", ids.Select(i => i + "=" + status[i]).ToArray());
        }

        public static Tickets FromStatusString(string s)
        {
            var t = new Tickets();
            if (string.IsNullOrEmpty(s)) return t;
            foreach (var pair in s.Split(';'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) t.Set(pair.Substring(0, eq), pair.Substring(eq + 1));
            }
            return t;
        }
    }

    public sealed class PageRow
    {
        public string Key;         // ticket number or title
        public string Status;      // status-anchored rows only
        public List<string> Cells = new List<string>();
    }

    /// <summary>What the page-reading script returns.</summary>
    public sealed class PageData
    {
        public string Url = "";
        public string Text = "";
        public List<PageRow> StatusRows = new List<PageRow>();
        public List<PageRow> IdRows = new List<PageRow>();
        public bool PickFound;
        public string PickText = "";

        /// <summary>ExecuteScriptAsync returns the script's value JSON-encoded; our script returns a JSON string.</summary>
        public static PageData FromScriptResult(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw == "null") return null;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };
            string inner = js.Deserialize<string>(raw);
            if (string.IsNullOrEmpty(inner)) return null;
            var d = js.Deserialize<Dictionary<string, object>>(inner);
            if (d == null) return null;
            var p = new PageData();
            p.Url = Str(d, "u");
            p.Text = Str(d, "t");
            p.StatusRows = Rows(d, "statusRows", "key");
            p.IdRows = Rows(d, "idRows", "id");
            object pick;
            var pd = d.TryGetValue("pick", out pick) ? pick as IDictionary<string, object> : null;
            if (pd != null)
            {
                object f;
                p.PickFound = pd.TryGetValue("found", out f) && f is bool && (bool)f;
                p.PickText = Str(pd, "text");
            }
            return p;
        }

        static string Str(IDictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }

        static List<PageRow> Rows(IDictionary<string, object> d, string name, string keyField)
        {
            var list = new List<PageRow>();
            object v;
            if (!d.TryGetValue(name, out v) || !(v is IEnumerable) || v is string) return list;
            foreach (var item in (IEnumerable)v)
            {
                var rd = item as IDictionary<string, object>;
                if (rd == null) continue;
                var row = new PageRow { Key = Str(rd, keyField), Status = Str(rd, "status") };
                object cells;
                if (rd.TryGetValue("cells", out cells) && cells is IEnumerable && !(cells is string))
                    foreach (var c in (IEnumerable)cells) if (c != null) row.Cells.Add(Convert.ToString(c));
                if (row.Key.Length > 0) list.Add(row);
            }
            return list;
        }
    }

    public sealed class TicketChange
    {
        public string Key, From, To;

        public string Describe()
        {
            if (From == null) return "New ticket " + Key + ": " + To;
            if (To == null) return Key + " is no longer listed (closed or archived?)";
            return Key + ": " + From + " -> " + To;
        }
    }

    public static class TicketParser
    {
        /// <summary>
        /// Whole-text status words used by support sites (Zendesk, Salesforce, Blizzard, EA, Steam...), in English,
        /// German, French, Spanish, Portuguese, Italian, Polish and Dutch. Shared with the page script, so it must be
        /// valid in both .NET and JavaScript regex syntax.
        /// </summary>
        public const string StatusPattern = "^(?:" +
            // English
            @"open(?:ed)?|re-?opened|new|pending|solved|resolved|closed|answered|replied|responded|on[ -]?hold|" +
            @"in[ -]progress|in[ -]review|under[ -]review|being reviewed|escalated|submitted|received|transferred|" +
            @"completed|cancell?ed|archived|need(?:s)?[ -]more[ -]info(?:rmation)?|more info needed|" +
            @"(?:awaiting|waiting)(?:\s[^\d\n|]{0,32})?|(?:action|reply|response|input) (?:needed|required)|" +
            @"(?:your|player|customer|user) (?:reply|response|action) (?:needed|required)|" +
            // German
            @"offen|neu|gelöst|geschlossen|abgeschlossen|beantwortet|in bearbeitung|ausstehend|angehalten|eskaliert|" +
            @"(?:erneut|wieder) geöffnet|wartend|warte[nt]? auf(?:\s[^\d\n|]{0,30})?|antwort erforderlich|" +
            @"weitere informationen (?:erforderlich|benötigt)|" +
            // French
            @"ouverte?|nouveau|nouvelle|résolue?|fermée?|clôturée?|répondue?|traitée?|en cours(?: de traitement)?|" +
            @"en attente(?:\s[^\d\n|]{0,30})?|en suspens|r[ée]?ouverte?|" +
            // Spanish
            @"abiert[oa]|nuev[oa]|resuelt[oa]|cerrad[oa]|solucionad[oa]|pendiente|en espera(?:\s[^\d\n|]{0,30})?|" +
            @"esperando(?:\s[^\d\n|]{0,30})?|en curso|en progreso|en proceso|en revisión|respondid[oa]|reabiert[oa]|" +
            // Portuguese
            @"abert[oa]|nov[oa]|resolvid[oa]|fechad[oa]|encerrad[oa]|pendente|aguardando(?:\s[^\d\n|]{0,30})?|" +
            @"em andamento|em análise|em espera|reabert[oa]|" +
            // Italian
            @"apert[oa]|nuov[oa]|risolt[oa]|chius[oa]|in attesa(?:\s[^\d\n|]{0,30})?|in corso|in lavorazione|" +
            @"in revisione|rispost[oa]|riapert[oa]|" +
            // Polish
            @"otwart[ey]|now[ey]|rozwiązan[ey]|zamknięt[ey]|oczekując[ey]|oczekuje(?:\s[^\d\n|]{0,30})?|w toku|" +
            @"w trakcie(?: realizacji)?|w realizacji|odpowiedziano|ponownie otwart[ey]|" +
            // Dutch
            @"nieuw|opgelost|gesloten|in behandeling|wacht(?:end)?(?: op(?:\s[^\d\n|]{0,30})?)?|" +
            @"in afwachting(?:\s[^\d\n|]{0,30})?|beantwoord|heropend" +
            ")$";

        /// <summary>Text that looks like a ticket reference: EU107708348, #1234567, HT-ABCD-1234-EFGH, 253361987.</summary>
        public const string KeyPattern =
            @"\b[A-Z]{2,4}-?\d{5,}\b|#\d{4,}\b|\b[A-Z0-9]{2,4}(?:-[A-Z0-9]{4}){2,3}\b|\b\d{7,}\b";

        static readonly Regex StatusRe = new Regex(StatusPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Digit = new Regex(@"\d");
        static readonly Regex Ago = new Regex(@"\bago\b", RegexOptions.IgnoreCase);

        public static bool IsStatus(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 0 && s.Length <= 40 && StatusRe.IsMatch(s);
        }

        static bool PlausibleStatus(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 0 && s.Length <= 30 && !Digit.IsMatch(s) && !Ago.IsMatch(s);
        }

        /// <summary>The script config: patterns to look for, and a pointed-at element path if any.</summary>
        public static string ScriptConfig(string idPattern, string pickPath)
        {
            var d = new Dictionary<string, object>
            {
                { "statusRe", StatusPattern },
                { "keyRe", KeyPattern },
                { "idRe", string.IsNullOrEmpty(idPattern) ? null : idPattern },
                { "pick", string.IsNullOrEmpty(pickPath) ? null : pickPath }
            };
            return new JavaScriptSerializer().Serialize(d);
        }

        /// <summary>Tickets on an auto-detected page: status-word rows, plus ticket-number rows the site profile recognises.</summary>
        public static Tickets Parse(PageData p)
        {
            var t = new Tickets();
            foreach (var r in p.StatusRows) if (!t.Contains(r.Key)) t.Set(r.Key, r.Status);
            foreach (var kv in ParseIdRows(p.IdRows)) if (!t.Contains(kv.Key)) t.Set(kv.Key, kv.Value);
            return t;
        }

        /// <summary>Rows found by ticket number: status = a known status in the row, else the short piece after the number.</summary>
        public static List<KeyValuePair<string, string>> ParseIdRows(IEnumerable<PageRow> rows)
        {
            var list = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>();
            foreach (var r in rows)
            {
                if (r == null || string.IsNullOrEmpty(r.Key) || !seen.Add(r.Key)) continue;
                string status = null;
                int at = r.Cells.FindIndex(c => c.Trim() == r.Key);
                for (int i = Math.Max(at + 1, 0); i < r.Cells.Count && status == null; i++) if (IsStatus(r.Cells[i])) status = r.Cells[i].Trim();
                for (int i = 0; i < r.Cells.Count && status == null; i++) if (IsStatus(r.Cells[i])) status = r.Cells[i].Trim();
                if (status == null && at >= 0)
                    for (int i = at + 1; i < r.Cells.Count && i <= at + 2 && status == null; i++)
                        if (PlausibleStatus(r.Cells[i])) status = r.Cells[i].Trim();
                list.Add(new KeyValuePair<string, string>(r.Key, status ?? "Unknown"));
            }
            return list;
        }

        /// <summary>Fallback for profiles with a ticket-number format: the page's plain text split into lines/cells.</summary>
        public static Tickets ParseText(string text, string idPattern)
        {
            var t = new Tickets();
            if (string.IsNullOrEmpty(idPattern)) return t;
            var idRe = new Regex("^(?:" + idPattern + ")$", RegexOptions.CultureInvariant);
            var tokens = (text ?? "").Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                                     .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            for (int i = 0; i < tokens.Count; i++)
            {
                if (!idRe.IsMatch(tokens[i]) || t.Contains(tokens[i])) continue;
                string status = null;
                for (int j = i + 1; j < tokens.Count && j <= i + 4 && status == null; j++) if (IsStatus(tokens[j])) status = tokens[j];
                if (status == null && i + 1 < tokens.Count && PlausibleStatus(tokens[i + 1])) status = tokens[i + 1];
                t.Set(tokens[i], status ?? "Unknown");
            }
            return t;
        }

        /// <summary>What changed between two reads. From = null: new ticket. To = null: no longer listed.</summary>
        public static List<TicketChange> Changes(Tickets prev, Tickets now)
        {
            var list = new List<TicketChange>();
            foreach (var id in now.Ids)
            {
                if (!prev.Contains(id)) list.Add(new TicketChange { Key = id, From = null, To = now[id] });
                else if (prev[id] != now[id]) list.Add(new TicketChange { Key = id, From = prev[id], To = now[id] });
            }
            foreach (var id in prev.Ids)
                if (!now.Contains(id)) list.Add(new TicketChange { Key = id, From = prev[id], To = null });
            return list;
        }

        public static List<string> Diff(Tickets prev, Tickets now)
        {
            return Changes(prev, now).Select(c => c.Describe()).ToList();
        }

        /// <summary>Sign-in pages of the big platforms, and generic login addresses.</summary>
        public static bool IsLoginUrl(string url)
        {
            url = url ?? "";
            return Regex.IsMatch(url, @"^https?://([a-z0-9-]+\.)*(account|accounts|login|auth|signin|sso|oauth|id)\.[a-z0-9.-]+/", RegexOptions.IgnoreCase)
                || Regex.IsMatch(url, @"/(login|log-in|signin|sign-in|sign_in|oauth2?|authorize|id/login)(\b|/|\?|$)", RegexOptions.IgnoreCase);
        }

        public static bool LooksLoggedOut(string text)
        {
            return Regex.IsMatch(text ?? "", @"(log ?in|sign ?in) to (view|see|continue|access|check)( your)? (tickets?|requests?|cases?|support)", RegexOptions.IgnoreCase);
        }

        public static bool LooksEmpty(string text)
        {
            return Regex.IsMatch(text ?? "",
                @"\b(no|0) (active |open )?(tickets|requests|cases)\b|\byou (currently )?(do not|don't) have any (active |open )?(tickets|requests|cases)|\bshowing\s+0\b|\b0 results\b|no requests found" +
                @"|\bkeine (offenen |aktiven )?(tickets|anfragen|fälle)\b|\baucun(e)? (demande|requête|ticket|dossier)s?\b" +
                @"|\bno (tienes|hay) (ningún |ninguna )?(ticket|solicitud|caso)|\bnenhum(a)? (ticket|solicitação|pedido|caso)" +
                @"|\bnessun(a)? (ticket|richiesta)|\bbrak (zgłoszeń|ticketów|próśb)|\bgeen (tickets|verzoeken|aanvragen)",
                RegexOptions.IgnoreCase);
        }

        public static bool InQuietHours(int hour, int start, int end)
        {
            if (start == end) return false;
            return start < end ? (hour >= start && hour < end) : (hour >= start || hour < end);
        }
    }
}
