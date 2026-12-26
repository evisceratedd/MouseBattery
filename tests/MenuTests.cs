using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseBattery
{
    /// <summary>Clicks through the real menu against a throwaway registry, without opening it on screen.</summary>
    static class MenuTests
    {
        [DllImport("advapi32.dll")] static extern int RegOverridePredefKey(IntPtr key, IntPtr replacement);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        static readonly IntPtr CurrentUser = new IntPtr(unchecked((int)0x80000001));
        static int failed;

        static void Is(object actual, object expected, string what)
        {
            bool ok = Equals(actual, expected);
            if (!ok) failed++;
            Console.WriteLine((ok ? "ok   " : "FAIL ") + what + (ok ? "" : ": expected " + expected + ", got " + actual));
        }

        static ToolStripMenuItem Item(ToolStripItemCollection items, string text)
        {
            foreach (ToolStripItem i in items) if (i.Text == text) return (ToolStripMenuItem)i;
            throw new Exception("No menu item " + text);
        }

        static object Field(object o, string name) { return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }

        static void Save(Control c, string path)
        {
            using (var b = new Bitmap(c.Width, c.Height)) { c.DrawToBitmap(b, new Rectangle(Point.Empty, c.Size)); b.Save(path, ImageFormat.Png); }
        }

        [STAThread]
        static int Main(string[] args)
        {
            const string temp = @"Software\MouseBatteryTest";
            RegistryKey sandbox = Registry.CurrentUser.CreateSubKey(temp);
            RegOverridePredefKey(CurrentUser, sandbox.Handle.DangerousGetHandle());
            try
            {
                const string run = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
                Registry.SetValue(run, "MouseBattery", "x");
                Application.EnableVisualStyles();
                var app = new TrayApp();
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 2500) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }

                ContextMenuStrip menu = (ContextMenuStrip)Field(app, "menu");
                Console.WriteLine("tooltip: " + ((NotifyIcon)Field(app, "tray")).Text);
                ToolStripItemCollection style = Item(menu.Items, "Icon style").DropDownItems, low = Item(menu.Items, "Low battery alert").DropDownItems;

                Item(style, "Percentage only").PerformClick(); Is(Settings.GetInt("ShowNumber", -1), 1, "number icon");
                foreach (Shape s in Shape.All)
                {
                    Item(style, s.Name).PerformClick();
                    Is(Settings.Get("Shape") + "/" + Settings.GetInt("ShowNumber", -1), s.Name + "/0", "icon " + s.Name);
                }
                Item(style, "Match my mouse").PerformClick(); Is(Settings.Get("Shape"), "", "automatic icon");
                Item(low, "At 30%").PerformClick(); Is(Settings.GetInt("LowAlert", -1), 30, "low alert at 30%");
                Item(low, "Off").PerformClick(); Is(Settings.GetInt("LowAlert", -1), 0, "low alert off");
                Item(menu.Items, "Alert when fully charged").PerformClick(); Is(Settings.GetInt("ChargedAlert", -1), 0, "charged alert off");
                Is(Settings.StartsWithWindows, true, "startup reads as on");
                Item(menu.Items, "Start with Windows").PerformClick(); Is(Settings.StartsWithWindows, false, "startup off");

                Registry.SetValue(run, "MouseBattery", "x");
                Registry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "MouseBattery", new byte[] { 3, 0, 0, 0 });
                Is(Settings.StartsWithWindows, false, "disabled in Task Manager reads as off");

                Registry.SetValue(@"HKEY_CURRENT_USER\Control Panel\NotifyIconSettings\1", "ExecutablePath", Application.ExecutablePath);
                Item(menu.Items, "Always show on taskbar").PerformClick(); Is(Settings.Pinned, true, "pinned");
                Item(menu.Items, "Always show on taskbar").PerformClick(); Is(Settings.Pinned, false, "unpinned");

                // Really shown, off screen: that is when Windows decides on a taskbar button.
                menu.Show(new Point(-3000, -3000));
                Item(menu.Items, "Icon style").ShowDropDown();
                Is(GetWindowLongW(menu.Handle, -20) & 0x40080, 0x80, "menu gets no taskbar button");
                Is(GetWindowLongW(Item(menu.Items, "Icon style").DropDown.Handle, -20) & 0x40080, 0x80, "submenu gets no taskbar button");
                menu.Close();

                if (args.Length > 0)
                {
                    menu.PerformLayout();
                    ToolStripDropDown d = Item(menu.Items, "Icon style").DropDown;
                    typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Item(menu.Items, "Icon style"), new object[] { EventArgs.Empty });
                    d.PerformLayout();
                    Save(d, args[0] + "\\styles.png");
                    Save(menu, args[0] + "\\menu.png");
                    Save((Control)Field(app, "flyout"), args[0] + "\\panel.png");
                    ((Flyout)Field(app, "flyout")).Reading = new Reading { State = MouseState.Ok, Percent = 58, Charging = true, Name = "Razer Viper V3 Pro" };
                    ((Flyout)Field(app, "flyout")).Detail = "Full in about 35 min";
                    Save((Control)Field(app, "flyout"), args[0] + "\\panel2.png");
                }
                // The level shows the real charge, whatever happens around it.
                ((Timer)Field(app, "poll")).Stop();
                MethodInfo apply = typeof(TrayApp).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
                Action<int, bool> read = delegate(int percent, bool charging) { apply.Invoke(app, new object[] { new Reading { State = MouseState.Ok, Percent = percent, Charging = charging, Name = "Razer Viper V3 Pro" } }); };
                Func<int> top = delegate // first green row of the taskbar icon
                {
                    using (Bitmap b = ((NotifyIcon)Field(app, "tray")).Icon.ToBitmap())
                        for (int y = 0; y < b.Height; y++) { Color c = b.GetPixel(b.Width * 7 / 16, y); if (c.A > 128 && c.G > c.R + 40) return b.Height - y; }
                    return 0;
                };
                read(58, true);
                int level = top();
                Is(level > 5 && level < 12, true, "level at 58% while charging is " + level + " rows");
                Is(((Timer)Field(app, "poll")).Interval, 10000, "checks often while charging");
                // Clicking the icon opens the panel; do it off screen and watch for longer than the old animation took.
                ((Timer)Field(app, "watch")).Stop();
                ((Timer)Field(app, "poll")).Stop();
                var panel = (Flyout)Field(app, "flyout");
                panel.Location = new Point(-3000, -3000);
                panel.Show();
                string shown = null;
                bool still = true;
                for (clock.Restart(); clock.ElapsedMilliseconds < 5000; System.Threading.Thread.Sleep(20)) { Application.DoEvents(); 
                    using (var b = new Bitmap(panel.Width, 88)) using (var m = new System.IO.MemoryStream()) // all but the "updated" line
                    {
                        panel.DrawToBitmap(b, new Rectangle(Point.Empty, panel.Size));
                        b.Save(m, ImageFormat.Bmp);
                        string now = Convert.ToBase64String(m.ToArray());
                        still &= (shown == null || shown == now) && top() == level;
                        shown = now;
                    }
                }
                Is(still, true, "panel and icon hold still at 58% while open");
                panel.Hide();
                int before = 0;
                bool rises = true;
                for (int p = 1; p <= 100; p++) { read(p, true); int now = top(); rises &= now >= before && now - before <= 4; before = now; }
                Is(rises, true, "level only creeps up as the charge does");
                SendMessage(panel.Handle, 0x0219, new IntPtr(7), IntPtr.Zero);
                Is(Field(app, "rechecks"), 2, "rechecks after a cable change");
                for (clock.Restart(); clock.ElapsedMilliseconds < 5000; System.Threading.Thread.Sleep(10)) Application.DoEvents();
                Is(Field(app, "rechecks"), 0, "both rechecks done");
                read(58, false);
                // Every picture in the Icon style menu is what the taskbar shows once it is picked.
                MethodInfo open = typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", BindingFlags.NonPublic | BindingFlags.Instance);
                var second = (NotifyIcon)Field(app, "second");
                Is(second.Visible, false, "one icon normally");
                foreach (int both in new[] { 0, 1 })
                foreach (var state in new[] { new Reading { Percent = 58 }, new Reading { Percent = 5 }, new Reading { Percent = 58, Charging = true } })
                {
                    if (second.Visible != (both == 1)) Item(style, "Percentage beside mouse").PerformClick();
                    read(state.Percent, state.Charging);
                    open.Invoke(Item(menu.Items, "Icon style"), new object[] { EventArgs.Empty });
                    bool same = true;
                    foreach (Shape s in Shape.All)
                    {
                        Item(style, s.Name).PerformClick();
                        using (Bitmap b = ((NotifyIcon)Field(app, (bool)Field(app, "secondIsLeft") && both == 1 ? "second" : "tray")).Icon.ToBitmap())
                        {
                            var m = (Bitmap)Item(style, s.Name).Image;
                            same &= m.Size == b.Size;
                            for (int y = 0; same && y < b.Height; y++)
                                for (int x = 0; x < b.Width; x++)
                                {
                                    Color p = m.GetPixel(x, y), q = b.GetPixel(x, y);
                                    same &= p.A == q.A && (p.A == 0 || p == q);
                                }
                        }
                    }
                    Is(same, true, "menu pictures match the taskbar at " + state.Percent + "%" + (state.Charging ? " charging" : "") + (both == 1 ? " beside the percentage" : ""));
                }
                Is(second.Visible && Settings.GetInt("ShowNumber", -1) == 2, true, "choosing a mouse keeps the percentage beside it");
                for (clock.Restart(); clock.ElapsedMilliseconds < 2500; System.Threading.Thread.Sleep(10)) Application.DoEvents();
                read(100, false); Is(second.Visible, true, "both icons at 100%");
                Item(style, "Percentage beside mouse").PerformClick();
                Is(!second.Visible && Settings.GetInt("ShowNumber", -1) == 0, true, "percentage off again");
                Item(style, "Match my mouse").PerformClick();
                if (args.Length > 0) Save(Item(menu.Items, "Icon style").DropDown, args[0] + "\\styles.png");
                read(58, false);
                Is(((Timer)Field(app, "poll")).Interval, 120000, "back to checking every 2 minutes");

                bool ended = false;
                app.ThreadExit += delegate { ended = true; };
                Item(menu.Items, "Quit").PerformClick(); Is(ended, true, "quit");
            }
            finally
            {
                RegOverridePredefKey(CurrentUser, IntPtr.Zero);
                sandbox.Close();
                Registry.CurrentUser.DeleteSubKeyTree(temp, false);
            }
            return failed;
        }
    }
}
