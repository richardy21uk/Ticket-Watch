using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TicketWatch
{
    /// <summary>A remote alert: Change and Problem are urgent (ping / high priority); EveryCheck and Daily are quiet.</summary>
    public enum AlertKind { Change, Problem, EveryCheck, Daily, Test }

    /// <summary>Request bodies for each phone/chat service. Pure functions so they can be unit-tested.</summary>
    public static class Payloads
    {
        static readonly JavaScriptSerializer Js = new JavaScriptSerializer();

        public static bool Urgent(AlertKind k) { return k == AlertKind.Change || k == AlertKind.Problem || k == AlertKind.Test; }

        public static string Discord(string title, string text, AlertKind kind, int color, string url, string footer, string userId)
        {
            var embed = new Dictionary<string, object>
            {
                { "title", title },
                { "description", Cut(text, 4000) },
                { "color", color },
                { "timestamp", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture) },
            };
            if (!string.IsNullOrEmpty(footer)) embed["footer"] = new Dictionary<string, object> { { "text", Cut(footer, 2000) } };
            if (!string.IsNullOrEmpty(url)) embed["url"] = url;
            var payload = new Dictionary<string, object> { { "username", "TicketWatch" }, { "embeds", new object[] { embed } } };
            string uid = (userId ?? "").Trim();
            if (Urgent(kind) && Regex.IsMatch(uid, @"^\d{17,20}$"))
            {
                payload["content"] = "<@" + uid + ">";
                payload["allowed_mentions"] = new Dictionary<string, object> { { "users", new object[] { uid } } };
            }
            else payload["allowed_mentions"] = new Dictionary<string, object> { { "parse", new object[0] } };
            return Js.Serialize(payload);
        }

        /// <summary>ntfy "publish as JSON" body (POST to the server root).</summary>
        public static string Ntfy(string topic, string title, string text, AlertKind kind, string url)
        {
            var d = new Dictionary<string, object>
            {
                { "topic", topic }, { "title", title }, { "message", Cut(text, 3500) },
                { "priority", Urgent(kind) ? 4 : (kind == AlertKind.Daily ? 2 : 3) },
                { "tags", new object[] { kind == AlertKind.Problem ? "warning" : kind == AlertKind.Change ? "bell" : "ticket" } },
            };
            if (!string.IsNullOrEmpty(url)) d["click"] = url;
            return Js.Serialize(d);
        }

        public static string Telegram(string chatId, string title, string text, AlertKind kind, string url)
        {
            string body = title + "\n" + text + (string.IsNullOrEmpty(url) ? "" : "\n" + url);
            object chat = Regex.IsMatch(chatId ?? "", @"^-?\d+$") ? (object)long.Parse(chatId, CultureInfo.InvariantCulture) : chatId;
            return Js.Serialize(new Dictionary<string, object>
            {
                { "chat_id", chat }, { "text", Cut(body, 4000) },
                { "disable_notification", !Urgent(kind) }, { "disable_web_page_preview", true }
            });
        }

        public static string Pushover(string appToken, string userKey, string title, string text, AlertKind kind, string url)
        {
            var d = new Dictionary<string, object>
            {
                { "token", appToken }, { "user", userKey }, { "title", Cut(title, 250) }, { "message", Cut(text, 1000) },
                { "priority", Urgent(kind) ? 1 : (kind == AlertKind.Daily ? -1 : 0) }
            };
            if (!string.IsNullOrEmpty(url)) { d["url"] = url; d["url_title"] = L.T("Open ticket page"); }
            return Js.Serialize(d);
        }

        static string Cut(string s, int max) { s = s ?? ""; return s.Length > max ? s.Substring(0, max - 3) + "..." : s; }

        // ---- validation of what users paste
        public static bool IsDiscordWebhook(string v) { return Regex.IsMatch(v ?? "", @"^https://(ptb\.|canary\.)?(discord|discordapp)\.com/api/webhooks/\d+/[\w-]+$"); }
        public static bool IsDiscordUser(string v) { return Regex.IsMatch(v ?? "", @"^\d{17,20}$"); }
        public static bool IsNtfyTopic(string v) { return Regex.IsMatch(v ?? "", @"^[-_A-Za-z0-9]{1,64}$"); }
        public static bool IsHttpsUrl(string v) { Uri u; return Uri.TryCreate(v ?? "", UriKind.Absolute, out u) && u.Scheme == "https"; }
        public static bool IsTelegramToken(string v) { return Regex.IsMatch(v ?? "", @"^\d{5,}:[\w-]{30,}$"); }
        public static bool IsTelegramChat(string v) { return Regex.IsMatch(v ?? "", @"^(-?\d+|@[A-Za-z0-9_]{5,})$"); }
        public static bool IsPushoverKey(string v) { return Regex.IsMatch(v ?? "", @"^[A-Za-z0-9]{30}$"); }
    }

    /// <summary>Sends to every configured service. Never throws; returns per-service results for tests.</summary>
    sealed class Notifier
    {
        /// <summary>Marks a test result as sent or failed (not words, so translations don't break the check).</summary>
        public const string OkMark = "\u2713", FailMark = "\u2717";

        readonly Config cfg;
        public Notifier(Config cfg) { this.cfg = cfg; }

        public bool AnyConfigured
        {
            get { return Discord || Ntfy || Telegram || Pushover; }
        }

        bool Discord { get { return !string.IsNullOrEmpty(cfg.DiscordWebhook); } }
        bool Ntfy { get { return !string.IsNullOrEmpty(cfg.NtfyTopic); } }
        bool Telegram { get { return !string.IsNullOrEmpty(cfg.TelegramToken) && !string.IsNullOrEmpty(cfg.TelegramChatId); } }
        bool Pushover { get { return !string.IsNullOrEmpty(cfg.PushoverUser) && !string.IsNullOrEmpty(cfg.PushoverToken); } }

        public string ConfiguredNames()
        {
            var n = new List<string>();
            if (Discord) n.Add("Discord");
            if (Ntfy) n.Add("ntfy");
            if (Telegram) n.Add("Telegram");
            if (Pushover) n.Add("Pushover");
            return n.Count == 0 ? "none" : string.Join(", ", n.ToArray());
        }

        /// <summary>Sends to all configured services (or only the named one). Returns "Service: ok/error" lines.</summary>
        public async Task<List<string>> Send(string title, string text, AlertKind kind, int color, string url, string footer, string only = null)
        {
            var results = new List<string>();
            var jobs = new List<Task<string>>();
            if (Discord && (only == null || only == "Discord"))
                jobs.Add(Post("Discord", cfg.DiscordWebhook, Payloads.Discord(title, text, kind, color, url, footer, cfg.DiscordUserId)));
            if (Ntfy && (only == null || only == "ntfy"))
                jobs.Add(Post("ntfy", (string.IsNullOrEmpty(cfg.NtfyServer) ? "https://ntfy.sh" : cfg.NtfyServer.TrimEnd('/')) + "/",
                              Payloads.Ntfy(cfg.NtfyTopic, title, text + (string.IsNullOrEmpty(footer) ? "" : "\n" + footer), kind, url)));
            if (Telegram && (only == null || only == "Telegram"))
                jobs.Add(Post("Telegram", "https://api.telegram.org/bot" + cfg.TelegramToken + "/sendMessage",
                              Payloads.Telegram(cfg.TelegramChatId, title, text, kind, url)));
            if (Pushover && (only == null || only == "Pushover"))
                jobs.Add(Post("Pushover", "https://api.pushover.net/1/messages.json",
                              Payloads.Pushover(cfg.PushoverToken, cfg.PushoverUser, title, text, kind, url)));
            foreach (var j in jobs) results.Add(await j);
            return results;
        }

        static async Task<string> Post(string service, string url, string json)
        {
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.ContentType] = "application/json";
                    wc.Headers[HttpRequestHeader.UserAgent] = "TicketWatch/" + App.Version;
                    wc.Encoding = Encoding.UTF8;
                    await wc.UploadStringTaskAsync(new Uri(url), "POST", json);
                }
                return OkMark + " " + L.F("{0}: sent", service);
            }
            catch (Exception ex)
            {
                string why = Describe(service, ex);
                Log.Write(service + " message failed: " + why);
                return FailMark + " " + L.F("{0}: failed - {1}", service, why);
            }
        }

        static string Describe(string service, Exception ex)
        {
            var we = ex as WebException;
            var resp = we != null ? we.Response as HttpWebResponse : null;
            if (resp == null) return ex.Message;
            int code = (int)resp.StatusCode;
            if (code == 401 || code == 403) return L.F("the key/token was rejected ({0})", code);
            if (code == 404) return service == "Discord" ? L.T("this webhook doesn't exist any more (404)") : L.T("not found - check the address/IDs (404)");
            if (code == 400) return L.T("the service rejected the details - check them (400)");
            if (code == 429) return L.T("rate limited - too many messages (429)");
            return code + " " + resp.StatusDescription;
        }
    }
}
