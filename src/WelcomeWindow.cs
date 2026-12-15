using System;
using System.Drawing;
using System.Windows.Forms;

namespace TicketWatch
{
    /// <summary>Shown the first time TicketWatch runs from a download: offers to install it, start it with Windows
    /// and keep its icon visible in the system tray.</summary>
    sealed class WelcomeWindow : Form
    {
        public readonly Toggle Install, Startup, TrayIcon, Desktop;
        public bool SetUp { get; private set; }

        public WelcomeWindow()
        {
            L.ApplyDirection(this);
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Text = L.T("Set up TicketWatch");
            Font = Ui.Body;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Ui.S(600), Ui.S(L.Code == "en" ? 470 : 510));   // most languages need a few more lines
            ShowInTaskbar = true;
            TopMost = true;
            try { Icon = Icon.ExtractAssociatedIcon(Paths.ExePath); } catch { }

            var p = new PageStack { MaxContentWidth = Ui.S(600) };
            p.Add(new TextBlock(L.T("Welcome to TicketWatch"), Ui.PageTitle));
            p.Add(new TextBlock(L.T("TicketWatch lives in the system tray, next to the clock, and checks your support tickets in the background. " +
                                "Choose how you'd like it set up - you can change any of this later in Settings > Install & app."), Ui.Body, true), Ui.S(6));
            var card = p.Add(new Card(), Ui.S(20));
            card.Add(new SettingRow(L.T("Install on this PC"), L.T("Copies TicketWatch into your user folder and adds it to the Start menu, so it keeps working " +
                                    "if you move or delete this download. No admin rights needed."), Install = new Toggle(true, L.T("Install on this PC"))));
            card.Add(new SettingRow(L.T("Start with Windows"), L.T("Starts quietly in the tray when you sign in."), Startup = new Toggle(true, L.T("Start with Windows"))));
            card.Add(new SettingRow(L.T("Always show the icon in the system tray"), L.T("Next to the clock, not hidden under the ^ arrow (Windows 11)."), TrayIcon = new Toggle(true, L.T("Always show the tray icon"))));
            card.Add(new SettingRow(L.T("Desktop shortcut"), null, Desktop = new Toggle(false, L.T("Desktop shortcut"))));

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(64), Tag = "nav" };
            var ok = Ui.Button(L.T("Set up"), () => { SetUp = true; DialogResult = DialogResult.OK; Close(); }, true);
            var later = Ui.Button(L.T("Not now"), () => { DialogResult = DialogResult.Cancel; Close(); });
            bottom.Controls.Add(ok);
            bottom.Controls.Add(later);
            bottom.Resize += (s, e) =>
            {
                later.Location = new Point(bottom.Width - Ui.S(24) - later.Width, (bottom.Height - later.Height) / 2);
                ok.Location = new Point(later.Left - Ui.S(10) - ok.Width, later.Top);
            };
            AcceptButton = ok;
            CancelButton = later;
            Install.CheckedChanged += (s, e) => { Desktop.Enabled = Install.Checked; ok.Text = Install.Checked ? L.T("Install") : L.T("Save"); };
            ok.Text = L.T("Install");

            Controls.Add(p);
            Controls.Add(bottom);
            ResumeLayout(false);
            Theme.Apply(this);
            HandleCreated += (s, e) => Theme.TitleBar(this);
            Shown += (s, e) => { TopMost = false; Activate(); };
        }
    }
}
