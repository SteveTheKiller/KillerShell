using System;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Says when files are being copied, moved or deleted in this process. The taskbar's process passes it on to the keeper,
    /// which never ends the desktop in the middle of that. It is said by the thread that does the work, so it is true even
    /// when the windows no longer answer.
    /// </summary>
    internal static class FileJob
    {
        private static readonly object Turn = new();
        private static int _moving;

        /// <summary>Called with true when the first job starts to move files and with false when none does any more.</summary>
        internal static Action<bool>? Moving { get; set; }

        /// <summary>Files move until this is disposed.</summary>
        internal static IDisposable Begin()
        {
            Count(1);
            return new End(-1);
        }

        /// <summary>Inside a job, nothing moves until this is disposed: a question waits for its answer, or it is paused.</summary>
        internal static IDisposable Wait()
        {
            Count(-1);
            return new End(1);
        }

        private static void Count(int step)
        {
            lock (Turn)
            {
                bool before = _moving > 0;
                _moving += step;
                if (_moving > 0 != before) Moving?.Invoke(_moving > 0);
            }
        }

        private sealed class End(int step) : IDisposable
        {
            private int _step = step;
            public void Dispose()
            {
                int once = Interlocked.Exchange(ref _step, 0);
                if (once != 0) Count(once);
            }
        }
    }
}
