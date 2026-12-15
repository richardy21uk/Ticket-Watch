using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TicketWatch
{
    /// <summary>Settings: Tickets, General, Alerts, Phone &amp; Discord, History. OK saves; Cancel discards
    /// (ticket rename/remove on the Tickets tab take effect straight away).</summary>
    sealed class SettingsWindow : Form
    {
        readonly App app;
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };

        // Tickets
        ListView tickets;
        // General
        ComboBox interval, theme;
        CheckBox autostart, paused, updates, keepBrowser, randomise, skipFullScreen, lightChecks;
        // Alerts
        CheckBox everyCheckToast, soundOnChange, soundOnEvery, quiet;
        ComboBox soundChange, soundEvery;
        TrackBar volume;
        Label volumeLabel, customLabel;
        NumericUpDown quietFrom, quietTo;
        string customPath;
        // Phone & Discord
        CheckBox onChange, onProblems, onEvery, daily;
        NumericUpDown dailyHour;
        TextBox discordHook, discordUser, ntfyServer, ntfyTopic, tgToken, tgChat, poUser, poToken;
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
            var c = app.Cfg;
            customPath = c.SoundCustomPath;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "TicketWatch settings";
            Size = new Size(860, 640);
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Paths.ExePath); } catch { }

            tabs.TabPages.Add(TicketsTab());
            tabs.TabPages.Add(GeneralTab(c));
            tabs.TabPages.Add(AlertsTab(c));
            tabs.TabPages.Add(PhoneTab(c));
            tabs.TabPages.Add(HistoryTab());
            tabs.SelectedIndexChanged += (s, e) => { if (tabs.SelectedTab.Text == "History") LoadHistory(); if (tabs.SelectedTab.Text == "Tickets") LoadTickets(); };

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 46, Padding = new Padding(8), Tag = "panel" };
            var cancel = new Button { Text = "Cancel", Width = 90, Height = 28, DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "Save", Width = 90, Height = 28 };
            ok.Click += (s, e) => SaveAndClose();
            cancel.Click += (s, e) => Close();
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(tabs);
            Controls.Add(bottom);
            ResumeLayout(false);
            PerformLayout();

            Theme.Apply(this);
            Theme.StyleTabs(tabs);
            HandleCreated += (s, e) => Theme.TitleBar(this);
            LoadTickets();
        }

        public void ShowTab(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            foreach (TabPage p in tabs.TabPages) if (p.Text == name) tabs.SelectedTab = p;
            if (name == "History") LoadHistory();
        }

        // ------------------------------------------------------------------ layout helpers

        static TableLayoutPanel Grid()
        {
            var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoScroll = true, Padding = new Padding(14, 12, 14, 12) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return g;
        }

        static void Row(TableLayoutPanel g, string label, Control c, Control extra = null)
        {
            int r = g.RowCount++;
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null) g.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 7, 10, 3) }, 0, r);
            c.Margin = new Padding(0, 3, 6, 3);
            if (label == null) { g.Controls.Add(c, 0, r); g.SetColumnSpan(c, extra == null ? 3 : 2); }
            else g.Controls.Add(c, 1, r);
            if (extra != null) { extra.Margin = new Padding(0, 2, 0, 2); g.Controls.Add(extra, 2, r); }
        }

        static void Heading(TableLayoutPanel g, string text, string sub = null)
        {
            int r = g.RowCount++;
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var l = new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Margin = new Padding(0, r == 0 ? 0 : 14, 0, 2) };
            g.Controls.Add(l, 0, r);
            g.SetColumnSpan(l, 3);
            if (sub != null) Note(g, sub);
        }

        static void Note(TableLayoutPanel g, string text)
        {
            int r = g.RowCount++;
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var l = new Label { Text = text, AutoSize = true, MaximumSize = new Size(760, 0), Tag = "muted", Margin = new Padding(0, 0, 0, 4) };
            g.Controls.Add(l, 0, r);
            g.SetColumnSpan(l, 3);
        }

        static CheckBox Check(string text, bool value) { return new CheckBox { Text = text, Checked = value, AutoSize = true }; }

        static Button Btn(string text, Action click)
        {
            var b = new Button { Text = text, AutoSize = true, Height = 27 };
            b.Click += (s, e) => { try { click(); } catch (Exception ex) { Log.Write("Settings button error: " + ex.Message); } };
            return b;
        }

        static LinkLabel Link(string text, string url)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(0, 7, 0, 3) };
            l.LinkClicked += (s, e) => App.OpenUrl(url);
            return l;
        }

        static TextBox Box(string value, bool secret = false)
        {
            return new TextBox { Text = value ?? "", Dock = DockStyle.Fill, UseSystemPasswordChar = secret };
        }

        static ComboBox Combo(IEnumerable<Choice> items, string selectedKey)
        {
            var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
            foreach (var i in items) cb.Items.Add(i);
            cb.SelectedItem = cb.Items.Cast<Choice>().FirstOrDefault(i => i.Key == selectedKey) ?? cb.Items[0];
            return cb;
        }

        static string Key(ComboBox cb) { var c = cb.SelectedItem as Choice; return c == null ? null : c.Key; }

        // ------------------------------------------------------------------ Tickets

        TabPage TicketsTab()
        {
            var page = new TabPage("Tickets");
            tickets = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            tickets.Columns.Add("Name", 150);
            tickets.Columns.Add("Site", 150);
            tickets.Columns.Add("How", 110);
            tickets.Columns.Add("Status", 260);
            tickets.Columns.Add("Last checked", 100);
            tickets.OwnerDraw = true;
            tickets.DrawColumnHeader += (s, e) =>
            {
                using (var bg = new SolidBrush(Theme.Panel2)) e.Graphics.FillRectangle(bg, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, tickets.Font, e.Bounds, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            };
            tickets.DrawItem += (s, e) => e.DrawDefault = true;
            tickets.DrawSubItem += (s, e) => e.DrawDefault = true;
            tickets.DoubleClick += (s, e) => { var w = Selected(); if (w != null) app.OpenMain(w.Url); };

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(10, 8, 10, 4) };
            buttons.Controls.Add(Btn("Add a ticket...", () => app.OpenMain(null)));
            buttons.Controls.Add(Btn("Open", () => { var w = Selected(); if (w != null) app.OpenMain(w.Url); }));
            buttons.Controls.Add(Btn("Open in my browser", () => { var w = Selected(); if (w != null) App.OpenUrl(w.Url); }));
            buttons.Controls.Add(Btn("Rename...", () => { var w = Selected(); if (w != null) { app.RenameWatch(w); LoadTickets(); } }));
            buttons.Controls.Add(Btn("Stop watching", () => { var w = Selected(); if (w != null) { app.RemoveWatch(w); LoadTickets(); } }));

            var note = new Label
            {
                Dock = DockStyle.Top, Height = 34, Padding = new Padding(12, 8, 12, 0), Tag = "muted",
                Text = "Pages TicketWatch checks. To add one, open the TicketWatch window, go to your tickets page and click Watch this page or Point at status."
            };
            page.Controls.Add(tickets);
            page.Controls.Add(note);
            page.Controls.Add(buttons);
            return page;
        }

        Watch Selected()
        {
            if (tickets.SelectedItems.Count == 0) { MessageBox.Show(this, "Select a ticket in the list first.", "TicketWatch"); return null; }
            return tickets.SelectedItems[0].Tag as Watch;
        }

        void LoadTickets()
        {
            tickets.Items.Clear();
            foreach (var w in app.Cfg.Watches)
            {
                string state = w.State == "LoggedOut" ? "signed out" : w.State == "Error" ? "can't reach the page" : (string.IsNullOrEmpty(w.LastStatus) ? "not checked yet" : w.LastStatus);
                var it = new ListViewItem(new[] { w.Name, w.Profile.Key == "other" ? HostOf(w.Url) : w.Profile.Name, w.Mode == "picked" ? "Pointed-at status" : "Auto-detected", state, App.FormatTime(w.LastChecked) }) { Tag = w };
                tickets.Items.Add(it);
            }
        }

        static string HostOf(string url) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) ? u.Host : url; }

        // ------------------------------------------------------------------ General

        TabPage GeneralTab(Config c)
        {
            var page = new TabPage("General");
            var g = Grid();
            Heading(g, "Checking");
            interval = Combo(App.Intervals.Select(n => new Choice { Key = n.ToString(), Text = n + " minutes" }), c.IntervalMinutes.ToString());
            Row(g, "Check every", interval);
            randomise = Check("Vary the check time slightly (up to 2 minutes either way), so checks aren't robotically regular", c.RandomiseChecks);
            Row(g, null, randomise);
            skipFullScreen = Check("Don't check while a full-screen game or app is running - check as soon as it closes", c.SkipFullScreen);
            Row(g, null, skipFullScreen);
            lightChecks = Check("Lighter checks - the background browser doesn't load images, fonts or video", c.LightChecks);
            Row(g, null, lightChecks);
            paused = Check("Pause checking", c.Paused);
            Row(g, null, paused);
            autostart = Check("Start TicketWatch when I log in to Windows", app.Autostart);
            Row(g, null, autostart);
            keepBrowser = Check("Keep a background browser open between checks (uses ~150 MB; only needed if a site keeps signing you out)", c.KeepBrowser);
            Row(g, null, keepBrowser);

            Heading(g, "Appearance");
            theme = Combo(new[] { new Choice { Key = "system", Text = "Same as Windows" }, new Choice { Key = "light", Text = "Light" }, new Choice { Key = "dark", Text = "Dark" } }, c.Theme);
            Row(g, "Theme", theme);

            Heading(g, "Updates");
            updates = Check("Check for a new version once a day", c.UpdateCheck);
            updates.Enabled = Project.HasRepo;
            Row(g, null, updates);
            Note(g, Project.HasRepo
                ? "Off by default. When on, TicketWatch asks GitHub once a day for the latest release of " + Project.Repo + " - nothing else is sent."
                : "Not available in this build (no project page configured).");

            Heading(g, "Logins and data");
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            row.Controls.Add(Btn("Log out of all sites...", () => app.LogOut()));
            row.Controls.Add(Btn("Open data folder", app.OpenDataFolder));
            row.Controls.Add(Btn("Open log file", app.OpenLogFile));
            Row(g, null, row);
            Note(g, "Settings, ticket history and the log are in " + Paths.DataDir + ". Saved logins are in " + Paths.ProfileDir + ".");
            page.Controls.Add(g);
            return page;
        }

        // ------------------------------------------------------------------ Alerts

        TabPage AlertsTab(Config c)
        {
            var page = new TabPage("Alerts");
            var g = Grid();
            Heading(g, "When a ticket changes", "You always get a Windows notification. You can also play a sound.");
            soundOnChange = Check("Play a sound", c.HornOnChange);
            soundChange = Combo(SoundChoices(false), c.SoundChange);
            Row(g, null, soundOnChange);
            Row(g, "Sound", soundChange, Btn("Test", () => app.PlaySoundTest(Key(soundChange), volume.Value, customPath)));

            Heading(g, "After every check");
            everyCheckToast = Check("Show a notification after every check, even with no change", c.NotifyEveryCheck);
            Row(g, null, everyCheckToast);
            soundOnEvery = Check("Also play a sound after every check", c.HornOnEveryCheck);
            soundEvery = Combo(SoundChoices(true), c.SoundEvery);
            Row(g, null, soundOnEvery);
            Row(g, "Sound", soundEvery, Btn("Test", () => app.PlaySoundTest(Key(soundEvery), volume.Value, customPath)));
            Action syncEvery = () => { soundOnEvery.Enabled = everyCheckToast.Checked; soundEvery.Enabled = everyCheckToast.Checked && soundOnEvery.Checked; };
            everyCheckToast.CheckedChanged += (s, e) => syncEvery();
            soundOnEvery.CheckedChanged += (s, e) => syncEvery();
            syncEvery();

            Heading(g, "Volume and quiet hours");
            volume = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Value = c.Volume, Width = 300, AutoSize = false, Height = 32 };
            volumeLabel = new Label { AutoSize = true, Text = c.Volume + "%", Margin = new Padding(0, 8, 0, 0) };
            volume.ValueChanged += (s, e) => volumeLabel.Text = volume.Value + "%";
            Row(g, "Volume", volume, volumeLabel);
            quiet = Check("Quiet hours - no sounds from", c.QuietHours);
            quietFrom = new NumericUpDown { Minimum = 0, Maximum = 23, Value = c.QuietStart, Width = 60 };
            quietTo = new NumericUpDown { Minimum = 0, Maximum = 23, Value = c.QuietEnd, Width = 60 };
            var qrow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            qrow.Controls.Add(quiet);
            qrow.Controls.Add(quietFrom);
            qrow.Controls.Add(new Label { Text = ":00   to", AutoSize = true, Margin = new Padding(2, 7, 6, 0) });
            qrow.Controls.Add(quietTo);
            qrow.Controls.Add(new Label { Text = ":00", AutoSize = true, Margin = new Padding(2, 7, 0, 0) });
            Row(g, null, qrow);
            Note(g, "Notifications and phone/Discord alerts still arrive during quiet hours.");

            Heading(g, "Your own sound");
            customLabel = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(0, 7, 0, 0), Text = string.IsNullOrEmpty(customPath) ? "No file chosen" : customPath };
            Row(g, null, customLabel, Btn("Choose .wav file...", ChooseCustom));
            Note(g, "Pick 'Custom .wav file' in a Sound list to use it.");
            page.Controls.Add(g);
            return page;
        }

        static IEnumerable<Choice> SoundChoices(bool withNone)
        {
            var list = Sounds.BuiltIn.Select(s => new Choice { Key = s.Key, Text = s.Value }).ToList();
            list.Add(new Choice { Key = Sounds.Custom, Text = Sounds.Label(Sounds.Custom) });
            if (withNone) list.Insert(0, new Choice { Key = Sounds.None, Text = Sounds.Label(Sounds.None) });
            return list;
        }

        void ChooseCustom()
        {
            using (var dlg = new OpenFileDialog { Filter = "WAV sound (*.wav)|*.wav", Title = "Choose an alert sound" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                customPath = dlg.FileName;
                customLabel.Text = customPath;
                soundChange.SelectedItem = soundChange.Items.Cast<Choice>().First(i => i.Key == Sounds.Custom);
            }
        }

        // ------------------------------------------------------------------ Phone & Discord

        TabPage PhoneTab(Config c)
        {
            var page = new TabPage("Phone & Discord");
            var g = Grid();
            Heading(g, "Send to your phone / Discord when...", "Changes and problems are sent as urgent alerts (with a ping); the others arrive quietly.");
            onChange = Check("a ticket status changes", c.DiscordOnChange);
            onProblems = Check("there's a problem (signed out, can't reach a page)", c.DiscordOnProblems);
            onEvery = Check("after every check", c.DiscordEveryCheck);
            daily = Check("once a day, 'still watching', at", c.DailyPost);
            dailyHour = new NumericUpDown { Minimum = 0, Maximum = 23, Value = c.DailyPostHour, Width = 60 };
            Row(g, null, onChange);
            Row(g, null, onProblems);
            Row(g, null, onEvery);
            var drow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            drow.Controls.Add(daily);
            drow.Controls.Add(dailyHour);
            drow.Controls.Add(new Label { Text = ":00", AutoSize = true, Margin = new Padding(2, 7, 0, 0) });
            Row(g, null, drow);

            Heading(g, "ntfy (free push notifications)", "Install the ntfy app, subscribe to a topic name only you know, and enter it here.");
            ntfyServer = Box(c.NtfyServer);
            ntfyTopic = Box(c.NtfyTopic);
            Row(g, "Server", ntfyServer, Link("What's ntfy?", "https://ntfy.sh/"));
            Row(g, "Topic", ntfyTopic, Btn("Test", () => Test("ntfy")));

            Heading(g, "Telegram", "Create a bot with @BotFather, send your bot a message, then enter the bot token and your chat ID.");
            tgToken = Box(c.TelegramToken, true);
            tgChat = Box(c.TelegramChatId);
            Row(g, "Bot token", tgToken, Link("How?", "https://core.telegram.org/bots/tutorial#obtain-your-bot-token"));
            Row(g, "Chat ID", tgChat, Btn("Test", () => Test("Telegram")));

            Heading(g, "Pushover", "Paid app with a free trial. Use your user key and an application token you create on pushover.net.");
            poUser = Box(c.PushoverUser, true);
            poToken = Box(c.PushoverToken, true);
            Row(g, "User key", poUser, Link("pushover.net", "https://pushover.net/"));
            Row(g, "App token", poToken, Btn("Test", () => Test("Pushover")));

            Heading(g, "Discord", "In a server you own: Edit Channel > Integrations > Webhooks > New Webhook > Copy Webhook URL. " +
                                   "For pings, your user ID: User Settings > Advanced > Developer Mode, then right-click your name > Copy User ID.");
            discordHook = Box(c.DiscordWebhook, true);
            discordUser = Box(c.DiscordUserId);
            Row(g, "Webhook", discordHook);
            Row(g, "User ID to ping", discordUser, Btn("Test", () => Test("Discord")));
            Note(g, "Keep these addresses and keys private - anyone with them can send messages to you.");
            page.Controls.Add(g);
            return page;
        }

        /// <summary>Copies the Phone tab's fields into a config (validating them). Returns an error or null.</summary>
        string ReadPhone(Config t)
        {
            string hook = discordHook.Text.Trim(), user = discordUser.Text.Trim(), srv = ntfyServer.Text.Trim(), topic = ntfyTopic.Text.Trim();
            string tok = tgToken.Text.Trim(), chat = tgChat.Text.Trim(), pu = poUser.Text.Trim(), pt = poToken.Text.Trim();
            if (hook.Length > 0 && !Payloads.IsDiscordWebhook(hook)) return "The Discord webhook should look like https://discord.com/api/webhooks/123.../abc...";
            if (user.Length > 0 && !Payloads.IsDiscordUser(user)) return "A Discord user ID is a 17-20 digit number.";
            if (srv.Length > 0 && !Payloads.IsHttpsUrl(srv)) return "The ntfy server should be an https:// address (default https://ntfy.sh).";
            if (topic.Length > 0 && !Payloads.IsNtfyTopic(topic)) return "An ntfy topic can only use letters, numbers, - and _ (up to 64).";
            if ((tok.Length > 0) != (chat.Length > 0)) return "Telegram needs both the bot token and the chat ID.";
            if (tok.Length > 0 && !Payloads.IsTelegramToken(tok)) return "That doesn't look like a Telegram bot token (123456:ABC...).";
            if (chat.Length > 0 && !Payloads.IsTelegramChat(chat)) return "A Telegram chat ID is a number (or @channelname).";
            if ((pu.Length > 0) != (pt.Length > 0)) return "Pushover needs both your user key and an app token.";
            if (pu.Length > 0 && !Payloads.IsPushoverKey(pu)) return "A Pushover user key is 30 letters and numbers.";
            if (pt.Length > 0 && !Payloads.IsPushoverKey(pt)) return "A Pushover app token is 30 letters and numbers.";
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
            if (!new Notifier(trial).ConfiguredNames().Contains(service)) { MessageBox.Show(this, "Fill in the " + service + " details first.", "TicketWatch"); return; }
            UseWaitCursor = true;
            try
            {
                var results = await app.TestRemote(trial, service);
                bool failed = results.Any(r => r.Contains("FAILED"));
                MessageBox.Show(this, string.Join("\n", results.ToArray()) + (failed ? "" : "\n\nCheck your phone/Discord - a test message should have arrived."),
                                "TicketWatch - test", MessageBoxButtons.OK, failed ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            finally { UseWaitCursor = false; }
        }

        // ------------------------------------------------------------------ History

        TabPage HistoryTab()
        {
            var page = new TabPage("History");
            history = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9.5f) };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(10, 8, 10, 4) };
            buttons.Controls.Add(Btn("Refresh", LoadHistory));
            buttons.Controls.Add(Btn("Open full log", app.OpenLogFile));
            page.Controls.Add(history);
            page.Controls.Add(buttons);
            return page;
        }

        void LoadHistory()
        {
            var lines = History.Timelines(History.Load(Paths.HistoryPath));
            history.Text = lines.Count == 0
                ? "No status history yet. It fills in as TicketWatch checks your tickets."
                : "Each ticket's status over time (newest activity first):\r\n\r\n" + string.Join("\r\n\r\n", lines.ToArray());
            history.SelectionStart = 0;
        }

        // ------------------------------------------------------------------ save

        void SaveAndClose()
        {
            var c = app.Cfg;
            string err = ReadPhone(c.Clone());   // validate first, without changing anything
            if (err != null)
            {
                tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().First(p => p.Text == "Phone & Discord");
                MessageBox.Show(this, err, "TicketWatch");
                return;
            }
            if (Key(soundChange) == Sounds.Custom || Key(soundEvery) == Sounds.Custom)
            {
                if (string.IsNullOrEmpty(customPath) || !File.Exists(customPath))
                {
                    tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().First(p => p.Text == "Alerts");
                    MessageBox.Show(this, "Choose a .wav file for 'Custom .wav file' first.", "TicketWatch");
                    return;
                }
            }
            ReadPhone(c);
            c.IntervalMinutes = int.Parse(Key(interval));
            c.Paused = paused.Checked;
            c.KeepBrowser = keepBrowser.Checked;
            c.RandomiseChecks = randomise.Checked;
            c.SkipFullScreen = skipFullScreen.Checked;
            c.LightChecks = lightChecks.Checked;
            c.Theme = Key(theme);
            c.UpdateCheck = updates.Checked && Project.HasRepo;
            c.HornOnChange = soundOnChange.Checked;
            c.SoundChange = Key(soundChange);
            c.NotifyEveryCheck = everyCheckToast.Checked;
            c.HornOnEveryCheck = soundOnEvery.Checked;
            c.SoundEvery = Key(soundEvery);
            c.Volume = volume.Value;
            c.SoundCustomPath = customPath ?? "";
            c.QuietHours = quiet.Checked;
            c.QuietStart = (int)quietFrom.Value;
            c.QuietEnd = (int)quietTo.Value;
            c.DiscordOnChange = onChange.Checked;
            c.DiscordOnProblems = onProblems.Checked;
            c.DiscordEveryCheck = onEvery.Checked;
            c.DailyPost = daily.Checked;
            c.DailyPostHour = (int)dailyHour.Value;
            app.ApplySettings(autostart.Checked);
            Close();
        }
    }

    /// <summary>Shows exactly what a detection report contains before it's copied or shared.</summary>
    sealed class ReportWindow : Form
    {
        public ReportWindow(string report)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "TicketWatch - report a detection problem";
            Size = new Size(820, 620);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Paths.ExePath); } catch { }

            var intro = new Label
            {
                Dock = DockStyle.Top, Height = 54, Padding = new Padding(12, 10, 12, 0),
                Text = "This is everything the report contains: the page's layout and any status words. Names, e-mail addresses, " +
                       "message text and ticket numbers are replaced with placeholders. Nothing is sent automatically - copy it and " +
                       "paste it into an issue if you're happy with it."
            };
            var box = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f), Text = report };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(10, 8, 10, 4), Tag = "panel" };
            var copy = new Button { Text = "Copy to clipboard", AutoSize = true, Height = 28 };
            copy.Click += (s, e) => { Clipboard.SetText(report); copy.Text = "Copied"; };
            buttons.Controls.Add(copy);
            if (Project.HasRepo)
            {
                var issue = new Button { Text = "Copy and open a GitHub issue", AutoSize = true, Height = 28 };
                issue.Click += (s, e) => { Clipboard.SetText(report); App.OpenUrl(Project.NewIssueUrl); };
                buttons.Controls.Add(issue);
            }
            var close = new Button { Text = "Close", AutoSize = true, Height = 28 };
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
