using System;

namespace MouseBattery
{
    /// <summary>Estimates time left, or time until full, from the pace since the cable was last pulled or plugged in.</summary>
    sealed class Estimator
    {
        public DateTime Since;
        public int From; // percent at Since; 0 = no data yet
        public bool Charging;

        public void Update(DateTime now, int percent, bool charging)
        {
            bool wrongWay = charging ? percent < From : percent > From;
            if (From == 0 || charging != Charging || wrongWay || now < Since) { Since = now; From = percent; Charging = charging; }
        }

        public TimeSpan? Left(DateTime now, int percent)
        {
            int change = Math.Abs(percent - From), remaining = Charging ? 100 - percent : percent;
            TimeSpan elapsed = now - Since;
            // Too little to be honest about
            if (change < 3 || remaining == 0 || elapsed.TotalMinutes < (Charging ? 3 : 30)) return null;
            return TimeSpan.FromTicks(elapsed.Ticks / change * remaining);
        }

        public static string DescribeCharge(TimeSpan t)
        {
            int minutes = Math.Max(5, (int)Math.Round(t.TotalMinutes / 5) * 5);
            return minutes < 60 ? "Full in about " + minutes + " min"
                : "Full in about " + minutes / 60 + " h" + (minutes % 60 > 0 ? " " + minutes % 60 + " min" : "");
        }

        public static string Describe(TimeSpan t)
        {
            if (t.TotalHours >= 48) return "About " + Math.Round(t.TotalDays) + " days left";
            int hours = Math.Max(1, (int)Math.Round(t.TotalHours));
            return "About " + hours + (hours == 1 ? " hour left" : " hours left");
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
