using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MouseBattery
{
    /// <summary>
    /// The mouse and "85%" as one item on the taskbar. Windows only allows square icons, too small for that, so this
    /// is a small window inside the taskbar, laid over our own (then blank) icons, which keep the space free.
    /// </summary>
    sealed class Label : NativeWindow, IDisposable
    {
        public event Action<MouseButtons> Clicked;

        readonly Tip tip = new Tip();
        readonly Timer hover = new Timer { Interval = 400 };
        Theme theme;
        Reading reading;
        Shape shape; // null for just the percentage
        bool low, hot;
        string text;
        Rectangle place; // inside the taskbar

        public Label()
        {
            hover.Tick += delegate { hover.Stop(); if (Handle != IntPtr.Zero) tip.ShowAbove(Bounds, text, theme); };
        }

        public Rectangle Bounds { get { return RectOf(Handle); } }

        public void Set(Theme t, Reading r, Shape s, bool isLow, string tipText)
        {
            theme = t; reading = r; shape = s; low = isLow; text = tipText;
            if (Handle != IntPtr.Zero) Redraw();
        }

        /// <summary>Covers this part of the screen. False if it isn't on the taskbar.</summary>
        public bool Place(Rectangle screen)
        {
            IntPtr bar = FindWindowW("Shell_TrayWnd", null);
            Rectangle area = RectOf(bar);
            if (bar == IntPtr.Zero || screen.Width <= 0 || !area.Contains(screen)) { Remove(); return false; }
            var target = new Rectangle(screen.X - area.X, screen.Y - area.Y, screen.Width, screen.Height);
            if (Handle != IntPtr.Zero && !IsWindow(Handle)) ReleaseHandle();
            bool made = Handle == IntPtr.Zero; // also after Explorer restarts, which takes the window with it
            if (made)
            {
                const int child = 0x40000000, visible = 0x10000000, layered = 0x80000, noActivate = 0x8000000;
                try { CreateHandle(new CreateParams { Caption = "Mouse battery", Parent = bar, Style = child | visible, ExStyle = layered | noActivate, X = target.X, Y = target.Y, Width = target.Width, Height = target.Height }); }
                catch (System.ComponentModel.Win32Exception) { return false; }
            }
            if (made || target != place || GetWindow(bar, 5) != Handle) // 5: the topmost child
                SetWindowPos(Handle, IntPtr.Zero, target.X, target.Y, target.Width, target.Height, 0x10);
            bool redraw = made || target.Size != place.Size;
            place = target;
            if (redraw) Redraw();
            return true;
        }

        public void Remove()
        {
            hover.Stop();
            tip.Hide();
            hot = false;
            if (Handle != IntPtr.Zero) DestroyHandle();
        }

        public void Dispose() { Remove(); hover.Dispose(); tip.Dispose(); }

        void Redraw()
        {
            using (Bitmap b = Draw(theme, reading, shape, low, place.Size, SystemInformation.SmallIconSize.Width, hot))
            {
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bits = b.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, bits);
                Size size = b.Size;
                Point zero = Point.Empty;
                int blend = 0x01FF0000; // use the picture's own transparency
                UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref zero, 0, ref blend, 2);
                SelectObject(dc, old);
                DeleteObject(bits);
                DeleteDC(dc);
            }
        }

        public static Bitmap Draw(Theme theme, Reading r, Shape shape, bool low, Size size, int icon, bool hot)
        {
            float s = icon / 16f;
            var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            using (Font font = Theme.TaskbarFont((shape == null && r.Percent == 100 ? 12 : 13) * s)) // alone, 100% has half the space
            using (var format = new StringFormat(StringFormat.GenericTypographic))
            {
                g.Clear(Color.FromArgb(1, theme.Text)); // not quite see-through, or clicks would miss it
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (hot)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath p = Glyph.Rounded(new RectangleF(0, 4 * s, size.Width, size.Height - 8 * s), 4 * s))
                    using (var b = new SolidBrush(theme.Light ? Color.FromArgb(150, Color.White) : Color.FromArgb(20, Color.White))) g.FillPath(b, p);
                }

                g.PixelOffsetMode = PixelOffsetMode.Default; // or the text blurs
                string text = r.Percent + "%";
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                SizeF t = g.MeasureString(text, font, PointF.Empty, format);
                int width = (int)Math.Ceiling(t.Width), mouse = 0, gap = 0;
                if (shape != null) { mouse = Glyph.MouseWidth(shape, icon); gap = (int)Math.Round(5 * s); }
                int x = (size.Width - mouse - gap - width) / 2;
                if (shape != null)
                    using (Bitmap b = Glyph.Mouse(shape, theme, r, icon, low, true)) g.DrawImage(b, x + mouse - icon, (size.Height - icon) / 2, icon, icon); // the mouse is at its right edge
                Color ink = low ? theme.Low : theme.Text;
                using (var b = new SolidBrush(r.State == MouseState.Ok ? ink : Color.FromArgb(170, ink)))
                    g.DrawString(text, font, b, x + mouse + gap, (int)Math.Round((size.Height - t.Height) / 2), format);
            }
            return result;
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x21: m.Result = new IntPtr(3); return; // clicks don't activate the taskbar
                case 0x200: // mouse move
                    if (hot) break;
                    hot = true;
                    var track = new Track { Size = Marshal.SizeOf(typeof(Track)), Flags = 2, Window = Handle };
                    TrackMouseEvent(ref track);
                    hover.Start();
                    Redraw();
                    break;
                case 0x2A3: // mouse left
                    hot = false;
                    hover.Stop();
                    tip.Hide();
                    Redraw();
                    break;
                case 0x202: Click(MouseButtons.Left); return;
                case 0x205: Click(MouseButtons.Right); return;
            }
            base.WndProc(ref m);
        }

        void Click(MouseButtons button)
        {
            hover.Stop();
            tip.Hide();
            if (Clicked != null) Clicked(button);
        }

        static Rectangle RectOf(IntPtr h)
        {
            Box r;
            return GetWindowRect(h, out r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;
        }

        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Track { public int Size, Flags; public IntPtr Window; public int Time; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string type, string title);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int which);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, int flags);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Track t);
        [DllImport("user32.dll")]
        static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, IntPtr at, ref Size size, IntPtr dc, ref Point from, int key, ref int blend, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

        /// <summary>What hovering shows, looking like the taskbar's own tooltips.</summary>
        sealed class Tip : Form
        {
            readonly Font font = Theme.Font(9, false);
            Theme theme;
            string text;

            public Tip()
            {
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000080 | 0x20; return p; } // no focus, no Alt+Tab, clicks pass
            }

            protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle, true); }

            public void ShowAbove(Rectangle item, string value, Theme t)
            {
                theme = t; text = value;
                Size size = TextRenderer.MeasureText(text, font);
                Size = new Size(size.Width + 12, size.Height + 12);
                Rectangle area = Screen.FromRectangle(item).Bounds;
                Location = new Point(Math.Max(area.Left, Math.Min(item.Left + (item.Width - Width) / 2, area.Right - Width)),
                    item.Top > area.Top + area.Height / 2 ? item.Top - Height - 4 : item.Bottom + 4);
                Invalidate();
                Show();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(theme.Back);
                TextRenderer.DrawText(e.Graphics, text, font, new Point(6, 6), theme.Text);
                if (!Theme.Windows11) using (var p = new Pen(theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
