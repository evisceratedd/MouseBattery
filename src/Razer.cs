using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MouseBattery
{
    enum MouseState { NotFound, Asleep, Ok }

    sealed class Reading
    {
        public MouseState State;
        public int Percent;
        public bool Charging;
        public string Name;
        public int Hz; // polling rate, 0 if unknown
    }

    /// <summary>Razer's 90-byte report, preceded by the HID report ID (always 0).</summary>
    static class RazerProtocol
    {
        public const int Length = 91;
        public const byte Battery = 0x80, Charging = 0x84, PollingRate = 0xC0;

        public enum Reply { Busy, Ok, NoAnswer, Unsupported, NotOurs }

        static byte ClassOf(byte command) { return (byte)(command == PollingRate ? 0 : 7); }

        public static byte[] Request(byte transaction, byte command)
        {
            var r = new byte[Length];
            r[2] = transaction;
            r[6] = (byte)(command == PollingRate ? 1 : 2); // argument size
            r[7] = ClassOf(command);
            r[8] = command;
            r[89] = Checksum(r);
            return r;
        }

        public static byte Checksum(byte[] r)
        {
            byte x = 0;
            for (int i = 3; i < 89; i++) x ^= r[i];
            return x;
        }

        /// <summary>Other Razer software shares this channel, so check that the reply is to our question.</summary>
        public static Reply Parse(byte[] r, byte transaction, byte command, out byte value)
        {
            value = 0;
            if (r[2] != transaction || r[7] != ClassOf(command) || r[8] != command) return Reply.NotOurs;
            switch (r[1])
            {
                case 0:
                case 1: return Reply.Busy;
                case 2:
                    if (r[89] != Checksum(r)) return Reply.NotOurs;
                    value = r[10];
                    return Reply.Ok;
                case 4: return Reply.NoAnswer;
                default: return Reply.Unsupported;
            }
        }

        /// <summary>1 means 8000 Hz, 8 means 1000 Hz, 64 means 125 Hz.</summary>
        public static int ToHz(byte raw) { return raw == 0 || raw > 64 || (raw & (raw - 1)) != 0 ? 0 : 8000 / raw; }

        public static int ToPercent(byte raw) { return (int)Math.Round(raw * 100 / 255.0); }
    }

    /// <summary>Reads the battery straight from the mouse. Call from one background thread at a time.</summary>
    sealed class RazerReader
    {
        // Which ID a mouse answers to depends on its generation.
        static readonly byte[] Transactions = { 0x1F, 0x3F, 0xFF };
        readonly Dictionary<string, byte> known = new Dictionary<string, byte>();

        public Reading Read()
        {
            Reading best = new Reading { State = MouseState.NotFound };
            foreach (string path in Native.HidPaths())
            {
                if (path.IndexOf("vid_1532", StringComparison.OrdinalIgnoreCase) < 0) continue;
                // No access rights requested: Windows owns the mouse input, but still allows feature reports.
                using (SafeFileHandle h = Native.CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid || !Native.IsMouseControl(h)) continue;
                    Reading r = ReadDevice(h, path);
                    if (r == null) continue;
                    if (MouseReader.Better(r, best)) best = r;
                }
            }
            return best;
        }

        Reading ReadDevice(SafeFileHandle h, string path)
        {
            var result = new Reading { State = MouseState.Asleep, Name = MouseReader.FullName(Native.ProductName(h), "Razer") };
            byte cached;
            bool haveCached = known.TryGetValue(path, out cached);
            bool allUnsupported = true;
            foreach (byte t in haveCached ? new[] { cached } : Transactions)
            {
                byte raw, charging, rate;
                RazerProtocol.Reply reply = Query(h, t, RazerProtocol.Battery, out raw);
                if (reply != RazerProtocol.Reply.Unsupported) allUnsupported = false;
                if (reply != RazerProtocol.Reply.Ok) continue;
                known[path] = t;
                if (raw == 0) return result; // receivers report 0 while the mouse is off
                result.State = MouseState.Ok;
                result.Percent = RazerProtocol.ToPercent(raw);
                result.Charging = Query(h, t, RazerProtocol.Charging, out charging) == RazerProtocol.Reply.Ok && charging != 0;
                if (!result.Charging && Query(h, t, RazerProtocol.PollingRate, out rate) == RazerProtocol.Reply.Ok) result.Hz = RazerProtocol.ToHz(rate);
                return result;
            }
            return allUnsupported ? null : result; // null: a wired mouse with no battery
        }

        static RazerProtocol.Reply Query(SafeFileHandle h, byte transaction, byte command, out byte value)
        {
            value = 0;
            var reply = RazerProtocol.Reply.NoAnswer;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                byte[] request = RazerProtocol.Request(transaction, command);
                if (!Native.HidD_SetFeature(h, request, request.Length)) { Thread.Sleep(50); continue; }
                for (int wait = 0; wait < 8; wait++)
                {
                    Thread.Sleep(30);
                    var answer = new byte[RazerProtocol.Length];
                    if (!Native.HidD_GetFeature(h, answer, answer.Length)) break;
                    reply = RazerProtocol.Parse(answer, transaction, command, out value);
                    if (reply == RazerProtocol.Reply.Ok || reply == RazerProtocol.Reply.Unsupported) return reply;
                    if (reply != RazerProtocol.Reply.Busy) break;
                }
            }
            return reply;
        }
    }

    static class Native
    {
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, byte[] caps);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder b, int bytes);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int n, ref Guid g, string id, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid g, string id, char[] b, int n, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);

        [StructLayout(LayoutKind.Sequential)] struct LastInput { public int Size; public uint Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);

        /// <summary>Time since the mouse or keyboard was last used.</summary>
        public static TimeSpan IdleTime
        {
            get
            {
                var i = new LastInput { Size = 8 };
                return GetLastInputInfo(ref i) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - i.Time)) : TimeSpan.Zero;
            }
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
        static readonly uint OwnProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        public static bool IsInFront()
        {
            uint process;
            GetWindowThreadProcessId(GetForegroundWindow(), out process);
            return process == OwnProcess;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr CreateIconFromResourceEx(byte[] data, int size, bool icon, int version, int width, int height, int flags);

        /// <summary>Bitmap.GetHicon would do, but it makes Windows draw everything see-through far too dark.</summary>
        public static IntPtr ToIcon(System.Drawing.Bitmap b)
        {
            using (var m = new System.IO.MemoryStream())
            {
                b.Save(m, System.Drawing.Imaging.ImageFormat.Png);
                IntPtr icon = CreateIconFromResourceEx(m.ToArray(), (int)m.Length, true, 0x30000, b.Width, b.Height, 0);
                return icon != IntPtr.Zero ? icon : b.GetHicon();
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct IconId { public int Size; public IntPtr Window; public uint Id; public Guid Guid; }
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IconId id, out Rect r);

        public static bool TrayIconBounds(IntPtr window, uint id, out System.Drawing.Rectangle bounds)
        {
            var n = new IconId { Window = window, Id = id };
            n.Size = Marshal.SizeOf(n);
            Rect r;
            bool ok = Shell_NotifyIconGetRect(ref n, out r) == 0;
            bounds = System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return ok;
        }

        public static string[] HidPaths()
        {
            Guid g;
            int n;
            HidD_GetHidGuid(out g);
            if (CM_Get_Device_Interface_List_SizeW(out n, ref g, null, 0) != 0 || n < 2) return new string[0];
            var b = new char[n];
            if (CM_Get_Device_Interface_ListW(ref g, null, b, n, 0) != 0) return new string[0];
            return new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>The HIDP_CAPS structure: usage, page, then input, output and feature report lengths.</summary>
        public static byte[] Caps(SafeFileHandle h)
        {
            IntPtr p;
            if (!HidD_GetPreparsedData(h, out p)) return null;
            var caps = new byte[64];
            HidP_GetCaps(p, caps);
            HidD_FreePreparsedData(p);
            return caps;
        }

        /// <summary>True for the mouse interface that carries Razer's control channel.</summary>
        public static bool IsMouseControl(SafeFileHandle h)
        {
            byte[] caps = Caps(h);
            return caps != null && BitConverter.ToUInt16(caps, 0) == 2 && BitConverter.ToUInt16(caps, 2) == 1
                && BitConverter.ToUInt16(caps, 8) == RazerProtocol.Length;
        }

        public static string ProductName(SafeFileHandle h)
        {
            var b = new StringBuilder(127);
            return HidD_GetProductString(h, b, 254) && b.Length > 0 ? b.ToString().Trim() : "";
        }

        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr h, int index, int value);

        /// <summary>Makes it a tool window. Otherwise Windows gives an open menu its own taskbar button, like an app.</summary>
        public static void HideFromTaskbar(IntPtr h) { SetWindowLongW(h, -20, GetWindowLongW(h, -20) | 0x80); }

        public static void RoundCorners(IntPtr h, bool small)
        {
            int v = small ? 3 : 2;
            try { DwmSetWindowAttribute(h, 33, ref v, 4); } catch (DllNotFoundException) { }
        }
    }
}
