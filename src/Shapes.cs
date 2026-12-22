using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MouseBattery
{
    /// <summary>
    /// A mouse seen from above, traced from top-down product photos. It is always 16 units long, and
    /// Width keeps the real proportions. To add a mouse, add an entry to All, then run build.ps1 -Preview to see it.
    /// </summary>
    sealed class Shape
    {
        public string Name;       // shown in the menu and stored in settings
        public string Match;      // parts of the device name that select it automatically, split by |
        public float Width;
        public PointF[] Outline;  // clockwise, joined by a soft curve
        public RectangleF Wheel;

        static PointF[] P(params float[] v)
        {
            var p = new PointF[v.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new PointF(v[2 * i], v[2 * i + 1]);
            return p;
        }

        public static readonly Shape Classic = new Shape
        {
            // The mouse everyone knows: round front, widest under the palm.
            Name = "Classic", Width = 8.8f, Wheel = new RectangleF(3.7f, 2.6f, 1.4f, 3),
            Outline = P(4.4f, 0, 6.6f, 0.5f, 8, 2, 8.55f, 4.6f, 8.8f, 8, 8.65f, 11.2f, 7.8f, 13.8f, 6.3f, 15.5f, 4.4f, 16,
                2.5f, 15.5f, 1, 13.8f, 0.15f, 11.2f, 0, 8, 0.25f, 4.6f, 0.8f, 2, 2.2f, 0.5f)
        };

        public static readonly Shape[] All =
        {
            Classic,
            // Flat, angled front split by the wheel channel; almost straight sides.
            new Shape { Name = "Razer Viper V4/V3 Pro", Match = "Viper", Width = 8, Wheel = new RectangleF(3.4f, 2.1f, 1.2f, 2.5f),
                Outline = P(4.75f, 1.1f, 4.75f, 0.1f, 5.9f, 0.4f, 6.9f, 0.8f, 7.7f, 1.25f, 8, 2, 8, 4, 7.75f, 7, 7.8f, 9, 8, 11.5f, 7.8f, 13, 7.5f, 14, 7, 14.7f, 6.3f, 15.3f, 5.2f, 15.85f, 4, 16, 2.8f, 15.85f, 1.7f, 15.3f, 1, 14.7f, 0.5f, 14, 0.2f, 13, 0, 11.5f, 0.2f, 9, 0.25f, 7, 0, 4, 0, 2, 0.3f, 1.25f, 1.1f, 0.8f, 2.1f, 0.4f, 3.25f, 0.1f, 3.25f, 1.1f) },
            // Right-handed: the right side bulges towards the back.
            new Shape { Name = "Razer DeathAdder V4/V3 Pro", Match = "DeathAdder", Width = 8.5f, Wheel = new RectangleF(3.7f, 1.9f, 1.2f, 2.6f),
                Outline = P(5.05f, 1.1f, 5.05f, 0.1f, 6.2f, 0.4f, 7.2f, 0.8f, 7.9f, 1.25f, 8.4f, 2, 8.3f, 4.5f, 8.3f, 7.5f, 8.5f, 10, 8.3f, 12, 7.95f, 13, 7.5f, 14, 6.9f, 14.7f, 6.2f, 15.3f, 5.1f, 15.85f, 4.2f, 16, 3, 15.85f, 1.5f, 15.3f, 0.9f, 14.7f, 0.45f, 14, 0.1f, 13, 0, 12, 0.1f, 10, 0.15f, 5, 0, 2, 0.3f, 1.25f, 0.7f, 0.8f, 2, 0.4f, 3.6f, 0.1f, 3.6f, 1.1f) },
            // Thumb rest on the left, slash across the palm.
            new Shape { Name = "Razer Basilisk V4/V3 Pro", Match = "Basilisk", Width = 9.5f, Wheel = new RectangleF(4.75f, 2.8f, 1.2f, 3.2f),
                Outline = P(6.1f, 1.2f, 6.1f, 0, 7.4f, 0.8f, 8.9f, 2, 9.3f, 5, 9.4f, 10, 9.5f, 12, 9.3f, 13.2f, 9, 14, 8.1f, 15.2f, 6.8f, 15.9f, 5.4f, 16, 3.7f, 15.8f, 2.3f, 14.7f, 1, 13, 0.3f, 12, 0, 10, 0.1f, 9, 0.3f, 8, 0.8f, 7, 1.4f, 6.3f, 1.5f, 5, 1.7f, 3.5f, 2.2f, 2.4f, 3.2f, 1.3f, 4.6f, 0.4f, 4.6f, 1.2f) },
            // Round front, slight waist.
            new Shape { Name = "Logitech G Pro X Superstrike/Superlight", Match = "Superlight|Superstrike", Width = 8, Wheel = new RectangleF(3.4f, 2, 1.2f, 2.6f),
                Outline = P(4, 0, 5.2f, 0.15f, 6.05f, 0.4f, 6.8f, 0.8f, 7.3f, 1.2f, 7.9f, 2, 8, 4, 8, 6, 7.75f, 8, 8, 10.5f, 8, 12, 7.8f, 13, 7.5f, 14, 7, 14.7f, 6.3f, 15.3f, 5.1f, 15.85f, 4, 16, 2.9f, 15.85f, 1.7f, 15.3f, 1, 14.7f, 0.5f, 14, 0.2f, 13, 0, 12, 0, 10.5f, 0.25f, 8, 0, 6, 0, 4, 0.1f, 2, 0.7f, 1.2f, 1.2f, 0.8f, 1.95f, 0.4f, 2.8f, 0.15f) },
            // Tall right side, thumb wing with its own wheel.
            new Shape { Name = "Logitech MX Master 4/3S", Match = "MX Master", Width = 10.8f, Wheel = new RectangleF(6, 2.2f, 1.2f, 2.4f),
                Outline = P(4.1f, 0.1f, 6, 0.1f, 7.5f, 0.45f, 9, 0.9f, 9.9f, 1.5f, 10.2f, 3, 10.35f, 6, 10.6f, 9, 10.8f, 11, 10.6f, 12.7f, 10, 14, 9, 15.2f, 7.8f, 15.85f, 6.5f, 16, 5.2f, 15.8f, 3.5f, 15, 1.8f, 13.9f, 0.4f, 12.8f, 0, 11.8f, 0.1f, 10, 0.35f, 8, 0.6f, 7.1f, 2, 6.1f, 2.85f, 5.2f, 3.15f, 4.4f, 3.2f, 2, 3.4f, 0.7f) }
        };

        /// <summary>Finds a saved choice; anything unknown (or automatic) goes by the connected mouse's name.</summary>
        public static Shape Pick(string chosen, string deviceName)
        {
            foreach (Shape s in All) if (s.Name == chosen) return s;
            foreach (Shape s in All) if (s.Fits(chosen)) return s; // saved under an older name
            foreach (Shape s in All) if (s.Fits(deviceName)) return s;
            return Classic;
        }

        bool Fits(string name)
        {
            if (Match == null || name == null) return false;
            foreach (string part in Match.Split('|')) if (name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public GraphicsPath Path()
        {
            var p = new GraphicsPath();
            p.AddClosedCurve(Outline, 0.3f);
            return p;
        }
    }
}
