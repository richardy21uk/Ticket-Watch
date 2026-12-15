using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using TicketWatch;

namespace TicketWatch
{
    static class Tests
    {
        static int failed, passed;

        static void Eq(string name, object expected, object actual)
        {
            if (Equals(expected, actual)) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + name + "\n   expected: " + expected + "\n   actual:   " + actual);
        }

        static PageRow Row(string key, string status, params string[] cells)
        {
            var r = new PageRow { Key = key, Status = status ?? "" };
            r.Cells.AddRange(cells);
            return r;
        }

        static int Main()
        {
            // --- status words
            foreach (var s in new[] { "Open", "Opened", "Awaiting your reply", "Solved", "Resolved", "Closed", "New", "Pending",
                                      "Waiting for player", "Waiting on Steam Support", "In progress", "On hold", "Need More Info",
                                      "Answered", "Under review", "Reply needed", "Escalated", "Reopened" })
                Eq("status word " + s, true, TicketParser.IsStatus(s));
            foreach (var s in new[] { "Appeal ban or suspension", "1 week ago", "Submit a request", "My tickets", "Open a ticket",
                                      "Status", "EU107708348", "Newsletter", "Closed captions are available for this video" })
                Eq("not status " + s, false, TicketParser.IsStatus(s));

            // --- merging status rows + id rows (Blizzard-style)
            var p = new PageData();
            p.StatusRows.Add(Row("EU107708348", "Opened"));
            p.StatusRows.Add(Row("EU107665461", "Resolved"));
            p.IdRows.Add(Row("EU107708348", null, "Appeal", "EU107708348", "Opened"));
            p.IdRows.Add(Row("EU107999999", null, "Appeal", "EU107999999", "With Senior GM", "2 days ago"));
            var t = TicketParser.Parse(p);
            Eq("merge", "EU107708348=Opened;EU107665461=Resolved;EU107999999=With Senior GM", t.ToStatusString());

            // --- text fallback only for profiles with an id format
            string text = "My Active Tickets\nIssue\tProduct\tStatus\tLast Update\nAppeal ban or suspension\nEU107708348\t\tOpened\t1 week ago\n";
            Eq("text fallback blizzard", "EU107708348=Opened", TicketParser.ParseText(text, Sites.Get("blizzard").IdPattern).ToStatusString());
            Eq("text fallback none", 0, TicketParser.ParseText(text, null).Count);

            // --- saved form survives odd characters
            var odd = new Tickets();
            odd.Set("Refund; part=2", "Waiting = soon");
            Eq("sanitize roundtrip", odd.ToStatusString(), Tickets.FromStatusString(odd.ToStatusString()).ToStatusString());
            Eq("sanitize count", 1, Tickets.FromStatusString(odd.ToStatusString()).Count);

            // --- diff
            var d = TicketParser.Diff(Tickets.FromStatusString("A=Open;B=Solved"), Tickets.FromStatusString("A=Awaiting your reply;C=New"));
            Eq("diff", "A: Open -> Awaiting your reply|New ticket C: New|B is no longer listed (closed or archived?)", string.Join("|", d.ToArray()));

            // --- login pages of the big platforms
            foreach (var u in new[] { "https://eu.account.battle.net/login/en/", "https://auth.riotgames.com/authorize?client_id=x",
                                      "https://store.steampowered.com/login/?redir=", "https://www.epicgames.com/id/login?redirectUrl=x",
                                      "https://signin.ea.com/p/juno/login", "https://signin.rockstargames.com/signin/user-form",
                                      "https://login.live.com/oauth20_authorize.srf", "https://connect.ubisoft.com/login?appId=x",
                                      "https://s.activision.com/activision/login" })
                Eq("login " + u, true, TicketParser.IsLoginUrl(u));
            foreach (var u in new[] { "https://eu.support.blizzard.com/en/tickets", "https://support-leagueoflegends.riotgames.com/hc/en-us/requests",
                                      "https://help.steampowered.com/en/wizard/HelpRequests", "https://help.ea.com/en/my-cases/",
                                      "https://www.epicgames.com/help/en-US/my-support" })
                Eq("not login " + u, false, TicketParser.IsLoginUrl(u));

            Eq("empty zendesk", true, TicketParser.LooksEmpty("My requests\nNo requests found"));
            Eq("empty ea", true, TicketParser.LooksEmpty("You currently do not have any cases with us."));
            Eq("not empty", false, TicketParser.LooksEmpty("My Active Tickets\nEU107708348 Opened"));
            Eq("logged out text", true, TicketParser.LooksLoggedOut("Please sign in to view your requests"));

            // --- site profiles
            Eq("site blizzard", "blizzard", Sites.ForUrl("https://eu.support.blizzard.com/en/tickets").Key);
            Eq("site riot", "riot", Sites.ForUrl("https://support-valorant.riotgames.com/hc/en-us/requests").Key);
            Eq("site steam", "steam", Sites.ForUrl("https://help.steampowered.com/en/").Key);
            Eq("site other", "other", Sites.ForUrl("https://help.example.org/tickets").Key);
            Eq("site not fooled", "other", Sites.ForUrl("https://notblizzard.com.evil.example/").Key);

            // --- quiet hours
            Eq("quiet 23-8 at 3", true, TicketParser.InQuietHours(3, 23, 8));
            Eq("quiet 23-8 at 12", false, TicketParser.InQuietHours(12, 23, 8));

            // --- script result decoding
            string inner = "{\"u\":\"https://x/\",\"t\":\"hi\",\"statusRows\":[{\"key\":\"#123456\",\"status\":\"Solved\",\"cells\":[\"Refund\",\"#123456\",\"Solved\"]}],\"idRows\":[],\"pick\":{\"found\":true,\"text\":\"Under review\"}}";
            var pd = PageData.FromScriptResult(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(inner));
            Eq("decode status rows", "#123456=Solved", TicketParser.Parse(pd).ToStatusString());
            Eq("decode pick", "Under review", pd.PickText);
            Eq("decode pick found", true, pd.PickFound);

            // --- settings: 2.0 file (single Blizzard ticket) upgrades to one watch, keeps statuses, no false alert
            Directory.CreateDirectory(Paths.DataDir);
            File.WriteAllText(Paths.CfgPath, "{\"TicketUrl\":\"https://eu.support.blizzard.com/en/tickets\",\"IntervalMinutes\":15," +
                "\"LastStatus\":\"EU107708348: Opened, EU107665461: Resolved\",\"LastStatuses\":\"EU107708348=Opened;EU107665461=Resolved\"," +
                "\"LastChecked\":\"2026-12-14T09:00:00.0000000+00:00\",\"DiscordWebhook\":\"\",\"DiscordSetByUser\":false,\"KeepBrowser\":true,\"QuietStart\":22}",
                new UTF8Encoding(true));
            var c = Config.Load();
            Eq("upgrade watches", 1, c.Watches.Count);
            Eq("upgrade site", "blizzard", c.Watches[0].Site);
            Eq("upgrade name", "Blizzard", c.Watches[0].Name);
            Eq("upgrade statuses", "EU107708348=Opened;EU107665461=Resolved", c.Watches[0].LastStatuses);
            Eq("upgrade status line", "EU107708348: Opened, EU107665461: Resolved", c.Watches[0].LastStatus);
            Eq("upgrade keeps settings", 22, c.QuietStart);
            Eq("upgrade keepbrowser", true, c.KeepBrowser);
            c.Watches.Add(new Watch { Name = "Steam refund", Site = "steam", Url = "https://help.steampowered.com/en/wizard/HelpRequests", Mode = "picked", PickPath = "body > div:nth-of-type(2)" });
            c.Save();
            var c2 = Config.Load();
            Eq("save/load watches", 2, c2.Watches.Count);
            Eq("save/load picked", "picked", c2.Watches[1].Mode);
            Eq("save/load path", "body > div:nth-of-type(2)", c2.Watches[1].PickPath);
            Eq("old keys cleared", "", c2.TicketUrl);
            Eq("public build: no webhook", BuildDefaults.DiscordWebhook, c2.DiscordWebhook);
            File.Delete(Paths.CfgPath);
            var fresh = Config.Load();
            Eq("fresh: no watches", 0, fresh.Watches.Count);

            // --- 3.1: status words in other languages
            foreach (var s in new[] { "Offen", "Gelöst", "Wartet auf Ihre Antwort", "In Bearbeitung", "Geschlossen",
                                      "Ouvert", "Résolu", "En attente de votre réponse", "Fermé", "En cours",
                                      "Abierto", "Resuelto", "Esperando tu respuesta", "Cerrado", "Pendiente",
                                      "Aberto", "Resolvido", "Aguardando sua resposta", "Em andamento",
                                      "Aperto", "Risolto", "In attesa di risposta", "Chiuso",
                                      "Otwarte", "Rozwiązane", "Oczekuje na odpowiedź", "W toku",
                                      "Opgelost", "In behandeling", "Wacht op jouw reactie", "Gesloten" })
                Eq("status word " + s, true, TicketParser.IsStatus(s));
            foreach (var s in new[] { "Ticket öffnen", "Mes demandes", "Mis solicitudes", "Meus pedidos", "Le mie richieste", "Moje zgłoszenia", "Mijn verzoeken" })
                Eq("not status " + s, false, TicketParser.IsStatus(s));
            Eq("empty de", true, TicketParser.LooksEmpty("Sie haben keine offenen Tickets."));
            Eq("empty fr", true, TicketParser.LooksEmpty("Vous n'avez aucune demande."));

            // --- 3.1: structured changes
            var ch = TicketParser.Changes(Tickets.FromStatusString("A=Open;B=Solved"), Tickets.FromStatusString("A=Answered;C=New"));
            Eq("changes count", 3, ch.Count);
            Eq("change from/to", "A Open Answered", ch[0].Key + " " + ch[0].From + " " + ch[0].To);
            Eq("change new", true, ch[1].From == null && ch[1].To == "New");
            Eq("change gone", true, ch[2].Key == "B" && ch[2].To == null);

            // --- 3.1: history import from older logs + timelines
            var log = new[]
            {
                "2026-12-14 00:13:05  Started watching. Status: EU107708348: Opened, EU107665461: Resolved",
                "2026-12-14 01:00:00  TEST STATUS CHANGED: EU107708348: Opened -> Answered  (TEST)",
                "2026-12-14 09:12:00  STATUS CHANGED: EU107708348: Opened -> Answered",
                "2026-12-15 10:00:00  Steam refund: watching. Status: Waiting on Steam Support",
                "2026-12-15 12:00:00  STATUS CHANGED: Blizzard - EU107708348: Answered -> Resolved; Steam refund - Status: Waiting on Steam Support -> Closed",
                "garbage line",
            };
            var ev = History.ImportFromLog(log, "Blizzard");
            Eq("import events", 6, ev.Count);
            var tl = History.Timelines(ev);
            Eq("timelines", 3, tl.Count);
            Eq("timeline picked", true, tl.Any(l => l.StartsWith("Steam refund (Steam refund): Waiting on Steam Support (first seen Tue 15 Dec 10:00) → Closed (Tue 15 Dec 12:00)")));
            Eq("timeline blizzard", true, tl.Any(l => l.StartsWith("EU107708348 (Blizzard): Opened (first seen Mon 14 Dec 00:13) → Answered (Mon 14 Dec 09:12) → Resolved (Tue 15 Dec 12:00)")));
            string hp = Path.Combine(Paths.DataDir, "test-history.json");
            History.Save(hp, ev);
            History.Append(hp, new[] { new HistoryEvent { Time = DateTime.Now, Watch = "Riot", Ticket = "#1234567", From = null, To = "Open" } });
            Eq("history save/load", 7, History.Load(hp).Count);
            File.Delete(hp);

            // --- 3.1: phone services
            var js = new System.Web.Script.Serialization.JavaScriptSerializer();
            var dz = js.Deserialize<Dictionary<string, object>>(Payloads.Discord("T", "body", AlertKind.Change, 1, "https://x/", "foot", "123456789012345678"));
            Eq("discord ping", "<@123456789012345678>", dz["content"]);
            var dq = js.Deserialize<Dictionary<string, object>>(Payloads.Discord("T", "body", AlertKind.Daily, 1, null, null, "123456789012345678"));
            Eq("discord quiet no ping", false, dq.ContainsKey("content"));
            var nz = js.Deserialize<Dictionary<string, object>>(Payloads.Ntfy("my-topic", "T", "body", AlertKind.Change, "https://x/"));
            Eq("ntfy topic", "my-topic", nz["topic"]); Eq("ntfy urgent", 4, nz["priority"]); Eq("ntfy click", "https://x/", nz["click"]);
            var tz = js.Deserialize<Dictionary<string, object>>(Payloads.Telegram("-100123", "T", "body", AlertKind.EveryCheck, null));
            Eq("telegram chat id numeric", -100123, Convert.ToInt32(tz["chat_id"])); Eq("telegram quiet", true, tz["disable_notification"]);
            var pz = js.Deserialize<Dictionary<string, object>>(Payloads.Pushover("a", "u", "T", "body", AlertKind.Problem, "https://x/"));
            Eq("pushover priority", 1, pz["priority"]); Eq("pushover url", "https://x/", pz["url"]);
            Eq("valid webhook", true, Payloads.IsDiscordWebhook("https://discord.com/api/webhooks/123/abc_DEF-9"));
            Eq("bad webhook", false, Payloads.IsDiscordWebhook("https://discord.com.evil/api/webhooks/1/x"));
            Eq("ntfy topic ok", true, Payloads.IsNtfyTopic("tw-ab12_x"));
            Eq("ntfy topic bad", false, Payloads.IsNtfyTopic("has space"));
            Eq("telegram token", true, Payloads.IsTelegramToken("123456789:AAHf_kexampleexampleexampleexample12"));
            Eq("pushover key", true, Payloads.IsPushoverKey("uQiRzpo4DXghDmr9QzzfQu27cmVRsG"));

            // --- 3.1: sounds
            var wav = new byte[48];
            System.Text.Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0); BitConverter.GetBytes(40).CopyTo(wav, 4);
            System.Text.Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(wav, 8); BitConverter.GetBytes(16).CopyTo(wav, 16);
            BitConverter.GetBytes((short)1).CopyTo(wav, 20); BitConverter.GetBytes((short)1).CopyTo(wav, 22);
            BitConverter.GetBytes(22050).CopyTo(wav, 24); BitConverter.GetBytes(44100).CopyTo(wav, 28);
            BitConverter.GetBytes((short)2).CopyTo(wav, 32); BitConverter.GetBytes((short)16).CopyTo(wav, 34);
            System.Text.Encoding.ASCII.GetBytes("data").CopyTo(wav, 36); BitConverter.GetBytes(4).CopyTo(wav, 40);
            BitConverter.GetBytes((short)20000).CopyTo(wav, 44); BitConverter.GetBytes((short)-20000).CopyTo(wav, 46);
            var half = Sounds.ScaleWav(wav, 0.5);
            Eq("volume half +", (short)10000, BitConverter.ToInt16(half, 44));
            Eq("volume half -", (short)-10000, BitConverter.ToInt16(half, 46));
            Eq("volume full untouched", (short)20000, BitConverter.ToInt16(Sounds.ScaleWav(wav, 1.0), 44));
            Eq("original untouched", (short)20000, BitConverter.ToInt16(wav, 44));
            foreach (var s in Sounds.BuiltIn)
                using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("TicketWatch.sounds." + s.Key + ".wav"))
                    Eq("sound embedded " + s.Key, true, st != null && st.Length > 10000);

            // --- 3.1: updates
            Eq("newer", true, Updates.IsNewer("v3.2", new Version(3, 1, 0, 0)));
            Eq("same", false, Updates.IsNewer("v3.1.0", new Version(3, 1, 0, 0)));
            Eq("older", false, Updates.IsNewer("3.0", new Version(3, 1, 0, 0)));
            Eq("garbage tag", false, Updates.IsNewer("latest", new Version(3, 1, 0, 0)));

            // --- 3.2: support-centre clocks (region from the address, else this PC's time zone)
            Func<string, string> city = u => { var sc = Sites.ForUrl(u).CentreFor(u); return sc == null ? null : sc.City; };
            Eq("blizzard eu", "Cork, Ireland", city("https://eu.support.blizzard.com/en/tickets"));
            Eq("blizzard us", "Austin, TX", city("https://us.support.blizzard.com/en/tickets"));
            Eq("ea en-gb", "Galway, Ireland", city("https://help.ea.com/en-gb/my-cases/"));
            Eq("ea en-us", "Austin, TX", city("https://help.ea.com/en-us/my-cases/"));
            Eq("ubisoft gb", "Newcastle, UK", city("https://www.ubisoft.com/en-gb/help"));
            Eq("ubisoft us", "Cary, NC", city("https://www.ubisoft.com/en-us/help"));
            Eq("steam everywhere", "Bellevue, WA", city("https://help.steampowered.com/en/wizard/HelpRequests"));
            Eq("activision", "El Segundo, CA", city("https://support.activision.com/uk/en/my-cases"));
            Eq("unknown site", null, city("https://help.example.org/tickets"));
            double off = TimeZoneInfo.Local.BaseUtcOffset.TotalHours;
            Eq("no hint uses PC time zone", off >= -1.5 && off <= 5 ? "Cork, Ireland" : "Austin, TX", city("https://support.blizzard.com/"));
            Eq("every site has a centre", true, Sites.All.Where(s => s.Key != "other").All(s => s.Centres.Length > 0));

            // --- 3.3: varied check timing and full-screen detection
            var rnd = new Random(7);
            Eq("no variation = exact", 900000, Schedule.NextIntervalMs(15, false, rnd));
            int lo = int.MaxValue, hi = 0;
            for (int i = 0; i < 5000; i++) { int v = Schedule.NextIntervalMs(15, true, rnd); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            Eq("15 min varies within 13-17", true, lo >= 780000 && hi <= 1020000);
            Eq("15 min really varies", true, hi - lo > 200000);
            int lo5 = int.MaxValue, hi5 = 0;
            for (int i = 0; i < 5000; i++) { int v = Schedule.NextIntervalMs(5, true, rnd); lo5 = Math.Min(lo5, v); hi5 = Math.Max(hi5, v); }
            Eq("5 min varies within 4-6", true, lo5 >= 240000 && hi5 <= 360000);
            Eq("1 min never under 48s", true, Enumerable.Range(0, 2000).All(i => Schedule.NextIntervalMs(1, true, rnd) >= 48000));
            Eq("0 min treated as 1", 60000, Schedule.NextIntervalMs(0, false, rnd));
            Eq("exact full screen", true, Schedule.CoversMonitor(0, 0, 2560, 1440, 0, 0, 2560, 1440));
            Eq("full screen 2nd monitor", true, Schedule.CoversMonitor(2560, 0, 4480, 1080, 2560, 0, 4480, 1080));
            Eq("borderless overhang", true, Schedule.CoversMonitor(-8, -8, 2568, 1448, 0, 0, 2560, 1440));
            Eq("maximised window (taskbar visible)", false, Schedule.CoversMonitor(0, 0, 2560, 1392, 0, 0, 2560, 1440));
            Eq("small window", false, Schedule.CoversMonitor(100, 100, 900, 700, 0, 0, 2560, 1440));
            var cfg33 = new Config();
            Eq("new settings on by default", true, cfg33.RandomiseChecks && cfg33.SkipFullScreen && cfg33.LightChecks);
            var old = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Config>("{\"IntervalMinutes\":15}");
            Eq("3.2 settings file gets new defaults", true, old.RandomiseChecks && old.SkipFullScreen && old.LightChecks);

            // --- 3.4: installer
            Func<Guid, string> la = g => g == new Guid("F1B32785-6FBA-4FCF-9D55-7B8E7F157091") ? @"C:\Users\K\AppData\Local" : null;
            Eq("known folder expanded", @"C:\Users\K\AppData\Local\Programs\TicketWatch\TicketWatch.exe",
               Installer.ExpandKnownFolder(@"{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}\Programs\TicketWatch\TicketWatch.exe", la));
            Eq("unknown known folder left alone", @"{00000000-0000-0000-0000-000000000000}\x.exe",
               Installer.ExpandKnownFolder(@"{00000000-0000-0000-0000-000000000000}\x.exe", la));
            Eq("plain path unchanged", @"C:\Games\TicketWatch.exe", Installer.ExpandKnownFolder(@"C:\Games\TicketWatch.exe", la));
            Eq("never delete a user folder", false, Installer.SafeToDelete(@"C:\Users\K"));
            Eq("never delete a lookalike", false, Installer.SafeToDelete(@"C:\Users\K\Desktop\TicketWatch"));
            Eq("never delete empty", false, Installer.SafeToDelete(""));
            Eq("never delete temp", false, Installer.SafeToDelete(System.IO.Path.GetTempPath()));
            Eq("same path ignores case", true, Installer.SamePath("/tmp/A/b.exe", "/tmp/A/b.exe"));
            var cfg34 = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Config>("{\"IntervalMinutes\":15}");
            Eq("3.3 settings: install not yet offered, tray icon kept visible", true, !cfg34.InstallOffered && cfg34.KeepIconVisible);

            // --- 3.4.2: renaming a watch keeps its history together
            string hist = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tw-hist-" + Guid.NewGuid().ToString("N") + ".json");
            History.Save(hist, new List<HistoryEvent> {
                new HistoryEvent { Time = new DateTime(2026, 12, 14, 9, 0, 0), Watch = "Blizzard", Ticket = "EU1234567", To = "Open" },
                new HistoryEvent { Time = new DateTime(2026, 12, 14, 9, 0, 0), Watch = "Steam ticket", Ticket = "Steam ticket", To = "Open" },
                new HistoryEvent { Time = new DateTime(2026, 12, 14, 9, 0, 0), Watch = "Other", Ticket = "X1", To = "Open" } });
            History.RenameWatch(hist, "Blizzard", "WoW appeal", false);
            History.RenameWatch(hist, "Steam ticket", "Steam refund", true);
            var hl = History.Load(hist);
            Eq("rename auto watch", "WoW appeal|EU1234567", hl[0].Watch + "|" + hl[0].Ticket);
            Eq("rename picked watch", "Steam refund|Steam refund", hl[1].Watch + "|" + hl[1].Ticket);
            Eq("other watch untouched", "Other|X1", hl[2].Watch + "|" + hl[2].Ticket);
            System.IO.File.Delete(hist);
            Eq("quiet hours same start/end = never quiet", false, TicketParser.InQuietHours(3, 23, 23));

            // --- 3.5: new replies and quiet renaming
            Eq("activity drops name, status and relative times", "Steam Support | Dec 15",
               TicketParser.ActivitySig(new List<string> { "Steam Support", "I am having trouble", "Open", "Dec 15", "2 hours ago" }, "I am having trouble", "Open"));
            Eq("activity keeps reply counts", "Appeal ban or suspension | 3 replies",
               TicketParser.ActivitySig(new List<string> { "Appeal ban or suspension", "EU107708348", "Answered", "3 replies", "Last update: yesterday" }, "EU107708348", "Answered"));
            var pa = new Tickets(); pa.Set("A", "Open"); pa.SetActivity("A", "Dec 15"); pa.Set("B", "Open"); pa.SetActivity("B", "Nov 2");
            var na = new Tickets(); na.Set("A", "Open"); na.SetActivity("A", "Dec 16"); na.Set("B", "Closed"); na.SetActivity("B", "Dec 16");
            var ac = TicketParser.ActivityChanges(Tickets.ActivityFromString(pa.ToActivityString()), pa, na);
            Eq("activity change found once (B is a status change)", 1, ac.Count);
            Eq("activity described", "A: new reply or update (still Open) - now shows Dec 16", ac[0].Describe());
            var nb = new Tickets(); nb.Set("A", "Open"); nb.SetActivity("A", "Dec 15");
            Eq("same details = no alert", 0, TicketParser.ActivityChanges(Tickets.ActivityFromString(pa.ToActivityString()), pa, nb).Count);
            var nc = new Tickets(); nc.Set("A", "Open");
            Eq("details missing this time = no alert", 0, TicketParser.ActivityChanges(Tickets.ActivityFromString(pa.ToActivityString()), pa, nc).Count);
            Eq("activity round trip", "A=Dec 15;B=Nov 2", pa.ToActivityString());
            var oldK = Tickets.FromStatusString("Steam Support=Open");
            var newK = Tickets.FromStatusString("I am having trouble with Big Picture=Open");
            Eq("renamed after update", true, TicketParser.LooksRenamed(oldK, newK));
            Eq("not renamed when status differs", false, TicketParser.LooksRenamed(oldK, Tickets.FromStatusString("X=Closed")));
            Eq("not renamed when a name is shared", false, TicketParser.LooksRenamed(Tickets.FromStatusString("A=Open;B=Open"), Tickets.FromStatusString("A=Open;C=Open")));
            Eq("not renamed when count differs", false, TicketParser.LooksRenamed(oldK, Tickets.FromStatusString("X=Open;Y=Open")));
            Eq("old watches get new fields", "|", Watch.FromDict(new Dictionary<string, object> { { "Url", "https://x" } }).LastActivity + "|" + Watch.FromDict(new Dictionary<string, object> { { "Url", "https://x" } }).Naming);

            // --- 3.5: "... ago" that jumps back = new activity
            TimeSpan rlo, rhi;
            Eq("2 hours ago", true, TicketParser.RelativeBounds("2 hours ago", out rlo, out rhi) && rlo == TimeSpan.FromHours(2) && rhi == TimeSpan.FromHours(3));
            Eq("an hour ago", true, TicketParser.RelativeBounds("Last update: an hour ago", out rlo, out rhi) && rlo == TimeSpan.FromHours(1));
            Eq("vor 3 Tagen", true, TicketParser.RelativeBounds("vor 3 Tagen", out rlo, out rhi) && rlo == TimeSpan.FromDays(3) && rhi == TimeSpan.FromDays(4));
            Eq("just now", true, TicketParser.RelativeBounds("just now", out rlo, out rhi) && rhi == TimeSpan.FromMinutes(2));
            Eq("a date isn't relative", false, TicketParser.RelativeBounds("Dec 15", out rlo, out rhi));
            var t0 = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Local);
            Func<string, DateTime, Tickets> blizz = (ago, at) => TicketParser.Parse(new PageData { StatusRows = new List<PageRow> {
                new PageRow { Key = "EU107708348", Status = "Opened", Cells = new List<string> { "Appeal ban or suspension", "EU107708348", "Opened", ago } } } }, at);
            var b0 = blizz("1 week ago", t0);
            var prevRecent = Tickets.RecentFromString(b0.ToRecentString());
            Eq("same '1 week ago' 15 min later = nothing new", 0, TicketParser.ActivityChanges(Tickets.ActivityFromString(b0.ToActivityString()), prevRecent, b0, blizz("1 week ago", t0.AddMinutes(15))).Count);
            Eq("'1 week ago' -> '2 weeks ago' = nothing new", 0, TicketParser.ActivityChanges(Tickets.ActivityFromString(b0.ToActivityString()), prevRecent, b0, blizz("2 weeks ago", t0.AddDays(2))).Count);
            var bn = TicketParser.ActivityChanges(Tickets.ActivityFromString(b0.ToActivityString()), prevRecent, b0, blizz("2 hours ago", t0.AddMinutes(15)));
            Eq("'1 week ago' -> '2 hours ago' = new reply", "EU107708348: new reply or update (still Opened) - now shows 2 hours ago", bn.Count == 1 ? bn[0].Describe() : "none");
            var bj = blizz("just now", t0);
            Eq("'just now' twice 15 min apart = new activity", 1, TicketParser.ActivityChanges(new Dictionary<string, string>(), Tickets.RecentFromString(bj.ToRecentString()), bj, blizz("just now", t0.AddMinutes(15))).Count);

            // --- 3.5: one-click updates
            string relJson = "{\"tag_name\":\"v3.5.0\",\"html_url\":\"https://github.com/richardy21uk/Ticket-Watch/releases/tag/v3.5.0\",\"assets\":[" +
                "{\"name\":\"TicketWatch.exe\",\"browser_download_url\":\"https://github.com/richardy21uk/Ticket-Watch/releases/download/v3.5.0/TicketWatch.exe\"}," +
                "{\"name\":\"TicketWatch.exe.sha256\",\"browser_download_url\":\"https://github.com/richardy21uk/Ticket-Watch/releases/download/v3.5.0/TicketWatch.exe.sha256\"}]}";
            var rel = Updates.ParseRelease(relJson);
            Eq("release tag", "3.5.0", rel.VersionText);
            Eq("release exe url", true, rel.ExeUrl.EndsWith("/v3.5.0/TicketWatch.exe"));
            Eq("release sha url", true, rel.ShaUrl.EndsWith("/TicketWatch.exe.sha256"));
            var evil = Updates.ParseRelease(relJson.Replace("https://github.com/richardy21uk/Ticket-Watch/releases/download/v3.5.0/TicketWatch.exe\"", "https://evil.example/TicketWatch.exe\""));
            Eq("download only from this project's releases", "", evil.ExeUrl);
            Eq("sha file parsed", "b31cb001fc8d2c128751c92f2162eecc3510d3e225259f9a1fbd5e431e3dc538",
               Updates.ParseSha256File("B31CB001FC8D2C128751C92F2162EECC3510D3E225259F9A1FBD5E431E3DC538  TicketWatch.exe\n"));
            Eq("bad sha file", null, Updates.ParseSha256File("not a hash"));
            string swapDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tw-swap-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(swapDir);
            string tgt = System.IO.Path.Combine(swapDir, "TicketWatch.exe"), nw = System.IO.Path.Combine(swapDir, "new.exe");
            System.IO.File.WriteAllText(tgt, "old"); System.IO.File.WriteAllText(nw, "new");
            Updates.SwapIn(nw, tgt);
            Eq("swap: new in place", "new", System.IO.File.ReadAllText(tgt));
            Eq("swap: old kept as .old", "old", System.IO.File.ReadAllText(tgt + ".old"));
            System.IO.Directory.Delete(swapDir, true);

            // --- 3.5: notifications with buttons, ticketwatch:// links
            var spec = new ToastSpec { Launch = LinkHandler.Open("https://help.steampowered.com/en/wizard/HelpRequests"), Tag = "check" }
                .Button("Open ticket", LinkHandler.Open("https://x/?a=1&b=2")).Button("Open in browser", "https://x/?a=1&b=2");
            string xml = ModernToasts.BuildXml("Ticket <status> changed!", "A: Open -> Answered\nB: Open -> Closed\nC: Open -> New\nClick to open.", spec);
            var xd = new System.Xml.XmlDocument(); xd.LoadXml(xml);   // must be valid XML
            Eq("toast: title escaped", "Ticket <status> changed!", xd.SelectSingleNode("//text[1]").InnerText);
            Eq("toast: 3 text lines max", 3, xd.SelectNodes("//text").Count);
            Eq("toast: extra lines folded", "B: Open -> Closed  -  C: Open -> New  -  Click to open.", xd.SelectNodes("//text")[2].InnerText);
            Eq("toast: buttons", 2, xd.SelectNodes("//action").Count);
            Eq("toast: & kept in links", "https://x/?a=1&b=2", xd.SelectNodes("//action")[1].Attributes["arguments"].Value);
            Eq("toast: silent", "true", xd.SelectSingleNode("//audio").Attributes["silent"].Value);
            var lk = LinkHandler.Parse(LinkHandler.Open("https://help.steampowered.com/en/wizard/HelpRequests?x=1&y=2"));
            Eq("link: open", "open|https://help.steampowered.com/en/wizard/HelpRequests?x=1&y=2", lk.Value.Key + "|" + lk.Value.Value);
            Eq("link: update", "update", LinkHandler.Parse(LinkHandler.Update).Value.Key);
            Eq("link: settings page", "Phone & Discord", LinkHandler.Parse(LinkHandler.Settings("Phone & Discord")).Value.Value);
            Eq("link: unknown action ignored", false, LinkHandler.Parse("ticketwatch://delete?all=1").HasValue);
            Eq("link: other schemes ignored", false, LinkHandler.Parse("https://evil.example").HasValue);

            // --- 3.5.1: error banners never count as ticket details
            Eq("error banner left out of details", "Dec 15",
               TicketParser.ActivitySig(new List<string> { "An error occurred trying to handle that request. Please give it another try.", "Try Again", "Dec 15", "Open", "I am having trouble" }, "I am having trouble", "Open"));
            Eq("a title mentioning an error is kept", "Error 51 when I launch the game",
               TicketParser.ActivitySig(new List<string> { "Error 51 when I launch the game", "Open" }, "X", "Open"));
            Eq("bad 3.5.0 name renamed quietly in 3.5.1", true, TicketParser.LooksRenamed(
               Tickets.FromStatusString("An error occurred trying to handle that request. Please give=Open"),
               Tickets.FromStatusString("I am having trouble with Big Picture=Open")));

            // --- 3.5.2: a quiet rename moves the ticket's history too
            string hist2 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tw-hist2-" + Guid.NewGuid().ToString("N") + ".json");
            History.Save(hist2, new List<HistoryEvent> {
                new HistoryEvent { Time = new DateTime(2026, 12, 15, 1, 32, 0), Watch = "Steam", Ticket = "Steam Support", To = "Open" },
                new HistoryEvent { Time = new DateTime(2026, 12, 15, 1, 32, 0), Watch = "Other", Ticket = "Steam Support", To = "Open" } });
            History.RenameTickets(hist2, "Steam", new Dictionary<string, string> { { "Steam Support", "I am having trouble with Big Picture" } });
            var h2 = History.Load(hist2);
            Eq("history follows the rename", "I am having trouble with Big Picture", h2[0].Ticket);
            Eq("other watches untouched", "Steam Support", h2[1].Ticket);
            System.IO.File.Delete(hist2);

            // --- 3.5.2: closed tickets
            foreach (var cl in new[] { "Closed", "Resolved", "solved", "Geschlossen", "Gelöst", "Résolu", "Cerrado", "Fechado", "Chiuso", "Zamknięte", "Opgelost" })
                Eq("closed: " + cl, true, TicketParser.IsClosed(cl));
            foreach (var op in new[] { "Open", "Answered", "Waiting on Steam Support", "Reopened", "In progress", "" })
                Eq("not closed: " + op, false, TicketParser.IsClosed(op));
            Eq("all closed", true, TicketParser.AllClosed(Tickets.FromStatusString("A=Closed;B=Resolved")));
            Eq("one still open", false, TicketParser.AllClosed(Tickets.FromStatusString("A=Closed;B=Open")));
            Eq("nothing found isn't closed", false, TicketParser.AllClosed(new Tickets()));
            var cwt = new Watch { Mode = "auto", LastStatuses = "I am having trouble with Big Picture=Closed" };
            Eq("closed watch offered", true, cwt.OfferRemove);
            cwt.KeepWhenClosed = "1";
            Eq("kept after closing: not offered", false, cwt.OfferRemove);
            Eq("picked status closed", true, new Watch { Mode = "picked", LastStatus = "Resolved" }.AllClosed);
            var rl = LinkHandler.Parse(LinkHandler.Remove("https://help.steampowered.com/en/wizard/HelpRequests"));
            Eq("remove link", "remove|https://help.steampowered.com/en/wizard/HelpRequests", rl.Value.Key + "|" + rl.Value.Value);

            // --- 3.5.2: major languages
            var statusSamples = new[] {
                "Открыт", "Закрыт", "Решено", "В обработке", "Ожидает вашего ответа", "Новый",            // Russian
                "Відкрито", "Вирішено", "Очікує відповіді",                                                // Ukrainian
                "Açık", "Çözüldü", "İşlemde", "Yanıtınız bekleniyor", "Kapatıldı",                          // Turkish
                "Otevřeno", "Vyřešeno", "Čeká na vaši odpověď",                                              // Czech
                "Öppen", "Löst", "Väntar på svar", "Åben", "Lukket", "Avoin", "Ratkaistu",                   // Nordic
                "オープン", "解決済み", "お客様の返信待ち", "対応中", "終了",                                  // Japanese
                "열림", "해결됨", "답변 대기 중", "처리 중", "종료됨",                                        // Korean
                "已解决", "已关闭", "处理中", "等待您的回复", "已解決", "處理中", "已關閉",                    // Chinese
                "Đang chờ phản hồi", "Đã giải quyết", "กำลังดำเนินการ", "ปิดแล้ว", "مغلق", "قيد المعالجة" };
            foreach (var s in statusSamples) Eq("status word: " + s, true, TicketParser.IsStatus(s));
            foreach (var s in new[] { "Закрыть", "閉じる", "关闭", "닫기", "Kapat", "Stäng", "Close", "Open ticket" })
                Eq("button text isn't a status: " + s, false, TicketParser.IsStatus(s) && TicketParser.IsClosed(s));
            foreach (var s in new[] { "Закрыт", "Решено", "Çözüldü", "Vyřešeno", "Löst", "Lukket", "Suljettu", "解決済み", "終了", "해결됨", "종료됨", "已解决", "已關閉", "Đã đóng", "ปิดแล้ว", "مغلقة" })
                Eq("closed: " + s, true, TicketParser.IsClosed(s));
            foreach (var s in new[] { "Открыт", "В обработке", "対応中", "처리 중", "处理中", "Açık" })
                Eq("still open: " + s, false, TicketParser.IsClosed(s));

            var agoSamples = new Dictionary<string, double> {      // text -> hours (lower bound)
                { "3 часа назад", 3 }, { "2 дня назад", 48 }, { "3 години тому", 3 }, { "5 saat önce", 5 }, { "il y a 2 heures", 2 },
                { "hace 3 horas", 3 }, { "há 2 dias", 48 }, { "2 ore fa", 2 }, { "3 godziny temu", 3 }, { "4 uur geleden", 4 },
                { "před 2 dny", 48 }, { "3 timmar sedan", 3 }, { "1 week ago", 168 }, { "vor 2 Wochen", 336 },
                { "2 dage siden", 48 }, { "3 timer siden", 3 }, { "3 tuntia sitten", 3 }, { "2 tuần trước", 336 }, { "3時間前", 3 }, { "2日前", 48 }, { "3시간 전", 3 }, { "2일 전", 48 }, { "3小时前", 3 }, { "2天前", 48 }, { "3小時前", 3 } };
            foreach (var kv in agoSamples)
            {
                TimeSpan lo2, hi2;
                bool ok = TicketParser.RelativeBounds(kv.Key, out lo2, out hi2);
                Eq("ago: " + kv.Key, kv.Value, ok ? lo2.TotalHours : -1);
            }
            foreach (var s in new[] { "сегодня", "вчера", "bugün", "今日", "昨天", "어제", "aujourd'hui", "hoy" })
            {
                TimeSpan lo3, hi3;
                Eq("today/yesterday: " + s, true, TicketParser.RelativeBounds(s, out lo3, out hi3));
            }
            // details that change by themselves never look like a new reply, in any language
            foreach (var pair in new[] { new[] { "3 часа назад", "4 часа назад" }, new[] { "3時間前", "4時間前" }, new[] { "3시간 전", "4시간 전" },
                                         new[] { "3小时前", "4小时前" }, new[] { "5 saat önce", "6 saat önce" }, new[] { "před 2 dny", "před 3 dny" },
                                         new[] { "сегодня", "вчера" }, new[] { "今日", "昨日" } })
            {
                string a1 = TicketParser.ActivitySig(new List<string> { "Тикет", pair[0], "Открыт" }, "Тикет", "Открыт");
                string a2 = TicketParser.ActivitySig(new List<string> { "Тикет", pair[1], "Открыт" }, "Тикет", "Открыт");
                Eq("relative time ignored: " + pair[0], a1, a2);
            }
            foreach (var s in new[] { "Произошла ошибка. Повторите попытку.", "エラーが発生しました。もう一度お試しください。", "오류가 발생했습니다. 다시 시도해 주세요.",
                                      "发生错误，请重试", "Bir hata oluştu. Lütfen tekrar deneyin.", "Ein Fehler ist aufgetreten." })
                Eq("error banner left out: " + s, "", TicketParser.ActivitySig(new List<string> { s, "Open" }, "X", "Open"));

            // ---- languages ----
            Eq("lang parse", "Hallo\nWelt", L.Parse("# c\nHello\\nWorld\tHallo\\nWelt\n\nbad line\n")["Hello\nWorld"]);
            Eq("culture de-AT", "de", L.FromCulture(new System.Globalization.CultureInfo("de-AT")));
            Eq("culture zh-TW", "zh-Hant", L.FromCulture(new System.Globalization.CultureInfo("zh-TW")));
            Eq("culture zh-CN", "zh-Hans", L.FromCulture(new System.Globalization.CultureInfo("zh-CN")));
            Eq("culture nn-NO", "nb", L.FromCulture(new System.Globalization.CultureInfo("nn-NO")));
            Eq("culture pt-BR", "pt", L.FromCulture(new System.Globalization.CultureInfo("pt-BR")));
            Eq("culture unknown", "en", L.FromCulture(new System.Globalization.CultureInfo("is-IS")));
            foreach (var lang in L.Languages)
            {
                if (lang.Key == "en") continue;
                var langTable = L.Load(lang.Key);
                Eq("lang file built in: " + lang.Key, true, langTable != null && langTable.Count > 400);
            }
            L.Use("de");
            Eq("de T", "Jetzt prüfen", L.T("Check now"));
            Eq("de F", "Prüft alle 15 Minuten.", L.F("Checking every {0} minutes.", 15));
            Eq("missing falls back", "Some phrase nobody wrote", L.T("Some phrase nobody wrote"));
            Eq("de describe", "EU1: neue Antwort oder Änderung (weiterhin Open)", new TicketChange { Key = "EU1", From = "Open", To = "Open", Activity = true }.Describe());
            Eq("log stays English", "EU1: new reply or update (still Open)", new TicketChange { Key = "EU1", From = "Open", To = "Open", Activity = true }.Describe(true));
            L.Use("ar");
            Eq("ar right to left", true, L.RightToLeft);
            L.Use("xx");
            Eq("unknown code -> en", "en", L.Code);
            L.Use("en");
            Eq("en T", "Check now", L.T("Check now"));

            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
