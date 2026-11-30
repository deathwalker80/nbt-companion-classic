using System;
using System.Threading;
using System.Windows.Forms;
using NbtClassic.Core;
using NbtClassic.UI;

namespace NbtClassic
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Settings start = Settings.Load();
            L.English = (start.Language.Length > 0 ? start.Language : L.DefaultLanguage()) == "en";
            using var single = new Mutex(true, "NBT-Companion-Classic-DeathWalkeR", out bool first);
            if (!first && Array.IndexOf(args, SelfUpdate.UpdatedArg) >= 0)
            {
                // started by the self-update: the previous instance is closing, wait for it
                try
                {
                    first = single.WaitOne(TimeSpan.FromSeconds(30));
                }
                catch (AbandonedMutexException)
                {
                    first = true;
                }
            }
            if (!first)
            {
                MessageBox.Show(AppInfo.Name + L.T(" e' gia' aperto.", " is already open."), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SelfUpdate.Cleanup();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                Log.Write("ERROR (UI): " + e.Exception);
                MessageBox.Show(e.Exception.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("ERROR: " + e.ExceptionObject);
            Application.Run(new MainForm());
        }
    }
}
