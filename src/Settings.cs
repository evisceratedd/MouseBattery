using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseBattery
{
    static class Settings
    {
        const string Key = @"Software\MouseBattery";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string TrayKey = @"Control Panel\NotifyIconSettings";
        const string App = "MouseBattery";

        public static int GetInt(string name, int fallback)
        {
            object v = Get(name);
            return v is int ? (int)v : fallback;
        }

        public static object Get(string name)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? null : k.GetValue(name);
        }

        public static void Set(string name, object value)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, value);
        }

        // ---- Start with Windows ----

        public static string InstalledExe
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\MouseBattery\MouseBattery.exe");
            }
        }

        public static bool StartsWithWindows
        {
            get
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (run == null || run.GetValue(App) == null) return false;
                // Task Manager's "Disable" leaves the Run entry and marks it here with an odd first byte.
                using (RegistryKey ok = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var state = ok == null ? null : ok.GetValue(App) as byte[];
                    return state == null || state.Length == 0 || (state[0] & 1) == 0;
                }
            }
        }

        /// <summary>Turning this on keeps a copy in a permanent place, so moving the download can't break it.</summary>
        public static void SetStartsWithWindows(bool on)
        {
            if (on) CopyToInstallFolder();
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) run.SetValue(App, "\"" + InstalledExe + "\"");
                else run.DeleteValue(App, false);
            }
            using (RegistryKey ok = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                if (ok != null) ok.DeleteValue(App, false);
        }

        static void CopyToInstallFolder()
        {
            if (string.Equals(Application.ExecutablePath, InstalledExe, StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(InstalledExe));
            // When updating, the copy that just quit can keep its exe locked for a moment.
            for (int attempt = 1; ; attempt++)
            {
                try { File.Copy(Application.ExecutablePath, InstalledExe, true); return; }
                catch (IOException) { if (attempt == 20) throw; }
                catch (UnauthorizedAccessException) { if (attempt == 20) throw; }
                Thread.Sleep(150);
            }
        }

        public static void RemoveAll()
        {
            SetStartsWithWindows(false);
            Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        }

        // ---- Always show on the taskbar (Windows 11 hides new icons behind the ^ arrow) ----

        /// <summary>Whether any of our icons is shown. Null when Windows has no record of our icon (Windows 10, or not registered yet).</summary>
        public static bool? Pinned
        {
            get
            {
                bool? result = null;
                EachTrayEntry(false, delegate(RegistryKey k) { result = result == true || Convert.ToInt32(k.GetValue("IsPromoted", 0)) != 0; });
                return result;
            }
            set
            {
                EachTrayEntry(true, delegate(RegistryKey k) { k.SetValue("IsPromoted", value == true ? 1 : 0, RegistryValueKind.DWord); });
            }
        }

        static void EachTrayEntry(bool write, Action<RegistryKey> action)
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(TrayKey))
            {
                if (root == null) return;
                foreach (string id in root.GetSubKeyNames())
                    using (RegistryKey k = root.OpenSubKey(id, write))
                    {
                        string exe = k == null ? null : k.GetValue("ExecutablePath") as string;
                        if (string.Equals(exe, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) action(k);
                    }
            }
        }
    }
}
