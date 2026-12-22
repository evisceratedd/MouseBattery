using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MouseBattery
{
    /// <summary>The small panel shown when the tray icon is clicked. Also listens for devices coming and going.</summary>
    sealed class Flyout : Form
    {
        public event Action DevicesChanged;
        public Theme Theme;
        public Reading Reading;
        public bool Low;
        public Shape Shape = Shape.Classic;
        public string Detail = "";
        public DateTime Updated;

        readonly float s;
        readonly Font title = Theme.Font(10, true), big = Theme.Font(26, true), small = Theme.Font(9, false);
        DateTime hidden;

        public Flyout(float scale)
        {
            s = scale;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            Text = "Mouse battery";
            ClientSize = new Size(Px(300), Px(148));
        }

        int Px(float v) { return (int)Math.Round(v * s); }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80;          // tool window: stay out of Alt+Tab
                p.ClassStyle |= 0x00020000; // drop shadow
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle, false);
        }

        public void Toggle(Rectangle icon)
        {
            // Clicking the icon while open first closes the panel by taking focus; don't reopen it.
            if (Visible || (DateTime.UtcNow - hidden).TotalMilliseconds < 250) { Hide(); return; }
            ShowAt(icon);
        }

        void ShowAt(Rectangle icon)
        {
            Rectangle area = Screen.FromRectangle(icon).WorkingArea;
            int gap = Px(12);
            Location = new Point(
                Math.Max(area.Left + gap, Math.Min(icon.Left + (icon.Width - Width) / 2, area.Right - Width - gap)),
                icon.Top < area.Top + area.Height / 2 ? area.Top + gap : area.Bottom - Height - gap);
            Show();
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); hidden = DateTime.UtcNow; Hide(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Hide(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0219 && DevicesChanged != null) DevicesChanged(); // WM_DEVICECHANGE
            base.WndProc(ref m);
        }

        /// <summary>Moves the level in the mouse picture; the number and bar keep showing the real one.</summary>
        public void Animate(int fill)
        {
            Fill = fill;
            if (Visible) Invalidate(new Rectangle(ClientSize.Width - Px(18 + 90), Px(13), Px(108), Px(72)));
        }

        int Fill;

        public string Status
        {
            get
            {
                switch (Reading.State)
                {
                    case MouseState.NotFound: return "Not connected";
                    case MouseState.Asleep: return "Asleep or off";
                    default: return Reading.Charging ? "Charging" : Low ? "Battery low" : "On battery";
                }
            }
        }

        static string Ago(DateTime t)
        {
            int min = (int)(DateTime.UtcNow - t).TotalMinutes;
            return min < 1 ? "Updated just now" : min < 60 ? "Updated " + min + " min ago" : "Updated " + min / 60 + " h ago";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Back);
            int pad = Px(18), right = ClientSize.Width - pad;
            Color level = Reading.Charging ? Theme.Charge : Low ? Theme.Low : Theme.Accent;

            Put(g, Reading.Name ?? "No wireless mouse found", title, Theme.Text, Rectangle.FromLTRB(pad, Px(14), right - Px(84), Px(36)), false);
            string percent = Reading.Percent > 0 ? Reading.Percent + "%" : "–";
            int after = pad + TextRenderer.MeasureText(g, percent, big, Size.Empty, TextFormatFlags.NoPadding).Width + Px(10);
            Put(g, percent, big, Theme.Text, Rectangle.FromLTRB(pad, Px(38), after, Px(88)), false);
            Put(g, Status, small, Reading.Charging || Low ? level : Theme.Muted, Rectangle.FromLTRB(after, Px(58), right - Px(84), Px(80)), false);
            using (Bitmap mouse = Glyph.Mouse(Shape, Theme, Fill > 0 ? Reading.At(Fill) : Reading, Px(72), Low))
            {
                // Right-aligned by the mouse itself, not the empty space around it.
                int bolt = Reading.Charging ? Px(20 + 5) : 0, side = (mouse.Width - Glyph.MouseWidth(Shape, mouse.Width)) / 2;
                g.DrawImage(mouse, right - bolt - mouse.Width + side, Px(13), mouse.Width, mouse.Height);
                if (Reading.Charging) Glyph.DrawBolt(g, level, right - Px(20), Px(13 + 20), Px(33));
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            var bar = new RectangleF(pad, Px(94), right - pad, Px(6));
            using (var b = new SolidBrush(Theme.Track)) using (GraphicsPath p = Glyph.Capsule(bar)) g.FillPath(b, p);
            if (Reading.Percent > 0)
            {
                bar.Width = Math.Max(bar.Height, bar.Width * Reading.Percent / 100f);
                using (var b = new SolidBrush(Reading.State == MouseState.Ok ? level : Theme.Muted)) using (GraphicsPath p = Glyph.Capsule(bar)) g.FillPath(b, p);
            }

            int mid = pad + (right - pad) / 2;
            Put(g, Detail, small, Theme.Muted, Rectangle.FromLTRB(pad, Px(110), mid + Px(14), Px(132)), false);
            if (Updated != DateTime.MinValue) Put(g, Ago(Updated), small, Theme.Muted, Rectangle.FromLTRB(mid + Px(14), Px(110), right, Px(132)), true);

            if (!Theme.Windows11)
                using (var p = new Pen(Theme.Border)) { g.PixelOffsetMode = PixelOffsetMode.None; g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }
        }

        static void Put(Graphics g, string text, Font font, Color color, Rectangle r, bool alignRight)
        {
            TextRenderer.DrawText(g, text, font, r, color, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (alignRight ? TextFormatFlags.Right : TextFormatFlags.Left));
        }
    }
}
