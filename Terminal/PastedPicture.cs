using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using KillerShell.Services;

namespace KillerShell.Terminal
{
    /// <summary>
    /// A picture pasted into a terminal. A program there can only be given text, so it gets the path of a file with the picture
    /// in it, which Claude Code and other programs open. The files are gone with their terminal, or with KillerShell.
    /// </summary>
    internal static class PastedPicture
    {
        internal const string Png = "PNG";
        private static readonly TimeSpan Kept = TimeSpan.FromDays(1);
        private static readonly ConcurrentDictionary<string, bool> Ours = new(StringComparer.OrdinalIgnoreCase);

        static PastedPicture() => AppDomain.CurrentDomain.ProcessExit += (_, _) => Forget(Ours.Keys);

        internal static string Folder { get; set; } = Path.Combine(Path.GetTempPath(), "KillerShell-pasted");

        internal static bool IsIn(IDataObject held) => held.GetDataPresent(Png) || held.GetDataPresent(DataFormats.Dib) || held.GetDataPresent(DataFormats.Bitmap);

        /// <summary>The picture as PNG, or null when it is damaged or too big.</summary>
        internal static byte[]? Read(IDataObject held)
            => held.GetData(Png) is MemoryStream png && ClipPicture.Whole(png.ToArray()) is { } own ? own
                : held.GetData(DataFormats.Dib) is MemoryStream dib ? ClipPicture.FromDib(dib.ToArray()) : null;

        internal static string Save(byte[] png)
        {
            var folder = Directory.CreateDirectory(Folder);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("The folder for pasted pictures leads somewhere else.");
            // What an earlier KillerShell couldn't delete, because it was ended.
            Forget(folder.EnumerateFiles("picture-*.png").Where(old => DateTime.UtcNow - old.LastWriteTimeUtc > Kept).Select(old => old.FullName));
            string file = Path.Combine(Folder, "picture-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".png");
            using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write)) to.Write(png, 0, png.Length);
            Ours[file] = true;
            return file;
        }

        internal static void Forget(IEnumerable<string> files)
        {
            foreach (string file in files.ToArray())
                try
                {
                    File.Delete(file);
                    Ours.TryRemove(file, out _);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* still open somewhere, so the next one gets it */ }
        }

        // What runs behind these is on another computer.
        private static readonly string[] Remote = ["ssh", "plink"];

        /// <param name="programs">The terminal's own program and the ones that run in it.</param>
        internal static bool CanOpen(IEnumerable<string> programs) => !programs.Any(name => Remote.Contains(name, StringComparer.OrdinalIgnoreCase));

        /// <summary>The path the way the program in the terminal knows it.</summary>
        internal static string PathFor(string file, TerminalShellKind kind, IEnumerable<string> programs)
        {
            bool linux = kind == TerminalShellKind.Wsl || programs.Contains("wsl", StringComparer.OrdinalIgnoreCase);
            if (linux) file = WslDistributions.ToLinuxPath(file, string.Empty);
            if (!file.Contains(' ')) return file;
            return linux ? WslDistributions.BashQuote(file) : "\"" + file + "\"";
        }
    }
}
