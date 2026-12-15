using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TicketWatch
{
    /// <summary>Building blocks for TicketWatch's settings-style windows: a scrolling page of sections,
    /// cards made of rows (title + description on the left, a control on the right), and toggle switches.
    /// Layout is done by hand so nothing can collapse to zero width.</summary>
    static class Ui
    {
        static float scale = -1;

        /// <summary>Scales a 96-dpi pixel size to the screen's DPI.</summary>
        public static int S(int px)
        {
            if (scale < 0)
            {
                try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f; }
                catch { scale = 1; }
                if (scale < 1) scale = 1;
            }
            return (int)Math.Round(px * scale);
        }

        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 9f);
        public static readonly Font Bold = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Section = new Font("Segoe UI Semibold", 11f);
        public static readonly Font PageTitle = new Font("Segoe UI Semibold", 18f);

        public static int TextHeight(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text) || width < 10) return 0;
            return TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
        }

        public static Button Button(string text, Action click, bool primary = false)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowOnly, Font = Body,
                                 MinimumSize = new Size(S(88), S(32)), Padding = new Padding(S(8), 0, S(8), 0), Tag = primary ? "primary" : null, UseMnemonic = false };
            b.Click += (s, e) => { try { click(); } catch (Exception ex) { Log.Write("Button error: " + ex.Message); MessageBox.Show(ex.GetBaseException().Message, "TicketWatch"); } };
            return b;
        }

        public static ComboBox Combo(int width)
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(width), Font = Body };
        }

        /// <summary>Several controls side by side (e.g. a sound list and its Play button).</summary>
        public static FlowLayoutPanel Inline(params Control[] controls)
        {
            var p = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
            foreach (var c in controls)
            {
                c.Margin = new Padding(p.Controls.Count == 0 ? 0 : S(8), 0, 0, 0);
                if (c is Label) c.Margin = new Padding(S(8), S(6), 0, 0);
                p.Controls.Add(c);
            }
            return p;
        }

        public static Label Text(string text, bool muted = false)
        {
            return new Label { Text = text, AutoSize = true, Font = Body, Tag = muted ? "muted" : null, UseMnemonic = false };
        }

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>A 1-pixel line in the theme's border colour.</summary>
    sealed class Divider : Control
    {
        public Divider(DockStyle dock) { Dock = dock; Height = 1; Width = 1; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Theme.CardBorder); }
    }

    /// <summary>Anything a <see cref="PageStack"/> can lay out: says how tall it is at a given width.</summary>
    interface IStackItem { int HeightFor(int width); }

    /// <summary>A scrolling page: its children are stacked top to bottom at full width (capped for readability).</summary>
    sealed class PageStack : Panel
    {
        public int MaxContentWidth = Ui.S(760);
        /// <summary>Space around the content. (Not Padding: scrolling panels treat Padding inconsistently.)</summary>
        public Padding Inset = new Padding(Ui.S(32), Ui.S(24), Ui.S(32), Ui.S(28));

        public PageStack()
        {
            AutoScroll = true;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
        }

        public T Add<T>(T c, int gapAbove = 0) where T : Control
        {
            c.Margin = new Padding(0, gapAbove, 0, 0);
            Controls.Add(c);
            return c;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int avail = ClientSize.Width - Inset.Horizontal;
            int w = Math.Max(Ui.S(200), Math.Min(avail, MaxContentWidth));
            int x = Inset.Left - (HorizontalScroll.Visible ? HorizontalScroll.Value : 0);
            int y = Inset.Top - (VerticalScroll.Visible ? VerticalScroll.Value : 0);
            int scrolled = Inset.Top - y;
            foreach (Control c in Controls)
            {
                if (!c.Visible) continue;
                y += c.Margin.Top;
                var item = c as IStackItem;
                int h = item != null ? item.HeightFor(w) : c.GetPreferredSize(new Size(w, 0)).Height;
                c.SetBounds(x, y, w, h);
                y += h;
            }
            var min = new Size(0, y + scrolled + Inset.Bottom);
            if (AutoScrollMinSize != min) AutoScrollMinSize = min;
            base.OnLayout(e);   // shows/updates the scrollbar
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }
    }

    /// <summary>A page title, section heading or paragraph of wrapped text.</summary>
    sealed class TextBlock : Label, IStackItem
    {
        public TextBlock(string text, Font font, bool muted = false)
        {
            Text = text; Font = font; AutoSize = false; UseMnemonic = false; Tag = muted ? "muted" : null;
        }
        public int HeightFor(int width) { return Ui.TextHeight(Text, Font, width) + Ui.S(2); }
    }

    /// <summary>A rounded card holding <see cref="SettingRow"/>s separated by thin lines.</summary>
    sealed class Card : Panel, IStackItem
    {
        public Card() { Tag = "card"; DoubleBuffered = true; Padding = new Padding(1); }

        public SettingRow Add(SettingRow r) { Controls.Add(r); return r; }

        public int HeightFor(int width)
        {
            int h = 2;
            foreach (Control c in Controls) if (c.Visible) h += ((IStackItem)c).HeightFor(width - 2);
            return Math.Max(h, Ui.S(8));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int y = 1, w = Width - 2;
            foreach (Control c in Controls)
            {
                if (!c.Visible) continue;
                int h = ((IStackItem)c).HeightFor(w);
                c.SetBounds(1, y, w, h);
                y += h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Rounded(r, Ui.S(8)))
            using (var fill = new SolidBrush(Theme.Card))
            using (var pen = new Pen(Theme.CardBorder))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
            // dividers between rows
            bool first = true;
            using (var pen = new Pen(Theme.CardBorder))
                foreach (Control c in Controls)
                {
                    if (!c.Visible) continue;
                    if (!first) g.DrawLine(pen, Ui.S(16), c.Top - 1, Width - Ui.S(16), c.Top - 1);
                    first = false;
                }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    }

    /// <summary>One setting: a title and optional description on the left, a control on the right
    /// and, optionally, a wide control underneath.</summary>
    sealed class SettingRow : Panel, IStackItem
    {
        readonly Label title, desc;
        readonly Control right, below;
        static int PadX { get { return Ui.S(16); } }
        static int PadY { get { return Ui.S(12); } }

        public SettingRow(string titleText, string description, Control right = null, Control below = null)
        {
            Tag = "card";
            title = new Label { Text = titleText ?? "", Font = Ui.Body, AutoSize = false, UseMnemonic = false };
            Controls.Add(title);
            if (description != null)   // "" = no text yet, but can be set later
            {
                desc = new Label { Text = description, Font = Ui.Small, AutoSize = false, Tag = "muted", UseMnemonic = false };
                Controls.Add(desc);
            }
            this.right = right;
            this.below = below;
            if (right != null) Controls.Add(right);
            if (below != null) Controls.Add(below);
        }

        public string Description
        {
            get { return desc == null ? "" : desc.Text; }
            set { if (desc != null) desc.Text = value; Relayout(); }
        }

        /// <summary>Re-measures after text or control sizes change: the page, then the card, then this row.</summary>
        public void Relayout()
        {
            if (Parent != null && Parent.Parent != null) Parent.Parent.PerformLayout();
            if (Parent != null) { Parent.PerformLayout(); Parent.Invalidate(); }
            PerformLayout();
        }

        public Label TitleLabel { get { return title; } }

        static Size Need(Control c)
        {
            if (c is FlowLayoutPanel || c is Button || c is CheckBox || c is Label) return c.GetPreferredSize(Size.Empty);
            return c.Size;
        }

        public int HeightFor(int width) { return Arrange(width, false); }

        protected override void OnLayout(LayoutEventArgs e) { Arrange(Width, true); }

        int Arrange(int width, bool apply)
        {
            Size rs = right != null ? Need(right) : Size.Empty;
            int textW = width - PadX * 2 - (right != null ? rs.Width + Ui.S(20) : 0);
            if (textW < Ui.S(120)) textW = Ui.S(120);
            int th = Ui.TextHeight(title.Text, title.Font, textW);
            int dh = desc != null ? Ui.TextHeight(desc.Text, desc.Font, textW) : 0;
            int textH = th + (dh > 0 ? Ui.S(2) + dh : 0);
            int top = Math.Max(textH, rs.Height);
            int bh = below != null ? Need(below).Height : 0;
            int total = PadY + top + (below != null ? Ui.S(10) + bh : 0) + PadY;
            if (apply)
            {
                int ty = PadY + (top - textH) / 2;
                title.SetBounds(PadX, ty, textW, th);
                if (desc != null) desc.SetBounds(PadX, ty + th + Ui.S(2), textW, dh);
                if (right != null) right.SetBounds(width - PadX - rs.Width, PadY + (top - rs.Height) / 2, rs.Width, rs.Height);
                if (below != null) below.SetBounds(PadX, PadY + top + Ui.S(10), width - PadX * 2, bh);
            }
            return total;
        }
    }

    /// <summary>An on/off switch (Windows 11 style). It's a CheckBox underneath, so it works with the keyboard and screen readers.</summary>
    sealed class Toggle : CheckBox
    {
        public Toggle(bool on, string accessibleName = null)
        {
            Checked = on;
            AutoSize = false;
            Size = new Size(Ui.S(44), Ui.S(22));
            Text = "";
            AccessibleName = accessibleName;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public override Size GetPreferredSize(Size proposed) { return new Size(Ui.S(44), Ui.S(22)); }

        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            Color accent = Enabled ? Theme.Accent : Theme.Border;
            using (var path = Ui.Rounded(r, r.Height / 2))
            {
                if (Checked) using (var b = new SolidBrush(accent)) g.FillPath(b, path);
                else using (var p = new Pen(Enabled ? Theme.Muted : Theme.Border, Math.Max(1f, Ui.S(1)))) g.DrawPath(p, path);
            }
            int d = r.Height - Ui.S(8);
            int x = Checked ? r.Right - d - Ui.S(4) : r.Left + Ui.S(4);
            using (var b = new SolidBrush(Checked ? Color.White : (Enabled ? Theme.Muted : Theme.Border)))
                g.FillEllipse(b, x, r.Top + (r.Height - d) / 2, d, d);
            if (Focused && ShowFocusCues)
                using (var p = new Pen(Theme.Text) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>The list of pages down the left of a settings window.</summary>
    sealed class NavList : Panel
    {
        readonly System.Collections.Generic.List<string> items = new System.Collections.Generic.List<string>();
        int selected = -1, hover = -1;
        public event Action<int> SelectedChanged;
        public string Header = "", SubHeader = "";

        public NavList()
        {
            Tag = "nav";
            DoubleBuffered = true;
            Width = Ui.S(210);
            Dock = DockStyle.Left;
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
        }

        int ItemTop { get { return Ui.S(84); } }
        int ItemH { get { return Ui.S(40); } }

        public void AddItem(string text) { items.Add(text); Invalidate(); }
        public int Selected
        {
            get { return selected; }
            set { if (value == selected || value < 0 || value >= items.Count) return; selected = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(value); }
        }

        int At(Point p) { int i = (p.Y - ItemTop) / ItemH; return p.Y >= ItemTop && i >= 0 && i < items.Count ? i : -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); int i = At(e.Location); if (i >= 0) Selected = i; }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down) Selected = Math.Min(items.Count - 1, selected + 1);
            if (e.KeyCode == Keys.Up) Selected = Math.Max(0, selected - 1);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Nav);
            TextRenderer.DrawText(g, Header, Ui.Section, new Point(Ui.S(20), Ui.S(22)), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, SubHeader, Ui.Small, new Point(Ui.S(20), Ui.S(46)), Theme.Muted, TextFormatFlags.NoPrefix);
            for (int i = 0; i < items.Count; i++)
            {
                var r = new Rectangle(Ui.S(10), ItemTop + i * ItemH + Ui.S(2), Width - Ui.S(20), ItemH - Ui.S(4));
                if (i == selected || i == hover)
                    using (var path = Ui.Rounded(r, Ui.S(6)))
                    using (var b = new SolidBrush(i == selected ? Theme.NavSelected : Theme.NavHover)) g.FillPath(b, path);
                if (i == selected)
                    using (var path = Ui.Rounded(new Rectangle(r.X, r.Y + Ui.S(10), Ui.S(3), r.Height - Ui.S(20)), Ui.S(1)))
                    using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
                TextRenderer.DrawText(g, items[i], i == selected ? Ui.Bold : Ui.Body, new Rectangle(r.X + Ui.S(14), r.Y, r.Width - Ui.S(14), r.Height),
                                      Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (i == selected && Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, r);
            }
        }
    }
}
