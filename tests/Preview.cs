using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace MouseBattery
{
    /// <summary>Renders every icon state to a PNG, plus the .ico used for the exe.</summary>
    static class Preview
    {
        static Reading R(MouseState s, int p, bool c) { return new Reading { State = s, Percent = p, Charging = c, Name = "Razer Viper V3 Pro" }; }

        static void Main(string[] a)
        {
            string dir = a[0];
            var states = new[] { R(MouseState.Ok, 100, false), R(MouseState.Ok, 58, false), R(MouseState.Ok, 12, false),
                R(MouseState.Ok, 12, true), R(MouseState.Ok, 58, true), R(MouseState.Ok, 100, true), R(MouseState.Asleep, 58, false) };
            const int row = 76;
            using (var sheet = new Bitmap(1200, 2 * row * Shape.All.Length))
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                for (int t = 0; t < 2; t++)
                {
                    var theme = new Theme(t == 1);
                    int y0 = t * row * Shape.All.Length;
                    using (var b = new SolidBrush(t == 1 ? Color.FromArgb(238, 238, 238) : Color.FromArgb(28, 28, 28)))
                        g.FillRectangle(b, 0, y0, sheet.Width, row * Shape.All.Length);
                    for (int i = 0; i < Shape.All.Length; i++)
                    {
                        int y = y0 + i * row + 6;
                        for (int k = 0; k < states.Length; k++)
                            using (Icon ic = Icon.FromHandle(Glyph.TrayIcon(theme, states[k], 16, Shape.All[i], false, states[k].Percent <= 20)))
                            using (Bitmap bm = ic.ToBitmap()) g.DrawImage(bm, 6 + k * 70, y, 64, 64);
                        using (Bitmap bm = Label.Draw(theme, states[1], Shape.All[i], false, new Size(64, 24), 16, false)) // percentage beside mouse
                            g.DrawImage(bm, 476, y + 4, 160, 60);
                        for (int k = 0; k < 2; k++)
                            using (Bitmap bm = Glyph.Mouse(Shape.All[i], theme, states[k == 0 ? 1 : 4], 72, false)) 
                            {
                                g.DrawImage(bm, 646 + k * 66, y - 4, 72, 72);
                                if (k == 1) Glyph.DrawBolt(g, theme.Charge, 781, y + 16, 33);
                            }
                        using (var f = new Font("Segoe UI", 13)) using (var b = new SolidBrush(theme.Text)) g.DrawString(Shape.All[i].Name, f, b, 810, y + 18);
                    }
                }
                sheet.Save(Path.Combine(dir, "icons.png"), ImageFormat.Png);
            }
            WriteIco(Path.Combine(dir, "app.ico"));
        }

        static void WriteIco(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 256 };
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                var images = new byte[sizes.Length][];
                for (int i = 0; i < sizes.Length; i++)
                {
                    int n = sizes[i];
                    using (var b = new Bitmap(n, n)) using (var m = new MemoryStream())
                    {
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                            using (var bg = new SolidBrush(Color.FromArgb(32, 32, 32))) g.FillEllipse(bg, 0, 0, n - 1, n - 1);
                        }
                        // Drawn separately so the wheel's cut-out doesn't punch through the disc.
                        using (Bitmap glyph = Glyph.Mouse(Shape.Classic, new Theme(false), R(MouseState.Ok, 60, false), (int)(n * 0.66f), false))
                        {
                            using (Graphics g = Graphics.FromImage(b)) g.DrawImage(glyph, (n - glyph.Width) / 2, (n - glyph.Height) / 2, glyph.Width, glyph.Height);
                        }
                        b.Save(m, ImageFormat.Png);
                        images[i] = m.ToArray();
                    }
                    w.Write((byte)(n == 256 ? 0 : n)); w.Write((byte)(n == 256 ? 0 : n)); w.Write((short)0);
                    w.Write((short)1); w.Write((short)32); w.Write(images[i].Length); w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] img in images) w.Write(img);
            }
        }
    }
}
