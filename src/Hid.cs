using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MouseBattery
{
    /// <summary>One HID collection: the unit Windows lets a program open. A mouse usually has several.</summary>
    sealed class HidCollection
    {
        public string Path, Name;
        public int Vendor, Product, Interface = -1;
        public int Page, Usage, InputLength, OutputLength, FeatureLength;

        static readonly Regex Ids = new Regex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})(?:&mi_([0-9a-f]{2}))?", RegexOptions.IgnoreCase);

        /// <summary>Fills in the IDs from the path, without touching the device.</summary>
        public static HidCollection FromPath(string path)
        {
            Match m = Ids.Match(path);
            if (!m.Success) return null;
            var c = new HidCollection { Path = path, Vendor = Convert.ToInt32(m.Groups[1].Value, 16), Product = Convert.ToInt32(m.Groups[2].Value, 16) };
            if (m.Groups[3].Success) c.Interface = Convert.ToInt32(m.Groups[3].Value, 16);
            return c;
        }

        /// <summary>Asks Windows what the collection is for. Nothing is sent to the device's control channel.</summary>
        public bool Describe()
        {
            using (SafeFileHandle h = Native.CreateFileW(Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                byte[] caps = h.IsInvalid ? null : Native.Caps(h);
                if (caps == null) return false;
                Usage = BitConverter.ToUInt16(caps, 0);
                Page = BitConverter.ToUInt16(caps, 2);
                InputLength = BitConverter.ToUInt16(caps, 4);
                OutputLength = BitConverter.ToUInt16(caps, 6);
                FeatureLength = BitConverter.ToUInt16(caps, 8);
                Name = Native.ProductName(h);
                return true;
            }
        }
    }

    /// <summary>An open collection, with reads that give up after a while.</summary>
    sealed class HidChannel : IDisposable
    {
        readonly SafeFileHandle handle;
        readonly HidCollection info;

        HidChannel(SafeFileHandle handle, HidCollection info) { this.handle = handle; this.info = info; }

        /// <summary>Null when another program holds the collection, or Windows does.</summary>
        public static HidChannel Open(HidCollection c)
        {
            SafeFileHandle h = CreateFileW(c.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); // read, write; overlapped
            if (!h.IsInvalid) return new HidChannel(h, c);
            h.Dispose();
            return null;
        }

        public void Dispose() { handle.Dispose(); }

        /// <summary>report[0] is the report ID, 0 when the device doesn't number its reports.</summary>
        public bool Write(byte[] report)
        {
            return info.OutputLength > 0 && Transfer(Sized(report, info.OutputLength), true, 500) > 0;
        }

        /// <summary>The next report, or null. An ID of 0 is left out, so byte 0 is always the first that means something.</summary>
        public byte[] Read(int timeout)
        {
            if (info.InputLength == 0) return null;
            var b = new byte[info.InputLength];
            int n = Transfer(b, false, timeout);
            if (n <= 0) return null;
            int skip = b[0] == 0 ? 1 : 0;
            var r = new byte[n - skip];
            Array.Copy(b, skip, r, 0, r.Length);
            return r;
        }

        public bool SetFeature(byte[] report)
        {
            byte[] b = Sized(report, info.FeatureLength);
            return info.FeatureLength > 0 && Native.HidD_SetFeature(handle, b, b.Length);
        }

        public byte[] GetFeature(byte id)
        {
            if (info.FeatureLength == 0) return null;
            var b = new byte[info.FeatureLength];
            b[0] = id;
            return Native.HidD_GetFeature(handle, b, b.Length) ? b : null;
        }

        /// <summary>Sends a request and returns the first reply that parse recognises. Other programs share the channel.</summary>
        public T Ask<T>(byte[] request, Func<byte[], T> parse, int timeout) where T : class
        {
            HidD_FlushQueue(handle); // a late reply to an old question is stale
            if (!Write(request)) return null;
            return Listen(parse, timeout);
        }

        public T Listen<T>(Func<byte[], T> parse, int timeout) where T : class
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeout)
            {
                byte[] r = Read(timeout - (int)clock.ElapsedMilliseconds);
                T result = r == null ? null : parse(r);
                if (result != null) return result;
                if (r == null) Thread.Sleep(5); // don't spin if the device just went away
            }
            return null;
        }

        static byte[] Sized(byte[] report, int length)
        {
            var b = new byte[length];
            Array.Copy(report, b, Math.Min(report.Length, length));
            return b;
        }

        int Transfer(byte[] data, bool write, int timeout)
        {
            // Pinned until the transfer has truly ended, because the driver writes to this memory.
            GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            using (var done = new ManualResetEvent(false))
            {
                IntPtr o = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
                try
                {
                    Marshal.StructureToPtr(new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() }, o, false);
                    bool ok = write ? WriteFile(handle, pin.AddrOfPinnedObject(), data.Length, IntPtr.Zero, o)
                        : ReadFile(handle, pin.AddrOfPinnedObject(), data.Length, IntPtr.Zero, o);
                    if (!ok && Marshal.GetLastWin32Error() != 997) return -1; // 997: still going
                    if (!done.WaitOne(Math.Max(0, timeout))) CancelIoEx(handle, o);
                    int n;
                    return GetOverlappedResult(handle, o, out n, true) ? n : -1;
                }
                finally
                {
                    Marshal.FreeHGlobal(o);
                    pin.Free();
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int n, IntPtr read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr b, int n, IntPtr written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CancelIoEx(SafeFileHandle h, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr overlapped, out int n, bool wait);
        [DllImport("hid.dll")] static extern bool HidD_FlushQueue(SafeFileHandle h);
    }

    /// <summary>Bluetooth mice of any brand: Windows already knows their level, so nothing is sent to the mouse.</summary>
    static class Bluetooth
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Key { public Guid Set; public int Id; public Key(string set, int id) { Set = new Guid(set); Id = id; } }

        static Key battery = new Key("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static Key connected = new Key("83DA6326-97A6-4088-9453-A1923F573B29", 15);
        static Key category = new Key("78C34FC8-104A-4ACA-9EA4-524D52996E57", 90);
        static Key name = new Key("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);

        public static IEnumerable<Reading> Read()
        {
            foreach (string bus in new[] { "BTHLE", "BTHENUM" })
                foreach (string id in Devices(bus))
                {
                    int node;
                    if (id.IndexOf(@"\DEV_", StringComparison.OrdinalIgnoreCase) < 0 || CM_Locate_DevNodeW(out node, id, 0) != 0) continue;
                    if (!IsMouse(Text(node, ref category))) continue;
                    byte[] level = Property(node, ref battery), on = Property(node, ref connected);
                    if (level == null || level.Length == 0 || level[0] > 100) continue;
                    // Windows reports the level but not whether a Bluetooth mouse is charging.
                    yield return new Reading { State = on != null && on.Length > 0 && on[0] == 0 ? MouseState.Asleep : MouseState.Ok, Percent = level[0], Name = Text(node, ref name) ?? "Bluetooth mouse" };
                }
        }

        public static bool IsMouse(string categories)
        {
            return categories != null && categories.IndexOf("Input.Mouse", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string[] Devices(string bus)
        {
            int n;
            if (CM_Get_Device_ID_List_SizeW(out n, bus, 0x101) != 0 || n < 2) return new string[0]; // of this bus, present
            var b = new char[n];
            if (CM_Get_Device_ID_ListW(bus, b, n, 0x101) != 0) return new string[0];
            return new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static byte[] Property(int node, ref Key key)
        {
            int type, size = 0;
            CM_Get_DevNode_PropertyW(node, ref key, out type, null, ref size, 0);
            if (size == 0) return null;
            var b = new byte[size];
            return CM_Get_DevNode_PropertyW(node, ref key, out type, b, ref size, 0) == 0 ? b : null;
        }

        static string Text(int node, ref Key key)
        {
            byte[] b = Property(node, ref key);
            return b == null ? null : Encoding.Unicode.GetString(b).Replace('\0', ' ').Trim();
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int n, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, char[] b, int n, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out int node, string id, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(int node, ref Key key, out int type, byte[] b, ref int size, int flags);
    }
}
