using System;

namespace MouseBattery
{
    static class Tests
    {
        static int failed, passed;

        static void Is(object actual, object expected, string what)
        {
            if (Equals(actual, expected)) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + what + ": expected " + expected + ", got " + actual);
        }

        static byte[] Answer(byte status, byte value)
        {
            byte[] r = RazerProtocol.Request(0x1F, 0x80);
            r[1] = status; r[10] = value; r[89] = RazerProtocol.Checksum(r);
            return r;
        }

        static string Say(Level l) { return l == null ? "not ours" : l.Asleep ? "asleep" : l.Percent + (l.Charging ? " charging" : ""); }

        static byte[] Frame(int length, params byte[] start) { Array.Resize(ref start, length); return start; }

        static DateTime now;

        static Reading R(int percent, bool charging, int hz) { return new Reading { State = MouseState.Ok, Name = "Razer Viper V3 Pro", Percent = percent, Charging = charging, Hz = hz }; }

        static string See(Estimator e, int minutes, int percent, bool charging, int hz)
        {
            now = now.AddMinutes(minutes);
            e.Update(now, R(percent, charging, hz), true);
            return e.Describe(R(percent, charging, hz));
        }

        static void Use(Estimator e, int minutes, int from, int to)
        {
            for (int m = 2; m <= minutes; m += 2) See(e, 2, m < minutes ? from : to, false, 1000);
        }

        static string Ask(int vendor, int product, params byte[] reply)
        {
            foreach (Family f in Brands.All) if (f.Covers(vendor, product)) return Say(f.Questions[f.Questions.Length > 1 && vendor == 0x03F0 ? 1 : 0].Parse(Frame(65, reply)));
            return "unknown mouse";
        }

