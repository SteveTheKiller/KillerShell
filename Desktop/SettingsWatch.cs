using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Desktop
{
    /// <summary>Says when anything under KillerShell's saved settings changes, whichever window saved it.</summary>
    internal static class SettingsWatch
    {
        /// <summary><paramref name="changed"/> is called on the watching thread.</summary>
        internal static void Start(string key, Action changed)
            => new Thread(() =>
            {
                using var settings = Registry.CurrentUser.CreateSubKey(key);
                using var signal = new AutoResetEvent(false);
                if (settings == null) return;
                // Asked for again before looking, so a change made while looking is not missed.
                while (RegNotifyChangeKeyValue(settings.Handle, false, 4, signal.SafeWaitHandle, true) == 0)
                {
                    signal.WaitOne();
                    changed();
                }
            }) { IsBackground = true, Name = "Taskbar settings" }.Start();

        [DllImport("advapi32.dll")]
        private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, int what, SafeWaitHandle signal, bool asynchronous);
    }
}
