using System;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Holds a file operation still. The worker asks on every progress report and waits inside it, so nothing is read or
    /// written meanwhile, and the file it was on carries on from where it stopped.
    /// </summary>
    internal sealed class PauseGate
    {
        private readonly ManualResetEventSlim _open = new(true);

        internal bool IsPaused => !_open.IsSet;

        internal void Toggle()
        {
            if (IsPaused) _open.Set();
            else _open.Reset();
        }

        /// <summary>Waits while paused. A cancel ends the wait, and the operation notices the cancel itself.</summary>
        internal void WaitWhilePaused(CancellationToken ct)
        {
            try { _open.Wait(ct); }
            catch (OperationCanceledException) { }
        }
    }
}
