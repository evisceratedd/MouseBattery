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

                Item(style, "Percentage").PerformClick(); Is(Settings.GetInt("ShowNumber", -1), 1, "number icon");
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
                // Charging moves the icon; a full or sleeping mouse stays still.
                ((Timer)Field(app, "poll")).Stop();
                MethodInfo apply = typeof(TrayApp).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
                var motion = (Timer)Field(app, "charge");
                apply.Invoke(app, new object[] { new Reading { State = MouseState.Ok, Percent = 58, Charging = true, Name = "Razer Viper V3 Pro" } });
                Is(motion.Enabled, Native.Animations, "charging animation runs");
                int highest = 0;
                TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
                bool returned = false;
                for (clock.Restart(); clock.ElapsedMilliseconds < 8500; System.Threading.Thread.Sleep(10))
                {
                    Application.DoEvents();
                    int fill = (int)Field(app, "fill");
                    highest = Math.Max(highest, fill);
                    returned |= highest == 100 && fill == 58;
                }
                Is(returned, Native.Animations, "fill rises to full and returns to 58%");
                Is(((Reading)Field(app, "last")).Percent, 58, "real level untouched");
                Console.WriteLine("animation: " + Math.Round((Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / 85, 1) + "% of one core");

                // Pulling the cable mid-rise stops it at once, even if the mouse still claims to be charging.
                for (clock.Restart(); (int)Field(app, "fill") <= 58 && clock.ElapsedMilliseconds < 5000; System.Threading.Thread.Sleep(10)) Application.DoEvents();
                Is((int)Field(app, "fill") > 58, Native.Animations, "rising before the cable is pulled");
                SendMessage(((Control)Field(app, "flyout")).Handle, 0x0219, new IntPtr(7), IntPtr.Zero);
                Is(motion.Enabled + " " + Field(app, "fill"), "False 58", "unplugging stops the rise");
                apply.Invoke(app, new object[] { new Reading { State = MouseState.Ok, Percent = 58, Charging = true, Name = "Razer Viper V3 Pro" } });
                Is(motion.Enabled, false, "late charging report ignored");
                Is(((Timer)Field(app, "poll")).Interval, 10000, "checks often while charging");
                for (clock.Restart(); clock.ElapsedMilliseconds < 5000; System.Threading.Thread.Sleep(10)) Application.DoEvents();
                Is(Field(app, "unsure"), 0, "both rechecks done");
                apply.Invoke(app, new object[] { new Reading { State = MouseState.Ok, Percent = 58, Charging = false, Name = "Razer Viper V3 Pro" } });
                Is(motion.Enabled + " " + Field(app, "fill"), "False 58", "still when not charging");
                Is(((Timer)Field(app, "poll")).Interval, 120000, "back to checking every 2 minutes");
                apply.Invoke(app, new object[] { new Reading { State = MouseState.Ok, Percent = 58, Charging = true, Name = "Razer Viper V3 Pro" } });
                Is(motion.Enabled, Native.Animations, "plugged in again, it rises");

                apply.Invoke(app, new object[] { new Reading { State = MouseState.Ok, Percent = 100, Charging = true, Name = "Razer Viper V3 Pro" } });
                Is(motion.Enabled, false, "still when full");
                apply.Invoke(app, new object[] { new Reading { State = MouseState.Asleep, Charging = false, Name = "Razer Viper V3 Pro" } });
                Is(motion.Enabled, false, "still when asleep");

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