        // Frames marked * were captured from real mice by the projects named in the README.
        static void Brand()
        {
            Is(Ask(0x1038, 0x1838, 0xD2, 0x8F), "70 charging", "SteelSeries Aerox");
            Is(Ask(0x1038, 0x1838, 0xD2, 0), "asleep", "SteelSeries Aerox off");
            Is(Ask(0x1038, 0x1890, 0xD2, 0, 0x61), "97", "SteelSeries Aerox Gen 2 *");
            Is(Ask(0x1038, 0x1892, 0x92, 1, 0x64), "100 charging", "SteelSeries Aerox Gen 2 cable *");
            Is(Ask(0x0B05, 0x1AD0, 3, 0x12, 7, 0, 0, 0x35, 2, 0x14, 0xFD, 0x0E), "53", "ASUS Harpe II *");
            Is(Ask(0x0B05, 0x1A94, 0xFF, 0xAA), "asleep", "ASUS asleep");
            Is(Ask(0x0B05, 0x1949, 0x12, 7, 0, 0, 3), "75", "ASUS quarters");
            Is(Ask(0x1B1C, 0x1BDC, 1, 2, 0, 0xE8, 3), "100", "Corsair receiver *");
            Is(Ask(0x1B1C, 0x1BDC, 1, 2, 5), "asleep", "Corsair off");
            Is(Ask(0x1B1C, 0x1BDC, 0, 2, 0, 0xE8, 3), "not ours", "Corsair receiver talking about itself");
            Is(Ask(0x1B1C, 0x2B42, 1, 0, 1, 2, 0, 0xAC, 3), "94", "Corsair Sabre v3 *");
            Is(Ask(0x03F0, 0x0F98, 0x51, 2, 80, 1), "80 charging", "HyperX");
            Is(Ask(0x36A7, 0x1234, 0, 0xA1, 0, 2, 2, 0, 0x83, 1, 0x60), "96 charging", "WLmouse *");
            Is(Ask(0x258A, 0x2022, 0, 0xA4, 0, 2, 2, 0, 0x83), "asleep", "Glorious asleep");
            Is(Ask(0x3710, 0x5403, 0, 1, 8, 0x81, 1, 0, 0, 88), "88", "Pulsar Fusion *");
            Is(Ask(0x3057, 0x2001, 0x0E, 0xA5, 0x0B, 1, 1, 9), "45", "VAXEE");
            Is(BitConverter.ToString(Brands.PulsarFusionRequest(0x81), 63), "8A-00", "Pulsar checksum");

            Is(Compx.Request(4)[16], (byte)0x49, "Compx battery checksum");
            Is(Compx.Request(3)[16], (byte)0x4A, "Compx status checksum");
            Is(Say(Compx.Parse(Frame(17, 8, 4, 0, 0, 0, 0, 77, 1), 0x3554, 1)), "77 charging", "VXE");
            Is(Say(Compx.Parse(Frame(17, 9, 4, 0, 0, 0, 1, 0x88), 0x25A7, 1)), "80 charging", "Redragon receiver");
            Is(Say(Compx.Parse(Frame(17, 8, 4, 0, 0, 0, 0, 60, 0, 0x0F, 0x28), 0x3710, 0x5406)), "50", "Pulsar level from voltage");
            byte[] status = Compx.Request(3);
            Is(Compx.Status(status), false, "Compx mouse off");
            status[16]++;
            Is(Compx.Status(status), null, "Compx bad checksum");
            Is(Compx.Covers(0x3554, 0xFA09), false, "Compx keyboard left alone");

            Is(Say(Logitech.Unified(new byte[] { 58, 4, 0 })), "58", "Logitech");
            Is(Say(Logitech.Unified(new byte[] { 0, 4, 1 })), "50 charging", "Logitech, words only");
            Is(Say(Logitech.Voltage(new byte[] { 0x0F, 0x28, 0x80 })), "62 charging", "Logitech voltage");
            Is(Logitech.Reply(Frame(20, 0x11, 1, 0x8F, 0, 0x0B, 4), 1, 0, 0).Length, 0, "Logitech refusal");
            Is(Logitech.Reply(Frame(20, 0x11, 1, 0, 0x0A, 6), 1, 0, 0), null, "reply to Logitech's own app");

            HidCollection c = HidCollection.FromPath(@"\\?\hid#vid_1532&pid_00c1&mi_02&col01#8&1&0&0000#{0}");
            Is(c.Product + " " + c.Interface, "193 2", "device path");
            Is(Bluetooth.IsMouse("Input.Keyboard"), false, "Bluetooth keyboard");
            Is(Bluetooth.IsMouse("Input Input.Mouse"), true, "Bluetooth mouse");
            Is(MouseReader.Known(0x31E3, 0x1342) || MouseReader.Known(0x048D, 0x5702) || MouseReader.Known(0x3142, 0xA010), false, "unknown devices left alone");
            Is(MouseReader.FullName("Razer Viper V3 Pro", "Razer"), "Razer Viper V3 Pro", "brand not repeated");
        }

        /// <summary>How wide the mouse is drawn: columns with ink in the bottom quarter, below the bolt.</summary>
        static int Columns(Shape shape, int size, bool charging)
        {
            using (System.Drawing.Bitmap b = Glyph.Mouse(shape, new Theme(false), new Reading { State = MouseState.Ok, Percent = 50, Charging = charging }, size, false))
            {
                int n = 0;
                for (int x = 0; x < size; x++)
                    for (int y = size * 3 / 4; y < size; y++)
                        if (b.GetPixel(x, y).A > 0) { n++; break; }
                return n;
            }
        }

