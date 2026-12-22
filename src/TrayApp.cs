using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace MouseBattery
{
    sealed class TrayApp : ApplicationContext
    {
        const int PollMs = 2 * 60 * 1000, ChargingPollMs = 10 * 1000; // charging can end without a device change
        const int StepMs = 80, FullMs = 500, RestMs = 3000; // charging animation

        readonly NotifyIcon tray = new NotifyIcon();
        readonly MouseReader reader = new MouseReader();
        readonly Estimator estimator = new Estimator();
        readonly AlertGate alerts = new AlertGate();
        readonly Timer poll = new Timer { Interval = PollMs };
        readonly Timer settle = new Timer();
        readonly Timer pin = new Timer { Interval = 2000 };
        readonly Timer watch = new Timer { Interval = 300 };
        readonly Timer charge = new Timer();
        readonly float scale;
        readonly Flyout flyout;
        ContextMenuStrip menu;

        Theme theme = Theme.Current();
        Reading last = new Reading { State = MouseState.NotFound };
        DateTime updated, opened;
        bool wasInFront;
        IntPtr iconHandle;
        int fill, unsure; // unsure: readings still to come after a cable or device change
        bool reading, readAgain;
        int lowAt = Settings.GetInt("LowAlert", 20);
        bool chargedAlert = Settings.GetInt("ChargedAlert", 1) != 0;
        bool showNumber = Settings.GetInt("ShowNumber", 0) != 0;
        string shapeName = Settings.Get("Shape") as string ?? "";

        public TrayApp()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            LoadHistory();
            if (shapeName != "") shapeName = Shape.Pick(shapeName, null).Name; // names change as new mice come out

            flyout = new Flyout(scale);
            IntPtr force = flyout.Handle; // needed for BeginInvoke and device messages before first show
            flyout.DevicesChanged += Recheck;

            BuildMenu();
            tray.MouseClick += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) OpenFlyout();
                if (e.Button == MouseButtons.Right) OpenMenu();
            };
            poll.Tick += delegate { Refresh(); };
            settle.Tick += delegate { unsure--; settle.Interval = 2500; settle.Enabled = unsure > 0; Refresh(); };
            charge.Tick += delegate { StepCharge(); };
            watch.Tick += delegate { ClosePopupsIfLeft(); };
            pin.Tick += delegate { pin.Stop(); PinOnFirstRun(); };
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            SystemEvents.PowerModeChanged += OnPowerChanged;

            Render();
            tray.Visible = true;
            poll.Start();
            pin.Start();
            Refresh();
        }

        public void Quit()
        {
            flyout.BeginInvoke((Action)ExitThread);
        }

        void OpenFlyout()
        {
            if (DateTime.UtcNow - updated > TimeSpan.FromSeconds(20)) Refresh();
            menu.Close();
            flyout.Toggle(IconBounds());
            Watch();
        }

        void Watch()
        {
            opened = DateTime.UtcNow;
            wasInFront = false;
            watch.Start();
        }

        /// <summary>Windows only reports losing focus to a window that had it, so popups can't rely on that alone.</summary>
        void ClosePopupsIfLeft()
        {
            if (Native.IsInFront()) { wasInFront = true; return; }
            if (!wasInFront && (DateTime.UtcNow - opened).TotalSeconds < 4) return;
            watch.Stop();
            menu.Close();
            flyout.Hide();
        }

        void OpenMenu()
        {
            flyout.Hide();
            Rectangle icon = IconBounds();
            bool above = icon.Top > Screen.FromRectangle(icon).Bounds.Top + Screen.FromRectangle(icon).Bounds.Height / 2;
            menu.Show(new Point(icon.Left + icon.Width / 2, above ? icon.Top : icon.Bottom),
                above ? ToolStripDropDownDirection.AboveRight : ToolStripDropDownDirection.BelowRight);
            Native.SetForegroundWindow(menu.Handle); // so that clicking elsewhere closes it
            Watch();
        }

        /// <summary>Where our icon is, so the panel and menu always open there and never at the cursor.</summary>
        Rectangle IconBounds()
        {
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            FieldInfo window = typeof(NotifyIcon).GetField("window", hidden), id = typeof(NotifyIcon).GetField("id", hidden);
            Rectangle r;
            if (window != null && id != null && Native.TrayIconBounds(((NativeWindow)window.GetValue(tray)).Handle, Convert.ToUInt32(id.GetValue(tray)), out r)) return r;
            Rectangle a = Screen.PrimaryScreen.WorkingArea;
            return new Rectangle(a.Right - 1, a.Bottom, 1, 1);
        }

        // ---- Reading ----

        /// <summary>
        /// Something was plugged in or out. The level stays still until two readings have been taken, because
        /// the mouse may not notice at once that its cable has gone.
        /// </summary>
        void Recheck()
        {
            unsure = 2;
            settle.Stop();
            settle.Interval = 1500;
            settle.Start();
            if (!charge.Enabled) return;
            charge.Stop();
            fill = last.Percent;
            if (!showNumber) DrawIcon(false);
            flyout.Animate(fill);
        }

        void Refresh()
        {
            if (reading) { readAgain = true; return; }
            reading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Reading r;
                try { r = reader.Read(); }
                catch (Exception) { r = new Reading { State = MouseState.NotFound }; } // unplugged mid-read
                try { flyout.BeginInvoke((Action)delegate { Apply(r); }); }
                catch (InvalidOperationException) { } // quitting
            });
        }

        void Apply(Reading r)
        {
            reading = false;
            if (readAgain) { readAgain = false; Refresh(); }

            if (r.State == MouseState.Ok)
            {
                updated = DateTime.UtcNow;
                estimator.Update(updated, r.Percent, r.Charging);
                SaveHistory(r);
                Alert a = alerts.Check(r.Percent, r.Charging, lowAt);
                if (a == Alert.Low) tray.ShowBalloonTip(5000, "Mouse battery low", r.Name + " is at " + r.Percent + "%. Time to charge it.", ToolTipIcon.None);
                if (a == Alert.Charged && chargedAlert) tray.ShowBalloonTip(5000, "Mouse fully charged", r.Name + " is ready to unplug.", ToolTipIcon.None);
            }
            else
            {
                r.Percent = last.Percent; // keep showing the last known level, dimmed
                r.Name = r.Name ?? last.Name;
            }
            last = r;
            Render();
        }

        void DrawIcon(bool low)
        {
            IntPtr h = Glyph.TrayIcon(theme, last.At(fill), SystemInformation.SmallIconSize.Width, Shape.Pick(shapeName, last.Name), showNumber, low);
            tray.Icon = Icon.FromHandle(h);
            if (iconHandle != IntPtr.Zero) Native.DestroyIcon(iconHandle);
            iconHandle = h;
        }

        /// <summary>While charging, the level rises from where it really is to full, then rests at the real level again.</summary>
        void StepCharge()
        {
            fill = NextFill(fill, last.Percent);
            charge.Interval = fill == last.Percent ? RestMs : fill == 100 ? FullMs : StepMs;
            if (!showNumber) DrawIcon(false);
            flyout.Animate(fill);
        }

        public static int NextFill(int fill, int percent) { return fill >= 100 ? percent : Math.Min(100, fill + 4); }

        void Render()
        {
            bool low = last.Percent > 0 && !last.Charging && last.Percent <= (lowAt > 0 ? lowAt : 10);
            fill = last.Percent;
            DrawIcon(low);
            charge.Interval = RestMs;
            bool charging = last.Charging && last.State == MouseState.Ok;
            charge.Enabled = charging && unsure == 0 && last.Percent < 100 && Native.Animations;
            poll.Interval = charging ? ChargingPollMs : PollMs;
            flyout.Animate(fill);

            TimeSpan? left = last.State == MouseState.Ok ? estimator.Left(DateTime.UtcNow, last.Percent) : null;
            flyout.Theme = theme;
            flyout.Reading = last;
            flyout.Low = low;
            flyout.Shape = Shape.Pick(shapeName, last.Name);
            flyout.Updated = updated;
            flyout.Detail = left.HasValue ? (last.Charging ? Estimator.DescribeCharge(left.Value) : Estimator.Describe(left.Value))
                : last.State != MouseState.Ok ? "" : !last.Charging ? "Estimating time left"
                : last.Percent >= 100 ? "Fully charged" : "Estimating time to full";
            flyout.Invalidate();

            string tip = last.Name ?? "No wireless mouse found";
            if (last.Percent > 0) tip += ": " + last.Percent + "%";
            if (last.Name != null && last.State != MouseState.Ok || last.Charging) tip += " (" + flyout.Status.ToLowerInvariant() + ")";
            if (left.HasValue) tip += "\n" + flyout.Detail;
            tray.Text = tip.Length > 63 ? tip.Substring(0, 62) + "…" : tip;
        }

        void LoadHistory()
        {
            long ticks;
            if (long.TryParse(Settings.Get("Since") as string, out ticks) && ticks > 0 && ticks <= DateTime.UtcNow.Ticks)
            {
                estimator.Since = new DateTime(ticks, DateTimeKind.Utc);
                estimator.From = Settings.GetInt("From", 0);
                estimator.Charging = Settings.GetInt("FromCharging", 0) != 0;
            }
            last.Percent = Settings.GetInt("LastPercent", 0);
            last.Name = Settings.Get("LastName") as string;
        }

        void SaveHistory(Reading r)
        {
            if (r.Percent == last.Percent && r.Name == last.Name && estimator.Since != updated) return;
            Settings.Set("Since", estimator.Since.Ticks.ToString());
            Settings.Set("From", estimator.From);
            Settings.Set("FromCharging", estimator.Charging ? 1 : 0);
            Settings.Set("LastPercent", r.Percent);
            Settings.Set("LastName", r.Name);
        }

        // ---- System events ----

        void OnPreferenceChanged(object o, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
            theme = Theme.Current();
            menu.Renderer = new MenuRenderer(theme, scale);
            Render();
        }

        void OnPowerChanged(object o, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) Recheck();
        }

        void PinOnFirstRun()
        {
            // Once only: if the user later hides the icon, that choice stands.
            if (Settings.GetInt("PinnedOnce", 0) != 0 || Settings.Pinned == null) return;
            Settings.Pinned = true;
            Settings.Set("PinnedOnce", 1);
        }

        // ---- Menu ----

        void BuildMenu()
        {
            menu = new ContextMenuStrip { Renderer = new MenuRenderer(theme, scale), Font = Theme.Font(9, false), ShowImageMargin = false, ShowCheckMargin = true };

            var style = new ToolStripMenuItem("Icon style");
            AddShape(style, "Match my mouse", "");
            style.DropDownItems.Add(new ToolStripSeparator());
            foreach (Shape shape in Shape.All) AddShape(style, shape.Name, shape.Name);
            style.DropDownItems.Add(new ToolStripSeparator());
            AddChoice(style, "Percentage", delegate { return showNumber; }, delegate { SetStyle(shapeName, true); });
            ((ToolStripDropDownMenu)style.DropDown).ShowImageMargin = true;

            var low = new ToolStripMenuItem("Low battery alert");
            foreach (int n in new[] { 0, 10, 15, 20, 30 })
            {
                int level = n;
                AddChoice(low, n == 0 ? "Off" : "At " + n + "%", delegate { return lowAt == level; }, delegate
                {
                    lowAt = level;
                    alerts.Reset();
                    Settings.Set("LowAlert", level);
                    Render();
                });
            }

            var charged = new ToolStripMenuItem("Alert when fully charged");
            charged.Click += delegate { chargedAlert = !chargedAlert; Settings.Set("ChargedAlert", chargedAlert ? 1 : 0); };

            var startup = new ToolStripMenuItem("Start with Windows");
            startup.Click += delegate
            {
                try { Settings.SetStartsWithWindows(!Settings.StartsWithWindows); }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    tray.ShowBalloonTip(5000, "Couldn't change the startup setting", ex.Message, ToolTipIcon.Warning);
                }
            };

            var pinned = new ToolStripMenuItem("Always show on taskbar");
            pinned.Click += delegate { Settings.Pinned = Settings.Pinned != true; };

            var refresh = new ToolStripMenuItem("Refresh now");
            refresh.Click += delegate { Refresh(); };
            var quit = new ToolStripMenuItem("Quit");
            quit.Click += delegate { ExitThread(); };

            menu.Items.AddRange(new ToolStripItem[] { refresh, new ToolStripSeparator(), style, low, charged, new ToolStripSeparator(), startup, pinned, new ToolStripSeparator(), quit });
            foreach (ToolStripItem i in menu.Items) Pad(i);
            menu.Opening += delegate
            {
                charged.Checked = chargedAlert;
                startup.Checked = Settings.StartsWithWindows;
                bool? p = Settings.Pinned;
                pinned.Available = p.HasValue;
                pinned.Checked = p == true;
            };
            Round(menu);
            Round(style.DropDown);
            Round(low.DropDown);
        }

        void AddShape(ToolStripMenuItem parent, string text, string name)
        {
            ToolStripMenuItem item = AddChoice(parent, text, delegate { return !showNumber && shapeName == name; }, delegate { SetStyle(name, false); });
            parent.DropDownOpening += delegate
            {
                Image old = item.Image; // redrawn each time, since the theme or the mouse may have changed
                item.Image = Glyph.Mouse(Shape.Pick(name, last.Name), theme, new Reading { State = MouseState.Ok, Percent = 50 }, (int)(16 * scale), false);
                if (old != null) old.Dispose();
            };
        }

        ToolStripMenuItem AddChoice(ToolStripMenuItem parent, string text, Func<bool> selected, EventHandler click)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += click;
            Pad(item);
            parent.DropDownItems.Add(item);
            parent.DropDownOpening += delegate { item.Checked = selected(); };
            var d = (ToolStripDropDownMenu)parent.DropDown;
            d.ShowImageMargin = false;
            d.ShowCheckMargin = true;
            return item;
        }

        void Pad(ToolStripItem i)
        {
            if (i is ToolStripMenuItem) i.Padding = new Padding(0, (int)(4 * scale), 0, (int)(4 * scale));
        }

        static void Round(ToolStripDropDown d)
        {
            d.Padding = new Padding(d.Padding.Left, 5, d.Padding.Right, 5);
            d.HandleCreated += delegate { Native.RoundCorners(d.Handle, false); Native.HideFromTaskbar(d.Handle); };
        }

        void SetStyle(string shape, bool number)
        {
            shapeName = shape;
            showNumber = number;
            Settings.Set("Shape", shape);
            Settings.Set("ShowNumber", number ? 1 : 0);
            Render();
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            SystemEvents.PowerModeChanged -= OnPowerChanged;
            charge.Stop();
            tray.Visible = false; // otherwise a ghost icon lingers
            tray.Dispose();
            menu.Dispose();
            if (iconHandle != IntPtr.Zero) Native.DestroyIcon(iconHandle);
            base.ExitThreadCore();
        }
    }
}
