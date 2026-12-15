using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TicketWatch
{
    /// <summary>Light/dark colours for TicketWatch's own windows ("system" follows the Windows app theme).</summary>
    static class Theme
    {
        public static bool Dark;

        public static Color Back { get { return Dark ? Color.FromArgb(32, 33, 36) : SystemColors.Control; } }
        public static Color Panel { get { return Dark ? Color.FromArgb(43, 45, 49) : Color.FromArgb(245, 246, 248); } }
        public static Color Panel2 { get { return Dark ? Color.FromArgb(38, 40, 44) : Color.FromArgb(235, 237, 241); } }
        public static Color Field { get { return Dark ? Color.FromArgb(52, 54, 59) : SystemColors.Window; } }
        public static Color Text { get { return Dark ? Color.FromArgb(232, 234, 237) : SystemColors.ControlText; } }
        public static Color Muted { get { return Dark ? Color.FromArgb(170, 176, 186) : Color.FromArgb(70, 80, 95); } }
        public static Color Border { get { return Dark ? Color.FromArgb(80, 84, 92) : Color.FromArgb(190, 195, 202); } }
        public static Color Card { get { return Dark ? Color.FromArgb(43, 45, 50) : Color.White; } }
        public static Color CardBorder { get { return Dark ? Color.FromArgb(58, 61, 67) : Color.FromArgb(226, 229, 234); } }
        public static Color Nav { get { return Dark ? Color.FromArgb(27, 28, 31) : Color.FromArgb(238, 240, 244); } }
        public static Color NavSelected { get { return Dark ? Color.FromArgb(50, 53, 59) : Color.White; } }
        public static Color NavHover { get { return Dark ? Color.FromArgb(40, 42, 47) : Color.FromArgb(228, 231, 236); } }
        public static Color Accent { get { return Dark ? Color.FromArgb(76, 160, 255) : Color.FromArgb(0, 103, 192); } }
        public static Color Page { get { return Dark ? Color.FromArgb(32, 33, 36) : Color.FromArgb(247, 248, 250); } }
        public static Color Link { get { return Dark ? Color.FromArgb(120, 180, 255) : Color.FromArgb(0, 102, 204); } }

        public static void Resolve(string setting)
        {
            if (setting == "dark") Dark = true;
            else if (setting == "light") Dark = false;
            else Dark = SystemPrefersDark();
        }

        static bool SystemPrefersDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Dark title bar on Windows 10 20H1+/11 (attribute 20; 19 on older builds).</summary>
        public static void TitleBar(Form f)
        {
            try
            {
                int on = Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
            }
            catch { }
        }

        /// <summary>Recolours a control tree. Panels keep their role colour via Tag = "panel" / "panel2".</summary>
        public static void Apply(Control root)
        {
            Paint(root);
            foreach (Control c in root.Controls) Apply(c);
        }

        static void Paint(Control c)
        {
            string role = c.Tag as string;
            if (c is Form) { c.BackColor = Back; c.ForeColor = Text; return; }
            if (role == "panel") { c.BackColor = Panel; c.ForeColor = Text; return; }
            if (role == "panel2") { c.BackColor = Panel2; c.ForeColor = Text; return; }
            if (role == "muted") { c.ForeColor = Muted; return; }
            if (role == "browser") return;   // the web page keeps its own look
            if (role == "card") { c.BackColor = Card; c.ForeColor = Text; return; }
            if (role == "nav") { c.BackColor = Nav; c.ForeColor = Text; return; }
            if (role == "page") { c.BackColor = Page; c.ForeColor = Text; return; }
            if (c is Toggle) { c.BackColor = Card; return; }

            var link = c as LinkLabel;
            if (link != null) { link.LinkColor = Link; link.ActiveLinkColor = Link; link.VisitedLinkColor = Link; link.BackColor = Color.Transparent; return; }

            var b = c as Button;
            if (b != null && role == "primary")
            {
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = Accent;
                b.ForeColor = Dark ? Color.FromArgb(10, 20, 35) : Color.White;
                b.FlatAppearance.BorderColor = Accent;
                b.UseVisualStyleBackColor = false;
                return;
            }
            if (b != null)
            {
                b.FlatStyle = Dark ? FlatStyle.Flat : FlatStyle.Standard;
                b.BackColor = Dark ? Color.FromArgb(60, 63, 69) : SystemColors.Control;
                b.ForeColor = Text;
                if (Dark) b.FlatAppearance.BorderColor = Border;
                b.UseVisualStyleBackColor = !Dark;
                return;
            }
            if (c is TextBox || c is ComboBox || c is ListView || c is ListBox || c is NumericUpDown || c is TreeView)
            {
                c.BackColor = Field;
                c.ForeColor = Text;
                var cb = c as ComboBox;
                if (cb != null && Dark) cb.FlatStyle = FlatStyle.Flat;
                return;
            }
            if ((c is FlowLayoutPanel || c is TrackBar || c is PageStack || c is Card) && c.Parent != null)
            {
                c.BackColor = c is PageStack ? Page : c.Parent.BackColor;   // blend into the card or page they sit on
                c.ForeColor = Text;
                return;
            }
            if (c is TabPage || c is Panel || c is GroupBox || c is FlowLayoutPanel || c is TableLayoutPanel || c is TrackBar)
            {
                c.BackColor = Back;
                c.ForeColor = Text;
                return;
            }
            if (c is Label || c is CheckBox || c is RadioButton) { c.ForeColor = Text; c.BackColor = Color.Transparent; return; }
            c.ForeColor = Text;
        }

        /// <summary>Owner-draws tab headers so they follow the theme.</summary>
        public static void StyleTabs(TabControl tabs)
        {
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(130, 28);
            tabs.DrawItem += (s, e) =>
            {
                bool sel = e.Index == tabs.SelectedIndex;
                using (var bg = new SolidBrush(sel ? Back : Panel2))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, e.Bounds,
                    sel ? Text : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
        }
    }
}
