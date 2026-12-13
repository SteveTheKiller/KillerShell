using System;
using System.Diagnostics;
using System.IO;

namespace KillerShell.Services
{
    /// <summary>
    /// Windows' own tools by full path. ShellExecute resolves a bare "explorer.exe" against the
    /// app folder and the current directory before System32, so a copy planted beside a document
    /// the user opened could start instead.
    /// </summary>
    internal static class SystemTools
    {
        internal static string Explorer { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

        internal static string ControlPanel { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "control.exe");

        internal static string Rundll32 { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "rundll32.exe");
    }

    /// <summary>The start info for every relaunch of this app as administrator.</summary>
    internal static class ElevatedRelaunch
    {
        /// <remarks>
        /// System32 as the working directory, never the browsed folder: an elevated process whose
        /// current directory a medium process can write resolves bare names there. The folder a
        /// relaunch is meant to open travels in its arguments (--cwd) instead.
        /// </remarks>
        /// Throws SecurityException when the environment carries a runtime injection variable,
        /// because the elevated child inherits it and cannot be handed a clean one.
        internal static ProcessStartInfo Info(string exe, string arguments)
        {
            ElevatedStart.RefuseInjectedEnvironment();
            return new ProcessStartInfo(exe)
            {
                UseShellExecute = true,          // required for the runas verb
                Verb = "runas",
                Arguments = arguments,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
            };
        }
    }
}
