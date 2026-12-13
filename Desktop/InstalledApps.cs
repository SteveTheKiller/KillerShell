using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Every app Windows has in its own Start menu, Store apps included, from the folder Windows keeps of them.
    /// Reading it takes a good part of a second, so it happens on a thread of its own and the last list stays up meanwhile.
    /// </summary>
    internal sealed class InstalledApps
    {
        private int _reading;

        internal InstalledApps() { }

        /// <summary>A fixed list, for tests.</summary>
        internal InstalledApps(IReadOnlyList<InstalledApp> apps)
        {
            Now = apps;
            _reading = 1;
        }

        internal IReadOnlyList<InstalledApp> Now { get; private set; } = [];

        /// <summary>The list is a different one now. Called on the reading thread.</summary>
        internal event Action? Changed;

        /// <summary>Reads the list again, unless that is already going on.</summary>
        internal void Refresh()
        {
            if (Interlocked.Exchange(ref _reading, 1) == 1) return;
            var thread = new Thread(() =>
            {
                var apps = Read();
                bool changed = apps.Count > 0 && !apps.SequenceEqual(Now);
                if (changed) Now = apps;
                Interlocked.Exchange(ref _reading, 0);
                if (changed) Changed?.Invoke();
            }) { IsBackground = true, Name = "Installed apps" };
            thread.SetApartmentState(ApartmentState.STA);   // the shell's folders expect one
            thread.Start();
        }

        private static IReadOnlyList<InstalledApp> Read()
        {
            var apps = new List<InstalledApp>();
            var target = new ShellItems.PropertyKey("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2);   // PKEY_Link_TargetParsingPath
            try
            {
                foreach (var item in ShellItems.In("shell:AppsFolder"))
                {
                    string name = item.Name(0), id = item.Name(ShellItems.ParsingName);
                    if (name.Length > 0 && id.Length > 0) apps.Add(new InstalledApp(id, name, item.Text(target)));
                }
            }
            catch (COMException) { /* Explorer is restarting; the next opening reads it */ }
            return apps;
        }
    }
}
