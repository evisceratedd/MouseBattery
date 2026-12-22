using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace MouseBattery
{
    /// <summary>The percentage icon. As large as the tray allows, because a font at that size is small and blurry.</summary>
    static class Digits
    {
        // For 16-pixel icons, one character per pixel: # solid, + a softened corner.
        static readonly string[][] Pixels =
        {
            new[] { "+#####+", "#######", "##+.+##", "##...##", "##...##", "##...##", "##...##", "##...##", "##...##", "##+.+##", "#######", "+#####+" },
            new[] { "..##", "+###", "####", "..##", "..##", "..##", "..##", "..##", "..##", "..##", "..##", "..##" },
            new[] { "+#####+", "#######", "##...##", ".....##", "....+##", "...+##+", "..+##+.", ".+##+..", "+##+...", "##+....", "#######", "#######" },
            new[] { "+#####+", "#######", "##...##", ".....##", "....+##", "..####+", "..####+", "....+##", ".....##", "##...##", "#######", "+#####+" },
            new[] { "....###", "...####", "..+####", "..##+##", ".+##.##", ".##+.##", "+##..##", "##+..##", "#######", "#######", ".....##", ".....##" },
            new[] { "#######", "#######", "##.....", "##.....", "######+", "#######", "....+##", ".....##", ".....##", "##..+##", "#######", "+#####+" },
            new[] { "+#####+", "#######", "##+..##", "##.....", "######+", "#######", "##+.+##", "##...##", "##...##", "##+.+##", "#######", "+#####+" },
            new[] { "#######", "#######", "....+##", "....##+", "...+##.", "...##+.", "..+##..", "..##+..", ".+##...", ".##+...", ".##....", ".##...." },
            new[] { "+#####+", "#######", "##+.+##", "##...##", "##+.+##", "+#####+", "+#####+", "##+.+##", "##...##", "##+.+##", "#######", "+#####+" },
            new[] { "+#####+", "#######", "##+.+##", "##...##", "##...##", "##+.+##", "#######", "+######", ".....##", "##..+##", "#######", "+#####+" }
        };

        public static Bitmap Draw(int percent, Color color, int size)
        {
            return size == 16 ? Sharp(percent, color) : Smooth(percent.ToString(), color, size);
        }

        static Bitmap Sharp(int percent, Color color)
        {
            string[][] digits = percent.ToString().Select(c => Pixels[c - '0']).ToArray();
            int gap = 2;
            if (digits.Length > 2) // 100 only fits with a plain 1 and slimmer zeros
            {
                gap = 1;
                digits = digits.Select(d => d.Select(row => row.Length == 4 ? row.Substring(2) : row.Remove(3, 1)).ToArray()).ToArray();
            }
            int x = (16 - digits.Sum(d => d[0].Length) - gap * (digits.Length - 1)) / 2;
            var b = new Bitmap(16, 16);
            Color soft = Color.FromArgb(color.A * 45 / 100, color);
            foreach (string[] d in digits)
            {
                for (int j = 0; j < d.Length; j++)
                    for (int i = 0; i < d[j].Length; i++)
                        if (d[j][i] != '.') b.SetPixel(x + i, 2 + j, d[j][i] == '#' ? color : soft);
                x += d[0].Length + gap;
            }
            return b;
        }

        /// <summary>Larger icons have the pixels for a real font, stretched to the same size.</summary>
        static Bitmap Smooth(string text, Color color, int size)
        {
            var b = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(b))
            using (var path = new GraphicsPath())
            using (var family = new FontFamily("Segoe UI"))
            using (var brush = new SolidBrush(color))
            {
                path.AddString(text, family, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF r = path.GetBounds();
                float height = (float)Math.Round(size * 0.78f), y = height / r.Height, x = Math.Min(size / r.Width, y);
                using (var fit = new Matrix(x, 0, 0, y, (size - r.Width * x) / 2 - r.X * x, (float)Math.Floor((size - height) / 2) - r.Y * y)) path.Transform(fit);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.FillPath(brush, path);
            }
            return b;
        }
    }
}
