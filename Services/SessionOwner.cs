using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Which KillerShell has the remembered tabs. The windows are processes of their own that share one list of tabs, so
    /// a start with no window open takes them, and saves them when it closes. A start beside an open window gets one tab of
    /// its own, as Explorer does it.
    /// </summary>
    internal sealed class SessionOwner : IDisposable
    {
        /// <summary>Long enough for a window that is closing to save its tabs.</summary>
        internal const int ClosingTime = 3000;

        private static readonly Lazy<SessionOwner> OfThisProcess = new(() => new SessionOwner(RealName()));

        internal static SessionOwner Mine => OfThisProcess.Value;

        private readonly Mutex _tabs;
        private readonly string _name;
        private bool _have;
        private EventWaitHandle? _open;
        private bool _othersOpen;

        internal SessionOwner(string name) => _tabs = new Mutex(false, _name = name);

        // With the program's own name, so a test that builds a window never takes the tabs of a KillerShell in use.
        private static string RealName()
        {
            using var identity = WindowsIdentity.GetCurrent();
            using var me = Process.GetCurrentProcess();
            return @"Local\KillerShell.Session." + identity.User!.Value + "." + Path.GetFileNameWithoutExtension(me.MainModule!.FileName).ToUpperInvariant();
        }

        /// <summary>Counts this process as an open window. True when there was one before it. Windows forgets the name with
        /// the last process that has it, so one that crashed doesn't count.</summary>
        internal bool Join()
        {
            if (_open == null)
            {
                _open = new EventWaitHandle(false, EventResetMode.ManualReset, _name + ".Open", out bool first);
                _othersOpen = !first;
            }
            return _othersOpen;
        }

        /// <summary>When its window begins to close, before the tabs are saved. A start from here on waits for them.</summary>
        internal void Leave()
        {
            _open?.Dispose();
            _open = null;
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

        public void Dispose()
        {
            Leave();
            _tabs.Dispose();
        }
    }
}
