using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Mouse Battery")] // the name Windows shows on notifications
[assembly: AssemblyProduct("Mouse Battery")]
[assembly: AssemblyDescription("Shows your mouse's battery on the taskbar")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace MouseBattery
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string arg = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MouseBattery.Quit"))
            using (var only = new Mutex(false, @"Local\MouseBattery.Running"))
            {
                bool first = Acquire(only, 0);
                if (!first && arg == "") return; // already on the taskbar
                if (!first)
                {
                    quit.Set();
                    if (!Acquire(only, 8000)) return;
                }
                quit.Reset();
                try
                {
                    if (arg == "--quit") return;
                    if (arg == "--uninstall") { Settings.RemoveAll(); return; }
                    if (arg == "--install")
                    {
                        try { Settings.SetStartsWithWindows(true); }
                        catch (Exception ex)
                        {
                            if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                            MessageBox.Show("Couldn't install: " + ex.Message, "Mouse Battery", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                    else { Run(quit); return; }
                }
                finally { only.ReleaseMutex(); }
                Process.Start(new ProcessStartInfo(Settings.InstalledExe) { UseShellExecute = true });
            }
        }

        static bool Acquire(Mutex m, int ms)
        {
            try { return m.WaitOne(ms); }
            catch (AbandonedMutexException) { return true; } // the previous copy was killed
        }

        static void Run(WaitHandle quit)
        {
            using (var app = new TrayApp())
            {
                RegisteredWaitHandle b = ThreadPool.RegisterWaitForSingleObject(quit, delegate { app.Quit(); }, null, -1, true);
                Application.Run(app);
                b.Unregister(null);
            }
        }
    }
}
