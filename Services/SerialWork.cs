using System;
using System.Threading;
using System.Threading.Tasks;

namespace KillerShell.Services
{
    /// <summary>Does one thing after the other, off the thread that asks for it.</summary>
    /// <param name="failed">Hears what went wrong. The rest is done all the same.</param>
    internal sealed class SerialWork(Action<Exception> failed) : IDisposable
    {
        private const int Patience = 2000;   // a taskbar that takes 5 seconds to leave is ended (Desktop/DesktopStart.cs)

        private readonly object _gate = new();
        private Task _last = Task.CompletedTask;
        private bool _closed;

        /// <summary>Does this after everything asked for before it, or not at all once this is closed.</summary>
        internal void Do(Action work)
        {
            lock (_gate)
            {
                if (_closed) return;
                _last = _last.ContinueWith(_ =>
                {
                    try { work(); }
                    catch (Exception error) { failed(error); }
                }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }

        /// <summary>Takes nothing more, and waits a moment for what is still to be done.</summary>
        public void Dispose()
        {
            Task last;
            lock (_gate) { _closed = true; last = _last; }
            last.Wait(Patience);
        }
    }
}
