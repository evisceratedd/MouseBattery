using System;
using System.Globalization;

namespace MouseBattery
{
    /// <summary>Hours it takes to gain or lose 1%. Starts from a typical figure and moves to what is measured.</summary>
    sealed class Pace
    {
        const double Trust = 3, Memory = 20; // in percent: how much the starting figure counts, and how much history is kept
        double hours, percent;

        public Pace(double hoursPerPercent) { percent = Trust; hours = Trust * hoursPerPercent; }

        public double HoursPerPercent { get { return hours / percent; } }

        public void Add(double time, int change)
        {
            hours += time;
            percent = Math.Max(1, percent + change);
            if (percent <= Memory) return;
            hours *= Memory / percent;
            percent = Memory;
        }

        public string Save() { return hours.ToString("R", CultureInfo.InvariantCulture) + " " + percent.ToString("R", CultureInfo.InvariantCulture); }

        public void Load(string saved)
        {
            string[] s = (saved ?? "").Split(' ');
            double h, p;
            if (s.Length != 2 || !double.TryParse(s[0], NumberStyles.Float, CultureInfo.InvariantCulture, out h)
                || !double.TryParse(s[1], NumberStyles.Float, CultureInfo.InvariantCulture, out p)) return;
            if (h > 0 && h < 10000 && p >= 1 && p <= Memory) { hours = h; percent = p; }
        }
    }

    /// <summary>
    /// Estimates hours of use left, or time until full. Only time with the mouse awake and in use counts,
    /// so nights and breaks don't distort it, and what it learned survives charging and restarts.
    /// </summary>
    sealed class Estimator
    {
        static readonly TimeSpan Gap = TimeSpan.FromMinutes(5); // longer between readings: the mouse or PC was asleep
        public Pace Drain = new Pace(TypicalHours(null, 0) / 100), Charge = new Pace(0.02);
        public string Name;
        public int Hz; // 0 = the mouse doesn't say

        DateTime seen;
        int percent;
        bool charging;

        /// <summary>Makers' battery life in hours of use; faster polling costs a lot (Razer's figures for the Viper V3 Pro).</summary>
        public static double TypicalHours(string name, int hz)
        {
            double hours = name != null && name.IndexOf("MX Master", StringComparison.OrdinalIgnoreCase) >= 0 ? 500 : 95;
            return hours * (hz >= 8000 ? 17 : hz >= 4000 ? 40 : hz >= 2000 ? 62 : 95) / 95;
        }

        public void Update(DateTime now, Reading r, bool inUse)
        {
            bool otherMouse = r.Name != Name, otherSpeed = r.Hz > 0 && r.Hz != Hz;
            if (otherMouse || otherSpeed)
            {
                Hz = r.Hz;
                Name = r.Name;
                Drain = new Pace(TypicalHours(Name, Hz) / 100);
                if (otherMouse) { Charge = new Pace(0.02); seen = DateTime.MinValue; }
            }
            if (seen != DateTime.MinValue && r.Charging == charging)
            {
                TimeSpan time = now - seen;
                bool followed = time >= TimeSpan.Zero && time <= Gap;
                int change = charging ? r.Percent - percent : percent - r.Percent;
                if (charging) { if (followed) Charge.Add(time.TotalHours, change); }
                // After a gap, 1% is most likely the end of the use before it; more was lost, or charged, elsewhere.
                else if (followed || Math.Abs(change) <= 1) Drain.Add(followed && inUse ? time.TotalHours : 0, change);
            }
            seen = now;
            percent = r.Percent;
            charging = r.Charging;
        }

        /// <summary>Null when full.</summary>
        public string Describe(Reading r)
        {
            if (!r.Charging) return DescribeUse(r.Percent * Drain.HoursPerPercent);
            return r.Percent >= 100 ? null : DescribeCharge(TimeSpan.FromHours((100 - r.Percent) * Charge.HoursPerPercent));
        }

        public static string DescribeCharge(TimeSpan t)
        {
            int minutes = Math.Max(5, (int)Math.Round(t.TotalMinutes / 5) * 5);
            return minutes < 60 ? "Full in about " + minutes + " min"
                : "Full in about " + minutes / 60 + " h" + (minutes % 60 > 0 ? " " + minutes % 60 + " min" : "");
        }

        public static string DescribeUse(double hours)
        {
            int h = (int)Math.Round(hours);
            return h < 1 ? "Under 1 hour of use left" : "About " + h + (h == 1 ? " hour" : " hours") + " of use left";
        }
    }

    enum Alert { None, Low, Charged }

    /// <summary>Fires each alert once, then waits until it makes sense again.</summary>
    sealed class AlertGate
    {
        bool lowSent, chargedSent;

        public void Reset() { lowSent = false; }

        public Alert Check(int percent, bool charging, int threshold)
        {
            if (charging || percent > threshold + 3) lowSent = false;
            if (!charging && percent < 95) chargedSent = false;

            if (!charging && threshold > 0 && percent <= threshold && !lowSent) { lowSent = true; return Alert.Low; }
            if (charging && percent >= 100 && !chargedSent) { chargedSent = true; return Alert.Charged; }
            return Alert.None;
        }
    }
}
