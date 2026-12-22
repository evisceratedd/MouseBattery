using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseBattery
{
    /// <summary>Colours that follow the taskbar's light or dark mode and the user's accent.</summary>
    sealed class Theme
    {
        public readonly bool Light;
        public readonly Color Text, Muted, Back, Border, Hover, Track, Accent, Low, Charge;

        public static readonly bool Windows11 = Environment.OSVersion.Version.Build >= 22000;

        public Theme(bool light)
        {
            Light = light;
            Text = light ? Color.FromArgb(27, 27, 27) : Color.White;
            Muted = light ? Color.FromArgb(96, 96, 96) : Color.FromArgb(200, 200, 200);
            Back = light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44);
            Border = light ? Color.FromArgb(218, 218, 218) : Color.FromArgb(68, 68, 68);
            Hover = light ? Color.FromArgb(236, 236, 236) : Color.FromArgb(61, 61, 61);
            Track = light ? Color.FromArgb(218, 218, 218) : Color.FromArgb(78, 78, 78);
            Low = light ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 122, 112);
            Charge = light ? Color.FromArgb(15, 123, 15) : Color.FromArgb(108, 203, 95);
            Accent = ReadAccent(light);
        }

        public static Theme Current()
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            return new Theme(v is int && (int)v != 0);
        }

        static Color ReadAccent(bool light)
        {
            // Eight RGBA shades, lightest first; Windows uses a light one on dark surfaces and vice versa.
            var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentPalette", null) as byte[];
            int i = light ? 16 : 4;
            return p != null && p.Length >= 32 ? Color.FromArgb(p[i], p[i + 1], p[i + 2])
                : light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(96, 205, 255);
        }

        public static Font Font(float points, bool bold)
        {
            return new Font(Windows11 ? (bold ? "Segoe UI Variable Text Semibold" : "Segoe UI Variable Text")
                : (bold ? "Segoe UI Semibold" : "Segoe UI"), points);
        }
    }

    static class Glyph
    {
        /// <summary>The caller owns the handle and must DestroyIcon it.</summary>
        public static IntPtr TrayIcon(Theme theme, Reading r, int size, Shape shape, bool asNumber, bool low)
        {
            if (!asNumber || r.Percent == 0)
                using (Bitmap b = Mouse(shape, theme, r, size, low)) return b.GetHicon();
            Color c = Color.FromArgb(r.State == MouseState.Ok ? 255 : (int)(255 * Dimmed), Level(theme, r, low));
            using (Bitmap b = Digits.Draw(r.Percent, c, size)) return b.GetHicon();
        }

        static Color Level(Theme t, Reading r, bool low)
        {
            return r.Charging ? t.Charge : low ? t.Low : t.Text;
        }

        const int Super = 8; // drawn this many times larger, then averaged down for smooth, even edges
        const float Dimmed = 0.67f;

        /// <summary>
        /// The mouse, filled up to its battery level. The wheel is cut out of the filled part and drawn solid
        /// above it. While charging, the mouse keeps its size and a bolt goes beside it.
        /// </summary>
        public static Bitmap Mouse(Shape shape, Theme theme, Reading r, int size, bool low)
        {
            float s = size / 16f;
            int line = Math.Max(1, (int)Math.Round(size < 40 ? s : s * 0.6f));
            int w = MouseWidth(shape, size), left = (size - w) / 2;
            bool tray = size < 40;
            if (r.Charging && tray) left = Math.Max(0, size * 3 / 4 - w); // room for the bolt
            float unit = w / shape.Width;
            Color level = Level(theme, r, low), ink = r.Charging ? theme.Text : level;

            using (var big = new Bitmap(size * Super, size * Super))
            {
                using (Graphics g = Graphics.FromImage(big))
                using (var toPixels = new Matrix(unit * Super, 0, 0, s * Super, left * Super, 0))
                using (GraphicsPath body = shape.Path())
                using (GraphicsPath marks = ScrollWheel(shape, size, unit))
                using (GraphicsPath bolt = Bolt(size * Super))
                using (var brush = new SolidBrush(level))
                using (var inkBrush = new SolidBrush(ink))
                // Half the pen falls outside the clip. Curves cover pixels only partly, so they need a little extra in the tray.
                using (var pen = new Pen(ink, 2 * line * Super * (size < 40 ? 1.3f : 1)))
                {
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    body.Transform(toPixels);
                    marks.Transform(toPixels);

                    int top = size;
                    if (r.Percent > 0)
                    {
                        int room = size - 2 * line;
                        top = size - line - Math.Max(1, (int)Math.Round(room * r.Percent / 100f));
                        // Don't let the fill just touch the wheel, or they merge into one blob.
                        int wheelEnd = size < 40 ? (int)Math.Round(Math.Max(shape.Wheel.Y, 2.6f) * s) + (int)Math.Round(3 * s) : (int)Math.Round(shape.Wheel.Bottom * s);
                        if (top >= wheelEnd && top < wheelEnd + line) top = wheelEnd + line;
                    }
                    var empty = new Rectangle(0, 0, size * Super, top * Super);
                    var full = Rectangle.FromLTRB(0, top * Super, size * Super, size * Super);

                    g.SetClip(body);
                    g.FillRectangle(brush, full);
                    g.SetClip(empty, CombineMode.Intersect);
                    g.FillPath(inkBrush, marks);
                    g.SetClip(body);
                    g.SetClip(full, CombineMode.Intersect);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.FillPath(Brushes.Transparent, marks);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SetClip(body);
                    g.DrawPath(pen, body);
                    g.ResetClip();
                    if (r.Charging && tray) g.FillPath(brush, bolt);
                }
                return Shrink(big, size, r.State == MouseState.Ok ? 1 : Dimmed);
            }
        }

        static GraphicsPath ScrollWheel(Shape shape, int size, float unit)
        {
            var p = new GraphicsPath(FillMode.Winding);
            RectangleF wheel = shape.Wheel;
            if (size < 40)
            {
                // A true-to-size wheel would be a blur in the tray.
                float s = size / 16f, middle = (float)Math.Round((wheel.X + wheel.Width / 2) * unit);
                float half = Math.Max(1, (float)Math.Round(s)), top = (float)Math.Round(Math.Max(wheel.Y, 2.6f) * s);
                p.AddRectangle(new RectangleF((middle - half) / unit, top / s, 2 * half / unit, (float)Math.Round(3 * s) / s));
                return p;
            }
            p.AddPath(Capsule(wheel), false);
            return p;
        }

        /// <summary>In pixels. The same whether or not the mouse is charging, so it never changes size.</summary>
        public static int MouseWidth(Shape shape, int size)
        {
            // Slightly wider than life, or it looks thin. The same in the tray and the panel, except that
            // the tray's limit leaves room for the bolt.
            float width = shape.Width * 1.15f;
            if (size < 40) width = Math.Min(12, width);
            return size % 2 + 2 * (int)Math.Round((width * size / 16 - size % 2) / 2); // centres on whole pixels
        }

        /// <summary>For the tray: the right-hand 3 of 16 units, built from whole pixels because slanted edges blur.</summary>
        static GraphicsPath Bolt(float size)
        {
            var p = new GraphicsPath(FillMode.Winding);
            int[] left = { 1, 1, 0, 0, 1, 1, 0 }, right = { 3, 2, 2, 3, 3, 2, 1 };
            for (int i = 0; i < left.Length; i++) p.AddRectangle(new RectangleF(13 + left[i], 4 + i, right[i] - left[i], 1));
            using (var m = new Matrix(size / 16, 0, 0, size / 16, 0, 0)) p.Transform(m);
            return p;
        }

        /// <summary>The panel's bolt, 0.6 times as wide as it is tall.</summary>
        public static void DrawBolt(Graphics g, Color color, float x, float y, float height)
        {
            var points = new[] { P(0.69f, 0), P(0, 0.56f), P(0.42f, 0.56f), P(0.31f, 1), P(1, 0.42f), P(0.58f, 0.42f) };
            for (int i = 0; i < points.Length; i++) points[i] = new PointF(x + points[i].X * height * 0.6f, y + points[i].Y * height);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(color)) g.FillPolygon(b, points);
            g.SmoothingMode = old;
        }

        static PointF P(float x, float y) { return new PointF(x, y); }

        static Bitmap Shrink(Bitmap big, int size, float opacity)
        {
            int n = size * Super;
            var src = new int[n * n];
            BitmapData d = big.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(d.Scan0, src, 0, src.Length);
            big.UnlockBits(d);

            var dst = new int[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int a = 0, red = 0, green = 0, blue = 0;
                    for (int j = 0; j < Super; j++)
                        for (int i = 0; i < Super; i++)
                        {
                            int c = src[(y * Super + j) * n + x * Super + i], ca = (c >> 24) & 255;
                            a += ca; red += ((c >> 16) & 255) * ca; green += ((c >> 8) & 255) * ca; blue += (c & 255) * ca;
                        }
                    if (a > 0) dst[y * size + x] = Color.FromArgb((int)(a * opacity / (Super * Super)), red / a, green / a, blue / a).ToArgb();
                }

            var result = new Bitmap(size, size);
            d = result.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(dst, 0, d.Scan0, dst.Length);
            result.UnlockBits(d);
            return result;
        }

        public static GraphicsPath Capsule(RectangleF r) { return Rounded(r, Math.Min(r.Width, r.Height) / 2); }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>Makes the right-click menu look like a Windows 11 one.</summary>
    sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Theme t;
        readonly float s;

        public MenuRenderer(Theme theme, float scale) { t = theme; s = scale; RoundedEdges = false; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(t.Back); }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (Theme.Windows11) return; // DWM draws the rounded one
            using (var p = new Pen(t.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(4 * s, 1 * s, e.Item.Width - 8 * s, e.Item.Height - 2 * s);
            float d = 8 * s;
            using (var p = new GraphicsPath())
            using (var b = new SolidBrush(t.Hover))
            {
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                e.Graphics.FillPath(b, p);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? t.Text : t.Muted;
            e.TextRectangle = new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height);
            e.TextFormat |= TextFormatFlags.VerticalCenter;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = t.Muted; base.OnRenderArrow(e); }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var p = new Pen(t.Border)) e.Graphics.DrawLine(p, 0, e.Item.Height / 2, e.Item.Width, e.Item.Height / 2);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(t.Text, 1.4f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                e.Graphics.DrawLines(p, new[] { new PointF(cx - 4 * s, cy), new PointF(cx - 1.2f * s, cy + 3 * s), new PointF(cx + 4.5f * s, cy - 3 * s) });
        }
    }
}
