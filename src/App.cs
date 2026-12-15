using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TicketWatch
{
    sealed class CheckResult
    {
        public enum Kinds { Ok, LoggedOut, Failure }
        public Kinds Kind;
        public string Error = "";
        public PageData Page;
        public Tickets Tickets;

        public static CheckResult Ok(PageData p, Tickets t) { return new CheckResult { Kind = Kinds.Ok, Page = p, Tickets = t }; }
        public static CheckResult Out() { return new CheckResult { Kind = Kinds.LoggedOut }; }
        public static CheckResult Fail(string why) { return new CheckResult { Kind = Kinds.Failure, Error = string.IsNullOrEmpty(why) ? "unknown error" : why }; }
    }

    sealed class App : ApplicationContext
    {
        public static readonly int[] Intervals = { 5, 10, 15, 30, 60 };
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const int Orange = 0xFFA500, Red = 0xE74C3C, Blue = 0x3498DB, Green = 0x2ECC71, Grey = 0x95A5A6;
        const string PickedKey = "Status";

        public static readonly string GrabJs = LoadResourceText("TicketWatch.grab.js");
        public static readonly string PickJs = LoadResourceText("TicketWatch.pick.js");
        public static readonly string OutlineJs = LoadResourceText("TicketWatch.outline.js");

        public readonly Config Cfg;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly Dictionary<string, Icon> icons = new Dictionary<string, Icon>();
        readonly Timer checkTimer = new Timer();
        readonly Timer clockTimer = new Timer { Interval = 1000 };
        readonly Control marshal = new Control();

        public bool Checking;
        bool unread, exiting, hadSuccess, retryPending, toastShown, waitingForFullScreen;
        bool testUnread;
        readonly List<string> changesForLog = new List<string>();   // the same changes in English, for the log
        int activityChanges;    // how many of this check's changes are new replies (status unchanged)
        static Font BoldMenuFont;
        const string NamingVersion = "3";   // bump when ticket naming rules change (3.5.0 = "2", 3.5.1 = "3")        // the orange "!" is only from Test > Simulate, so it clears itself
        bool recheckWanted;     // a check was asked for while one was running: run another straight after
        readonly Random rng = new Random();
        readonly Timer fullScreenTimer = new Timer { Interval = 30000 };
        int clockTicks;
        DateTime nextCheck = DateTime.MinValue;
        BrowserHost keep;
        Task<BrowserHost> keepStarting;
        MainWindow main;
        readonly SoundBox sound = new SoundBox();
        readonly Notifier notifier;
        string pendingClickUrl;          // a notification that should open a web page when clicked
        Action pendingClickAction;       // ...or do something (e.g. install an update)
        ReleaseInfo availableUpdate;     // a newer release found by the update check
        ToolStripMenuItem miUpdate;
        SettingsWindow settingsWin;
        System.Threading.EventWaitHandle exitSignal, linkSignal;

        ToolStripMenuItem miStatus, miTimes, miCheckNow, miWatches, miPause;
        readonly List<ToolStripItem> extraTopItems = new List<ToolStripItem>();

        public App()
        {
            Cfg = Config.Load();
            L.Use(Cfg.Language);
            Theme.Resolve(Cfg.Theme);
            notifier = new Notifier(Cfg);
            ImportHistoryIfNeeded();
            var h = marshal.Handle;   // window handle used to bring system events onto this thread

            icons["Watching"] = MakeIcon(Color.FromArgb(0, 116, 224), "T");
            icons["Setup"] = MakeIcon(Color.FromArgb(120, 120, 120), "T");
            icons["Changed"] = MakeIcon(Color.FromArgb(255, 140, 0), "!");
            icons["LoggedOut"] = MakeIcon(Color.FromArgb(200, 50, 50), "?");
            icons["Error"] = MakeIcon(Color.FromArgb(160, 90, 90), "x");
            icons["Paused"] = MakeIcon(Color.FromArgb(120, 120, 120), "II");

            menu = BuildMenu();
            tray = new NotifyIcon { ContextMenuStrip = menu, Icon = icons["Setup"], Text = "TicketWatch" };
            tray.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var mi = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mi != null) mi.Invoke(tray, null);
            };
            tray.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenMain(null); };
            tray.BalloonTipClicked += (s, e) =>
            {
                if (pendingClickAction != null) { var a = pendingClickAction; pendingClickAction = null; a(); }
                else if (pendingClickUrl != null) { string u = pendingClickUrl; pendingClickUrl = null; OpenUrl(u); }
                else OpenMain(FirstAttentionUrl());
            };
            tray.Visible = true;

            checkTimer.Tick += (s, e) =>
            {
                checkTimer.Interval = Schedule.NextIntervalMs(Cfg.IntervalMinutes, Cfg.RandomiseChecks, rng);   // vary the next one
                nextCheck = DateTime.Now.AddMilliseconds(checkTimer.Interval);
                StartCheck();
            };
            fullScreenTimer.Tick += (s, e) =>
            {
                if (Cfg.SkipFullScreen && FullScreen.Active()) return;
                fullScreenTimer.Stop();
                waitingForFullScreen = false;
                Log.Write("Full-screen app closed - checking now.");
                Later(5000, StartCheck);
            };
            SetInterval(Cfg.IntervalMinutes, false);
            clockTimer.Tick += (s, e) => OnClockTick();
            clockTimer.Start();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            if (GetAutostart() && (Installer.RunningInstalled || !Installer.IsInstalled)) SetAutostart(true);   // keep the startup entry pointing at this exe
            ListenForExitRequest();
            ListenForLinks();
            if (Installer.RunningInstalled || !Installer.IsInstalled) LinkHandler.Register();
            if (Installer.RunningInstalled) Installer.EnsureStartMenuShortcut();
            string startLink = ArgAfter("--url");
            if (startLink != null) Later(3000, () => HandleLink(startLink));
            if (Cfg.KeepIconVisible) { Later(4000, () => { if (!Installer.SetTrayIconVisible(true)) Later(60000, () => Installer.SetTrayIconVisible(true)); }); }
            Later(10000, Updates.CleanUp);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--updated") >= 0)
                Later(2500, () => Toast(L.F("TicketWatch updated to {0}", Version), L.T("See what's new in Settings > Install & app."), ToolTipIcon.Info,
                                        Project.Url + "/blob/main/CHANGELOG.md"));
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "--installed") >= 0)
                Later(2500, () => Toast(L.T("TicketWatch is installed"), L.T("Find it in the Start menu. You can delete the copy you downloaded."), ToolTipIcon.Info));
            else Later(2000, OfferInstall);
            Log.Write("TicketWatch " + Version + " started. Watching " + Cfg.Watches.Count + " page(s).");
            Cfg.Save();   // writes any upgraded settings
            UpdateTray();
            EnsureKeepBrowser();

            if (Cfg.Watches.Count > 0) Later(4000, StartCheck);
            else Later(300, () => OpenMain(null));
            Later(15000, DailyPostIfDue);
            Later(30000, CheckForUpdate);
        }

        public static string Version
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
        }

        // ------------------------------------------------------------------ helpers

        static string LoadResourceText(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        public static void Later(int ms, Action action)
        {
            var t = new Timer { Interval = Math.Max(1, ms) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                t.Dispose();
                try { action(); } catch (Exception ex) { Log.Write("Error: " + ex.Message); }
            };
            t.Start();
        }

        static Icon MakeIcon(Color color, string glyph)
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var brush = new SolidBrush(color))
                using (var font = new Font("Segoe UI", glyph.Length > 1 ? 14f : 17f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    g.FillEllipse(brush, 1, 1, 30, 30);
                    g.DrawString(glyph, font, Brushes.White, new RectangleF(0, 1, 32, 32), sf);
                }
                IntPtr hIcon = bmp.GetHicon();
                try { using (var tmp = Icon.FromHandle(hIcon)) return (Icon)tmp.Clone(); }
                finally { Native.DestroyIcon(hIcon); }
            }
        }

        public void Toast(string title, string text, ToolTipIcon kind = ToolTipIcon.Info, string clickUrl = null, Action onClick = null, ToastSpec spec = null)
        {
            toastShown = true;
            if (Cfg.ModernNotifications)
            {
                var s = spec ?? new ToastSpec { Launch = clickUrl ?? LinkHandler.Open(FirstAttentionUrl()) };
                if (ModernToasts.Show(title, text, s)) return;
            }
            pendingClickUrl = clickUrl;
            pendingClickAction = onClick;
            if (string.IsNullOrEmpty(title)) title = "TicketWatch";
            if (string.IsNullOrEmpty(text)) text = " ";   // Windows refuses an empty notification text
            if (title.Length > 63) title = title.Substring(0, 63);
            if (text.Length > 255) text = text.Substring(0, 252) + "...";
            tray.ShowBalloonTip(10000, title, text, kind);
        }

        public static string Ask(string prompt, string title, string current)
        {
            return Microsoft.VisualBasic.Interaction.InputBox(prompt, title, current ?? "");
        }

        public static void OpenUrl(string url)
        {
            try { Process.Start(url); } catch (Exception ex) { Log.Write("Couldn't open " + url + ": " + ex.Message); }
        }

        // ------------------------------------------------------------------ support-centre clocks

        static TimeZoneInfo Zone(string[] z)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(z[0]); } catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById(z[1]); } catch { }
            return null;
        }

        /// <summary>
        /// Clocks to show: the site open in the TicketWatch window first (if any), then the watched pages',
        /// one per support centre, at most 3. Each page gets the centre for its region (e.g. Blizzard EU -> Cork).
        /// </summary>
        List<KeyValuePair<SiteProfile, SupportCentre>> ClockSites(bool includeWindow)
        {
            var urls = new List<string>();
            if (includeWindow && main != null && !main.IsDisposed)
            {
                string u = main.BrowsingUrl;
                if (!string.IsNullOrEmpty(u)) urls.Add(u);
            }
            urls.AddRange(Cfg.Watches.Select(w => w.Url));
            var list = new List<KeyValuePair<SiteProfile, SupportCentre>>();
            foreach (var u in urls)
            {
                var p = Sites.ForUrl(u);
                var c = p.CentreFor(u);
                if (c == null || list.Any(x => x.Value.City == c.City && x.Key.Key == p.Key)) continue;
                list.Add(new KeyValuePair<SiteProfile, SupportCentre>(p, c));
                if (list.Count == 3) break;
            }
            return list;
        }

        /// <summary>e.g. "Blizzard EU customer service (Cork, Ireland): Tue 00:55 GMT - same as you"</summary>
        static string ClockText(SiteProfile p, SupportCentre c, bool seconds)
        {
            string who = L.F("{0} {1} ({2})", p.Name.Split(' ')[0], L.T(c.Label), L.T(c.City));
            var zone = Zone(c.Zone);
            if (zone == null) return L.F("{0}: time unavailable", who);
            DateTime local = DateTime.Now;
            DateTime there = TimeZoneInfo.ConvertTime(local, TimeZoneInfo.Local, zone);
            string abbr = c.Zone[zone.IsDaylightSavingTime(there) ? 3 : 2];
            double diff = Math.Round((local - there).TotalHours * 2) / 2;
            string rel = diff == 0 ? L.T("same as you") : diff > 0 ? L.F("{0}h behind you", Fmt(diff)) : L.F("{0}h ahead of you", Fmt(-diff));
            return who + ": " + there.ToString(seconds ? "ddd HH:mm:ss" : "ddd HH:mm", L.Culture) + " " + abbr + " - " + rel;
        }

        static string Fmt(double h) { return h.ToString("0.#", CultureInfo.InvariantCulture); }

        public string ClocksText(bool seconds, bool includeWindow = true)
        {
            var sites = ClockSites(includeWindow);
            if (sites.Count == 0) return includeWindow ? L.T("Choose a support site in 'Go to' to see the local time where its support team works.") : "";
            return string.Join("     ", sites.Select(x => ClockText(x.Key, x.Value, seconds)).ToArray());
        }

        void OnClockTick()
        {
            if (main != null && !main.IsDisposed) main.SetClock(ClocksText(true));
            if (++clockTicks % 60 == 0) { DailyPostIfDue(); CheckForUpdate(); }
        }

        // ------------------------------------------------------------------ sleep / wake

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            try
            {
                marshal.BeginInvoke((Action)(() =>
                {
                    Log.Write("PC woke from sleep - checking in 1 minute.");
                    SetInterval(Cfg.IntervalMinutes, false);
                    Later(60000, StartCheck);
                }));
            }
            catch { }
        }

        // ------------------------------------------------------------------ the check (all watches, one browser)

        /// <summary>A scheduled check: waits while a full-screen game/app runs (if that setting is on).</summary>
        public void StartCheck() { RunCheck(false); }

        /// <summary>"Check now" from the menu or window: always runs straight away, and says why when it can't.</summary>
        public void CheckNow()
        {
            if (Cfg.Watches.Count == 0) { OpenMain(null); return; }
            if (Cfg.Paused)
            {
                if (MessageBox.Show(L.T("Checking is paused.\n\nResume checking and check now?"), "TicketWatch",
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Cfg.Paused = false;
                Cfg.Save();
                Log.Write("Resumed.");
                UpdateTray();
            }
            if (Checking) { Toast("TicketWatch", L.T("Already checking - results in a moment.")); return; }
            RunCheck(true);
        }

        void WaitForFullScreenToEnd()
        {
            if (waitingForFullScreen) return;
            waitingForFullScreen = true;
            Log.Write("Check postponed: a full-screen game or app is running. Checking as soon as it closes.");
            fullScreenTimer.Start();
            UpdateTray();
        }

        async void RunCheck(bool manual)
        {
            if (Checking) { recheckWanted = true; return; }   // e.g. a ticket was added mid-check: check again right after
            if (exiting || Cfg.Paused || Cfg.Watches.Count == 0) return;
            if (!manual && Cfg.SkipFullScreen && FullScreen.Active()) { WaitForFullScreenToEnd(); return; }
            if (waitingForFullScreen) { fullScreenTimer.Stop(); waitingForFullScreen = false; }   // this check covers it
            Checking = true;
            UpdateTray();
            var results = new List<KeyValuePair<Watch, CheckResult>>();
            BrowserHost b = null;
            try
            {
                b = Cfg.KeepBrowser ? await GetKeepBrowserAsync() : await BrowserHost.CreateHiddenAsync(Cfg.LightChecks);
                foreach (var w in Cfg.Watches.ToList())
                {
                    if (exiting) break;
                    CheckResult r;
                    if (!b.IsAlive) r = CheckResult.Fail("the background browser closed");
                    else
                    {
                        try { r = await ReadWatchAsync(b, w); }
                        catch (Exception ex) { r = CheckResult.Fail(ex.GetBaseException().Message); }
                    }
                    results.Add(new KeyValuePair<Watch, CheckResult>(w, r));
                }
            }
            catch (Exception ex)
            {
                string why = ex.GetBaseException().Message;
                foreach (var w in Cfg.Watches.Where(w => results.All(x => x.Key != w)).ToList())
                    results.Add(new KeyValuePair<Watch, CheckResult>(w, CheckResult.Fail(why)));
            }

            if (b != null)
            {
                bool isKeep = ReferenceEquals(b, keep);
                bool failed = results.Any(x => x.Value.Kind == CheckResult.Kinds.Failure);
                if (!isKeep || (failed && !b.IsAlive) || (failed && results.All(x => x.Value.Kind == CheckResult.Kinds.Failure)))
                {
                    if (isKeep) { keep = null; keepStarting = null; }
                    var dead = b;
                    Later(500, dead.Dispose);
                }
            }
            try { Complete(results); }
            catch (Exception ex) { Log.Write("Error handling check results: " + ex); Checking = false; UpdateTray(); }
        }

        static string ConfigFor(Watch w)
        {
            return TicketParser.ScriptConfig(w.Mode == "auto" ? w.Profile.IdPattern : null, w.Mode == "picked" ? w.PickPath : null);
        }

        public static string GrabScript(string configJson) { return GrabJs.Replace("__CFG__", configJson); }

        async Task<CheckResult> ReadWatchAsync(BrowserHost b, Watch w)
        {
            b.NavDone = false;
            Wv2.Navigate(b.Core, w.Url);
            string js = GrabScript(ConfigFor(w));
            bool picked = w.Mode == "picked";
            bool expectIds = !picked && Tickets.FromStatusString(w.LastStatuses).Count > 0;
            var sw = Stopwatch.StartNew();
            int stable = 0, polls = 0;
            string lastSig = null;

            while (sw.Elapsed.TotalSeconds < 90)
            {
                await Task.Delay(1500);
                if (exiting) return CheckResult.Fail("closing");
                if (!b.IsAlive) return CheckResult.Fail("the background browser closed");
                if (!b.NavDone) continue;

                PageData p;
                try { p = PageData.FromScriptResult(await Wv2.ExecuteScriptAsync(b.Core, js)); }
                catch (Exception ex) { Log.Write(w.Name + ": page read hiccup: " + ex.GetBaseException().Message); continue; }
                if (p == null) continue;

                if (TicketParser.IsLoginUrl(p.Url) || TicketParser.LooksLoggedOut(p.Text)) return CheckResult.Out();

                Tickets now;
                bool ready;
                if (picked)
                {
                    now = new Tickets();
                    if (p.PickFound && p.PickText.Length > 0) now.Set(PickedKey, p.PickText);
                    ready = now.Count > 0;
                }
                else
                {
                    now = TicketParser.Parse(p);
                    if (now.Count == 0) now = TicketParser.ParseText(p.Text, w.Profile.IdPattern);
                    // a JavaScript page may still be loading: don't mistake "not drawn yet" for "all tickets gone"
                    ready = !expectIds || now.Count > 0 || TicketParser.LooksEmpty(p.Text);
                }

                // finished when what we read (and the page size) stays the same for 2 reads in a row
                string sig = now.ToStatusString() + "|" + (p.Text.Length / 20);
                if (p.Text.Length > 150 && sig == lastSig) stable++; else stable = 0;
                lastSig = sig;
                polls++;

                if (stable >= 2 && ready) return CheckResult.Ok(p, now);
                if (polls >= 20)
                {
                    if (ready && p.Text.Length > 0) return CheckResult.Ok(p, now);
                    return CheckResult.Fail(picked ? "couldn't find the status you pointed at (the page may have changed - point at it again)"
                                                   : "the ticket list did not load");
                }
            }
            return CheckResult.Fail("timed out loading the page");
        }

        async Task<BrowserHost> GetKeepBrowserAsync()
        {
            if (keep != null && keep.IsAlive) return keep;
            if (keepStarting == null || keepStarting.IsFaulted || keepStarting.IsCanceled) keepStarting = BrowserHost.CreateHiddenAsync(Cfg.LightChecks);
            try { keep = await keepStarting; }
            catch { keepStarting = null; throw; }
            return keep;
        }

        async void EnsureKeepBrowser()
        {
            if (!Cfg.KeepBrowser || exiting) return;
            try { await GetKeepBrowserAsync(); }
            catch (Exception ex) { Log.Write("Could not start background browser: " + ex.GetBaseException().Message); }
        }

        string Prefix(Watch w) { return Cfg.Watches.Count > 1 || w.Mode == "picked" ? w.Name + " - " : ""; }

        void Complete(List<KeyValuePair<Watch, CheckResult>> results)
        {
            if (exiting) { Checking = false; return; }   // closing (e.g. switching to the installed copy): nothing to show
            activityChanges = 0;
            Checking = false;
            toastShown = false;
            var changes = new List<string>();
            changesForLog.Clear();
            var problems = new List<string>();
            var started = new List<string>();
            var recovered = new List<string>();
            Watch changedWatch = null, closedWatch = null;
            string nowIso = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            Cfg.LastChecked = nowIso;
            bool needRetry = false;

            foreach (var x in results)
            {
                Watch w = x.Key;
                CheckResult r = x.Value;
                w.LastChecked = nowIso;
                switch (r.Kind)
                {
                    case CheckResult.Kinds.Failure:
                        w.FailCount++;
                        w.LastError = r.Error;
                        Log.Write(w.Name + ": check failed: " + r.Error);
                        if (w.FailCount >= 3)
                        {
                            if (w.State != "Error") problems.Add(L.F("{0}: can't check right now ({1}). Will keep trying.", w.Name, L.T(r.Error)));
                            w.State = "Error";
                        }
                        if (w.FailCount <= 2) needRetry = true;
                        break;

                    case CheckResult.Kinds.LoggedOut:
                        w.FailCount = 0;
                        if (hadSuccess && !Cfg.KeepBrowser)
                        {
                            // Logged in earlier in this run but it didn't survive the browser closing:
                            // keep one browser open in the background from now on.
                            Cfg.KeepBrowser = true;
                            Log.Write("A login was lost when the background browser closed - keeping a background browser open from now on.");
                        }
                        if (w.State != "LoggedOut")
                        {
                            Log.Write(w.Name + ": signed out - waiting for the user to log in again.");
                            problems.Add(L.F("{0}: you've been signed out. Click here, log in, then close the window.", w.Name));
                        }
                        w.State = "LoggedOut";
                        break;

                    default:
                        w.FailCount = 0;
                        hadSuccess = true;
                        if (w.State == "LoggedOut") recovered.Add(L.F("{0}: signed in again - watching.", w.Name));
                        else if (w.State == "Error") recovered.Add(L.F("{0}: checking works again.", w.Name));
                        w.State = "Watching";
                        int before = changes.Count;
                        bool wasClosed = w.AllClosed;
                        Compare(w, r, changes, started);
                        if (changedWatch == null && changes.Count > before) changedWatch = w;
                        if (!w.AllClosed && w.KeepWhenClosed == "1") w.KeepWhenClosed = "";   // reopened: ask again next time it closes
                        if (!wasClosed && w.OfferRemove && changes.Count > before)
                        {
                            closedWatch = w;
                            Log.Write(w.Name + ": all its tickets are closed - offering to stop watching it.");
                        }
                        break;
                }
            }

            if (needRetry && !retryPending)
            {
                retryPending = true;
                Later(120000, () => { retryPending = false; StartCheck(); });
            }

            // one notification per check, most important first
            bool onlyActivity = changes.Count > 0 && activityChanges == changes.Count;
            if (changes.Count > 0)
            {
                Log.Write("STATUS CHANGED: " + string.Join("; ", (changesForLog.Count == changes.Count ? changesForLog : changes).ToArray()));
                unread = true;
                testUnread = false;
                var cw = closedWatch ?? changedWatch ?? Cfg.Watches.FirstOrDefault();
                var spec = new ToastSpec { Launch = LinkHandler.Open(cw == null ? null : cw.Url) };
                if (cw != null) spec.Button(L.T("Open ticket"), LinkHandler.Open(cw.Url)).Button(L.T("Open in browser"), cw.Url);
                string closedNote = "";
                if (closedWatch != null)
                {
                    spec.Button(L.T("Stop watching"), LinkHandler.Remove(closedWatch.Url));
                    closedNote = "\n" + L.T("It's closed - you can stop watching it from the tray menu.");
                }
                Toast(onlyActivity ? L.T("New reply or update on your ticket") : L.T("Ticket status changed!"),
                      string.Join("\n", changes.Concat(problems).ToArray()) + closedNote + "\n" + L.T("Click to open."), ToolTipIcon.Info, null, null, spec);
            }
            else if (problems.Count > 0)
            {
                var pw = Cfg.Watches.FirstOrDefault(x => x.State == "LoggedOut") ?? Cfg.Watches.FirstOrDefault(x => x.State == "Error");
                var spec = new ToastSpec { Launch = LinkHandler.Open(pw == null ? null : pw.Url) };
                if (pw != null && pw.State == "LoggedOut") spec.Button(L.T("Sign in"), LinkHandler.Open(pw.Url));
                Toast(L.T("TicketWatch needs attention"), string.Join("\n", problems.ToArray()), ToolTipIcon.Warning, null, null, spec);
            }
            else if (started.Count > 0) Toast(L.T("TicketWatch is watching"), string.Join("\n", started.ToArray()) + "\n" + L.F("Checking every {0} minutes.", Cfg.IntervalMinutes));
            else if (recovered.Count > 0) Toast(L.T("TicketWatch is back to normal"), string.Join("\n", recovered.ToArray()));
            if (recovered.Count > 0) Log.Write("Recovered: " + string.Join("; ", recovered.ToArray()));

            string when = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (Cfg.NotifyEveryCheck && !toastShown)
                Toast(L.F("Checked at {0} - no change", when), AllLines(), ToolTipIcon.Info, null, null,
                      new ToastSpec { Launch = LinkHandler.Open(OnlyUrl()), Tag = "check" });   // each replaces the last

            if (changes.Count > 0 && Cfg.HornOnChange) PlaySound(Cfg.SoundChange, true);
            else if (Cfg.NotifyEveryCheck && Cfg.HornOnEveryCheck) PlaySound(Cfg.SoundEvery, true, false);
            if (changes.Count == 0 && problems.Count == 0 && results.Count > 0)
                Log.Write("Checked: no change. " + string.Join("; ", WatchLines(true).Take(4).ToArray()) + (results.Count > 4 ? "; ..." : ""));

            if (changes.Count > 0 && Cfg.DiscordOnChange)
                Remote(onlyActivity ? L.T("New reply or update on your ticket") : L.T("Ticket status changed!"),
                       string.Join("\n", changes.Concat(problems).ToArray()), AlertKind.Change, Orange);
            else if (problems.Count > 0 && Cfg.DiscordOnProblems)
                Remote(L.T("TicketWatch needs attention"), string.Join("\n", problems.ToArray()), AlertKind.Problem, Red);
            else if (recovered.Count > 0 && Cfg.DiscordOnProblems)   // the problem was reported there, so report the all-clear too
                Remote(L.T("TicketWatch is back to normal"), string.Join("\n", recovered.ToArray()), AlertKind.EveryCheck, Green);
            else if (Cfg.DiscordEveryCheck)
                Remote(L.F("Checked at {0}", when), AllLines(), AlertKind.EveryCheck, Blue);

            if (started.Count > 0 && !notifier.AnyConfigured && !Cfg.DiscordTipShown)
            {
                Cfg.DiscordTipShown = true;
                Later(15000, () => Toast(L.T("Tip: alerts on your phone"),
                    L.T("TicketWatch can alert your phone (ntfy, Telegram, Pushover or Discord) when a ticket changes.\nRight-click the tray icon > Settings... > Phone & Discord.")));
            }

            Cfg.Save();
            EnsureKeepBrowser();
            UpdateTray();
            if (recheckWanted) { recheckWanted = false; Later(1000, StartCheck); }
        }

        void Compare(Watch w, CheckResult r, List<string> changes, List<string> started)
        {
            Tickets now = r.Tickets;
            Tickets prev = Tickets.FromStatusString(w.LastStatuses);
            var prevActivity = Tickets.ActivityFromString(w.LastActivity);
            var prevRecent = Tickets.RecentFromString(w.LastRecent);
            string old = w.LastStatus ?? "";
            if (w.Naming != NamingVersion)
            {
                // first check since an update changed how untitled tickets are named: carry the old names over quietly
                if (w.Mode != "picked" && TicketParser.LooksRenamed(prev, now))
                {
                    Log.Write(w.Name + ": ticket names updated (" + string.Join(", ", prev.Ids.ToArray()) + " -> " + string.Join(", ", now.Ids.ToArray()) + ").");
                    var renames = new Dictionary<string, string>();
                    for (int i = 0; i < prev.Count; i++) renames[prev.Ids[i]] = now.Ids[i];
                    try { History.RenameTickets(Paths.HistoryPath, w.Name, renames); }
                    catch (Exception ex) { Log.Write("Couldn't rename tickets in the history: " + ex.Message); }
                    prev = now;
                    prevActivity = new Dictionary<string, string>();
                    prevRecent = new Dictionary<string, DateTime>();
                }
                w.Naming = NamingVersion;
            }
            string status;
            if (now.Count > 0) status = now.Join(", ");
            else if (prev.Count > 0) status = L.T("No tickets listed");
            else status = L.T("No ticket status found");

            var diffs = prev.Count > 0 ? TicketParser.Changes(prev, now) : new List<TicketChange>();
            if (prev.Count > 0 && Cfg.AlertOnActivity && w.Mode != "picked") diffs.AddRange(TicketParser.ActivityChanges(prevActivity, prevRecent, prev, now));
            var events = new List<HistoryEvent>();
            DateTime at = DateTime.Now;
            Func<string, string> key = id => w.Mode == "picked" ? w.Name : id;

            if (old.Length == 0 || (now.Count > 0 && prev.Count == 0))
            {
                Log.Write(w.Name + ": watching. " + status);
                started.Add(w.Name + ": " + status);
                foreach (var id in now.Ids) events.Add(new HistoryEvent { Time = at, Watch = w.Name, Ticket = key(id), From = null, To = now[id] });
            }
            else if (diffs.Count > 0)
            {
                changes.AddRange(diffs.Select(d => Prefix(w) + d.Describe()));
                changesForLog.AddRange(diffs.Select(d => Prefix(w) + d.Describe(true)));
                activityChanges += diffs.Count(d => d.Activity);
                foreach (var d in diffs)
                    events.Add(new HistoryEvent { Time = at, Watch = w.Name, Ticket = key(d.Key), From = d.From ?? "",
                                                  To = d.Activity ? d.To + " (new reply or update)" : d.To });
            }
            else if (now.Count == 0 && prev.Count == 0 && status != old)
            {
                changes.Add(Prefix(w) + old + " -> " + status);
                changesForLog.Add(Prefix(w) + old + " -> " + status);
                events.Add(new HistoryEvent { Time = at, Watch = w.Name, Ticket = w.Name, From = old, To = status });
            }
            if (events.Count > 0) History.Append(Paths.HistoryPath, events);

            w.LastStatus = status;
            w.LastStatuses = now.ToStatusString();
            w.LastActivity = now.ToActivityString();
            w.LastRecent = now.ToRecentString();
        }

        /// <summary>Menu: Test > Simulate a status change - the real alert path, nothing saved.</summary>
        void SimulateChange()
        {
            var w = Cfg.Watches.FirstOrDefault();
            string text;
            if (w == null) text = L.T("Example ticket: Open -> Answered  (TEST)");
            else
            {
                var t = Tickets.FromStatusString(w.LastStatuses);
                string id = t.Count > 0 ? t.Ids[0] : L.T("Example ticket");
                string from = t.Count > 0 ? t[id] : "Open";
                string to = string.Equals(from, "Answered", StringComparison.OrdinalIgnoreCase) ? "Resolved" : "Answered";
                text = Prefix(w) + id + ": " + from + " -> " + to + "  (" + L.T("TEST") + ")";
            }
            Log.Write("TEST status change: " + text);
            if (!unread)
            {
                unread = testUnread = true;   // show the orange "!" like a real change, then put it back
                Later(20000, () => { if (testUnread) { testUnread = unread = false; UpdateTray(); } });
            }
            var spec = new ToastSpec { Launch = LinkHandler.Open(w == null ? null : w.Url) };
            if (w != null) spec.Button(L.T("Open ticket"), LinkHandler.Open(w.Url)).Button(L.T("Open in browser"), w.Url);
            Toast(L.T("Ticket status changed! (TEST)"), text + "\n" + L.T("This is only a test - nothing really changed."), ToolTipIcon.Info, null, null, spec);
            if (Cfg.HornOnChange) PlaySound(Cfg.SoundChange, true);
            if (Cfg.DiscordOnChange)
                Remote(L.T("TEST - Ticket status changed!"), text + "\n" + L.T("This is only a test - nothing really changed."), AlertKind.Change, Orange);
            UpdateTray();
        }

        // ------------------------------------------------------------------ text for menus / tooltips

        public List<string> WatchLines(bool withNames)
        {
            var lines = new List<string>();
            foreach (var w in Cfg.Watches)
            {
                string pre = withNames ? w.Name + " - " : "";
                if (w.State == "LoggedOut") { lines.Add(L.F("{0}: signed out - open to log in", w.Name)); continue; }
                if (w.State == "Error") { lines.Add(L.F("{0}: can't reach the page", w.Name)); continue; }
                var t = Tickets.FromStatusString(w.LastStatuses);
                if (t.Count == 0) lines.Add(w.Name + ": " + (string.IsNullOrEmpty(w.LastStatus) ? L.T("not checked yet") : w.LastStatus));
                else if (w.Mode == "picked") lines.Add(w.Name + ": " + t[t.Ids[0]]);
                else foreach (var id in t.Ids) lines.Add(pre + id + ": " + t[id]);
            }
            return lines;
        }

        public string AllLines()
        {
            if (Cfg.Watches.Count == 0) return L.T("Nothing watched yet.");
            return string.Join("\n", WatchLines(Cfg.Watches.Count > 1).ToArray());
        }

        string OnlyUrl() { return Cfg.Watches.Count == 1 ? Cfg.Watches[0].Url : null; }

        string FirstAttentionUrl()
        {
            var w = Cfg.Watches.FirstOrDefault(x => x.State == "LoggedOut") ?? Cfg.Watches.FirstOrDefault();
            return w == null ? null : w.Url;
        }

        public static string FormatTime(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return L.T("never");
            DateTime d;
            if (!DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d)) return L.T("unknown");
            if (d.Kind == DateTimeKind.Utc) d = d.ToLocalTime();
            return d.Date == DateTime.Today ? d.ToString("HH:mm", L.Culture) : d.ToString("ddd HH:mm", L.Culture);
        }

        public string SummaryText()
        {
            if (Cfg.Watches.Count == 0)
                return L.T("Nothing watched yet: choose your support site in 'Go to', log in, open your tickets, then click 'Watch this page'.");
            string s = string.Join("    ", WatchLines(Cfg.Watches.Count > 1).ToArray());
            if (Cfg.Paused) s = L.T("PAUSED") + " - " + s;
            return s + "    |    " + L.F("Last checked: {0}", FormatTime(Cfg.LastChecked)) + (Checking ? " (" + L.T("checking now...") + ")" : "");
        }

        // ------------------------------------------------------------------ fog horn

        bool InQuietHours() { return Cfg.QuietHours && TicketParser.InQuietHours(DateTime.Now.Hour, Cfg.QuietStart, Cfg.QuietEnd); }
        string QuietLabel() { return Cfg.QuietStart.ToString("00") + ":00-" + Cfg.QuietEnd.ToString("00") + ":00"; }

        /// <summary>Plays an alert sound at the chosen volume (quiet hours mute it, except for tests).</summary>
        public void PlaySound(string key, bool respectQuietHours, bool logMuted = true)
        {
            if (respectQuietHours && InQuietHours())
            {
                if (logMuted) Log.Write("Alert sound muted (quiet hours " + QuietLabel() + ").");
                return;
            }
            try { sound.Play(key, Cfg.Volume, Cfg.SoundCustomPath); }
            catch (Exception ex) { Log.Write("Couldn't play the alert sound: " + ex.Message); SystemSounds.Exclamation.Play(); }
        }

        public void PlaySoundTest(string key, int volume, string customPath)
        {
            try { sound.Play(key, volume, customPath); } catch (Exception ex) { Log.Write("Sound test failed: " + ex.Message); }
        }

        // ------------------------------------------------------------------ phone / Discord alerts

        string Footer() { return ClocksText(false, false).Replace("     ", "  |  "); }

        async void Remote(string title, string text, AlertKind kind, int color)
        {
            if (!notifier.AnyConfigured) return;
            try { await notifier.Send(title, text, kind, color, OnlyUrl(), Footer()); }
            catch (Exception ex) { Log.Write("Phone/Discord alert failed: " + ex.Message); }
        }

        /// <summary>Settings window "Test" buttons: sends with the settings as typed (not yet saved).</summary>
        public Task<List<string>> TestRemote(Config trial, string only)
        {
            Log.Write("Sending a test alert to " + (only ?? new Notifier(trial).ConfiguredNames()) + ".");
            return new Notifier(trial).Send(L.T("TicketWatch test"), L.T("Alerts are working.") + "\n" + AllLines(), AlertKind.Test, Green, OnlyUrl(), Footer(), only);
        }

        async void TestAllRemote()
        {
            if (!notifier.AnyConfigured)
            {
                MessageBox.Show(L.T("No phone or Discord alerts are set up yet.\n\nOpen Settings... > Phone & Discord to add one."), "TicketWatch");
                return;
            }
            var results = await TestRemote(Cfg, null);
            Toast(L.T("Test alert"), string.Join("\n", results.ToArray()), results.Any(r => r.StartsWith(Notifier.FailMark)) ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        void DailyPostIfDue()
        {
            if (!Cfg.DailyPost || !notifier.AnyConfigured || Cfg.Watches.Count == 0) return;
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (DateTime.Now.Hour < Cfg.DailyPostHour || Cfg.LastDailyPost == today) return;
            Cfg.LastDailyPost = today;
            Cfg.Save();
            string state = Cfg.Paused ? L.T("Checking is PAUSED.") : L.F("Checking every {0} minutes.", Cfg.IntervalMinutes);
            Remote(L.T("TicketWatch is still watching"), AllLines() + "\n" + state + "\n" + L.F("Last checked {0}", FormatTime(Cfg.LastChecked)), AlertKind.Daily, Grey);
            Log.Write("Daily still-watching post sent.");
            Log.Trim();
        }

        // ------------------------------------------------------------------ updates / history

        async void CheckForUpdate()
        {
            if (!Cfg.UpdateCheck || !Project.HasRepo) return;
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (Cfg.LastUpdateCheck == today) return;
            Cfg.LastUpdateCheck = today;
            Cfg.Save();
            var latest = await Updates.LatestAsync();
            if (latest == null || !Updates.IsNewer(latest.Tag, Assembly.GetExecutingAssembly().GetName().Version)) return;
            availableUpdate = latest;
            Log.Write("Update available: " + latest.Tag);
            Toast(L.F("TicketWatch {0} is available", latest.VersionText), L.T("Click to update now - it takes a few seconds and keeps your tickets and settings."),
                  ToolTipIcon.Info, null, () => InstallUpdate(true),
                  new ToastSpec { Launch = LinkHandler.Update }.Button(L.T("Update now"), LinkHandler.Update).Button(L.T("What's new"), Project.Url + "/blob/main/CHANGELOG.md"));
        }

        /// <summary>Settings > Install & app > Check now.</summary>
        public async void CheckForUpdateNow(IWin32Window owner)
        {
            var latest = await Updates.LatestAsync();
            if (latest == null) { MessageBox.Show(owner, L.T("Couldn't reach GitHub to check for updates. Try again later."), "TicketWatch"); return; }
            if (!Updates.IsNewer(latest.Tag, Assembly.GetExecutingAssembly().GetName().Version))
            {
                MessageBox.Show(owner, L.F("You have the latest version ({0}).", Version), "TicketWatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            availableUpdate = latest;
            InstallUpdate(true, owner);
        }

        bool updating;

        /// <summary>Downloads the new version, checks it, swaps it in and restarts. Falls back to the download page if anything fails.</summary>
        public async void InstallUpdate(bool ask, IWin32Window owner = null)
        {
            var r = availableUpdate;
            if (r == null || updating) return;
            if (ask && MessageBox.Show(owner, L.F("Update TicketWatch from {0} to {1} now?\n\nTicketWatch restarts. Your tickets, logins and settings are kept.", Version, r.VersionText), "TicketWatch",
                                       MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            updating = true;
            try
            {
                Toast(L.T("Updating TicketWatch"), L.F("Downloading version {0}...", r.VersionText));
                string file = await Updates.DownloadAsync(r);
                Updates.SwapIn(file, Paths.ExePath);
                if (Installer.RunningInstalled) Installer.RefreshEntry();
                Log.Write("Updated to " + r.VersionText + " - restarting.");
                Process.Start(Paths.ExePath, "--restarted --updated");
                ExitApp();
            }
            catch (Exception ex)
            {
                Log.Write("Update failed: " + ex.GetBaseException().Message);
                if (MessageBox.Show(owner, L.F("The update couldn't be installed automatically:\n{0}\n\nOpen the download page instead?", ex.GetBaseException().Message), "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    OpenUrl(r.PageUrl);
            }
            finally { updating = false; }
        }

        void ImportHistoryIfNeeded()
        {
            try
            {
                if (File.Exists(Paths.HistoryPath) || !File.Exists(Paths.LogPath)) return;
                string name = Cfg.Watches.Count > 0 ? Cfg.Watches[0].Name : L.T("My tickets");
                var ev = History.ImportFromLog(File.ReadAllLines(Paths.LogPath, Encoding.UTF8), name);
                History.Save(Paths.HistoryPath, ev);
                if (ev.Count > 0) Log.Write("Ticket history rebuilt from the log (" + ev.Count + " events).");
            }
            catch (Exception ex) { Log.Write("Couldn't import history: " + ex.Message); }
        }

        // ------------------------------------------------------------------ watches

        public void AddWatch(Watch w)
        {
            var same = Cfg.Watches.FirstOrDefault(x => x.Url == w.Url && x.Mode == w.Mode && x.PickPath == w.PickPath);
            if (same != null) Cfg.Watches.Remove(same);
            w.Naming = NamingVersion;
            Cfg.Watches.Add(w);
            unread = false;
            Cfg.Save();
            Log.Write("Now watching \"" + w.Name + "\" (" + (w.Mode == "picked" ? "pointed-at status" : "auto-detected tickets") + "): " + w.Url);
            UpdateTray();
            Later(500, StartCheck);
        }

        public void RemoveWatch(Watch w)
        {
            if (MessageBox.Show(L.F("Stop watching \"{0}\"?\n\nIts ticket history is kept.", w.Name), "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Cfg.Watches.Remove(w);
            if (Cfg.Watches.Count == 0) unread = testUnread = false;
            Cfg.Save();
            if (main != null && !main.IsDisposed) main.RefreshGoTo();
            Log.Write("Stopped watching \"" + w.Name + "\".");
            UpdateTray();
        }

        public void RenameWatch(Watch w)
        {
            string v = Ask(L.T("New name for this watched ticket:"), L.T("TicketWatch - rename"), w.Name).Trim();
            if (v.Length == 0 || v == w.Name) return;
            string old = w.Name;
            w.Name = v.Replace(";", ",");
            Cfg.Save();
            try { History.RenameWatch(Paths.HistoryPath, old, w.Name, w.Mode == "picked"); }
            catch (Exception ex) { Log.Write("Couldn't rename in the ticket history: " + ex.Message); }
            Log.Write("Renamed \"" + old + "\" to \"" + w.Name + "\".");
            UpdateTray();
        }

        // ------------------------------------------------------------------ tray + menu

        public void UpdateTray()
        {
            if (exiting) return;
            string key = Cfg.Paused ? "Paused"
                       : Cfg.Watches.Count == 0 ? "Setup"
                       : Cfg.Watches.Any(w => w.State == "LoggedOut") ? "LoggedOut"
                       : unread ? "Changed"
                       : Cfg.Watches.Any(w => w.State == "Error") ? "Error" : "Watching";
            tray.Icon = icons[key];
            string tip;
            switch (key)
            {
                case "Paused": tip = L.T("TicketWatch - paused"); break;
                case "Setup": tip = L.T("TicketWatch - nothing watched yet"); break;
                case "LoggedOut": tip = L.T("TicketWatch - please log in again"); break;
                case "Changed": tip = L.T("CHANGED") + "\n" + AllLines(); break;
                default: tip = AllLines(); break;
            }
            if (tip.Length > 63) tip = tip.Substring(0, 60) + "...";
            tray.Text = tip;
            if (main != null && !main.IsDisposed) main.SetSummary(SummaryText());
        }

        static ToolStripMenuItem Item(string text, Action onClick = null)
        {
            var i = new ToolStripMenuItem(text);
            if (onClick != null) i.Click += (s, e) =>
            {
                try { onClick(); } catch (Exception ex) { Log.Write("Menu error: " + ex.Message); }
            };
            return i;
        }

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            if (L.RightToLeft) m.RightToLeft = RightToLeft.Yes;
            var bold = new Font(m.Font, FontStyle.Bold);

            miStatus = Item(L.T("Status")); miStatus.Enabled = false; miStatus.Font = bold;
            miTimes = Item(L.T("Last checked")); miTimes.Enabled = false;

            var open = Item(L.T("Open TicketWatch"), () => OpenMain(null)); open.Font = bold;
            miCheckNow = Item(L.T("Check now"), CheckNow);
            miWatches = Item(L.T("Watched tickets"));

            var test = Item(L.T("Test"));
            test.DropDownItems.AddRange(new ToolStripItem[]
            {
                Item(L.T("Simulate a status change"), SimulateChange),
                Item(L.T("Send a test alert to phone/Discord"), TestAllRemote),
                Item(L.T("Play the alert sound"), () => PlaySound(Cfg.SoundChange, false))
            });

            miPause = Item(L.T("Pause checking"), () =>
            {
                Cfg.Paused = !Cfg.Paused;
                Cfg.Save();
                Log.Write(Cfg.Paused ? "Paused." : "Resumed.");
                if (!Cfg.Paused) Later(500, StartCheck);
                UpdateTray();
            });

            m.Items.AddRange(new ToolStripItem[]
            {
                miStatus, miTimes, new ToolStripSeparator(),
                open, miCheckNow, miWatches, new ToolStripSeparator(),
                Item(L.T("Settings..."), () => OpenSettings(null)), test, Item(L.T("Ticket history"), () => OpenSettings("History")),
                (miUpdate = Item(L.T("Update"), () => InstallUpdate(true))),
                new ToolStripSeparator(),
                miPause, Item(L.T("Restart"), Restart), Item(L.T("Exit"), ExitApp)
            });
            bool unreadWhenOpened = false;
            m.Opening += (s, e) => { unreadWhenOpened = unread; try { RefreshMenu(m); } catch (Exception ex) { Log.Write("Menu error: " + ex.Message); } };
            // Opening the menu shows the statuses, so a change you've now seen goes back to blue
            // (one that arrived while the menu was open - including a test you just ran - stays).
            m.Closed += (s, e) => { if (unreadWhenOpened && unread) { unread = testUnread = false; UpdateTray(); } };
            return m;
        }

        void RefreshMenu(ContextMenuStrip m)
        {
            foreach (var x in extraTopItems) { m.Items.Remove(x); x.Dispose(); }
            extraTopItems.Clear();

            var lines = Cfg.Watches.Count == 0 ? new List<string> { L.T("Nothing watched yet - open TicketWatch to add a ticket") }
                                               : WatchLines(Cfg.Watches.Count > 1);
            miStatus.Text = lines[0];
            int at = 1;
            foreach (var line in lines.Skip(1).Take(9).Concat(lines.Count > 10 ? new[] { L.F("...and {0} more", lines.Count - 10) } : new string[0]))
            {
                var it = Item(line); it.Enabled = false; it.Font = miStatus.Font;
                m.Items.Insert(at++, it); extraTopItems.Add(it);
            }
            string next = Cfg.Paused ? L.T("paused") : Checking ? L.T("checking now...") :
                          waitingForFullScreen ? L.T("after the full-screen app closes") :
                          nextCheck > DateTime.MinValue ? nextCheck.ToString("HH:mm") : "-";
            miTimes.Text = L.F("Last checked {0}  -  next {1}", FormatTime(Cfg.LastChecked), next);
            int clockAt = m.Items.IndexOf(miTimes) + 1;
            foreach (var x in ClockSites(false))
            {
                var it = Item(ClockText(x.Key, x.Value, false)); it.Enabled = false;
                m.Items.Insert(clockAt++, it); extraTopItems.Add(it);
            }

            // closed tickets: offer to stop watching (never automatic)
            int offerAt = m.Items.IndexOf(miTimes);
            foreach (var cw in Cfg.Watches.Where(x => x.OfferRemove).ToList())
            {
                var watch = cw;
                var offer = Item(L.F("{0} is closed - stop watching?", watch.Name));
                offer.Font = BoldMenuFont ?? (BoldMenuFont = new Font(miStatus.Font, FontStyle.Bold));
                offer.DropDownItems.AddRange(new ToolStripItem[] {
                    Item(L.F("Stop watching \"{0}\"", watch.Name), () => RemoveWatch(watch)),
                    Item(L.T("Keep watching (don't ask again)"), () => { watch.KeepWhenClosed = "1"; Cfg.Save(); Log.Write("Keeping \"" + watch.Name + "\" after it closed."); }),
                    Item(L.T("Open it"), () => OpenMain(watch.Url)) });
                m.Items.Insert(offerAt++, offer); extraTopItems.Add(offer);
            }

            miWatches.DropDownItems.Clear();
            foreach (var w in Cfg.Watches)
            {
                var watch = w;
                var wi = Item(w.Name + (w.Mode == "picked" ? "  (" + L.T("pointed-at status") + ")" : ""));
                wi.DropDownItems.AddRange(new ToolStripItem[]
                {
                    Item(L.T("Open in TicketWatch"), () => OpenMain(watch.Url)),
                    Item(L.T("Open in my web browser"), () => OpenUrl(watch.Url)),
                    Item(L.T("Rename..."), () => RenameWatch(watch)),
                    Item(L.T("Stop watching"), () => RemoveWatch(watch))
                });
                miWatches.DropDownItems.Add(wi);
            }
            if (Cfg.Watches.Count > 0) miWatches.DropDownItems.Add(new ToolStripSeparator());
            miWatches.DropDownItems.Add(Item(L.T("Add a ticket to watch..."), () => OpenMain(null)));
            miWatches.Text = L.F("Watched tickets ({0})", Cfg.Watches.Count);

            miCheckNow.Enabled = Cfg.Watches.Count > 0 && !Checking;   // when paused it offers to resume
            miPause.Checked = Cfg.Paused;
            miUpdate.Visible = availableUpdate != null;
            if (availableUpdate != null) miUpdate.Text = L.F("Update to {0}...", availableUpdate.VersionText);
        }

        public void OpenSettings(string tab)
        {
            if (settingsWin != null && !settingsWin.IsDisposed)
            {
                settingsWin.ShowTab(tab);
                if (settingsWin.WindowState == FormWindowState.Minimized) settingsWin.WindowState = FormWindowState.Normal;
                settingsWin.Activate();
                return;
            }
            settingsWin = new SettingsWindow(this);
            settingsWin.FormClosed += (s, e) => settingsWin = null;
            settingsWin.Show();
            settingsWin.ShowTab(tab);
        }

        // ------------------------------------------------------------------ install / uninstall

        static string ArgAfter(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        /// <summary>Notification buttons start "TicketWatch.exe --url ticketwatch://..."; that copy hands the link to us.</summary>
        void ListenForLinks()
        {
            try
            {
                linkSignal = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, LinkHandler.SignalName);
                System.Threading.ThreadPool.RegisterWaitForSingleObject(linkSignal, (st, timedOut) =>
                {
                    string link = LinkHandler.TakeRequest();
                    if (link != null) try { marshal.BeginInvoke((Action)(() => HandleLink(link))); } catch { }
                }, null, -1, false);
            }
            catch (Exception ex) { Log.Write("Notification buttons unavailable: " + ex.Message); }
        }

        /// <summary>Only TicketWatch's own few actions; "open" only opens pages you watch (a web page can't make it open anything else).</summary>
        void HandleLink(string link)
        {
            var p = LinkHandler.Parse(link);
            if (p == null || exiting) return;
            switch (p.Value.Key)
            {
                case "open":
                    string url = p.Value.Value;
                    OpenMain(Cfg.Watches.Any(w => w.Url == url) ? url : null);
                    break;
                case "update":
                    if (availableUpdate != null) InstallUpdate(true); else CheckForUpdateNow(null);
                    break;
                case "remove":
                    var rw = Cfg.Watches.FirstOrDefault(w => w.Url == p.Value.Value);
                    if (rw != null) RemoveWatch(rw);
                    break;
                case "settings":
                    var pages = new[] { "Tickets", "Checking", "Alerts", "Phone & Discord", "Install & app", "History" };
                    OpenSettings(pages.Contains(p.Value.Value) ? p.Value.Value : null);
                    break;
            }
        }

        /// <summary>Another TicketWatch (an upgrade, or the uninstaller) can ask this one to exit.</summary>
        void ListenForExitRequest()
        {
            try
            {
                exitSignal = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, Installer.ExitEventName);
                System.Threading.ThreadPool.RegisterWaitForSingleObject(exitSignal, (st, timedOut) =>
                {
                    try { marshal.BeginInvoke((Action)(() => { Log.Write("Asked to exit by another TicketWatch."); ExitApp(); })); } catch { }
                }, null, -1, true);
            }
            catch (Exception ex) { Log.Write("Exit listener unavailable: " + ex.Message); }
        }

        /// <summary>First run from a download: offer to install. Running an older/newer copy: offer to update the installed one.</summary>
        void OfferInstall()
        {
            if (exiting || Installer.RunningInstalled) { MarkOffered(); return; }
            if (Installer.ThisIsNewerThanInstalled)
            {
                string mine = Installer.ThisVersion.ToString(3);
                if (Cfg.UpdateInstalledDeclined == mine) return;
                var v = Installer.InstalledVersion;
                var r = MessageBox.Show(L.F("TicketWatch {0} is installed on this PC.\n\nUpdate it to version {1}?", v == null ? "" : v.ToString(3), mine),
                                        "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes) Install(Installer.HasDesktopShortcut, GetAutostart(), Cfg.KeepIconVisible);
                else { Cfg.UpdateInstalledDeclined = mine; Cfg.Save(); }
                return;
            }
            if (Installer.IsInstalled || Cfg.InstallOffered) return;
            MarkOffered();
            using (var w = new WelcomeWindow())
            {
                w.ShowDialog();
                if (!w.SetUp) return;
                Cfg.KeepIconVisible = w.TrayIcon.Checked;
                Cfg.Save();
                if (w.Install.Checked) { Install(w.Desktop.Checked, w.Startup.Checked, w.TrayIcon.Checked); return; }
                SetAutostart(w.Startup.Checked);
                Installer.SetTrayIconVisible(w.TrayIcon.Checked);
            }
        }

        void MarkOffered() { if (!Cfg.InstallOffered) { Cfg.InstallOffered = true; Cfg.Save(); } }

        /// <summary>Installs (or updates) the per-user copy, then restarts from it.</summary>
        public void Install(bool desktopShortcut, bool startWithWindows, bool keepIconVisible)
        {
            Cfg.InstallOffered = true;
            Cfg.KeepIconVisible = keepIconVisible;
            Cfg.Save();
            try { Installer.Install(desktopShortcut, startWithWindows); }
            catch (Exception ex)
            {
                Log.Write("Install failed: " + ex);
                MessageBox.Show(L.F("TicketWatch couldn't be installed:\n\n{0}", ex.GetBaseException().Message), "TicketWatch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Installer.RunningInstalled) { Toast("TicketWatch", L.T("Install settings updated.")); return; }
            SwitchTo(Installer.InstalledExe, "--restarted --installed");
        }

        /// <summary>Close this copy and start the installed one.</summary>
        public void SwitchToInstalled() { SwitchTo(Installer.InstalledExe, "--restarted"); }

        void SwitchTo(string exe, string args)
        {
            try { Process.Start(exe, args); }
            catch (Exception ex) { Log.Write("Couldn't start " + exe + ": " + ex.Message); MessageBox.Show("Couldn't start the installed TicketWatch:\n\n" + ex.Message, "TicketWatch"); return; }
            ExitApp();
        }

        /// <summary>Asks, then uninstalls. Returns true if TicketWatch is closing.</summary>
        public bool Uninstall(IWin32Window owner)
        {
            if (MessageBox.Show(owner, L.T("Uninstall TicketWatch from this PC?\n\nThis removes the program, its Start menu and desktop shortcuts and its startup entry."),
                                "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
            bool data = MessageBox.Show(owner, L.T("Also delete your settings, ticket history and saved logins?\n\nChoose No to keep them in case you install TicketWatch again."),
                                        "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            try { Installer.Uninstall(data); }
            catch (Exception ex) { MessageBox.Show(owner, L.F("Uninstall failed:\n\n{0}", ex.Message), "TicketWatch"); return false; }
            MessageBox.Show(owner, L.T("TicketWatch has been uninstalled. It will close now."), "TicketWatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
            ExitApp();
            return true;
        }

        /// <summary>Called by the Settings window after OK (Cfg already holds the new values).</summary>
        public void ApplySettings(bool autostart, bool wasPaused = false)
        {
            if (wasPaused && !Cfg.Paused) { Log.Write("Resumed."); Later(1500, StartCheck); }
            Installer.SetTrayIconVisible(Cfg.KeepIconVisible);
            SetInterval(Cfg.IntervalMinutes, false);   // restart the countdown with the new interval / variation setting
            if (!Cfg.SkipFullScreen && waitingForFullScreen) { fullScreenTimer.Stop(); waitingForFullScreen = false; Later(1000, StartCheck); }
            if (autostart != GetAutostart()) SetAutostart(autostart);
            Theme.Resolve(Cfg.Theme);
            if (main != null && !main.IsDisposed) main.ApplyTheme();
            Cfg.Save();
            Log.Write("Settings saved.");
            EnsureKeepBrowser();
            UpdateTray();
        }

        public bool Autostart { get { return GetAutostart(); } }

        public void OpenDataFolder() { Process.Start("explorer.exe", "\"" + Paths.DataDir + "\""); }

        public void OpenLogFile()
        {
            if (!File.Exists(Paths.LogPath)) Log.Write("History started.");
            Process.Start("notepad.exe", "\"" + Paths.LogPath + "\"");
        }

        void SetInterval(int minutes, bool save)
        {
            Cfg.IntervalMinutes = minutes;
            checkTimer.Stop();
            checkTimer.Interval = Schedule.NextIntervalMs(minutes, Cfg.RandomiseChecks, rng);
            checkTimer.Start();
            nextCheck = DateTime.Now.AddMilliseconds(checkTimer.Interval);
            if (save)
            {
                Cfg.Save();
                Log.Write("Check interval set to " + minutes + " minutes.");
            }
        }

        // ------------------------------------------------------------------ window

        public void OpenMain(string url)
        {
            unread = testUnread = false;
            if (main != null && !main.IsDisposed)
            {
                main.ShowAndFocus(url);
                UpdateTray();
                return;
            }
            main = new MainWindow(this, url ?? (Cfg.Watches.Count > 0 ? Cfg.Watches[0].Url : null));
            main.FormClosed += (s, e) =>
            {
                main = null;
                if (!exiting && Cfg.Watches.Any(w => w.State != "Watching")) Later(1500, StartCheck);
            };
            main.SetSummary(SummaryText());
            main.SetClock(ClocksText(true));
            main.Show();
            main.Activate();
            UpdateTray();
        }

        // ------------------------------------------------------------------ autostart / restart / exit

        static bool GetAutostart()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Paths.AppName) != null;
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(Paths.AppName, "\"" + Paths.ExePath + "\"");
                    else if (k.GetValue(Paths.AppName) != null) k.DeleteValue(Paths.AppName);
                }
            }
            catch (Exception ex) { Log.Write("Could not change Start with Windows: " + ex.Message); }
        }

        public void LogOut()
        {
            if (MessageBox.Show(L.T("Forget the saved logins for every support site?\n\nTicketWatch will restart and you'll need to log in again."),
                                "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            File.WriteAllText(Paths.ResetFlag, "1");
            Restart();
        }

        /// <summary>Settings changed the language: restart so every window and menu uses it.</summary>
        public void RestartForLanguage()
        {
            L.Use(Cfg.Language);   // so this question is already in the new language
            if (MessageBox.Show(L.T("Restart TicketWatch now to switch language?"), "TicketWatch",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Restart();
        }

        void Restart()
        {
            try { Process.Start(Paths.ExePath, "--restarted"); }
            catch (Exception ex) { Log.Write("Restart failed: " + ex.Message); return; }
            ExitApp();
        }

        void ExitApp()
        {
            if (exiting) return;
            exiting = true;
            checkTimer.Stop();
            clockTimer.Stop();
            fullScreenTimer.Stop();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Cfg.Save();
            if (main != null && !main.IsDisposed) main.Close();
            if (keep != null) keep.Dispose();
            tray.Visible = false;
            tray.Dispose();
            if (exitSignal != null) exitSignal.Dispose();
            if (linkSignal != null) linkSignal.Dispose();
            Log.Write("TicketWatch exited.");
            ExitThread();
        }
    }
}
