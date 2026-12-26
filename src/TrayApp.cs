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

        const int MouseOnly = 0, NumberOnly = 1, Both = 2;

        // A taskbar icon is too small for a mouse and a readable number, so showing both takes the space of two.
        // The label draws over them; where it can't (behind the ^ arrow, or dragged apart), they show the two parts.
        // Windows numbers the icons in this order and remembers each one's place.
        readonly NotifyIcon tray = new NotifyIcon(), second = new NotifyIcon();
        readonly Label label = new Label();
        readonly Timer track = new Timer { Interval = 1000 }; // Windows doesn't say when icons move
        readonly MouseReader reader = new MouseReader();
        readonly Estimator estimator = new Estimator();
        readonly AlertGate alerts = new AlertGate();
        readonly Timer poll = new Timer { Interval = PollMs };
        readonly Timer settle = new Timer();
        readonly Timer pin = new Timer { Interval = 2000 };
        readonly Timer watch = new Timer { Interval = 300 };
        readonly float scale;
        readonly Flyout flyout;
        ContextMenuStrip menu;

        Theme theme = Theme.Current();
        Reading last = new Reading { State = MouseState.NotFound };
        DateTime updated, opened, saved;
        bool wasInFront, secondIsLeft, labelled, pinned;
        Rectangle slot;
        IntPtr iconHandle, secondHandle;
        int arranging; // checks still to come after the second icon appears
        int rechecks; // readings still to come after a cable or device change
        bool reading, readAgain;
        int lowAt = Settings.GetInt("LowAlert", 20);
        bool chargedAlert = Settings.GetInt("ChargedAlert", 1) != 0;
        int show = Settings.GetInt("ShowNumber", MouseOnly);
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
            foreach (NotifyIcon icon in new[] { tray, second })
            {
                NotifyIcon clicked = icon;
                icon.MouseClick += delegate(object o, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) OpenFlyout(clicked);
                    if (e.Button == MouseButtons.Right) OpenMenu(clicked);
                };
                icon.MouseMove += delegate { Arrange(); }; // the user may have just dragged one past the other
            }
            label.Clicked += delegate(MouseButtons button)
            {
                if (button == MouseButtons.Left) OpenFlyout(tray); else OpenMenu(tray);
            };
            track.Tick += delegate { PlaceLabel(); };
            poll.Tick += delegate { Refresh(); };
            settle.Tick += delegate { rechecks--; settle.Interval = 2500; settle.Enabled = rechecks > 0; Refresh(); };
            watch.Tick += delegate { ClosePopupsIfLeft(); };
            pin.Tick += delegate
            {
                PinOnFirstRun();
                if (arranging > 0) PinSecondOnce();
                Arrange();
                pin.Enabled = --arranging > 0;
            };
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

        void OpenFlyout(NotifyIcon clicked)
        {
            if (DateTime.UtcNow - updated > TimeSpan.FromSeconds(20)) Refresh();
            menu.Close();
            flyout.Toggle(labelled ? label.Bounds : IconBounds(clicked));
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

        void OpenMenu(NotifyIcon clicked)
        {
            flyout.Hide();
            Rectangle icon = labelled ? label.Bounds : IconBounds(clicked);
            bool above = icon.Top > Screen.FromRectangle(icon).Bounds.Top + Screen.FromRectangle(icon).Bounds.Height / 2;
            menu.Show(new Point(icon.Left + icon.Width / 2, above ? icon.Top : icon.Bottom),
                above ? ToolStripDropDownDirection.AboveRight : ToolStripDropDownDirection.BelowRight);
            Native.SetForegroundWindow(menu.Handle); // so that clicking elsewhere closes it
            Watch();
        }

        /// <summary>Where our icon is, so the panel and menu always open there and never at the cursor.</summary>
        static Rectangle IconBounds(NotifyIcon icon)
        {
            Rectangle r;
            if (TryBounds(icon, out r)) return r;
            Rectangle a = Screen.PrimaryScreen.WorkingArea;
            return new Rectangle(a.Right - 1, a.Bottom, 1, 1);
        }

        static bool TryBounds(NotifyIcon icon, out Rectangle r)
        {
            r = Rectangle.Empty;
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            FieldInfo window = typeof(NotifyIcon).GetField("window", hidden), id = typeof(NotifyIcon).GetField("id", hidden);
            return window != null && id != null && Native.TrayIconBounds(((NativeWindow)window.GetValue(icon)).Handle, Convert.ToUInt32(id.GetValue(icon)), out r);
        }

        // ---- Reading ----

        /// <summary>Something was plugged in or out. Reads twice, because the mouse may not notice at once.</summary>
        void Recheck()
        {
            rechecks = 2;
            settle.Stop();
            settle.Interval = 1500;
            settle.Start();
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
                estimator.Update(updated, r, Native.IdleTime < TimeSpan.FromMinutes(5));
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

        /// <summary>Until there is a level to show, "both" is just the mouse.</summary>
        bool ShowsBoth { get { return show == Both && last.Percent > 0; } }

        void DrawIcons(bool low)
        {
            bool both = ShowsBoth;
            DrawIcon(tray, ref iconHandle, both ? secondIsLeft : show == NumberOnly, low);
            if (both) DrawIcon(second, ref secondHandle, !secondIsLeft, low);
            if (second.Visible == both) return;
            second.Visible = both;
            if (!both) return;
            arranging = 3;
            pin.Start();
        }

        void DrawIcon(NotifyIcon icon, ref IntPtr handle, bool number, bool low)
        {
            IntPtr h = labelled ? Glyph.Blank() : Glyph.TrayIcon(theme, last, SystemInformation.SmallIconSize.Width, Shape.Pick(shapeName, last.Name), number, low, ShowsBoth);
            icon.Icon = Icon.FromHandle(h);
            if (handle != IntPtr.Zero) Native.DestroyIcon(handle);
            handle = h;
        }

        /// <summary>Windows and the user decide where the icons go; whichever is on the left shows the mouse.</summary>
        void Arrange()
        {
            Rectangle a, b;
            if (!second.Visible || !TryBounds(tray, out a) || !TryBounds(second, out b) || a.Left == b.Left || b.Left < a.Left == secondIsLeft) return;
            secondIsLeft = !secondIsLeft;
            DrawIcons(IsLow);
        }

        void PlaceLabel()
        {
            Rectangle r;
            bool on = TrySlot(out r);
            if (on && (r != slot || !labelled)) { slot = r; pinned = Settings.Pinned != false; }
            on = on && pinned && label.Place(r); // a hidden icon's place is the ^ arrow, which must stay clear
            if (!on) label.Remove();
            if (on == labelled) return;
            labelled = on;
            DrawIcons(IsLow);
        }

        /// <summary>The space our icons keep free, if it is in one piece.</summary>
        bool TrySlot(out Rectangle r)
        {
            r = Rectangle.Empty;
            if (show == MouseOnly || last.Percent == 0 || !TryBounds(tray, out r)) return false;
            if (show == NumberOnly) return true;
            Rectangle b;
            if (!second.Visible || !TryBounds(second, out b) || b.Size != r.Size || b.Top != r.Top || Math.Abs(b.Left - r.Left) != r.Width) return false;
            r = Rectangle.Union(r, b);
            return true;
        }

        bool IsLow { get { return last.Percent > 0 && !last.Charging && last.Percent <= (lowAt > 0 ? lowAt : 10); } }

        void Render()
        {
            bool low = IsLow;
            DrawIcons(low);
            Arrange();
            poll.Interval = last.Charging && last.State == MouseState.Ok ? ChargingPollMs : PollMs;

            string left = last.State == MouseState.Ok ? estimator.Describe(last) : null;
            flyout.Theme = theme;
            flyout.Reading = last;
            flyout.Low = low;
            flyout.Shape = Shape.Pick(shapeName, last.Name);
            flyout.Updated = updated;
            flyout.Detail = left ?? (last.State == MouseState.Ok ? "Fully charged" : "");
            flyout.Invalidate();

            string tip = last.Name ?? "No wireless mouse found";
            if (last.Percent > 0) tip += ": " + last.Percent + "%";
            if (last.Name != null && last.State != MouseState.Ok || last.Charging) tip += " (" + flyout.Status.ToLowerInvariant() + ")";
            if (left != null) tip += "\n" + left;
            tray.Text = second.Text = tip.Length > 63 ? tip.Substring(0, 62) + "…" : tip;

            label.Set(theme, last, show == Both ? flyout.Shape : null, low, tip);
            PlaceLabel();
            track.Enabled = show != MouseOnly;
        }

        void LoadHistory()
        {
            last.Percent = Settings.GetInt("LastPercent", 0);
            last.Name = Settings.Get("LastName") as string;
            estimator.Name = last.Name;
            estimator.Hz = Settings.GetInt("Hz", 0);
            estimator.Drain = new Pace(Estimator.TypicalHours(last.Name, estimator.Hz) / 100);
            estimator.Drain.Load(Settings.Get("Drain") as string);
            estimator.Charge.Load(Settings.Get("Charge") as string);
        }

        void SaveHistory(Reading r)
        {
            if (r.Percent == last.Percent && r.Name == last.Name && updated - saved < TimeSpan.FromMinutes(10)) return;
            saved = updated;
            Settings.Set("Hz", estimator.Hz);
            Settings.Set("Drain", estimator.Drain.Save());
            Settings.Set("Charge", estimator.Charge.Save());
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

        /// <summary>The second icon starts out where the first is, instead of behind the ^ arrow.</summary>
        void PinSecondOnce()
        {
            if (Settings.GetInt("SecondPinnedOnce", 0) != 0 || Settings.Pinned != true) return;
            Settings.Pinned = true;
            Settings.Set("SecondPinnedOnce", 1);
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
            AddChoice(style, "Percentage beside mouse", delegate { return show == Both; }, delegate { SetStyle(shapeName, show == Both ? MouseOnly : Both); });
            AddChoice(style, "Percentage only", delegate { return show == NumberOnly; }, delegate { SetStyle(shapeName, NumberOnly); });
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
            ToolStripMenuItem item = AddChoice(parent, text, delegate { return show != NumberOnly && shapeName == name; }, delegate { SetStyle(name, show == Both ? Both : MouseOnly); });
            parent.DropDownOpening += delegate
            {
                Image old = item.Image; // redrawn each time: exactly what the taskbar would show right now
                item.Image = Glyph.Mouse(Shape.Pick(name, last.Name), theme, last, SystemInformation.SmallIconSize.Width, IsLow, ShowsBoth);
                if (old != null) old.Dispose();
            };
        }

        ToolStripMenuItem AddChoice(ToolStripMenuItem parent, string text, Func<bool> selected, EventHandler click)
        {
            var item = new ToolStripMenuItem(text) { ImageScaling = ToolStripItemImageScaling.None };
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

        void SetStyle(string shape, int what)
        {
            shapeName = shape;
            show = what;
            Settings.Set("Shape", shape);
            Settings.Set("ShowNumber", what);
            Render();
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            SystemEvents.PowerModeChanged -= OnPowerChanged;
            track.Stop();
            label.Dispose();
            tray.Visible = second.Visible = false; // otherwise a ghost icon lingers
            tray.Dispose();
            second.Dispose();
            menu.Dispose();
            if (iconHandle != IntPtr.Zero) Native.DestroyIcon(iconHandle);
            if (secondHandle != IntPtr.Zero) Native.DestroyIcon(secondHandle);
            base.ExitThreadCore();
        }
    }
}
