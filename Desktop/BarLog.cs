using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Why the taskbar went out of sight or was started again, and when it came back: %LOCALAPPDATA%\KillerShell\taskbar.log, beside crash.log.
    /// It names programs and kinds of window, and never what is in one.
    /// </summary>
    internal static class BarLog
    {
        private const int Most = 64 * 1024;
        private static readonly object Turn = new();

        private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.DisplayName, "taskbar.log");

        /// <summary>Writes a line about a bar, with where it is among the other windows at this moment. Off the bar's thread,
        /// which has nothing to gain by waiting for a disk.</summary>
        internal static void Note(string what, IntPtr bar, IntPtr other = default)
        {
            var now = DateTime.Now;
            var (above, front) = (BarOrder.Above(bar), DesktopNative.GetForegroundWindow());
            string place = Text(DesktopNative.BoundsOf(bar)), state = DesktopNative.StateOf(bar);
            Task.Run(() =>
            {
                string line = now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + what
                    + (other == IntPtr.Zero ? "" : ": " + Describe(other)) + " | bar " + place + ", " + state + ", under " + Describe(above) + " | in use " + Describe(front);
                lock (Turn) Append(FilePath, line);
            });
        }

        /// <summary>Writes a line about the taskbar's process, with how full the memory is. It is written when this returns,
        /// because the program may be about to end.</summary>
        internal static void Note(string what)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + what
                + " | " + PcMemory.Load().ToString(CultureInfo.InvariantCulture) + "% of the memory in use";
            lock (Turn) Append(FilePath, line);
        }

        /// <summary>Adds a line, and drops the older half of the file once it is long. The keeper and the taskbar share the
        /// file, so one waits a moment for the other.</summary>
        internal static void Append(string path, string line)
        {
            for (int turn = 1; ; turn++)
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    if (File.Exists(path) && new FileInfo(path).Length > Most)
                    {
                        string old = File.ReadAllText(path);
                        File.WriteAllText(path, old.Substring(old.IndexOf('\n', old.Length / 2) + 1), new UTF8Encoding(false));
                    }
                    File.AppendAllText(path, line + "\n", new UTF8Encoding(false));
                    return;
                }
                catch (IOException) when (turn < 10) { Thread.Sleep(30); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }   // the bar matters more than its log
        }

        private static string Describe(IntPtr window)
        {
            if (window == IntPtr.Zero) return "nothing";
            string program = "?";
            try
            {
                using var owner = Process.GetProcessById(DesktopNative.ProcessOf(window));
                program = owner.ProcessName;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException) { }   // it has closed
            string kind = BarOrder.ClassOf(window);
            // WPF's names for its windows end in a number that means nothing.
            return program + " " + (kind.StartsWith("HwndWrapper", StringComparison.Ordinal) ? "WPF" : kind) + " " + Text(DesktopNative.BoundsOf(window));
        }

        private static string Text(DesktopNative.Rect at) => $"{at.Left},{at.Top} {at.Width}x{at.Height}";
    }
}
