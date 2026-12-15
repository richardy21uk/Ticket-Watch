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
        readonly Dictionary<string, string> activity = new Dictionary<string, string>(StringComparer.Ordinal);
        // from "2 hours ago"-style text: when the last activity happened, at the earliest and at the latest
        readonly Dictionary<string, DateTime> recentEarliest = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        readonly Dictionary<string, DateTime> recentLatest = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        readonly Dictionary<string, string> recentText = new Dictionary<string, string>(StringComparer.Ordinal);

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

        /// <summary>What else the ticket's row shows (last-updated date, reply count...), used to spot new replies.</summary>
        public void SetActivity(string id, string sig)
        {
            id = Sanitize(id);
            sig = Sanitize(sig);
            if (id.Length > 0 && sig.Length > 0) activity[id] = sig;
        }

        public void SetRecent(string id, DateTime earliest, DateTime latest, string text)
        {
            id = Sanitize(id);
            if (id.Length == 0) return;
            recentEarliest[id] = earliest; recentLatest[id] = latest; recentText[id] = text ?? "";
        }

        public bool Recent(string id, out DateTime earliest, out DateTime latest, out string text)
        {
            id = Sanitize(id);
            text = recentText.ContainsKey(id) ? recentText[id] : "";
            latest = default(DateTime);
            return recentEarliest.TryGetValue(id, out earliest) & recentLatest.TryGetValue(id, out latest);
        }

        /// <summary>Saved form: "key=latest-ticks;..." (only the latest possible time is needed next check).</summary>
        public string ToRecentString()
        {
            return string.Join(";", ids.Where(i => recentLatest.ContainsKey(i))
                                       .Select(i => i + "=" + recentLatest[i].ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
        }

        public static Dictionary<string, DateTime> RecentFromString(string s)
        {
            var d = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            foreach (var kv in ActivityFromString(s))
            {
                long ticks;
                if (long.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ticks) && ticks > 0)
                    d[kv.Key] = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
            }
            return d;
        }

        public string Activity(string id)
        {
            string s;
            return activity.TryGetValue(Sanitize(id), out s) ? s : "";
        }

        public string ToActivityString()
        {
            return string.Join(";", ids.Where(i => activity.ContainsKey(i)).Select(i => i + "=" + activity[i]).ToArray());
        }

        public static Dictionary<string, string> ActivityFromString(string s)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(s)) return d;
            foreach (var pair in s.Split(';'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) d[pair.Substring(0, eq)] = pair.Substring(eq + 1);
            }
            return d;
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
        public bool Activity;      // status unchanged, but the row shows something new (a reply, a new date)
        public string Detail = "";

        public string Describe() { return Describe(false); }

        /// <summary>english: for the log, which stays in English whatever the app's language.</summary>
        public string Describe(bool english)
        {
            Func<string, object[], string> f = english ? (Func<string, object[], string>)L.English : L.F;
            if (Activity) return Detail.Length > 0 ? f("{0}: new reply or update (still {1}) - now shows {2}", new object[] { Key, To, Detail })
                                                   : f("{0}: new reply or update (still {1})", new object[] { Key, To });
            if (From == null) return f("New ticket {0}: {1}", new object[] { Key, To });
            if (To == null) return f("{0} is no longer listed (closed or archived?)", new object[] { Key });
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
            @"in afwachting(?:\s[^\d\n|]{0,30})?|beantwoord|heropend|" +
            // Russian
            @"открыт[оаы]?|открыт повторно|повторно открыт[оа]?|нов(?:ый|ая|ое)|решен[оа]?|решён|закрыт[оаы]?|в обработке|в работе|" +
            @"на рассмотрении|рассматривается|приостановлен[оа]?|отвечен[оа]?|получен ответ|выполнен[оа]?|отмен[её]н[оа]?|" +
            @"ожида(?:ет|ние|ются)(?:\s[^\d\n|]{0,30})?|в ожидании(?:\s[^\d\n|]{0,30})?|требуется (?:ваш )?ответ|" +
            // Ukrainian
            @"відкрит(?:о|ий|а)|нов(?:ий|а|е)|вирішен(?:о|а|ий)|закрит(?:о|а|ий)|в обробці|на розгляді|" +
            @"очіку(?:є|ється|вання)(?:\s[^\d\n|]{0,30})?|надано відповідь|" +
            // Turkish
            @"açık|yeni|beklemede|çözüldü|kapalı|kapatıldı|yanıtlandı|cevaplandı|[iİ]şlemde|[iİ]şleniyor|[iİ]nceleniyor|[iİ]ncelemede|" +
            @"yanıt(?:ınız)? bekleniyor|yanıt bekliyor|yeniden açıldı|" +
            // Czech
            @"otevřen[ýoa]|nový|nová|vyřešen[oýa]|uzavřen[oýa]|zavřen[oýa]|probíhá|zpracovává se|čeká(?:me)? na(?:\s[^\d\n|]{0,30})?|" +
            @"zodpovězen[oý]|znovu otevřen[oý]|" +
            // Swedish, Danish, Norwegian
            @"öppen|öppet|ny|löst|stängd|stängt|pågår|väntar(?: på(?:\s[^\d\n|]{0,30})?)?|besvarad|besvarat|återöppnad|" +
            @"åben|åpen|løst|lukket|i gang|venter(?: på(?:\s[^\d\n|]{0,30})?)?|besvaret|genåbnet|gjenåpnet|" +
            // Finnish
            @"avoin|uusi|ratkaistu|suljettu|käsittelyssä|odottaa(?:\s[^\d\n|]{0,30})?|vastattu|avattu uudelleen|" +
            // Japanese
            @"オープン|新規|保留中?|解決済み?|終了|クローズ(?:済み)?|完了|対応中|処理中|確認中|調査中|返信待ち|回答待ち|" +
            @"お客様(?:から)?の返信待ち|回答済み?|返信済み|再オープン|" +
            // Korean
            @"열림|신규|새 문의|대기\s?중|보류(?:\s?중)?|해결(?:됨|\s?완료)|종료(?:됨)?|닫힘|처리\s?중|진행\s?중|검토\s?중|" +
            @"답변\s?대기(?:\s?중)?|답변\s?완료|답변됨|다시 열림|접수(?:됨|\s?완료)?|" +
            // Chinese (Simplified, Traditional)
            @"打开|开启|已开启|新建|待处理|等待[^\d\n|]{0,15}|处理中|进行中|审核中|已解决|已关闭|已回复|已答复|重新打开|已完成|已提交|" +
            @"開啟|已開啟|待處理|處理中|進行中|審核中|已解決|已關閉|已回覆|已答覆|重新開啟|" +
            // Vietnamese
            @"đang mở|mới|đã giải quyết|đã đóng|đang xử lý|đang chờ(?:\s[^\d\n|]{0,30})?|chờ phản hồi|đã trả lời|đã mở lại|" +
            // Thai
            @"เปิดอยู่|ใหม่|แก้ไขแล้ว|ปิดแล้ว|กำลังดำเนินการ|รอ[^\d\n|]{1,30}|ตอบกลับแล้ว|" +
            // Arabic
            @"مفتوحة?|جديدة?|تم الحل|محلولة?|مغلقة?|قيد المعالجة|قيد المراجعة|بانتظار(?:\s[^\d\n|]{0,30})?|في انتظار(?:\s[^\d\n|]{0,30})?|تم الرد" +
            ")$";

        /// <summary>Text that looks like a ticket reference: EU107708348, #1234567, HT-ABCD-1234-EFGH, 253361987.</summary>
        public const string KeyPattern =
            @"\b[A-Z]{2,4}-?\d{5,}\b|#\d{4,}\b|\b[A-Z0-9]{2,4}(?:-[A-Z0-9]{4}){2,3}\b|\b\d{7,}\b";

        static readonly Regex StatusRe = new Regex(StatusPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Digit = new Regex(@"\d");
        static readonly Regex Ago = new Regex(@"\bago\b", RegexOptions.IgnoreCase);

        static readonly Regex ClosedRe = new Regex("^(?:" +
            @"solved|resolved|closed|completed|cancell?ed|archived|" +
            @"gelöst|geschlossen|abgeschlossen|" +
            @"résolue?|fermée?|clôturée?|" +
            @"resuelt[oa]|cerrad[oa]|solucionad[oa]|" +
            @"resolvid[oa]|fechad[oa]|encerrad[oa]|" +
            @"risolt[oa]|chius[oa]|" +
            @"rozwiązan[ey]|zamknięt[ey]|" +
            @"opgelost|gesloten|" +
            @"решен[оа]?|решён|закрыт[оаы]?|выполнен[оа]?|вирішен(?:о|а|ий)|закрит(?:о|а|ий)|" +
            @"çözüldü|kapalı|kapatıldı|vyřešen[oýa]|uzavřen[oýa]|zavřen[oýa]|" +
            @"löst|stängd|stängt|løst|lukket|ratkaistu|suljettu|" +
            @"解決済み?|終了|クローズ(?:済み)?|完了|해결(?:됨|\s?완료)|종료(?:됨)?|닫힘|" +
            @"已解决|已关闭|已完成|已解決|已關閉|" +
            @"đã giải quyết|đã đóng|แก้ไขแล้ว|ปิดแล้ว|تم الحل|محلولة?|مغلقة?" + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>A finished ticket: Closed, Resolved, Solved... (in the 8 languages TicketWatch reads).</summary>
        public static bool IsClosed(string status)
        {
            return ClosedRe.IsMatch((status ?? "").Trim());
        }

        /// <summary>Every ticket on the page is finished (and there is at least one).</summary>
        public static bool AllClosed(Tickets t)
        {
            return t != null && t.Count > 0 && t.Ids.All(id => IsClosed(t[id]));
        }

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
                { "errorRe", ErrorPattern },
                { "keyRe", KeyPattern },
                { "idRe", string.IsNullOrEmpty(idPattern) ? null : idPattern },
                { "pick", string.IsNullOrEmpty(pickPath) ? null : pickPath }
            };
            return new JavaScriptSerializer().Serialize(d);
        }

        /// <summary>Tickets on an auto-detected page: status-word rows, plus ticket-number rows the site profile recognises.</summary>
        public static Tickets Parse(PageData p) { return Parse(p, DateTime.Now); }

        public static Tickets Parse(PageData p, DateTime now)
        {
            var t = new Tickets();
            foreach (var r in p.StatusRows) if (!t.Contains(r.Key)) { t.Set(r.Key, r.Status); Describe(t, r.Key, r.Cells, r.Status, now); }
            foreach (var kv in ParseIdRows(p.IdRows))
                if (!t.Contains(kv.Key))
                {
                    t.Set(kv.Key, kv.Value);
                    var row = p.IdRows.FirstOrDefault(r => r.Key == kv.Key);
                    if (row != null) Describe(t, kv.Key, row.Cells, kv.Value, now);
                }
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
        static readonly Regex Relative = new Regex(@"\bago\b|\bjust now\b|\btoday\b|\byesterday\b|\bminutes?\b|\bhours?\b|\bmins?\b|\bhrs?\b|" +
            @"\bvor\b|\bheute\b|\bgestern\b|\bil y a\b|\baujourd|\bhier\b|\bhace\b|\bhoy\b|\bayer\b|\bhá\b|\bhoje\b|\bontem\b|\bfa\b|\boggi\b|\bieri\b|\btemu\b|\bdzisiaj\b|\bwczoraj\b|\bgeleden\b|\bvandaag\b|\bgisteren\b|" +
            @"назад|сегодня|вчера|тому|сьогодні|учора|\bönce\b|\bbugün\b|\bdün\b|\bpřed\b|\bdnes\b|\bvčera\b|\bsedan\b|\bidag\b|\bi dag\b|\bigår\b|\bi går\b|\bsiden\b|" +
            @"\bsitten\b|\btänään\b|\beilen\b|\btrước\b|hôm nay|hôm qua|منذ|اليوم|أمس|ที่แล้ว|วันนี้|เมื่อวาน|" +
            @"\d\s*(?:秒|分|時間|日|週間|ヶ月|か月|年|小时|小時|天|周|週|个月|個月)前|今日|昨日|今天|昨天|\d\s*(?:초|분|시간|일|주|개월|달|년)\s*전|오늘|어제",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Regex Errorish = new Regex(ErrorPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>A site's error banner ("An error occurred... Try again") in the languages TicketWatch reads - never a ticket.</summary>
        public const string ErrorPattern =
            @"an error (?:has )?occurred|error occurred|try again|something went wrong|please give it another|" +
            @"ein fehler ist aufgetreten|erneut versuchen|une erreur (?:s'est produite|est survenue)|réessayer|" +
            @"(?:se ha producido|ocurrió|se produjo) un error|vuelve a intentarlo|volver a intentar|ocorreu um erro|tente novamente|" +
            @"si è verificato un errore|riprova|wystąpił błąd|spróbuj ponownie|er is een fout opgetreden|probeer het opnieuw|" +
            @"произошла ошибка|повторите попытку|попробуйте (?:ещё|еще) раз|сталася помилка|bir hata oluştu|tekrar deneyin|" +
            @"došlo k chybě|zkuste to znovu|ett fel (?:har )?uppstod|försök igen|der opstod en fejl|det oppstod en feil|prøv igjen|prøv igen|" +
            @"tapahtui virhe|yritä uudelleen|エラーが発生しました|もう一度お試し|오류가 발생했습니다|다시 시도|发生错误|出现错误|请重试|發生錯誤|請重試|" +
            @"đã xảy ra lỗi|thử lại|เกิดข้อผิดพลาด|ลองอีกครั้ง|حدث خطأ|حاول مرة أخرى";

        /// <summary>
        /// A ticket row's other details (last-updated date, reply count, latest message...), minus its name, its status and
        /// anything relative like "2 hours ago" (that changes on its own). If this changes while the status stays the same,
        /// something new happened on the ticket.
        /// </summary>
        public static string ActivitySig(IList<string> cells, string key, string status)
        {
            if (cells == null) return "";
            var keep = new List<string>();
            foreach (var raw in cells)
            {
                string c = Regex.Replace(raw ?? "", @"\s+", " ").Trim();
                if (c.Length == 0 || c == key || c == status || (key != null && key.Length > 3 && c.Contains(key))) continue;
                if (IsStatus(c) || Relative.IsMatch(c) || Errorish.IsMatch(c)) continue;
                if (!keep.Contains(c)) keep.Add(c);
            }
            string s = string.Join(" | ", keep.ToArray());
            return s.Length > 200 ? s.Substring(0, 200) : s;
        }

        static void Describe(Tickets t, string key, IList<string> cells, string status, DateTime now)
        {
            t.SetActivity(key, ActivitySig(cells, key, status));
            // the most recent "... ago" on the row (e.g. Last update: 2 hours ago, not Created: 3 weeks ago)
            TimeSpan bestLo = TimeSpan.Zero, bestHi = TimeSpan.MaxValue;
            string bestText = null;
            foreach (var c in cells)
            {
                TimeSpan lo, hi;
                if (RelativeBounds(c, out lo, out hi) && hi < bestHi) { bestLo = lo; bestHi = hi; bestText = c.Trim(); }
            }
            if (bestText != null) t.SetRecent(key, now - bestHi, now - bestLo, bestText);
        }

        const string AgoNum = @"(\d+|an?|one|einem|einer|un[ae]?|una|um|uma|een|один|одну|одна|bir)";
        const string AgoUnit = @"(sec(?:ond)?s?|seconde?n?|segund[oa]s?|second[oi]|sekund(?:er|a|e|y|ę)?|sekunden?|секунд[ауы]?|секунд|秒|초|saniye|sekuntia?|" +
            @"min(?:ute)?s?|minuten?|minut(?:ter|er|[oiaeyę]s?)|минут[ауы]?|хвилин[иу]?|minuuttia?|分(?:鐘|钟)?|분|dakika|" +
            @"hours?|hrs?|stunden?|heures?|horas?|or[ae]|godzin[aeyę]?|uur|час(?:а|ов)?|годин[иа]?|hodin[ay]?|timm(?:ar|e)|timer?|tunti(?:a)?|giờ|時間|小时|小時|시간|saat|" +
            @"days?|tage?n?|jours?|días?|dias?|giorn[oi]|dzień|dni|dag(?:ar|e|er|en)?|дн(?:я|ей|і|ів)|день|dn[yí]|den|päivää?|ngày|日|天|일|gün|" +
            @"weeks?|wochen?|semaines?|semanas?|settiman[ae]|tydzień|tygodni[e]?|weken|недел[юиь]|тижн(?:і|ів|ень)|týd(?:en|ny|nů)|veck(?:or|a)|u[gk]er?|viikkoa?|tuần|週間|周|週|주|hafta|" +
            @"months?|monate?n?|mois|mes(?:es)?|mês|mes[ei]|miesi(?:ąc|ące|ęcy)|maand(?:en)?|месяц(?:а|ев)?|місяц(?:і|ів|ь)|měsíc[eů]?|månad(?:er)?|måned(?:er)?|kuukautta|kuukausi|tháng|ヶ月|か月|个月|個月|개월|달|ay|" +
            @"years?|jahre?n?|années?|ans?|años?|anos?|ann[oi]|rok[yů]?|lat[a]?|let|jaar|год(?:а)?|лет|рок(?:и|ів)|рік|år|vuotta|vuosi|năm|年|년|yıl)";
        static readonly Regex AgoAfter = new Regex(AgoNum + @"\s*" + AgoUnit + @"\s*(?:ago|назад|тому|전|前|önce|fa|temu|geleden|sedan|siden|sitten|trước)(?!\w)",
                                                  RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex AgoBefore = new Regex(@"(?:\bvor|\bil y a|\bhace|\bhá|\bpřed|منذ)\s+" + AgoNum + @"\s*" + AgoUnit + @"(?!\w)",
                                                   RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Which unit a matched unit word is (second, minute, hour, day, week, month, year).</summary>
        static string UnitOf(string u)
        {
            u = u.ToLowerInvariant();
            if (Regex.IsMatch(u, @"^(?:sec|second|segund|sekund|секунд|sekunt|秒|초|saniye)")) return "second";
            if (Regex.IsMatch(u, @"^(?:min|минут|хвилин|minuut|分|분|dakika)")) return "minute";
            if (Regex.IsMatch(u, @"^(?:hour|hr|stund|heure|hora|or[ae]$|godzin|uur|час|годин|hodin|timm|timer?$|tunti|giờ|時間|小时|小時|시간|saat)")) return "hour";
            if (Regex.IsMatch(u, @"^(?:day|tag|jour|día|dia|giorn|dzień|dni|dag|дн|день|dn[yí]|den$|päivä|ngày|日|天|일|gün)")) return "day";
            if (Regex.IsMatch(u, @"^(?:week|woche|semaine|semana|settiman|tydzień|tygodni|weken|недел|тижн|týd|veck|u[gk]er?$|viikko|tuần|週|周|주|hafta)")) return "week";
            if (Regex.IsMatch(u, @"^(?:month|monat|mois|mes|mês|miesi|maand|месяц|місяц|měsíc|månad|måned|kuukau|tháng|ヶ月|か月|个月|個月|개월|달|ay$)")) return "month";
            return "year";
        }

        /// <summary>
        /// "2 hours ago" -> the activity was between 2 and 3 hours ago (sites round down). "just now" -> 0-2 min,
        /// "today" -> 0-24 h, "yesterday" -> 0-48 h. False if the text isn't a relative time.
        /// </summary>
        public static bool RelativeBounds(string s, out TimeSpan lo, out TimeSpan hi)
        {
            lo = hi = TimeSpan.Zero;
            s = (s ?? "").Trim();
            if (s.Length == 0 || s.Length > 60) return false;
            string l = s.ToLowerInvariant();
            if (Regex.IsMatch(l, @"\b(just now|moments? ago|a moment ago|gerade eben|à l'instant|ahora mismo|agora mesmo|proprio ora|przed chwilą|zojuist)\b|только что|方才|刚刚|剛剛|たった今|방금")) { hi = TimeSpan.FromMinutes(2); return true; }
            Match m = AgoAfter.Match(s);
            if (!m.Success) m = AgoBefore.Match(s);
            string unit = null; int n = 0;
            if (m.Success) { n = Amount(m.Groups[1].Value); unit = UnitOf(m.Groups[2].Value); }
            if (unit != null)
            {
                TimeSpan u, uMax;
                switch (unit)
                {
                    case "second": u = uMax = TimeSpan.FromSeconds(1); break;
                    case "minute": u = uMax = TimeSpan.FromMinutes(1); break;
                    case "hour": u = uMax = TimeSpan.FromHours(1); break;
                    case "day": u = uMax = TimeSpan.FromDays(1); break;
                    case "week": u = uMax = TimeSpan.FromDays(7); break;
                    case "month": u = TimeSpan.FromDays(28); uMax = TimeSpan.FromDays(31); break;
                    default: u = TimeSpan.FromDays(365); uMax = TimeSpan.FromDays(366); break;
                }
                lo = TimeSpan.FromTicks(u.Ticks * n);
                hi = TimeSpan.FromTicks(uMax.Ticks * (n + 1));
                return true;
            }
            if (Regex.IsMatch(l, @"^(?:updated |last update:? )?(?:today|heute|aujourd'hui|hoy|hoje|oggi|dzisiaj|vandaag|сегодня|сьогодні|bugün|dnes|idag|i dag|tänään|hôm nay|今日|今天|오늘|اليوم|วันนี้)")) { hi = TimeSpan.FromHours(24); return true; }
            if (Regex.IsMatch(l, @"^(?:updated |last update:? )?(?:yesterday|gestern|hier|ayer|ontem|ieri|wczoraj|gisteren|вчера|учора|dün|včera|igår|i går|eilen|hôm qua|昨日|昨天|어제|أمس|เมื่อวาน)")) { hi = TimeSpan.FromHours(48); return true; }
            return false;
        }

        static int Amount(string s)
        {
            int n;
            return int.TryParse(s, out n) ? n : 1;   // "a", "an", "one", "einem", "un", "один", "bir"...
        }

        /// <summary>Tickets whose status is unchanged but whose row shows something new since last time.</summary>
        public static List<TicketChange> ActivityChanges(Dictionary<string, string> prevActivity, Tickets prev, Tickets now)
        {
            return ActivityChanges(prevActivity, new Dictionary<string, DateTime>(), prev, now);
        }

        public static List<TicketChange> ActivityChanges(Dictionary<string, string> prevActivity, Dictionary<string, DateTime> prevLatest, Tickets prev, Tickets now)
        {
            var list = new List<TicketChange>();
            foreach (var id in now.Ids)
            {
                string before;
                if (!prev.Contains(id) || prev[id] != now[id]) continue;     // new or status changed: reported already
                // a "... ago" that's newer than anything possible from last time = new activity (e.g. 1 week ago -> 2 hours ago)
                DateTime earliest, latest, was;
                string recentText;
                if (now.Recent(id, out earliest, out latest, out recentText) && prevLatest.TryGetValue(id, out was) && earliest > was)
                {
                    list.Add(new TicketChange { Key = id, From = now[id], To = now[id], Activity = true, Detail = recentText });
                    continue;
                }
                if (!prevActivity.TryGetValue(id, out before) || before.Length == 0) continue;
                string after = now.Activity(id);
                if (after.Length == 0 || after == before) continue;
                var old = new HashSet<string>(before.Split(new[] { " | " }, StringSplitOptions.None));
                string detail = string.Join(", ", after.Split(new[] { " | " }, StringSplitOptions.None).Where(x => !old.Contains(x)).ToArray());
                if (detail.Length > 60) detail = detail.Substring(0, 57) + "...";
                list.Add(new TicketChange { Key = id, From = now[id], To = now[id], Activity = true, Detail = detail });
            }
            return list;
        }

        /// <summary>
        /// After an update that names tickets differently (e.g. Steam rows by title instead of a label): same number of
        /// tickets, same statuses in the same order, but no names in common = the same tickets, renamed. Not an alert.
        /// </summary>
        public static bool LooksRenamed(Tickets prev, Tickets now)
        {
            if (prev.Count == 0 || prev.Count != now.Count) return false;
            if (prev.Ids.Any(now.Contains)) return false;
            for (int i = 0; i < prev.Count; i++) if (prev[prev.Ids[i]] != now[now.Ids[i]]) return false;
            return true;
        }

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
