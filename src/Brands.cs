// Protocols ported from Battery Hub, Copyright (c) 2026 Battery Hub contributors, MIT license (see LICENSE).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace MouseBattery
{
    /// <summary>What a mouse said. A second question may only fill in Charging, so Percent can be missing.</summary>
    sealed class Level
    {
        public int Percent = -1;
        public bool Charging, Asleep;

        public static readonly Level Off = new Level { Asleep = true };

        public static Level Of(int percent, bool charging)
        {
            return percent < 0 || percent > 100 ? null : new Level { Percent = percent, Charging = charging };
        }

        /// <summary>For mice whose 0 means "not connected".</summary>
        public static Level OrOff(int percent, bool charging)
        {
            return percent == 0 ? Off : Of(percent, charging);
        }
    }

    /// <summary>One read-only question. Parse returns null for a frame that isn't the answer.</summary>
    sealed class Question
    {
        public byte[] Request;
        public Func<byte[], Level> Parse;
        public bool Feature; // asked and answered through feature reports
        public int Wait = 50, Tries = 6;
    }

    /// <summary>Mice that share a protocol. Only these exact IDs are ever written to.</summary>
    sealed class Family
    {
        public string Brand;
        public int Vendor;
        public int[] Products;               // null = every product of the vendor that has the channel
        public Func<HidCollection, bool> Channel;
        public Question[] Questions;

        public bool Covers(int vendor, int product) { return vendor == Vendor && (Products == null || Products.Contains(product)); }
    }

    /// <summary>
    /// The protocols, ported from Battery Hub (MIT) and rivalcfg; see README. To add a mouse, add its ID or a Family here.
    /// </summary>
    static class Brands
    {
        static byte[] B(params byte[] b) { return b; }
        static Func<HidCollection, bool> On(int page, int usage) { return c => c.Page == page && (usage == 0 || c.Usage == usage); }
        static Func<HidCollection, bool> OnInterface(int n) { return c => c.Interface == n || (n == 0 && c.Interface < 0); }
        static Question[] Ask(byte[] request, Func<byte[], Level> parse) { return new[] { new Question { Request = request, Parse = parse } }; }

        public static readonly Family[] All =
        {
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(3), Questions = Ask(B(0, 0xD2), Aerox(0xD2)),
                Products = new[] { 0x1838, 0x1878, 0x1852, 0x185C, 0x1860, 0x1858, 0x1874, 0x1840, 0x1848 } },
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(3), Questions = Ask(B(0, 0x92), Aerox(0x92)), // on the cable
                Products = new[] { 0x183A, 0x187A, 0x1854, 0x185E, 0x1862, 0x185A, 0x1876, 0x1842, 0x184A } },
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(3), Questions = Ask(B(0, 0xD2), AeroxGen2(0xD2)), Products = new[] { 0x1890 } },
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(3), Questions = Ask(B(0, 0x92), AeroxGen2(0x92)), Products = new[] { 0x1892 } },
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(3), Questions = Ask(B(0, 0xAA, 1), Rival), Products = new[] { 0x1830, 0x1872 } },
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(0), Questions = Ask(B(0, 0xAA, 1), Rival), Products = new[] { 0x1726, 0x172B } },
            new Family { Brand = "SteelSeries", Vendor = 0x1038, Channel = OnInterface(2), Products = new[] { 0x1880 },
                Questions = Ask(B(0, 0x92), f => f.Length < 3 || f[0] != 0x92 || f[2] == 0 ? null : Level.Of(f[2], false)) },

            new Family { Brand = "ASUS", Vendor = 0x0B05, Channel = OnInterface(0), Questions = Ask(B(0, 0x12, 7), Asus),
                Products = new[] { 0x1A1A, 0x1A18, 0x197F, 0x197D, 0x1A72, 0x1A70, 0x1B0C, 0x1B0A, 0x1A94, 0x1A92, 0x1B67, 0x1B63, 0x1C69, 0x1B16, 0x1C0C,
                    0x1D4C, 0x1A68, 0x1A66, 0x1979, 0x1977, 0x19F4, 0x1A8D, 0x1AF5, 0x1AF3, 0x1C57, 0x1C56 } },
            new Family { Brand = "ASUS", Vendor = 0x0B05, Channel = OnInterface(0), Questions = Ask(B(0, 0x12, 7), AsusQuarters), Products = new[] { 0x18E5, 0x18E3, 0x1949 } },
            new Family { Brand = "ASUS", Vendor = 0x0B05, Channel = OnInterface(2), Questions = Ask(B(0, 0x12, 7), Asus), Products = new[] { 0x1A24 } },
            new Family { Brand = "ASUS", Vendor = 0x0B05, Channel = OnInterface(3), Questions = Ask(B(0, 0x12, 7), Asus), Products = new[] { 0x1CD3, 0x1CD5 } },
            new Family { Brand = "ASUS", Vendor = 0x0B05, Channel = On(0xFF01, 0), Questions = Ask(B(3, 0x12, 7), Asus), Products = new[] { 0x1AD0 } },
            // The Omni receiver has one collection for the mouse and one for a keyboard.
            new Family { Brand = "ASUS", Vendor = 0x0B05, Channel = c => c.Path.IndexOf("mi_02&col03", StringComparison.OrdinalIgnoreCase) >= 0,
                Questions = Ask(B(3, 0x12, 7), Asus), Products = new[] { 0x1ACE } },

            new Family { Brand = "Corsair", Vendor = 0x1B1C, Channel = On(0xFF42, 1), Questions = Ask(B(0, 9, 2, 0x0F), Corsair(1)), // receivers
                Products = new[] { 0x1BDC, 0x1B7F, 0x1BA6, 0x1B81, 0x1B66, 0x1B65, 0x2B00, 0x1B94 } },
            new Family { Brand = "Corsair", Vendor = 0x1B1C, Channel = On(0xFF42, 1), Questions = Ask(B(0, 8, 2, 0x0F), Corsair(0)),
                Products = new[] { 0x1BB5, 0x1BD6, 0x1B80, 0x1B7E, 0x1B4C, 0x1B5E, 0x1BB8, 0x1BDB, 0x2B22, 0x1BF1, 0x2B08, 0x1BF2, 0x1BB2, 0x2B32, 0x2B2E, 0x1B98 } },
            new Family { Brand = "Corsair", Vendor = 0x1B1C, Channel = On(0xFF42, 1), Questions = Ask(B(0, 1, 1, 1, 2, 0x0F), CorsairV2(1)), Products = new[] { 0x2B42 } },
            new Family { Brand = "Corsair", Vendor = 0x1B1C, Channel = On(0xFF42, 1), Questions = Ask(B(0, 0, 1, 1, 2, 0x0F), CorsairV2(0)), Products = new[] { 0x2B43, 0x2B1C } },

            new Family { Brand = "HyperX", Vendor = 0x03F0, Channel = On(0xFF00, 1), Products = new[] { 0x0F98, 0x0D97, 0x0AB5 }, Questions = new[]
            {
                new Question { Request = B(0x52, 1), Parse = f => f.Length < 3 || f[0] != 0x53 || f[1] != 1 ? null : f[2] == 0 ? Level.Off : new Level() },
                new Question { Request = B(0x50, 2), Parse = f => f.Length < 4 || f[0] != 0x51 || f[1] != 2 || f[2] == 0 ? null : Level.Of(f[2], f[3] == 1) }
            } },
            new Family { Brand = "HyperX", Vendor = 0x0951, Channel = c => c.Page == 0xFF00 || c.Page == 0xFF13, Products = new[] { 0x16E1, 0x16E2 },
                Questions = Ask(B(0, 0x51), f => f.Length < 6 || f[0] != 0x51 || f[4] == 0 ? null : Level.Of(f[4], f[5] == 1)) },

            Sinowealth("Glorious", 0x258A, c => c.Page == 0xFFFF || c.Interface == 2, 0x2011, 0x2022, 0x2013, 0x2024, 0x2012, 0x2023, 0x2014, 0x2025, 0x201B, 0x2035,
                0x201C, 0x2036, 0x2019, 0x2033, 0x201A, 0x2034, 0x201D, 0x2039, 0x2018, 0x2031, 0x2015, 0x2027, 0x2017, 0x2029),
            Sinowealth("LAMZU", 0x373E, On(0xFFFF, 0)),
            Sinowealth("LAMZU", 0x37B0, On(0xFFFF, 0)),
            Sinowealth("WLmouse", 0x36A7, On(0xFFFF, 0)),

            new Family { Brand = "Pulsar", Vendor = 0x3710, Channel = OnInterface(3), Products = new[] { 0x5402, 0x5403, 0x5404, 0x3401, 0x3408, 0x3409, 0x3410 }, Questions = new[]
            {
                PulsarFusion(0x81, v => v == 0xFF ? Level.Off : v == 0 ? null : Level.Of(v, false)),
                PulsarFusion(0x83, v => new Level { Charging = v == 1 })
            } },
            new Family { Brand = "VAXEE", Vendor = 0x3057, Channel = On(0xFF05, 0), Products = new[] { 0x1001, 0x1002, 0x2001, 0x2002 }, Questions = new[]
            {
                Vaxee(0x0B, v => v == 0 ? null : Level.Of(v * 5, false)),
                Vaxee(0x10, v => new Level { Charging = v != 0 })
            } },
        };

        static Func<byte[], Level> Aerox(byte command)
        {
            return f =>
            {
                if (f.Length < 2 || f[0] != command) return null;
                int percent = ((f[1] & 0x7F) - 1) * 5;
                return percent < 0 || percent > 100 ? Level.Off : Level.Of(percent, (f[1] & 0x80) != 0);
            };
        }

        static Func<byte[], Level> AeroxGen2(byte command)
        {
            return f => f.Length < 3 || f[0] != command ? null : Level.OrOff(f[2], f[1] == 1);
        }

        static Level Rival(byte[] f) { return f.Length < 3 ? null : f[0] == 0 || f[0] > 100 ? Level.Off : Level.Of(f[0], f[2] != 0); }

        public static Level Asus(byte[] f)
        {
            int o = f.Length > 0 && f[0] == 3 ? 1 : 0; // some receivers number their reports
            if (f.Length < 10 + o) return null;
            if (f[o] == 0xFF && f[o + 1] == 0xAA) return Level.Off;
            if (f[o] != 0x12 || f[o + 1] != 7) return null;
            bool charging = f[o + 9] != 0;
            return f[o + 4] > 100 || (f[o + 4] == 0 && !charging) ? Level.Off : Level.Of(f[o + 4], charging);
        }

        static Level AsusQuarters(byte[] f)
        {
            Level l = Asus(f);
            return l == null || l.Asleep ? l : Level.Of(l.Percent * 25, l.Charging);
        }

        /// <summary>Tenths of a percent. The mouse doesn't say whether it is charging.</summary>
        static Level Tenths(byte low, byte high)
        {
            int tenths = low | high << 8;
            return tenths < 1 || tenths > 1000 ? null : Level.Of((tenths + 5) / 10, false);
        }

        public static Func<byte[], Level> Corsair(byte source)
        {
            return f => f.Length < 5 || f[0] != source || f[1] != 2 ? null : f[2] == 5 ? Level.Off : f[2] != 0 ? null : Tenths(f[3], f[4]);
        }

        static Func<byte[], Level> CorsairV2(byte endpoint)
        {
            return f => f.Length < 7 || f[0] != endpoint || f[2] != 1 || f[3] != 2 ? null : f[4] != 0 ? Level.Off : Tenths(f[5], f[6]);
        }

        static Family Sinowealth(string brand, int vendor, Func<HidCollection, bool> channel, params int[] products)
        {
            return new Family
            {
                Brand = brand, Vendor = vendor, Channel = c => channel(c) && c.FeatureLength == 65, Products = products.Length == 0 ? null : products,
                Questions = new[] { new Question { Feature = true, Request = B(0, 0, 0, 2, 2, 0, 0x83), Parse = SinowealthReply } }
            };
        }

        public static Level SinowealthReply(byte[] f)
        {
            if (f.Length < 9 || f[6] != 0x83) return null;
            return f[1] == 0xA4 ? Level.Off : f[1] != 0xA1 && f[1] != 0xA2 ? null : Level.Of(f[8], f[7] == 1);
        }

        public static byte[] PulsarFusionRequest(byte register)
        {
            var r = new byte[65];
            r[2] = 8; r[3] = register; r[4] = 1;
            int sum = 9 + register;
            r[63] = (byte)sum; r[64] = (byte)(sum >> 8);
            return r;
        }

        static Question PulsarFusion(byte register, Func<byte, Level> parse)
        {
            return new Question
            {
                Feature = true, Request = PulsarFusionRequest(register), Wait = 20, Tries = 40,
                Parse = f => f.Length < 8 || f[2] != 8 || f[3] != register ? null : f[1] == 5 ? Level.Off : f[1] != 1 ? null : parse(f[7])
            };
        }

        static Question Vaxee(byte command, Func<byte, Level> parse)
        {
            return new Question
            {
                Feature = true, Request = B(0x0E, 0xA5, command, 1, 1), Wait = 100, Tries = 3,
                Parse = f => f.Length < 6 || f[0] != 0x0E || f[1] != 0xA5 || f[2] != command ? null : parse(f[5])
            };
        }

        /// <summary>Null when no channel could be opened; Asleep when the mouse didn't answer.</summary>
        public static Level Read(Family family, IEnumerable<HidCollection> collections)
        {
            Level result = null;
            bool feature = family.Questions[0].Feature;
            foreach (HidCollection c in collections.Where(c => family.Channel(c) && (feature ? c.FeatureLength : c.OutputLength) > 0).OrderByDescending(c => c.Page >= 0xFF00))
                using (HidChannel channel = HidChannel.Open(c))
                {
                    if (channel == null) continue;
                    Level l = AskAll(channel, family.Questions);
                    if (l != null) return l;
                    result = Level.Off;
                }
            return result;
        }

        static Level AskAll(HidChannel channel, Question[] questions)
        {
            Level all = null;
            foreach (Question q in questions)
            {
                Level l = q.Feature ? AskFeature(channel, q) : channel.Ask(q.Request, q.Parse, 1000);
                if (l == null) { if (all == null) return null; continue; }
                if (l.Asleep) return l;
                all = all ?? new Level();
                if (l.Percent >= 0) all.Percent = l.Percent;
                all.Charging |= l.Charging;
            }
            return all.Percent < 0 ? null : all;
        }

        static Level AskFeature(HidChannel channel, Question q)
        {
            if (!channel.SetFeature(q.Request)) return null;
            for (int i = 0; i < q.Tries; i++)
            {
                Thread.Sleep(q.Wait);
                byte[] f = channel.GetFeature(q.Request[0]);
                Level l = f == null ? null : q.Parse(f);
                if (l != null) return l;
            }
            return null;
        }
    }

    /// <summary>
    /// The Compx chip inside mice from ATK, VXE, VGN, Pulsar, Scyrox, DAREU, Redragon and many smaller brands.
    /// </summary>
    static class Compx
    {
        static readonly int[] AnyProduct = { 0x3554, 0x373B, 0x25A7, 0x260D, 0x379A };
        static readonly string[] Exact =
        {
            "3710:5406", "3710:3414", "3710:3510", "3710:3527", "3710:5504", "3710:7507", "33E4:3854", "3367:1961", "14A5:C009", "14A5:C010", "35BB:D3FB",
            "391D:1005", "391D:1A05", "391D:101D", "391D:1A1A", "391D:1032", "391D:102D", "391D:1034", "391D:1A2F", "391D:1035", "391D:1A30",
            "391D:1036", "391D:1A31", "391D:1038", "391D:1A32", "391D:1039", "391D:1A33"
        };
        // Keyboards, and mice that use another protocol on the same IDs.
        static readonly string[] Not =
        {
            "3554:FA09", "3554:FA0A", "3554:FC0A", "373B:108C", "373B:108B", "373B:1179", "373B:11B5", "373B:1156", "373B:1147", "373B:1148", "373B:1196",
            "373B:11FF", "373B:1282", "373B:1283", "379A:0921", "379A:A006", "260D:0042", "260D:0037", "260D:1131", "25A7:2420"
        };
        static readonly string[] LevelFromVoltage = { "3554:F54C", "3554:F54F", "3554:F54D", "3554:F517", "3554:F5F4", "3554:F5F7", "3554:F515", "3554:F5F6" };
        static readonly int[] TenthsReceivers = { 0xFA3F, 0xFA07, 0xFA08, 0xFA4A };
        static readonly int[] Volts = { 3050, 3420, 3480, 3540, 3600, 3660, 3720, 3760, 3800, 3840, 3880, 3920, 3940, 3960, 3980, 4000, 4020, 4040, 4060, 4080, 4110 };

        static string Id(int vendor, int product) { return vendor.ToString("X4") + ":" + product.ToString("X4"); }

        public static bool Covers(int vendor, int product)
        {
            string id = Id(vendor, product);
            return Exact.Contains(id) || (AnyProduct.Contains(vendor) && !Not.Contains(id));
        }

        public static byte[] Request(byte command)
        {
            var r = new byte[17];
            r[0] = 8; r[1] = command;
            r[16] = (byte)(0x55 - 8 - command);
            return r;
        }

        public static Level Parse(byte[] f, int vendor, int product)
        {
            if (f.Length < 10 || f[1] != 4 || (f[0] != 8 && f[0] != 9)) return null;
            bool tenths = TenthsReceivers.Contains(product);
            int percent = f[6];
            bool charging = f[7] == 1 || (vendor == 0x260D && f[7] == 2);
            if (f[0] == 9)
            {
                percent &= 0x7F;
                charging = f[7] != 0 || (f[6] & 0x80) != 0;
                tenths |= f[5] == 1 || f[4] == 0x0A;
            }
            if (tenths && percent <= 10) percent *= 10;
            if (percent < 1 || percent > 100) return null;
            charging &= percent < 100;
            if (f[0] == 8 && (vendor == 0x3710 || LevelFromVoltage.Contains(Id(vendor, product)))) percent = FromVoltage(f[8] << 8 | f[9], charging) ?? percent;
            return Level.Of(percent, charging);
        }

        /// <summary>Pulsar's own table: 5% per step, straight between steps.</summary>
        static int? FromVoltage(int mv, bool charging)
        {
            if (mv < Volts[0]) return null;
            for (int i = 1; i < Volts.Length; i++)
                if (mv < Volts[i]) return Math.Max(1, (int)Math.Round(5 * (i - 1) + 5.0 * (mv - Volts[i - 1]) / (Volts[i] - Volts[i - 1])));
            return charging ? 99 : 100;
        }

        /// <summary>False when the receiver says the mouse is off, null when this isn't a status reply.</summary>
        public static bool? Status(byte[] f)
        {
            if (f.Length < 17 || (f[0] != 8 && f[0] != 9) || f[1] != 3 || f[6] > 1) return null;
            byte sum = 0;
            for (int i = 0; i < 16; i++) sum += f[i];
            return (byte)(0x55 - sum) == f[16] ? f[6] == 1 : (bool?)null;
        }

        public static Level Read(List<HidCollection> all)
        {
            HidCollection command = all.FirstOrDefault(c => c.Page == 0xFF02 && c.Usage == 2);
            if (command == null || Math.Max(command.OutputLength, command.FeatureLength) < 17) return null;
            // Some receivers answer on a collection of their own, and some only through feature reports.
            HidCollection answers = command.InputLength > 0 ? command : all.FirstOrDefault(c => c.Page == 0xFF01 && c.InputLength > 0);
            string exact = Id(command.Vendor, command.Product);
            if (answers == null && !Exact.Contains(exact) && command.Vendor != 0x3554 && !all.Any(c => c.Page == 0xFF04 && c.Usage == 2)) return null;

            using (HidChannel to = HidChannel.Open(command))
            using (HidChannel from = answers == null || answers == command ? null : HidChannel.Open(answers))
            {
                if (to == null) return null;
                HidChannel listen = answers == command ? to : from;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int off = 0;
                while (clock.ElapsedMilliseconds < 2500) // this chip often ignores a question, so repeat it
                {
                    foreach (byte question in new byte[] { 3, 4 })
                    {
                        byte[] request = Request(question);
                        if (command.OutputLength > 0 ? !to.Write(request) : !to.SetFeature(request)) return Level.Off;
                        Func<byte[], Level> parse = f =>
                        {
                            if (question == 3 && Status(f) == false) { off++; return Level.Off; }
                            if (question == 3 && Status(f) == true) { off = 0; return new Level(); }
                            return Parse(f, command.Vendor, command.Product);
                        };
                        Level l;
                        if (listen != null) l = listen.Listen(parse, 400);
                        else
                        {
                            Thread.Sleep(150);
                            byte[] f = to.GetFeature(8);
                            l = f == null || f.Take(17).SequenceEqual(request) ? null : parse(f);
                        }
                        if (l != null && l.Percent >= 0) return l;
                        if (off >= 2) return Level.Off; // once can be the mouse just waking
                        if (l == Level.Off) break;
                    }
                }
                return Level.Off;
            }
        }
    }

    /// <summary>Logitech's HID++ 2.0, used by its wireless mice since about 2011, on a receiver or cable.</summary>
    sealed class Logitech
    {
        public const int Vendor = 0x046D;
        const byte Software = 0x0B; // tags our questions, so replies to Logitech's own app aren't taken for ours
        static readonly int[,] Cell = { { 4190, 100 }, { 4060, 90 }, { 3980, 80 }, { 3920, 70 }, { 3870, 60 }, { 3830, 50 }, { 3790, 40 }, { 3760, 30 }, { 3730, 20 }, { 3690, 10 }, { 3500, 0 } };

        sealed class Route { public byte Slot, Index, Function; public Func<byte[], Level> Parse; public string Name; }
        readonly Dictionary<string, Route> routes = new Dictionary<string, Route>();

        public static byte[] Request(byte slot, byte index, byte function, params byte[] arguments)
        {
            var r = new byte[20];
            r[0] = 0x11; r[1] = slot; r[2] = index; r[3] = (byte)(function << 4 | Software);
            arguments.CopyTo(r, 4);
            return r;
        }

        /// <summary>The reply's arguments, empty if the device refused, or null if the frame isn't our reply.</summary>
        public static byte[] Reply(byte[] f, byte slot, byte index, byte function)
        {
            byte tag = (byte)(function << 4 | Software);
            if (f.Length < 7 || f[1] != slot) return null;
            if ((f[2] == 0xFF || f[2] == 0x8F) && f[3] == index && f[4] == tag) return new byte[0];
            return f[2] == index && f[3] == tag ? f.Skip(4).ToArray() : null;
        }

        public static Level Unified(byte[] p)
        {
            int percent = p[0] > 0 ? p[0] : (p[1] & 8) != 0 ? 100 : (p[1] & 4) != 0 ? 50 : (p[1] & 2) != 0 ? 20 : (p[1] & 1) != 0 ? 5 : 0;
            return p[2] == 3 ? Level.Of(100, true) : Level.OrOff(percent, p[2] == 1 || p[2] == 2);
        }

        static Level Status(byte[] p)
        {
            return p[2] == 3 ? Level.Of(100, true) : Level.OrOff(p[0], p[2] == 1 || p[2] == 2 || p[2] == 4);
        }

        public static Level Voltage(byte[] p)
        {
            int mv = p[0] << 8 | p[1], percent = mv >= Cell[0, 0] ? 100 : 0;
            bool charging = (p[2] & 0x80) != 0 && (p[2] & 7) < 2;
            if (mv == 0) return Level.Off;
            for (int i = 1; i < Cell.GetLength(0) && mv < Cell[0, 0]; i++)
                if (mv >= Cell[i, 0]) { percent = Cell[i, 1] + (mv - Cell[i, 0]) * (Cell[i - 1, 1] - Cell[i, 1]) / (Cell[i - 1, 0] - Cell[i, 0]); break; }
            return Level.Of(charging && (p[2] & 7) == 1 ? 100 : percent, charging);
        }

        static byte[] Call(HidChannel c, byte slot, byte index, byte function, params byte[] arguments)
        {
            return c.Ask(Request(slot, index, function, arguments), f => Reply(f, slot, index, function), 400);
        }

        /// <summary>Null when nothing on this receiver or cable is a mouse with a battery.</summary>
        public Level Read(List<HidCollection> all, out string name)
        {
            name = null;
            HidCollection control = all.FirstOrDefault(c => c.Page == 0xFF00 && c.Usage == 2) ?? all.FirstOrDefault(c => c.Page == 0xFF43 && (c.Usage == 0x202 || c.Usage == 0x302));
            if (control == null || control.OutputLength < 20) return null;
            using (HidChannel c = HidChannel.Open(control))
            {
                if (c == null) return null;
                Route known;
                if (routes.TryGetValue(control.Path, out known))
                {
                    name = known.Name;
                    byte[] p = Call(c, known.Slot, known.Index, known.Function);
                    if (p != null && p.Length >= 3) return known.Parse(p);
                    if (p == null) return Level.Off;
                    routes.Remove(control.Path); // refused: another device took this slot
                    name = null;
                }
                bool receiver = control.Name.IndexOf("receiver", StringComparison.OrdinalIgnoreCase) >= 0, silent = false;
                foreach (byte slot in receiver ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF, 1 })
                {
                    byte[] type = Feature(c, slot, 5);
                    if (type == null || type.Length == 0) { silent |= type == null; continue; }
                    if (type[0] != 0)
                    {
                        byte[] kind = Call(c, slot, type[0], 2);
                        if (kind == null || kind.Length == 0 || kind[0] < 3 || kind[0] > 5) continue; // 3 mouse, 4 touchpad, 5 trackball
                    }
                    Route r = Find(c, slot);
                    if (r == null) continue;
                    if (type[0] != 0) r.Name = Name(c, slot, type[0]);
                    byte[] p = Call(c, slot, r.Index, r.Function);
                    if (p == null || p.Length < 3) { silent = true; continue; }
                    routes[control.Path] = r;
                    name = r.Name;
                    return r.Parse(p);
                }
                return receiver && silent ? Level.Off : null;
            }
        }

        /// <summary>First byte: where the device keeps this feature, 0 = it doesn't have it.</summary>
        static byte[] Feature(HidChannel c, byte slot, int feature) { return Call(c, slot, 0, 0, (byte)(feature >> 8), (byte)feature); }

        static Route Find(HidChannel c, byte slot)
        {
            var kinds = new[] { new { Id = 0x1004, Function = (byte)1, Parse = (Func<byte[], Level>)Unified }, new { Id = 0x1000, Function = (byte)0, Parse = (Func<byte[], Level>)Status },
                new { Id = 0x1001, Function = (byte)0, Parse = (Func<byte[], Level>)Voltage } };
            foreach (var k in kinds)
            {
                byte[] f = Feature(c, slot, k.Id);
                if (f == null) return null;
                if (f.Length > 0 && f[0] != 0) return new Route { Slot = slot, Index = f[0], Function = k.Function, Parse = k.Parse };
            }
            return null;
        }

        static string Name(HidChannel c, byte slot, byte index)
        {
            byte[] length = Call(c, slot, index, 0);
            if (length == null || length.Length == 0) return null;
            var name = new StringBuilder();
            while (name.Length < length[0])
            {
                byte[] part = Call(c, slot, index, 1, (byte)name.Length);
                if (part == null || part.Length == 0) return null;
                name.Append(Encoding.ASCII.GetString(part, 0, Math.Min(part.Length, length[0] - name.Length)));
            }
            string s = name.ToString().Trim('\0', ' ');
            return s.Length == 0 ? null : s.StartsWith("Logi", StringComparison.OrdinalIgnoreCase) ? s : "Logitech " + s;
        }
    }

    /// <summary>Finds the mouse, whatever its brand. Call from one background thread at a time.</summary>
    sealed class MouseReader
    {
        readonly RazerReader razer = new RazerReader();
        readonly Logitech logitech = new Logitech();

        public Reading Read()
        {
            Reading best = razer.Read();
            foreach (Reading r in Others()) if (Better(r, best)) best = r;
            foreach (Reading r in Bluetooth.Read()) if (Better(r, best)) best = r;
            return best;
        }

        /// <summary>An awake mouse beats a sleeping one. With both cable and receiver plugged in, the charging one is the live one.</summary>
        public static bool Better(Reading r, Reading best)
        {
            return r.State > best.State || (r.State == best.State && r.Charging && !best.Charging);
        }

        public static bool Known(int vendor, int product)
        {
            return vendor == Logitech.Vendor || Compx.Covers(vendor, product) || Brands.All.Any(f => f.Covers(vendor, product));
        }

        IEnumerable<Reading> Others()
        {
            var devices = Native.HidPaths().Select(HidCollection.FromPath).Where(c => c != null && Known(c.Vendor, c.Product)).GroupBy(c => c.Vendor << 16 | c.Product);
            foreach (var device in devices)
            {
                List<HidCollection> all = device.Where(c => c.Describe()).ToList();
                if (!all.Any(c => c.Page == 1 && c.Usage == 2)) continue; // no mouse in there
                HidCollection first = all[0];
                string name = null, brand = null;
                Level l;
                Family family = Brands.All.FirstOrDefault(f => f.Covers(first.Vendor, first.Product));
                if (first.Vendor == Logitech.Vendor) { l = logitech.Read(all, out name); brand = "Logitech"; }
                else if (family != null) { l = Brands.Read(family, all); brand = family.Brand; }
                else l = Compx.Read(all);
                if (l == null) continue;
                yield return new Reading { State = l.Asleep ? MouseState.Asleep : MouseState.Ok, Percent = Math.Max(0, l.Percent), Charging = l.Charging, Name = name ?? FullName(first.Name, brand) };
            }
        }

        public static string FullName(string product, string brand)
        {
            if (string.IsNullOrEmpty(product)) return (brand ?? "Wireless") + " mouse";
            return brand == null || product.IndexOf(brand, StringComparison.OrdinalIgnoreCase) >= 0 ? product : brand + " " + product;
        }
    }
}