        static int Main()
        {
            byte v;
            foreach (int size in new[] { 16, 20, 24, 32 })
                foreach (int n in new[] { 1, 57, 88, 100 })
                    using (System.Drawing.Bitmap b = Digits.Draw(n, System.Drawing.Color.White, size))
                    {
                        int first = size, last = -1;
                        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (b.GetPixel(x, y).A > 0) { first = Math.Min(first, y); last = y; }
                        Is(last - first + 1 >= size * 3 / 4, true, "number " + n + " fills a " + size + " pixel icon");
                    }
            Is(RazerProtocol.Request(0x1F, 0x80)[89], (byte)(2 ^ 7 ^ 0x80), "request checksum");
            Is(RazerProtocol.Parse(Answer(2, 0x94), 0x1F, 0x80, out v), RazerProtocol.Reply.Ok, "good reply");
            Is(RazerProtocol.ToPercent(v), 58, "real Viper V3 Pro reading");
            Is(RazerProtocol.ToPercent(255), 100, "full");
            Is(RazerProtocol.Parse(Answer(1, 0), 0x1F, 0x80, out v), RazerProtocol.Reply.Busy, "busy");
            Is(RazerProtocol.Parse(Answer(4, 0), 0x1F, 0x80, out v), RazerProtocol.Reply.NoAnswer, "asleep");
            Is(RazerProtocol.Parse(Answer(5, 0), 0x1F, 0x80, out v), RazerProtocol.Reply.Unsupported, "unsupported");
            Is(RazerProtocol.Parse(Answer(2, 9), 0x1F, 0x84, out v), RazerProtocol.Reply.NotOurs, "reply to another command");
            byte[] bad = Answer(2, 9); bad[10] = 10;
            Is(RazerProtocol.Parse(bad, 0x1F, 0x80, out v), RazerProtocol.Reply.NotOurs, "corrupt reply");

            Is(RazerProtocol.ToHz(8), 1000, "1000 Hz");
            Is(RazerProtocol.ToHz(1), 8000, "8000 Hz");
            Is(RazerProtocol.ToHz(3), 0, "nonsense polling rate");
            Is(RazerProtocol.Request(0x1F, RazerProtocol.PollingRate)[7], (byte)0, "polling rate is another command class");

            now = new DateTime(2026, 1, 1);
            var e = new Estimator();
            Is(See(e, 0, 57, false, 1000), "About 54 hours of use left", "estimate from the first reading");
            Is(See(e, 0, 57, false, 8000), "About 10 hours of use left", "8000 Hz drains faster");
            See(e, 0, 80, false, 1000);
            for (int p = 80; p > 40; p--) Use(e, 30, p, p - 1); // really 2% per hour
            Is(Math.Abs(e.Drain.HoursPerPercent - 0.5) < 0.05, true, "within 10% after one cycle, from a guess that was twice too high");
            for (int cycle = 0; cycle < 3; cycle++)
            {
                now = now.AddHours(14);
                See(e, 0, 100, false, 1000);
                for (int p = 100; p > 40; p--) Use(e, 30, p, p - 1);
            }
            Is(See(e, 0, 40, false, 1000), "About 20 hours of use left", "learns the real pace");
            now = now.AddHours(14);
            Is(See(e, 0, 40, false, 1000), "About 20 hours of use left", "a night off changes nothing");
            now = now.AddHours(14);
            Is(See(e, 0, 34, false, 1000), "About 17 hours of use left", "drained elsewhere: pace kept");
            for (int i = 0; i < 100; i++) { now = now.AddMinutes(2); e.Update(now, R(34, false, 1000), false); }
            Is(See(e, 0, 34, false, 0), "About 17 hours of use left", "idle time and a missing polling rate change nothing");

            Is(See(e, 1, 34, true, 0), "Full in about 1 h 20 min", "charge estimate at once");
            for (int p = 34; p < 80; p++) See(e, 2, p + 1, true, 0); // really 2 min per 1%
            Is(See(e, 0, 80, true, 0), "Full in about 40 min", "learns the charging pace");
            Is(See(e, 0, 100, true, 0), null, "full");
            Is(See(e, 1, 100, false, 1000), "About 50 hours of use left", "pace survives a charge");

            var again = new Pace(5);
            again.Load(e.Drain.Save());
            Is(again.HoursPerPercent, e.Drain.HoursPerPercent, "pace survives a restart");
            foreach (string junk in new[] { null, "", "x y", "NaN 3", "-1 3", "1 0" }) again.Load(junk);
            Is(again.HoursPerPercent, e.Drain.HoursPerPercent, "junk settings ignored");

            Is(Estimator.DescribeUse(0.3), "Under 1 hour of use left", "nearly empty");
            Is(Estimator.DescribeUse(1.2), "About 1 hour of use left", "one hour");
            Is(Estimator.DescribeCharge(TimeSpan.FromMinutes(33)), "Full in about 35 min", "charge minutes");
            Is(Estimator.DescribeCharge(TimeSpan.FromMinutes(76)), "Full in about 1 h 15 min", "charge hours");

            Is(Shape.Pick("", "Razer Viper V3 Pro").Name, "Razer Viper V4/V3 Pro", "automatic shape");
            Is(Shape.Pick("", "Razer Viper V4 Pro").Name, "Razer Viper V4/V3 Pro", "Viper V4 shape");
            Is(Shape.Pick("", "Logitech PRO X3 SUPERSTRIKE").Name, "Logitech G Pro X Superstrike/Superlight", "Superstrike shape");
            Is(Shape.Pick("Razer Viper V3 Pro", "Logitech MX Master 4").Name, "Razer Viper V4/V3 Pro", "choice saved under the old name");
            Is(Shape.Pick("", "Razer Cobra Pro").Name, "Classic", "unknown mouse");
            Is(Shape.Pick("Logitech MX Master", "Razer Viper V3 Pro").Name, "Logitech MX Master 4/3S", "chosen shape wins");

            Is(Shape.Pick("", "Logitech PRO X SUPERLIGHT 2").Name, "Logitech G Pro X Superstrike/Superlight", "Superlight shape");
            Is(Shape.Pick("", "Logitech Wireless Mouse MX Master 3").Name, "Logitech MX Master 4/3S", "MX Master shape");
            Is(Shape.Pick("Razer Basilisk", "").Name, "Razer Basilisk V4/V3 Pro", "setting saved by an older version");

            foreach (int size in new[] { 16, 20, 24, 32 })
                foreach (Shape s in new System.Collections.Generic.List<Shape>(Shape.All) { null })
                    using (var b = Label.Draw(new Theme(false), new Reading { Percent = 100, Charging = true }, s, false, new System.Drawing.Size((s == null ? 2 : 4) * size, 3 * size), size, false))
                    {
                        bool clear = true;
                        for (int y = 0; y < b.Height; y++) clear &= b.GetPixel(0, y).A <= 1 && b.GetPixel(b.Width - 1, y).A <= 1;
                        Is(clear, true, (s == null ? "nothing" : s.Name) + " with 100% fits at " + size + " px");
                    }
            Brand();

            foreach (Shape s in Shape.All)
                foreach (int size in new[] { 16, 20, 24, 32 })
                    Is(Columns(s, size, true), Columns(s, size, false), s.Name + " keeps its size while charging at " + size + " px");

            var a = new AlertGate();
            Is(a.Check(21, false, 20), Alert.None, "above threshold");
            Is(a.Check(20, false, 20), Alert.Low, "at threshold");
            Is(a.Check(19, false, 20), Alert.None, "only once");
            Is(a.Check(22, false, 20), Alert.None, "wobble");
            Is(a.Check(20, false, 20), Alert.None, "wobble does not re-alert");
            Is(a.Check(25, true, 20), Alert.None, "charging");
            Is(a.Check(20, false, 20), Alert.Low, "alerts again after a charge");
            Is(a.Check(5, false, 0), Alert.None, "off");
            Is(a.Check(100, true, 20), Alert.Charged, "charged");
            Is(a.Check(100, true, 20), Alert.None, "charged only once");

            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed;
        }
    }
}
