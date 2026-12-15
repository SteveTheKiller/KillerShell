using System;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>Checks whether a navigation still belongs to its originating pane and tab.</summary>
    internal sealed class NavigationRequests
    {
        private long _generation;

        internal Func<bool> Begin(Func<bool> ownsTab, bool backgroundRefresh = false)
        {
            long generation = backgroundRefresh
                ? Interlocked.Read(ref _generation)
                : Interlocked.Increment(ref _generation);
            return () => Interlocked.Read(ref _generation) == generation && ownsTab();
        }
    }
}
