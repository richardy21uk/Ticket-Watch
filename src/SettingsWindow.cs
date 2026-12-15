using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TicketWatch
{
    /// <summary>Settings, laid out like Windows 11's own: pages listed on the left, each setting on its own row with the
    /// switch or control on the right. Save applies everything; Cancel discards (ticket rename/remove and
    /// install/uninstall take effect straight away).</summary>
    sealed class SettingsWindow : Form
    {
        readonly App app;
        readonly NavList nav = new NavList();
        readonly Panel host = new Panel { Dock = DockStyle.Fill, Tag = "page" };
        readonly List<KeyValuePair<string, Control>> pages = new List<KeyValuePair<string, Control>>();

        // Tickets
        ListView tickets;
        // Checking
        ComboBox interval;
        Toggle randomise, skipFullScreen, lightChecks, paused, keepBrowser;
        // Alerts
        Toggle soundOnChange, everyCheckToast, soundOnEvery, quiet, onActivity, modern;
        ComboBox soundChange, soundEvery, quietFrom, quietTo;
        Button playChange, playEvery;
        TrackBar volume;
        Label volumeLabel;
        SettingRow customRow;
        string customPath;
        // Phone & Discord
        Toggle onChange, onProblems, onEvery, daily;
        ComboBox dailyHour;
        TextBox discordHook, discordUser, ntfyServer, ntfyTopic, tgToken, tgChat, poUser, poToken;
        // Install & app
        Toggle autostart, keepIconVisible, desktopShortcut, updates;
        ComboBox theme, language;
        SettingRow installRow;
        Button installButton;
        // History
        TextBox history;

        sealed class Choice
        {
            public string Key, Text;
            public override string ToString() { return Text; }
        }

        public SettingsWindow(App app)
        {
            this.app = app;
            L.ApplyDirection(this);
            var c = app.Cfg;
            customPath = c.SoundCustomPath;
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;   // sizes are scaled by Ui.S
            Text = L.T("TicketWatch settings");
            Font = Ui.Body;
            var work = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Ui.S(980), work.Width - 40), Math.Min(Ui.S(860), work.Height - 40));
            MinimumSize = new Size(Ui.S(760), Ui.S(520));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Paths.ExePath); } catch { }

            nav.Header = "TicketWatch";
            nav.SubHeader = L.F("Settings  -  version {0}", App.Version);
            AddPage("Tickets", TicketsPage());
            AddPage("Checking", CheckingPage(c));
            AddPage("Alerts", AlertsPage(c));
            AddPage("Phone & Discord", PhonePage(c));
            AddPage("Install & app", AppPage(c));
            AddPage("History", HistoryPage());
            nav.SelectedChanged += ShowPage;

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(60), Tag = "nav" };
            var save = Ui.Button(L.T("Save"), SaveAndClose, true);
            var cancel = Ui.Button(L.T("Cancel"), Close);
            bottom.Controls.Add(save);
            bottom.Controls.Add(cancel);
            bottom.Resize += (s, e) =>
            {
                cancel.Location = new Point(bottom.Width - Ui.S(24) - cancel.Width, (bottom.Height - cancel.Height) / 2);
                save.Location = new Point(cancel.Left - Ui.S(10) - save.Width, cancel.Top);
            };
            CancelButton = cancel;

            Controls.Add(host);
            Controls.Add(nav);
            Controls.Add(bottom);
            ResumeLayout(false);

            Theme.Apply(this);
            HandleCreated += (s, e) => Theme.TitleBar(this);
            nav.Selected = 0;
        }

        void AddPage(string name, Control page)
        {
            page.Visible = false;
            page.Dock = DockStyle.Fill;
            host.Controls.Add(page);
            pages.Add(new KeyValuePair<string, Control>(name, page));
            nav.AddItem(L.T(name));
        }

        void ShowPage(int i)
        {
            for (int n = 0; n < pages.Count; n++) pages[n].Value.Visible = n == i;
            string name = pages[i].Key;
            if (name == "History") LoadHistory();
            if (name == "Tickets") LoadTickets();
            if (name == "Install & app") RefreshInstall();
        }

        public void ShowTab(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (name == "General") name = "Checking";
            int i = pages.FindIndex(p => p.Key == name);
            if (i >= 0) nav.Selected = i;
        }

        // ------------------------------------------------------------------ helpers

        static PageStack Page(string title, string intro)
        {
            var p = new PageStack();
            p.Add(new TextBlock(title, Ui.PageTitle));
            if (intro != null) p.Add(new TextBlock(intro, Ui.Body, true), Ui.S(4));
            return p;
        }

        static void Section(PageStack p, string title, string note = null)
        {
            p.Add(new TextBlock(title, Ui.Section), Ui.S(26));
            if (note != null) p.Add(new TextBlock(note, Ui.Small, true), Ui.S(2));
        }

        static Card NewCard(PageStack p, int gap = 8) { return p.Add(new Card(), Ui.S(gap)); }

        static ComboBox Combo(IEnumerable<Choice> items, string selectedKey, int width = 240)
        {
            var cb = Ui.Combo(width);
            foreach (var i in items) cb.Items.Add(i);
            cb.SelectedItem = cb.Items.Cast<Choice>().FirstOrDefault(i => i.Key == selectedKey) ?? cb.Items[0];
            return cb;
        }

        static IEnumerable<Choice> Hours()
        {
            return Enumerable.Range(0, 24).Select(h => new Choice { Key = h.ToString(), Text = h.ToString("00") + ":00" });
        }

        static string Key(ComboBox cb) { var c = cb.SelectedItem as Choice; return c == null ? null : c.Key; }

        static TextBox Box(string value, bool secret = false, int width = 330)
        {
            var b = new TextBox { Text = value ?? "", Width = Ui.S(width), Font = Ui.Body, UseSystemPasswordChar = secret };
            // Ctrl+A selects everything (Windows' hidden-text boxes don't do it by themselves)
            b.KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.A) { b.SelectAll(); e.SuppressKeyPress = true; } };
            return b;
        }

        /// <summary>A text box with a Clear button beside it, so secrets can be removed without selecting hidden text.</summary>
        static Control WithClear(TextBox b)
        {
            return Ui.Inline(b, Ui.Button(L.T("Clear"), () => { b.Clear(); b.Focus(); }));
        }

        static LinkLabel Link(string text, string url)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, Font = Ui.Body, UseMnemonic = false };
            l.LinkClicked += (s, e) => App.OpenUrl(url);
            return l;
        }

        /// <summary>A page with a title at the top, buttons at the bottom and one control filling the middle.</summary>
        static Panel FillPage(string title, string intro, Control fill, params Control[] buttons)
        {
            var page = new Panel { Tag = "page", Padding = new Padding(Ui.S(32), Ui.S(24), Ui.S(32), Ui.S(20)) };
            var top = new PageStack { Dock = DockStyle.Top, AutoScroll = false, Inset = Padding.Empty, Height = Ui.S(84) };
            top.Add(new TextBlock(title, Ui.PageTitle));
            if (intro != null) top.Add(new TextBlock(intro, Ui.Body, true), Ui.S(4));
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(48), Padding = new Padding(0, Ui.S(12), 0, 0), WrapContents = false };
            foreach (var b in buttons) { b.Margin = new Padding(0, 0, Ui.S(8), 0); bar.Controls.Add(b); }
            var gap = new Panel { Dock = DockStyle.Top, Height = Ui.S(12) };
            fill.Dock = DockStyle.Fill;
            page.Controls.Add(fill);
            page.Controls.Add(gap);
            page.Controls.Add(top);
            page.Controls.Add(bar);
            return page;
        }

        // ------------------------------------------------------------------ Tickets

        Control TicketsPage()
        {
            tickets = new ListView { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.FixedSingle, Font = Ui.Body };
            tickets.Columns.Add(L.T("Name"), Ui.S(150));
            tickets.Columns.Add(L.T("Site"), Ui.S(120));
            tickets.Columns.Add(L.T("How"), Ui.S(125));
            tickets.Columns.Add(L.T("Status"), Ui.S(165));
            tickets.Columns.Add(L.T("Last checked"), Ui.S(105));
            tickets.OwnerDraw = true;
            tickets.DrawColumnHeader += (s, e) =>
            {
                using (var bg = new SolidBrush(Theme.Panel2)) e.Graphics.FillRectangle(bg, e.Bounds);
                TextRenderer.DrawText(e.Graphics, "  " + e.Header.Text, Ui.Bold, e.Bounds, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            };
            tickets.DrawItem += (s, e) => e.DrawDefault = true;
            tickets.DrawSubItem += (s, e) => e.DrawDefault = true;
            tickets.DoubleClick += (s, e) => { var w = Selected(); if (w != null) app.OpenMain(w.Url); };
            return FillPage(L.T("Tickets"),
                L.T("The pages TicketWatch checks. To add one, open the TicketWatch window, go to your tickets page and click Watch this page (or Point at status)."),
                tickets,
                Ui.Button(L.T("Add a ticket..."), () => app.OpenMain(null), true),
                Ui.Button(L.T("Open"), () => { var w = Selected(); if (w != null) app.OpenMain(w.Url); }),
                Ui.Button(L.T("Open in my browser"), () => { var w = Selected(); if (w != null) App.OpenUrl(w.Url); }),
                Ui.Button(L.T("Rename..."), () => { var w = Selected(); if (w != null) { app.RenameWatch(w); LoadTickets(); LoadHistory(); } }),
                Ui.Button(L.T("Stop watching"), () => { var w = Selected(); if (w != null) { app.RemoveWatch(w); LoadTickets(); } }));
        }

        Watch Selected()
        {
            if (tickets.SelectedItems.Count == 0) { MessageBox.Show(this, L.T("Select a ticket in the list first."), "TicketWatch"); return null; }
            return tickets.SelectedItems[0].Tag as Watch;
        }

        void LoadTickets()
        {
            tickets.Items.Clear();
            foreach (var w in app.Cfg.Watches)
            {
                string state = w.State == "LoggedOut" ? L.T("signed out") : w.State == "Error" ? L.T("can't reach the page") : (string.IsNullOrEmpty(w.LastStatus) ? L.T("not checked yet") : w.LastStatus);
                var it = new ListViewItem(new[] { w.Name, w.Profile.Key == "other" ? HostOf(w.Url) : w.Profile.Name, w.Mode == "picked" ? L.T("Pointed-at status") : L.T("Auto-detected"), state, App.FormatTime(w.LastChecked) }) { Tag = w };
                tickets.Items.Add(it);
            }
        }

        static string HostOf(string url) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) ? u.Host : url; }

        // ------------------------------------------------------------------ Checking

        Control CheckingPage(Config c)
        {
            var p = Page(L.T("Checking"), L.T("How often and how TicketWatch looks at your tickets."));
            var card = NewCard(p, 20);
            interval = Combo(App.Intervals.Select(n => new Choice { Key = n.ToString(), Text = L.F("Every {0} minutes", n) }), c.IntervalMinutes.ToString(), 200);
            card.Add(new SettingRow(L.T("Check every"), L.T("How often each ticket page is checked."), interval));
            card.Add(new SettingRow(L.T("Vary the check time"), L.T("Each check comes up to 2 minutes earlier or later, so checks aren't robotically regular."), randomise = new Toggle(c.RandomiseChecks, L.T("Vary the check time"))));
            card.Add(new SettingRow(L.T("Pause checking"), L.T("Stops checking until you turn this off again."), paused = new Toggle(c.Paused, L.T("Pause checking"))));

            Section(p, L.T("While you're gaming"));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Wait while a full-screen game is running"), L.T("Scheduled checks wait until you leave the game, then run straight away. Check now always runs."),
                                    skipFullScreen = new Toggle(c.SkipFullScreen, L.T("Wait while a full-screen game is running"))));
            card.Add(new SettingRow(L.T("Lighter checks"), L.T("The background browser skips images, fonts and video, so each check uses less data and CPU."),
                                    lightChecks = new Toggle(c.LightChecks, L.T("Lighter checks"))));

            Section(p, L.T("Advanced"));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Keep a background browser open"), L.T("Only needed if a site keeps signing you out between checks. Uses about 150 MB of memory."),
                                    keepBrowser = new Toggle(c.KeepBrowser, L.T("Keep a background browser open"))));
            return p;
        }

        // ------------------------------------------------------------------ Alerts

        Control AlertsPage(Config c)
        {
            var p = Page(L.T("Alerts"), L.T("How TicketWatch gets your attention on this PC."));

            Section(p, L.T("When a ticket changes"));
            var card = NewCard(p);
            card.Add(new SettingRow(L.T("Windows notification"), L.T("Always on, so you never miss a change."), Ui.Text(L.T("Always on"), true)));
            card.Add(new SettingRow(L.T("Notifications with buttons"), L.T("Open ticket and Open in browser buttons, kept in the notification centre. " +
                                    "Needs TicketWatch installed (Install & app); otherwise the classic tray balloon is used."),
                                    modern = new Toggle(c.ModernNotifications, L.T("Notifications with buttons"))));
            card.Add(new SettingRow(L.T("Also alert on new replies and updates"), L.T("When a ticket's details change (like its last-updated date or reply count) but its status stays the same."),
                                    onActivity = new Toggle(c.AlertOnActivity, L.T("Alert on new replies and updates"))));
            card.Add(new SettingRow(L.T("Play a sound"), null, soundOnChange = new Toggle(c.HornOnChange, L.T("Play a sound when a ticket changes"))));
            soundChange = Combo(SoundChoices(false), c.SoundChange, 220);
            playChange = Ui.Button(L.T("Play"), () => app.PlaySoundTest(Key(soundChange), volume.Value, customPath));
            card.Add(new SettingRow(L.T("Sound"), L.T("Played when a ticket's status changes."), Ui.Inline(soundChange, playChange)));

            Section(p, L.T("After every check"));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Show a notification after every check"), L.T("Even when nothing changed - handy to know it's working."),
                                    everyCheckToast = new Toggle(c.NotifyEveryCheck, L.T("Notification after every check"))));
            card.Add(new SettingRow(L.T("Also play a sound"), null, soundOnEvery = new Toggle(c.HornOnEveryCheck, L.T("Sound after every check"))));
            soundEvery = Combo(SoundChoices(true), c.SoundEvery, 220);
            playEvery = Ui.Button(L.T("Play"), () => app.PlaySoundTest(Key(soundEvery), volume.Value, customPath));
            card.Add(new SettingRow(L.T("Sound"), L.T("Played after each check."), Ui.Inline(soundEvery, playEvery)));

            Section(p, L.T("Volume and quiet hours"));
            card = NewCard(p);
            volume = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 5, LargeChange = 10, Value = Math.Max(0, Math.Min(100, c.Volume)),
                                    AutoSize = false, Width = Ui.S(220), Height = Ui.S(32), TickStyle = TickStyle.None };
            volumeLabel = new Label { AutoSize = false, Width = Ui.S(44), Height = Ui.S(24), Text = volume.Value + "%", Font = Ui.Body, TextAlign = ContentAlignment.MiddleRight };
            volume.ValueChanged += (s, e) => volumeLabel.Text = volume.Value + "%";
            card.Add(new SettingRow(L.T("Volume"), L.T("For TicketWatch's sounds only."), Ui.Inline(volume, volumeLabel)));
            card.Add(new SettingRow(L.T("Quiet hours"), L.T("No sounds overnight. Notifications and phone/Discord alerts still arrive."), quiet = new Toggle(c.QuietHours, L.T("Quiet hours"))));
            quietFrom = Combo(Hours(), c.QuietStart.ToString(), 90);
            quietTo = Combo(Hours(), c.QuietEnd.ToString(), 90);
            card.Add(new SettingRow(L.T("Quiet from"), null, Ui.Inline(quietFrom, Ui.Text(L.T("to")), quietTo)));

            Section(p, L.T("Your own sound"));
            card = NewCard(p);
            customRow = card.Add(new SettingRow(L.T("Custom sound file"), CustomText(), Ui.Button(L.T("Choose .wav file..."), ChooseCustom)));

            Action sync = () =>
            {
                soundChange.Enabled = playChange.Enabled = soundOnChange.Checked;
                soundOnEvery.Enabled = everyCheckToast.Checked;
                soundEvery.Enabled = playEvery.Enabled = everyCheckToast.Checked && soundOnEvery.Checked;
                quietFrom.Enabled = quietTo.Enabled = quiet.Checked;
            };
            foreach (var t in new[] { soundOnChange, everyCheckToast, soundOnEvery, quiet }) t.CheckedChanged += (s, e) => sync();
            sync();
            return p;
        }

        string CustomText()
        {
            return string.IsNullOrEmpty(customPath)
                ? L.T("No file chosen. Choose one, then pick 'Custom .wav file' as a sound above.")
                : customPath;
        }

        static IEnumerable<Choice> SoundChoices(bool withNone)
        {
            var list = Sounds.BuiltIn.Select(s => new Choice { Key = s.Key, Text = Sounds.Label(s.Key) }).ToList();
            list.Add(new Choice { Key = Sounds.Custom, Text = Sounds.Label(Sounds.Custom) });
            if (withNone) list.Insert(0, new Choice { Key = Sounds.None, Text = Sounds.Label(Sounds.None) });
            return list;
        }

        void ChooseCustom()
        {
            using (var dlg = new OpenFileDialog { Filter = L.T("WAV sound") + " (*.wav)|*.wav", Title = L.T("Choose an alert sound") })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                customPath = dlg.FileName;
                customRow.Description = CustomText();
                soundChange.SelectedItem = soundChange.Items.Cast<Choice>().First(i => i.Key == Sounds.Custom);
                soundOnChange.Checked = true;
            }
        }

        // ------------------------------------------------------------------ Phone & Discord

        Control PhonePage(Config c)
        {
            var p = Page(L.T("Phone & Discord"), L.T("Get alerts away from your PC. Set up any of the services below - you only need one."));

            Section(p, L.T("Send an alert when..."), L.T("Changes and problems arrive as urgent alerts (with a ping); the others arrive quietly."));
            var card = NewCard(p);
            card.Add(new SettingRow(L.T("A ticket's status changes"), null, onChange = new Toggle(c.DiscordOnChange, L.T("Alert when a status changes"))));
            card.Add(new SettingRow(L.T("There's a problem"), L.T("Signed out, or a page can't be reached."), onProblems = new Toggle(c.DiscordOnProblems, L.T("Alert on problems"))));
            card.Add(new SettingRow(L.T("After every check"), null, onEvery = new Toggle(c.DiscordEveryCheck, L.T("Alert after every check"))));
            card.Add(new SettingRow(L.T("Once a day: 'still watching'"), null, daily = new Toggle(c.DailyPost, L.T("Daily still-watching message"))));
            dailyHour = Combo(Hours(), c.DailyPostHour.ToString(), 90);
            card.Add(new SettingRow(L.T("Daily message time"), null, dailyHour));
            daily.CheckedChanged += (s, e) => dailyHour.Enabled = daily.Checked;
            dailyHour.Enabled = daily.Checked;

            Section(p, L.T("Discord"), L.T("In a server you own: Edit Channel > Integrations > Webhooks > New Webhook > Copy Webhook URL. " +
                                  "For pings, your user ID: User Settings > Advanced > Developer Mode, then right-click your name > Copy User ID."));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Webhook address"), null, WithClear(discordHook = Box(c.DiscordWebhook, true, 260))));
            card.Add(new SettingRow(L.T("Your user ID (to ping you)"), null, WithClear(discordUser = Box(c.DiscordUserId, false, 260))));
            card.Add(new SettingRow(L.T("Send a test message"), null, Ui.Button(L.T("Test Discord"), () => Test("Discord"))));

            Section(p, L.T("ntfy (free phone notifications)"), L.T("Install the ntfy app, subscribe to a topic name only you know, and enter it here."));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Server"), null, ntfyServer = Box(c.NtfyServer)));
            card.Add(new SettingRow(L.T("Topic"), null, ntfyTopic = Box(c.NtfyTopic)));
            card.Add(new SettingRow(L.T("Send a test message"), null, Ui.Inline(Link(L.T("What's ntfy?"), "https://ntfy.sh/"), Ui.Button(L.T("Test ntfy"), () => Test("ntfy")))));

            Section(p, L.T("Telegram"), L.T("Create a bot with @BotFather, send your bot a message, then enter the bot token and your chat ID."));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Bot token"), null, WithClear(tgToken = Box(c.TelegramToken, true, 260))));
            card.Add(new SettingRow(L.T("Chat ID"), null, tgChat = Box(c.TelegramChatId)));
            card.Add(new SettingRow(L.T("Send a test message"), null, Ui.Inline(Link(L.T("How?"), "https://core.telegram.org/bots/tutorial#obtain-your-bot-token"), Ui.Button(L.T("Test Telegram"), () => Test("Telegram")))));

            Section(p, L.T("Pushover"), L.T("Paid app with a free trial. Use your user key and an application token you create on pushover.net."));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("User key"), null, WithClear(poUser = Box(c.PushoverUser, true, 260))));
            card.Add(new SettingRow(L.T("App token"), null, WithClear(poToken = Box(c.PushoverToken, true, 260))));
            card.Add(new SettingRow(L.T("Send a test message"), null, Ui.Inline(Link(L.T("pushover.net"), "https://pushover.net/"), Ui.Button(L.T("Test Pushover"), () => Test("Pushover")))));

            p.Add(new TextBlock(L.T("Keep these addresses and keys private - anyone with them can send messages to you."), Ui.Small, true), Ui.S(16));
            return p;
        }

        /// <summary>Copies the Phone page's fields into a config (validating them). Returns an error or null.</summary>
        string ReadPhone(Config t)
        {
            string hook = discordHook.Text.Trim(), user = discordUser.Text.Trim(), srv = ntfyServer.Text.Trim(), topic = ntfyTopic.Text.Trim();
            string tok = tgToken.Text.Trim(), chat = tgChat.Text.Trim(), pu = poUser.Text.Trim(), pt = poToken.Text.Trim();
            if (hook.Length > 0 && !Payloads.IsDiscordWebhook(hook)) return L.T("The Discord webhook should look like https://discord.com/api/webhooks/123.../abc...");
            if (user.Length > 0 && !Payloads.IsDiscordUser(user)) return L.T("A Discord user ID is a 17-20 digit number.");
            if (srv.Length > 0 && !Payloads.IsHttpsUrl(srv)) return L.T("The ntfy server should be an https:// address (default https://ntfy.sh).");
            if (topic.Length > 0 && !Payloads.IsNtfyTopic(topic)) return L.T("An ntfy topic can only use letters, numbers, - and _ (up to 64).");
            if ((tok.Length > 0) != (chat.Length > 0)) return L.T("Telegram needs both the bot token and the chat ID.");
            if (tok.Length > 0 && !Payloads.IsTelegramToken(tok)) return L.T("That doesn't look like a Telegram bot token (123456:ABC...).");
            if (chat.Length > 0 && !Payloads.IsTelegramChat(chat)) return L.T("A Telegram chat ID is a number (or @channelname).");
            if ((pu.Length > 0) != (pt.Length > 0)) return L.T("Pushover needs both your user key and an app token.");
            if (pu.Length > 0 && !Payloads.IsPushoverKey(pu)) return L.T("A Pushover user key is 30 letters and numbers.");
            if (pt.Length > 0 && !Payloads.IsPushoverKey(pt)) return L.T("A Pushover app token is 30 letters and numbers.");
            if (hook != t.DiscordWebhook) t.DiscordSetByUser = true;
            t.DiscordWebhook = hook; t.DiscordUserId = user;
            t.NtfyServer = srv.Length > 0 ? srv : "https://ntfy.sh"; t.NtfyTopic = topic;
            t.TelegramToken = tok; t.TelegramChatId = chat;
            t.PushoverUser = pu; t.PushoverToken = pt;
            return null;
        }

        async void Test(string service)
        {
            var trial = app.Cfg.Clone();
            string err = ReadPhone(trial);
            if (err != null) { MessageBox.Show(this, err, "TicketWatch"); return; }
            if (!new Notifier(trial).ConfiguredNames().Contains(service)) { MessageBox.Show(this, L.F("Fill in the {0} details first.", service), "TicketWatch"); return; }
            UseWaitCursor = true;
            try
            {
                var results = await app.TestRemote(trial, service);
                bool failed = results.Any(r => r.StartsWith(Notifier.FailMark));
                MessageBox.Show(this, string.Join("\n", results.ToArray()) + (failed ? "" : "\n\n" + L.T("Check your phone/Discord - a test message should have arrived.")),
                                L.T("TicketWatch - test"), MessageBoxButtons.OK, failed ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            finally { UseWaitCursor = false; }
        }

        // ------------------------------------------------------------------ Install & app

        Control AppPage(Config c)
        {
            var p = Page(L.T("Install & app"), null);

            Section(p, L.T("Install"));
            var card = NewCard(p);
            installButton = Ui.Button(L.T("Install"), InstallClicked, true);
            installRow = card.Add(new SettingRow(L.T("Install TicketWatch on this PC"), "", installButton));
            card.Add(new SettingRow(L.T("Start with Windows"), L.T("TicketWatch starts quietly in the system tray when you sign in."), autostart = new Toggle(app.Autostart, L.T("Start with Windows"))));
            card.Add(new SettingRow(L.T("Always show the icon in the system tray"), L.T("Keeps the TicketWatch icon next to the clock instead of hidden under the ^ arrow. " +
                                    "Windows 11; on Windows 10, drag the icon from the ^ area onto the taskbar."), keepIconVisible = new Toggle(c.KeepIconVisible, L.T("Always show the tray icon"))));
            card.Add(new SettingRow(L.T("Desktop shortcut"), null, desktopShortcut = new Toggle(Installer.HasDesktopShortcut, L.T("Desktop shortcut"))));

            Section(p, L.T("Appearance"));
            card = NewCard(p);
            theme = Combo(new[] { new Choice { Key = "system", Text = L.T("Same as Windows") }, new Choice { Key = "light", Text = L.T("Light") }, new Choice { Key = "dark", Text = L.T("Dark") } }, c.Theme, 200);
            card.Add(new SettingRow(L.T("Theme"), L.T("Light or dark windows."), theme));
            var langs = new List<Choice> { new Choice { Key = "", Text = L.F("Same as Windows ({0})", L.NativeName(L.FromCulture(System.Globalization.CultureInfo.CurrentUICulture))) } };
            langs.AddRange(L.Languages.Select(x => new Choice { Key = x.Key, Text = x.Value }));
            language = Combo(langs, c.Language ?? "", 200);
            card.Add(new SettingRow(L.T("Language"), L.T("For TicketWatch's windows, menus and alerts. TicketWatch restarts to switch."), language));

            Section(p, L.T("Updates"));
            card = NewCard(p);
            updates = new Toggle(c.UpdateCheck && Project.HasRepo, L.T("Check for updates")) { Enabled = Project.HasRepo };
            card.Add(new SettingRow(L.T("Check for a new version once a day"), Project.HasRepo
                ? L.F("Asks GitHub for the latest release of {0}. Nothing else is sent. When there's one, click the notification to update.", Project.Repo)
                : L.T("Not available in this build."), updates));
            if (Project.HasRepo)
                card.Add(new SettingRow(L.F("You have version {0}", App.Version), L.T("Updates download from GitHub and are checked against the release's SHA-256 checksum before they're used."),
                                        Ui.Inline(Link(L.T("What's new"), Project.Url + "/blob/main/CHANGELOG.md"), Ui.Button(L.T("Check now"), () => app.CheckForUpdateNow(this)))));

            Section(p, L.T("Your data"));
            card = NewCard(p);
            card.Add(new SettingRow(L.T("Settings, history and log"), Paths.DataDir, Ui.Inline(Ui.Button(L.T("Open folder"), app.OpenDataFolder), Ui.Button(L.T("Open log"), app.OpenLogFile))));
            card.Add(new SettingRow(L.T("Saved logins"), L.F("Sign-ins to support sites, kept in {0}.", Paths.ProfileDir), Ui.Button(L.T("Log out of all sites..."), () => app.LogOut())));
            if (Project.HasRepo)
            {
                card = NewCard(p, 26);
                card.Add(new SettingRow("TicketWatch " + App.Version, L.T("Free and open source (MIT licence)."), Link(L.T("Project page"), "https://github.com/" + Project.Repo)));
            }
            return p;
        }

        void RefreshInstall()
        {
            if (installRow == null) return;
            if (Installer.RunningInstalled)
            {
                installRow.TitleLabel.Text = L.T("Installed on this PC");
                installRow.Description = L.F("In {0}, with a Start menu shortcut. To remove it, use Uninstall here or Windows Settings > Apps.", Installer.Dir);
                installButton.Text = L.T("Uninstall...");
                installButton.Tag = null;
            }
            else if (Installer.IsInstalled)
            {
                var v = Installer.InstalledVersion;
                installRow.TitleLabel.Text = L.T("Installed copy found");
                installRow.Description = L.F("Version {0} is installed in {1}, but you're running a copy from {2}.", v == null ? "?" : v.ToString(3), Installer.Dir, Paths.ExeDir) + " " +
                    (Installer.ThisIsNewerThanInstalled ? L.T("Update it to this version?") : L.T("Switch to the installed copy?"));
                installButton.Text = Installer.ThisIsNewerThanInstalled ? L.T("Update") : L.T("Switch");
                installButton.Tag = "primary";
            }
            else
            {
                installRow.TitleLabel.Text = L.T("Install TicketWatch on this PC");
                installRow.Description = L.F("Copies TicketWatch to {0} and adds it to the Start menu, so it keeps working if you move or delete this download. No admin rights needed.", Installer.Dir);
                installButton.Text = L.T("Install");
                installButton.Tag = "primary";
            }
            Theme.Apply(installButton);
            installRow.Relayout();
        }

        void InstallClicked()
        {
            if (Installer.RunningInstalled) { if (app.Uninstall(this)) Close(); return; }
            if (Installer.IsInstalled && !Installer.ThisIsNewerThanInstalled) { app.SwitchToInstalled(); Close(); return; }
            app.Install(desktopShortcut.Checked, autostart.Checked, keepIconVisible.Checked);   // restarts from the installed copy
            Close();
        }

        // ------------------------------------------------------------------ History

        Control HistoryPage()
        {
            history = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10f), BorderStyle = BorderStyle.FixedSingle };
            return FillPage(L.T("History"), L.T("Each ticket's status over time, newest activity first."), history,
                            Ui.Button(L.T("Refresh"), LoadHistory), Ui.Button(L.T("Open full log"), app.OpenLogFile));
        }

        void LoadHistory()
        {
            var lines = History.Timelines(History.Load(Paths.HistoryPath));
            history.Text = lines.Count == 0
                ? L.T("No status history yet. It fills in as TicketWatch checks your tickets.")
                : string.Join("\r\n\r\n", lines.ToArray());
            history.SelectionStart = 0;
        }

        // ------------------------------------------------------------------ save

        void SaveAndClose()
        {
            var c = app.Cfg;
            string err = ReadPhone(c.Clone());   // validate first, without changing anything
            if (err != null)
            {
                ShowTab("Phone & Discord");
                MessageBox.Show(this, err, "TicketWatch");
                return;
            }
            if ((soundOnChange.Checked && Key(soundChange) == Sounds.Custom) || (soundOnEvery.Checked && Key(soundEvery) == Sounds.Custom))
            {
                if (string.IsNullOrEmpty(customPath) || !File.Exists(customPath))
                {
                    ShowTab("Alerts");
                    MessageBox.Show(this, L.T("Choose a .wav file for 'Custom .wav file' first (under Your own sound)."), "TicketWatch");
                    return;
                }
            }
            if (quiet.Checked && Key(quietFrom) == Key(quietTo))
            {
                ShowTab("Alerts");
                MessageBox.Show(this, L.T("Quiet hours start and end at the same time. Choose different times, or turn quiet hours off."), "TicketWatch");
                return;
            }
            bool wasPaused = c.Paused;
            ReadPhone(c);
            c.IntervalMinutes = int.Parse(Key(interval));
            c.Paused = paused.Checked;
            c.KeepBrowser = keepBrowser.Checked;
            c.RandomiseChecks = randomise.Checked;
            c.SkipFullScreen = skipFullScreen.Checked;
            c.LightChecks = lightChecks.Checked;
            c.Theme = Key(theme);
            bool languageChanged = (c.Language ?? "") != Key(language);
            c.Language = Key(language);
            c.UpdateCheck = updates.Checked && Project.HasRepo;
            c.HornOnChange = soundOnChange.Checked;
            c.AlertOnActivity = onActivity.Checked;
            c.ModernNotifications = modern.Checked;
            c.SoundChange = Key(soundChange);
            c.NotifyEveryCheck = everyCheckToast.Checked;
            c.HornOnEveryCheck = soundOnEvery.Checked;
            c.SoundEvery = Key(soundEvery);
            c.Volume = volume.Value;
            c.SoundCustomPath = customPath ?? "";
            c.QuietHours = quiet.Checked;
            c.QuietStart = int.Parse(Key(quietFrom));
            c.QuietEnd = int.Parse(Key(quietTo));
            c.DiscordOnChange = onChange.Checked;
            c.DiscordOnProblems = onProblems.Checked;
            c.DiscordEveryCheck = onEvery.Checked;
            c.DailyPost = daily.Checked;
            c.DailyPostHour = int.Parse(Key(dailyHour));
            c.KeepIconVisible = keepIconVisible.Checked;
            if (desktopShortcut.Checked != Installer.HasDesktopShortcut) Installer.SetDesktopShortcut(desktopShortcut.Checked);
            app.ApplySettings(autostart.Checked, wasPaused);
            Close();
            if (languageChanged) app.RestartForLanguage();
        }
    }

    /// <summary>Shows exactly what a detection report contains before it's copied or shared.</summary>
    sealed class ReportWindow : Form
    {
        public ReportWindow(string report)
        {
            L.ApplyDirection(this);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = L.T("TicketWatch - report a detection problem");
            Size = new Size(820, 620);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Paths.ExePath); } catch { }

            var intro = new Label
            {
                Dock = DockStyle.Top, Height = 54, Padding = new Padding(12, 10, 12, 0),
                Text = L.T("This is everything the report contains: the page's layout and any status words. Names, e-mail addresses, " +
                       "message text and ticket numbers are replaced with placeholders. Nothing is sent automatically - copy it and " +
                       "paste it into an issue if you're happy with it.")
            };
            var box = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f), Text = report };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(10, 8, 10, 4), Tag = "panel" };
            var copy = new Button { Text = L.T("Copy to clipboard"), AutoSize = true, Height = 28 };
            copy.Click += (s, e) => { Clipboard.SetText(report); copy.Text = L.T("Copied"); };
            buttons.Controls.Add(copy);
            if (Project.HasRepo)
            {
                var issue = new Button { Text = L.T("Copy and open a GitHub issue"), AutoSize = true, Height = 28 };
                issue.Click += (s, e) => { Clipboard.SetText(report); App.OpenUrl(Project.NewIssueUrl); };
                buttons.Controls.Add(issue);
            }
            var close = new Button { Text = L.T("Close"), AutoSize = true, Height = 28 };
            close.Click += (s, e) => Close();
            buttons.Controls.Add(close);
            Controls.Add(box);
            Controls.Add(intro);
            Controls.Add(buttons);
            Theme.Apply(this);
            HandleCreated += (s, e) => Theme.TitleBar(this);
        }
    }
}
