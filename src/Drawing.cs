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

        /// <summary>Looks like the taskbar's clock, which Windows draws a little bolder than we could with the same font.</summary>
        public static Font TaskbarFont(float pixels)
        {
            return new Font(Windows11 ? "Segoe UI Variable Text Semibold" : "Segoe UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }
    }

    static class Glyph
    {
        /// <summary>Keeps a place on the taskbar without showing anything.</summary>
        public static IntPtr Blank()
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (var b = new Bitmap(size, size)) return Native.ToIcon(b);
        }

        /// <summary>The caller owns the handle and must DestroyIcon it.</summary>
        public static IntPtr TrayIcon(Theme theme, Reading r, int size, Shape shape, bool asNumber, bool low, bool solid = false)
        {
            if (!asNumber || r.Percent == 0)
                using (Bitmap b = Mouse(shape, theme, r, size, low, solid)) return Native.ToIcon(b);
            Color c = Color.FromArgb(r.State == MouseState.Ok ? 255 : (int)(255 * Dimmed), Level(theme, r, low));
            using (Bitmap b = Digits.Draw(r.Percent, c, size)) return Native.ToIcon(b);
        }

        static Color Level(Theme t, Reading r, bool low)
        {
            return r.Charging ? t.Charge : low ? t.Low : t.Text;
        }

        const int Super = 8; // drawn this many times larger, then averaged down for smooth, even edges
        const float Dimmed = 0.67f;
        const float Empty = 0.3f; // the used-up part is a faint fill, so the whole mouse stands out from the taskbar

        /// <summary>
        /// The mouse, filled up to its battery level. The wheel is cut out of the filled part and drawn solid
        /// above it. While charging, the mouse keeps its size and a bolt goes beside it.
        /// Solid is for when the percentage is shown next to it: one colour all over, close to the number.
        /// </summary>
        public static Bitmap Mouse(Shape shape, Theme theme, Reading r, int size, bool low, bool solid = false)
        {
            Color level = Level(theme, r, low), ink = r.Charging ? theme.Text : level;
            return size < 40 ? Small(shape, r, size, level, solid ? level : ink, solid) : Large(shape, r, size, level, ink);
        }

        /// <summary>For the panel: smooth curves.</summary>
        static Bitmap Large(Shape shape, Reading r, int size, Color level, Color ink)
        {
            float s = size / 16f;
            int line = Math.Max(1, (int)Math.Round(s * 0.6f)), w = MouseWidth(shape, size);
            using (var big = new Bitmap(size * Super, size * Super))
            {
                using (Graphics g = Graphics.FromImage(big))
                using (var toPixels = new Matrix(w / shape.Width * Super, 0, 0, s * Super, (size - w) / 2 * Super, 0))
                using (GraphicsPath body = shape.Path())
                using (GraphicsPath wheel = Capsule(shape.Wheel))
                using (var brush = new SolidBrush(level))
                using (var inkBrush = new SolidBrush(ink))
                using (var pen = new Pen(ink, 2 * line * Super)) // half of it falls outside the clip
                {
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    body.Transform(toPixels);
                    wheel.Transform(toPixels);
                    int top = FillTop(r.Percent, size, line, (int)Math.Round(shape.Wheel.Bottom * s));
                    var empty = new Rectangle(0, 0, size * Super, top * Super);
                    var full = Rectangle.FromLTRB(0, top * Super, size * Super, size * Super);

                    g.SetClip(body);
                    g.FillRectangle(brush, full);
                    g.SetClip(empty, CombineMode.Intersect);
                    using (var faint = new SolidBrush(Fade(ink, Empty))) g.FillRectangle(faint, empty);
                    g.FillPath(inkBrush, wheel);
                    g.SetClip(body);
                    g.SetClip(full, CombineMode.Intersect);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.FillPath(Brushes.Transparent, wheel);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SetClip(body);
                    g.DrawPath(pen, body);
                }
                return Shrink(big, size, r.State == MouseState.Ok ? 1 : Dimmed);
            }
        }

        /// <summary>For the tray and menu: whole pixels, because at this size smooth edges are just grey blur.</summary>
        static Bitmap Small(Shape shape, Reading r, int size, Color level, Color ink, bool solid)
        {
            float s = size / 16f, over = 0.5f * s; // stretched a little, or the rounded ends fade out and it looks short
            int line = Math.Max(1, (int)Math.Round(s)), w = MouseWidth(shape, size);
            // Room for the bolt: on the right, or on the left if the percentage is on the right.
            int left = solid ? size - w : r.Charging ? Math.Max(0, size * 3 / 4 - w) : (size - w) / 2;
            float unit = w / shape.Width;
            float opacity = r.State == MouseState.Ok ? 1 : Dimmed;
            float[,] body, bolt;
            using (GraphicsPath p = shape.Path())
            using (var toPixels = new Matrix(unit * Super, 0, 0, (size + 2 * over) / 16 * Super, left * Super, -over * Super))
            {
                p.Transform(toPixels);
                body = Coverage(p, size);
            }
            using (GraphicsPath p = Bolt(size * Super, solid ? 0 : 13)) bolt = Coverage(p, size);

            // A true-to-size wheel would be a blur.
            int middle = left + (int)Math.Round((shape.Wheel.X + shape.Wheel.Width / 2) * unit), half = 1; // 2 pixels wide at every small size
            int wheelTop = (int)Math.Round(Math.Max(shape.Wheel.Y, 2.6f) * s) + line - 1, wheelEnd = wheelTop + (int)Math.Round(3 * s);
            int top = solid ? 0 : FillTop(r.Percent, size, line, wheelEnd);

            var result = new Bitmap(size, size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (r.Charging && bolt[x, y] > 0) { result.SetPixel(x, y, Fade(level, bolt[x, y] * opacity)); continue; }
                    if (!Solid(body, x, y))
                    {
                        // Only corners are softened (here and below); along a straight side it would be a grey line.
                        bool corner = (Solid(body, x - 1, y) || Solid(body, x + 1, y)) && (Solid(body, x, y - 1) || Solid(body, x, y + 1));
                        if (corner && body[x, y] > 0.15f) result.SetPixel(x, y, Fade(ink, body[x, y] * opacity));
                        continue;
                    }
                    bool edge = false;
                    for (int i = 1; i <= line; i++) edge |= !Solid(body, x - i, y) || !Solid(body, x + i, y) || !Solid(body, x, y - i) || !Solid(body, x, y + i);
                    bool wheel = x >= middle - half && x < middle + half && y >= wheelTop && y < wheelEnd, filled = y >= top;
                    bool tip = (!Solid(body, x - 1, y) || !Solid(body, x + 1, y)) && (!Solid(body, x, y - 1) || !Solid(body, x, y + 1));
                    if (edge) result.SetPixel(x, y, Fade(ink, (tip ? body[x, y] : 1) * opacity));
                    else if (wheel != filled) result.SetPixel(x, y, Fade(filled ? level : ink, opacity));
                    else if (!wheel) result.SetPixel(x, y, Fade(ink, Empty * opacity));
                }
            return result;
        }

        static bool Solid(float[,] body, int x, int y)
        {
            return x >= 0 && y >= 0 && x < body.GetLength(0) && y < body.GetLength(1) && body[x, y] >= 0.5f;
        }

        static Color Fade(Color c, float opacity) { return Color.FromArgb((int)(255 * Math.Min(1, opacity)), c); }

        /// <summary>How much of each pixel the path covers, 0 to 1.</summary>
        static float[,] Coverage(GraphicsPath path, int size)
        {
            var c = new float[size, size];
            using (var big = new Bitmap(size * Super, size * Super))
            {
                using (Graphics g = Graphics.FromImage(big)) { g.PixelOffsetMode = PixelOffsetMode.Half; g.FillPath(Brushes.White, path); }
                using (Bitmap b = Shrink(big, size, 1))
                    for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) c[x, y] = b.GetPixel(x, y).A / 255f;
            }
            return c;
        }

        /// <summary>The first filled row. It never just touches the wheel, or they merge into one blob.</summary>
        static int FillTop(int percent, int size, int line, int wheelEnd)
        {
            if (percent <= 0) return size;
            int top = size - line - Math.Max(1, (int)Math.Round((size - 2 * line) * percent / 100f));
            return top >= wheelEnd && top < wheelEnd + line ? wheelEnd + line : top;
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

        /// <summary>For the tray: 3 of 16 units wide, built from whole pixels because slanted edges blur.</summary>
        static GraphicsPath Bolt(float size, int x)
        {
            var p = new GraphicsPath(FillMode.Winding);
            int[] left = { 1, 1, 0, 0, 1, 1, 0 }, right = { 3, 2, 2, 3, 3, 2, 1 };
            for (int i = 0; i < left.Length; i++) p.AddRectangle(new RectangleF(x + left[i], 4 + i, right[i] - left[i], 1));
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
