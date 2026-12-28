using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Which KillerShell has the remembered tabs. The windows are processes of their own that share one list of tabs, so
    /// the first one that would show them takes them, and saves them when it closes. A second one starts with a tab of its
    /// own. A plain start normally doesn't get this far, because it brings the open window forward (TrayWake.cs). It does
    /// when that window is too busy to answer, or isn't up yet.
    /// </summary>
    internal sealed class SessionOwner : IDisposable
    {
        /// <summary>Long enough for a window that is closing to save its tabs.</summary>
        internal const int ClosingTime = 3000;

        private static readonly Lazy<SessionOwner> OfThisProcess = new(() => new SessionOwner(RealName()));

        internal static SessionOwner Mine => OfThisProcess.Value;

        private readonly Mutex _tabs;
        private bool _have;

        internal SessionOwner(string name) => _tabs = new Mutex(false, name);

        // With the program's own name, so a test that builds a window never takes the tabs of a KillerShell in use.
        private static string RealName()
        {
            using var identity = WindowsIdentity.GetCurrent();
            using var me = Process.GetCurrentProcess();
            return @"Local\KillerShell.Session." + identity.User!.Value + "." + Path.GetFileNameWithoutExtension(me.MainModule!.FileName).ToUpperInvariant();
        }

        /// <summary>True when this process has the tabs, now or already. Ask on the window's own thread.</summary>
        internal bool Take(int milliseconds)
        {
            if (_have) return true;
            try { _have = _tabs.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { _have = true; }   // the last one crashed
            return _have;
        }

        /// <summary>Lets the next one have them. Windows does it for a process that ends without asking.</summary>
        internal void Release()
        {
            if (!_have) return;
            _have = false;
            _tabs.ReleaseMutex();
        }

        public void Dispose() => _tabs.Dispose();
    }
}
