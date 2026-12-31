using System;
using System.Diagnostics;

namespace KillerShell.Services
{
    /// <summary>Hands a URL to the default browser.</summary>
    internal static class WebLink
    {
        /// <summary>Starts the browser. Replaced by tests.</summary>
        internal static Action<string> Start = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        internal static void Open(string url)
        {
            try { Start(url); }
            catch { /* no browser available */ }
        }
    }
}
