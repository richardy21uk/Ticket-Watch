using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TicketWatch
{
    /// <summary>The visible window: a browser for logging in and choosing what to watch, with a toolbar on top.</summary>
    sealed class MainWindow : Form
    {
        readonly App app;
        readonly Label summary, clock, hint;
        readonly ComboBox goTo;
        readonly Button watchBtn, pickBtn;
        Control view;
        string pendingUrl;
        bool busy;

        const string Welcome = @"<html><body style='font-family:Segoe UI,sans-serif;max-width:640px;margin:40px auto;color:#223;line-height:1.5'>
<h2>Welcome to TicketWatch</h2>
<ol>
<li>Pick your support site in <b>Go to</b> above (or choose <i>Any other site</i> and paste an address).</li>
<li>Log in as you normally would.</li>
<li>Open the page that lists your tickets / requests / cases.</li>
<li>Click <b>Watch this page</b>. If TicketWatch can't find the statuses itself, click <b>Point at status</b> and then click the status on the page.</li>
</ol>
<p>Close this window when you're done - TicketWatch keeps checking from the system tray.</p>
<p style='color:#667'>Your password is typed into the support site itself; TicketWatch keeps only the site's login session, like a browser does.</p>
</body></html>";

        public MainWindow(App app, string startUrl)
        {
            this.app = app;
            pendingUrl = startUrl;
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;   // sizes are scaled by Ui.S, like the Settings window
            Text = "TicketWatch " + App.Version;
            Font = Ui.Body;
            var rtl = L.RightToLeft ? RightToLeft.Yes : RightToLeft.No;   // the toolbars read right to left in Arabic; the web page is left alone
            var work = Screen.PrimaryScreen.WorkingArea;   // fit on smaller or scaled screens
            Size = new Size(Math.Min(Ui.S(1200), work.Width - 20), Math.Min(Ui.S(900), work.Height - 20));
            MinimumSize = new Size(Math.Min(Ui.S(820), work.Width - 20), Math.Min(Ui.S(520), work.Height - 20));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Paths.ExePath); } catch { }

            // row 1: what's being watched + support-centre clocks on the left, actions on the right
            var top = new Panel { Dock = DockStyle.Top, Height = Ui.S(68), Padding = new Padding(Ui.S(20), Ui.S(12), Ui.S(16), Ui.S(10)), Tag = "nav" };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
                                                Padding = new Padding(0, Ui.S(4), 0, 0), Tag = "nav" };
            watchBtn = Ui.Button(L.T("Watch this page"), WatchThisPage, true);
            pickBtn = Ui.Button(L.T("Point at status"), PointAtStatus);
            foreach (var b in new[] { watchBtn, pickBtn, Ui.Button(L.T("Check now"), app.CheckNow), Ui.Button(L.T("Settings"), () => app.OpenSettings(null)) })
            {
                b.Margin = new Padding(Ui.S(8), 0, 0, 0);
                actions.Controls.Add(b);
            }
            var texts = new Panel { Dock = DockStyle.Fill, Tag = "nav" };
            summary = new Label { Dock = DockStyle.Top, Height = Ui.S(24), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Font = Ui.Section, UseMnemonic = false };
            clock = new Label { Dock = DockStyle.Top, Height = Ui.S(20), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Font = Ui.Small, Tag = "muted", UseMnemonic = false };
            texts.Controls.Add(clock);
            texts.Controls.Add(summary);
            top.Controls.Add(texts);
            top.Controls.Add(actions);

            // row 2: Go to (watched tickets and support sites) + a hint for the chosen site
            var nav = new Panel { Dock = DockStyle.Top, Height = Ui.S(48), Padding = new Padding(Ui.S(20), Ui.S(8), Ui.S(20), Ui.S(8)), Tag = "page" };
            var goLabel = new Label { Text = L.T("Go to"), Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(0, Ui.S(6), Ui.S(8), 0), TextAlign = ContentAlignment.MiddleLeft, Font = Ui.Body };
            goTo = Ui.Combo(340);
            goTo.Dock = DockStyle.Left;
            hint = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Padding = new Padding(Ui.S(14), 0, 0, 0), Font = Ui.Small, Tag = "muted", UseMnemonic = false };
            var report = new LinkLabel { Text = L.T("Wrong or no tickets found? Report it"), Dock = DockStyle.Right, AutoSize = true, Font = Ui.Small, Padding = new Padding(0, Ui.S(8), 0, 0) };
            report.LinkClicked += (s, e) => ReportProblem();
            nav.Controls.Add(hint);
            nav.Controls.Add(report);
            nav.Controls.Add(goTo);
            nav.Controls.Add(goLabel);
            top.RightToLeft = rtl; nav.RightToLeft = rtl;
            FillGoTo();
            goTo.SelectionChangeCommitted += (s, e) => OnGoTo();

            Controls.Add(new Divider(DockStyle.Top));
            Controls.Add(nav);
            Controls.Add(new Divider(DockStyle.Top));
            Controls.Add(top);
            ResumeLayout(false);
            PerformLayout();
            ApplyTheme();
            HandleCreated += (s, e) => Theme.TitleBar(this);

            Shown += async (s, e) =>
            {
                try
                {
                    view = Wv2.NewWebView();
                    view.Dock = DockStyle.Fill;
                    view.Tag = "browser";
                    Controls.Add(view);
                    view.BringToFront();
                    await Wv2.InitAsync(view);
                    if (pendingUrl != null) { Go(pendingUrl); pendingUrl = null; }
                    else Wv2.NavigateToString(Wv2.Core(view), Welcome);
                }
                catch (Exception ex)
                {
                    string why = ex.GetBaseException().Message;
                    Log.Write("Window browser failed: " + why);
                    MessageBox.Show(this, L.F("Couldn't start the browser:\n{0}", why), "TicketWatch");
                }
            };
            FormClosed += (s, e) => { if (view != null) view.Dispose(); };
        }

        sealed class GoItem
        {
            public string Text, Url;
            public SiteProfile Site;
            public override string ToString() { return Text; }
        }

        void FillGoTo()
        {
            goTo.Items.Clear();
            goTo.Items.Add(new GoItem { Text = L.T("Choose a support site...") });
            foreach (var w in app.Cfg.Watches) goTo.Items.Add(new GoItem { Text = L.F("Watched: {0}", w.Name), Url = w.Url, Site = w.Profile });
            foreach (var p in Sites.All) goTo.Items.Add(new GoItem { Text = p.Key == "other" ? L.T(p.Name) : L.F("Sign in: {0}", p.Name), Url = p.StartUrl, Site = p });
            goTo.SelectedIndex = 0;
        }

        void OnGoTo()
        {
            var it = goTo.SelectedItem as GoItem;
            if (it == null || it.Site == null) return;
            hint.Text = L.T(it.Site.Hint ?? "");
            string url = it.Url;
            if (string.IsNullOrEmpty(url))
            {
                url = App.Ask(L.T("Address of the page that lists your support tickets (or the sign-in page of that support site):"), L.T("TicketWatch - any site"), "https://").Trim();
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || url.Length < 12) return;
            }
            Go(url);
        }

        public void ApplyTheme()
        {
            Theme.Apply(this);
            if (IsHandleCreated) Theme.TitleBar(this);
        }

        public void RefreshGoTo() { FillGoTo(); }

        public void SetSummary(string s) { summary.Text = s; }
        public void SetClock(string s) { clock.Text = s; }

        object Core { get { return view == null ? null : Wv2.Core(view); } }

        void Go(string url)
        {
            if (Core == null) { pendingUrl = url; return; }
            Wv2.Navigate(Core, url);
            var p = Sites.ForUrl(url);
            if (p.Key != "other") hint.Text = L.T(p.Hint);
        }

        public void ShowAndFocus(string url)
        {
            if (url != null) Go(url);
            FillGoTo();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        /// <summary>The http(s) page showing in the window right now, for the support-centre clock.</summary>
        public string BrowsingUrl
        {
            get
            {
                try { string u = CurrentUrl(); return u != null && u.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? u : null; }
                catch { return null; }
            }
        }

        string CurrentUrl()
        {
            Uri src = view == null ? null : Wv2.Source(view);
            return src == null ? null : src.AbsoluteUri;
        }

        bool CheckPageUsable(string url)
        {
            if (url == null || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, L.T("Open your support site's ticket list first (use Go to)."), "TicketWatch");
                return false;
            }
            if (TicketParser.IsLoginUrl(url))
            {
                MessageBox.Show(this, L.T("This looks like a sign-in page. Log in first, then open the page that lists your tickets."), "TicketWatch");
                return false;
            }
            return true;
        }

        string AskName(string suggestion)
        {
            string v = App.Ask(L.T("Name for this in TicketWatch (shown in alerts):"), L.T("TicketWatch - name"), suggestion).Trim();
            return v.Replace(";", ",");
        }

        static string ShortName(SiteProfile p, string url)
        {
            if (p.Key != "other") return p.Name.Split(' ')[0];
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) ? u.Host.Replace("www.", "") : L.T("My tickets");
        }

        /// <summary>Auto mode: read the page now, show what was found, and watch it.</summary>
        async void WatchThisPage()
        {
            if (busy || Core == null) return;
            string url = CurrentUrl();
            if (!CheckPageUsable(url)) return;
            busy = true;
            watchBtn.Enabled = false;
            try
            {
                var profile = Sites.ForUrl(url);
                string js = App.GrabScript(TicketParser.ScriptConfig(profile.IdPattern, null));
                Tickets found = new Tickets();
                for (int i = 0; i < 4 && found.Count == 0; i++)   // the list may still be drawing
                {
                    var p = PageData.FromScriptResult(await Wv2.ExecuteScriptAsync(Core, js));
                    if (p != null)
                    {
                        found = TicketParser.Parse(p);
                        if (found.Count == 0) found = TicketParser.ParseText(p.Text, profile.IdPattern);
                    }
                    if (found.Count == 0) await Task.Delay(1000);
                }
                if (found.Count == 0)
                {
                    MessageBox.Show(this, L.T("TicketWatch couldn't spot any ticket statuses on this page by itself.\n\n" +
                        "Click 'Point at status', then click the status of your ticket on the page - that works on any site."), "TicketWatch",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string list = string.Join("\n", found.Ids.Take(8).Select(id => "  " + id + ": " + found[id]).ToArray()) +
                              (found.Count > 8 ? "\n  " + L.F("...and {0} more", found.Count - 8) : "");
                if (MessageBox.Show(this, (found.Count == 1 ? L.T("Found 1 ticket:") : L.F("Found {0} tickets:", found.Count)) + "\n\n" + list + "\n\n" +
                        L.T("Watch this page?\n\nIf that's not right, click No and use 'Point at status' instead."), "TicketWatch",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                string name = AskName(ShortName(profile, url));
                if (name.Length == 0) return;
                app.AddWatch(new Watch { Name = name, Site = profile.Key, Url = url, Mode = "auto" });
                FillGoTo();
            }
            catch (Exception ex) { MessageBox.Show(this, L.F("Couldn't read this page: {0}", ex.GetBaseException().Message), "TicketWatch"); }
            finally { busy = false; watchBtn.Enabled = true; }
        }

        /// <summary>Builds a privacy-safe outline of the current page for a GitHub issue, and shows it before anything is shared.</summary>
        async void ReportProblem()
        {
            if (Core == null) return;
            string url = CurrentUrl();
            if (url == null || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, L.T("Open the support page that TicketWatch has trouble with first."), "TicketWatch");
                return;
            }
            try
            {
                var profile = Sites.ForUrl(url);
                string cfg = TicketParser.ScriptConfig(profile.IdPattern, null);
                var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var o = js.Deserialize<System.Collections.Generic.Dictionary<string, object>>(
                            js.Deserialize<string>(await Wv2.ExecuteScriptAsync(Core, App.OutlineJs.Replace("__CFG__", cfg))));
                var p = PageData.FromScriptResult(await Wv2.ExecuteScriptAsync(Core, App.GrabScript(cfg)));
                var found = p == null ? new Tickets() : TicketParser.Parse(p);
                var shape = new System.Text.RegularExpressions.Regex("[A-Za-z]");
                string detected = found.Count == 0 ? "nothing" :
                    string.Join(", ", found.Ids.Select(id => shape.Replace(System.Text.RegularExpressions.Regex.Replace(id, @"\d", "9"), "A") + " = " + found[id]).ToArray());
                string report =
                    "TicketWatch " + App.Version + " detection report\r\n" +
                    "Site: " + o["host"] + "   Path: " + o["path"] + "   Page language: " + o["lang"] + "\r\n" +
                    "Site profile: " + profile.Name + "\r\n" +
                    "Found automatically: " + detected + "\r\n" +
                    "What I expected (please fill in): \r\n\r\n" +
                    "--- page outline (text replaced with placeholders) ---\r\n" +
                    Convert.ToString(o["outline"]).Replace("\n", "\r\n");
                new ReportWindow(report).ShowDialog(this);
            }
            catch (Exception ex) { MessageBox.Show(this, L.F("Couldn't build the report: {0}", ex.GetBaseException().Message), "TicketWatch"); }
        }

        /// <summary>Picked mode: the user clicks the status on the page; we remember where it is.</summary>
        async void PointAtStatus()
        {
            if (busy || Core == null) return;
            string url = CurrentUrl();
            if (!CheckPageUsable(url)) return;
            busy = true;
            pickBtn.Enabled = false;
            string oldText = pickBtn.Text;
            pickBtn.Text = L.T("Click the status... (Esc cancels)");
            try
            {
                await Wv2.ExecuteScriptAsync(Core, App.PickJs);
                view.Focus();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string raw = "null";
                while (sw.Elapsed.TotalMinutes < 3 && !IsDisposed)
                {
                    await Task.Delay(400);
                    raw = await Wv2.ExecuteScriptAsync(Core, "window.__twPick ? JSON.stringify(window.__twPick) : null");
                    if (raw != "null") break;
                }
                if (raw == "null") return;
                var js = new System.Web.Script.Serialization.JavaScriptSerializer();
                var d = js.Deserialize<System.Collections.Generic.Dictionary<string, object>>(js.Deserialize<string>(raw));
                if (d.ContainsKey("cancel")) return;
                string path = Convert.ToString(d["path"]), text = Convert.ToString(d["text"]);
                if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(text)) return;
                if (MessageBox.Show(this, L.F("Watch this status?\n\n  \"{0}\"\n\nTicketWatch will alert you when this text changes.", text), "TicketWatch",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                var profile = Sites.ForUrl(url);
                string name = AskName(L.F("{0} ticket", ShortName(profile, url)));
                if (name.Length == 0) return;
                app.AddWatch(new Watch { Name = name, Site = profile.Key, Url = url, Mode = "picked", PickPath = path });
                FillGoTo();
            }
            catch (Exception ex) { MessageBox.Show(this, L.F("Couldn't use this page: {0}", ex.GetBaseException().Message), "TicketWatch"); }
            finally { busy = false; pickBtn.Enabled = true; pickBtn.Text = oldText; }
        }
    }

    static class Program
    {
        const string MutexName = @"Local\TicketWatch_SingleInstance";

        /// <summary>Run by Windows Settings > Apps > TicketWatch > Uninstall.</summary>
        static void UninstallFromWindows()
        {
            if (MessageBox.Show(L.T("Uninstall TicketWatch from this PC?"), "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            bool data = MessageBox.Show(L.T("Also delete your settings, ticket history and saved logins?\n\nChoose No to keep them in case you install TicketWatch again."),
                                        "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            using (var mutex = new Mutex(false, MutexName))
            {
                bool free;
                try { free = mutex.WaitOne(0); } catch (AbandonedMutexException) { free = true; }
                if (!free) free = Installer.CloseOtherInstance(mutex, 20000);
                if (!free) { MessageBox.Show(L.T("Please close TicketWatch first (right-click its tray icon > Exit), then uninstall again."), "TicketWatch"); return; }
                try { Installer.Uninstall(data); }
                catch (Exception ex) { MessageBox.Show(L.F("Uninstall failed:\n\n{0}", ex.Message), "TicketWatch"); return; }
                finally { try { mutex.ReleaseMutex(); } catch { } }
            }
            MessageBox.Show(L.T("TicketWatch has been uninstalled."), "TicketWatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            try { L.Use(Config.Load().Language); } catch { L.Use(""); }   // messages before the app starts use the chosen language too

            if (Array.IndexOf(args, "--uninstall") >= 0) { UninstallFromWindows(); return; }

            int ui = Array.IndexOf(args, "--url");
            string link = ui >= 0 && ui + 1 < args.Length ? args[ui + 1] : null;

            bool restarted = Array.IndexOf(args, "--restarted") >= 0;
            using (var mutex = new Mutex(false, MutexName))
            {
                bool got;
                try { got = mutex.WaitOne(restarted ? 20000 : 0); }
                catch (AbandonedMutexException) { got = true; }
                if (!got && link != null)
                {
                    LinkHandler.PassToRunning(link);   // a notification button: the running TicketWatch handles it
                    return;
                }
                if (!got)
                {
                    var r = MessageBox.Show(L.T("TicketWatch is already running - its icon is in the system tray, next to the clock (or under the ^ arrow).\n\n" +
                                            "Close that one and start this copy instead?"),
                                            "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2);
                    if (r != DialogResult.Yes) return;
                    if (!Installer.CloseOtherInstance(mutex, 20000))
                    {
                        MessageBox.Show(L.T("The running TicketWatch didn't close (older versions can't be closed this way).\n\n" +
                                        "Right-click its tray icon, choose Exit, then start this copy again."), "TicketWatch");
                        return;
                    }
                }
                try
                {
                    System.IO.Directory.CreateDirectory(Paths.DataDir);
                    System.IO.Directory.CreateDirectory(Paths.LocalDir);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += (s, e) => Log.Write("Unhandled error: " + e.Exception);
                    AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Fatal error: " + e.ExceptionObject);
                    Log.Trim();

                    if (System.IO.File.Exists(Paths.ResetFlag))
                    {
                        System.IO.File.Delete(Paths.ResetFlag);
                        Thread.Sleep(3000);
                        try { System.IO.Directory.Delete(Paths.ProfileDir, true); } catch { }
                        Log.Write("Saved logins cleared.");
                    }
                    System.IO.Directory.CreateDirectory(Paths.ProfileDir);

                    Wv2.EnsureLoaded();
                    Application.Run(new App());
                }
                catch (WebView2MissingException)
                {
                    if (MessageBox.Show(L.T("TicketWatch needs the Microsoft Edge WebView2 Runtime, which isn't installed.\n\nOpen the download page now?"),
                                        "TicketWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        System.Diagnostics.Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/");
                }
                catch (Exception ex)
                {
                    Log.Write("Startup failed: " + ex);
                    MessageBox.Show(L.F("TicketWatch couldn't start:\n\n{0}\n\nDetails are in {1}", ex.GetBaseException().Message, Paths.LogPath),
                                    "TicketWatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { try { mutex.ReleaseMutex(); } catch { } }
            }
        }
    }
}
