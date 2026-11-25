using System.IO;

namespace KillerShell.Services
{
    /// <summary>
    /// Where KillerShell puts its own temporary files. Unelevated, the user's temp folder.
    /// Elevated, an admin-only folder under %ProgramData%\KillerShell\Elevated: the user's temp
    /// folder is writable by every process running as the user, so a folder planted there in
    /// advance (a junction at %TEMP%\KillerShell\archive) would steer admin writes anywhere.
    /// </summary>
    internal static class AppTemp
    {
        internal static string Root() => Root(Shell.MainWindow.IsElevated);

        /// <exception cref="IOException">Elevated and no admin-only folder could be had.</exception>
        internal static string Root(bool elevated)
        {
            if (!elevated) return Path.GetTempPath();
            return Shell.MainWindow.ElevatedFolder("Temp")
                ?? throw new IOException("There is no private temporary folder for the administrator window, so nothing was written.");
        }
    }
}
