using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>
    /// Renames one item, and offers to replace the file that already has the new name. That file goes to the Recycle Bin, so
    /// one undo brings back both. Only a file ever replaces a file.
    /// </summary>
    internal static class RenameOver
    {
        /// <param name="Renamed">The new path, or null when nothing was renamed.</param>
        /// <param name="Reason">Why it failed. Null when it worked, or when the answer was no.</param>
        /// <param name="Changes">What there is to undo.</param>
        internal sealed record Outcome(string? Renamed, string? Reason, IReadOnlyList<FileChange> Changes);

        /// <param name="agreed">Asks about the file in the way. True as its second value means that one would be gone for good.</param>
        internal static Outcome Give(string path, string newName, Func<string, bool, bool> agreed, IRecycleBin bin,
            Func<IReadOnlyList<string>, FileOpResult> recycle, Func<string, bool>? hasNoBin = null, Action<string, string>? move = null)
        {
            string? reason = FileOps.Rename(path, newName);
            string target = Path.Combine(Path.GetDirectoryName(path.TrimEnd('\\')) ?? "", newName);
            if (reason == null)
                return new Outcome(target, null, string.Equals(path, target, StringComparison.Ordinal) ? [] : [FileChange.Moved(path, target, Directory.Exists(target))]);
            if (reason != "already exists" || !File.Exists(path) || !File.Exists(target) || !FileChange.AreDifferentFiles(path, target)) return Failed(reason);

            target = Path.GetFullPath(target);
            bool forGood = (hasNoBin ?? HasNoBin)(target);
            if (!agreed(target, forGood)) return new Outcome(null, null, []);
            return forGood ? ReplaceForGood(path, target, move ?? File.Move) : Replace(path, target, bin, recycle, move ?? File.Move);
        }

        private static Outcome Failed(string reason) => new(null, reason, []);

        private static Outcome Replace(string path, string target, IRecycleBin bin, Func<IReadOnlyList<string>, FileOpResult> recycle, Action<string, string> move)
        {
            // The bin may have no room for the old file, and Windows then offers to delete it for good. So the rename has to be
            // sure to work before that file goes, and stay so for as long as Windows asks.
            using var renameable = Hold(path, out string refusal);
            if (renameable == null) return Failed(refusal);

            var since = DateTime.UtcNow;
            FileOpResult result;
            try { result = recycle([target]); }
            catch (Exception ex) when (IsExpected(ex)) { return Failed(ex.Message); }
            if (File.Exists(target))
            {
                if (result.AccessDenied) return Failed(new Win32Exception(5).Message);
                return result.Failed.Count > 0 ? Failed(result.Failed[0].Error) : new Outcome(null, null, []);   // stopped in Windows' own question
            }

            var recycled = FileChange.Recycled(target, since);
            try { move(path, target); }
            catch (Exception ex) when (IsExpected(ex))
            {
                string? lost = PutBack(recycled, bin);
                // When even that fails, undo still has the file.
                return lost == null ? Failed(ex.Message) : new Outcome(null, ex.Message + " " + lost, [recycled]);
            }
            return new Outcome(target, null, [recycled, FileChange.Moved(path, target, false)]);
        }

        /// <summary>The file held open so that its rename is sure to work, or null and Windows' reason.</summary>
        private static Microsoft.Win32.SafeHandles.SafeFileHandle? Hold(string path, out string refusal)
        {
            refusal = "";
            try { return FileOps.HoldForRename(path); }
            catch (Exception ex) when (IsExpected(ex)) { refusal = ex.Message; return null; }
        }

        private static string? PutBack(FileChange recycled, IRecycleBin bin)
        {
            try
            {
                if (RecycleBin.Find(bin.List(), recycled.From, recycled.TimeUtc, recycled.UntilUtc) is not { } item) return "not in the Recycle Bin";
                var restored = bin.Restore([item]);
                return restored.Failed.Count > 0 ? restored.Failed[0].Error : null;
            }
            catch (Exception ex) when (IsExpected(ex)) { return ex.Message; }
        }

        /// <summary>The old file waits under another name until the new one has its place, and only then is it deleted.</summary>
        private static Outcome ReplaceForGood(string path, string target, Action<string, string> move)
        {
            string aside = target + ".KillerShell-backup-" + Guid.NewGuid().ToString("N");
            bool renamed = false;
            try
            {
                File.Move(target, aside);
                move(path, target);
                renamed = true;
                var attributes = File.GetAttributes(aside);
                if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(aside, attributes & ~FileAttributes.ReadOnly);
                File.Delete(aside);
                return new Outcome(target, null, [FileChange.Moved(path, target, false, replaced: true)]);
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                try
                {
                    if (renamed) File.Move(target, path);
                    if (File.Exists(aside)) File.Move(aside, target);
                }
                catch (Exception again) when (IsExpected(again)) { return Failed(ex.Message + " " + again.Message + " " + aside); }
                return Failed(ex.Message);
            }
        }

        private static bool IsExpected(Exception ex) => ex is IOException or UnauthorizedAccessException or COMException;

        /// <summary>Network and removable drives have no Recycle Bin, and it can be turned off for any other one.</summary>
        private static bool HasNoBin(string file)
        {
            try
            {
                string root = Path.GetPathRoot(file) ?? "";
                if (root.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(root).DriveType != DriveType.Fixed) return true;
                var volume = new StringBuilder(64);
                if (!GetVolumeNameForVolumeMountPoint(root, volume, volume.Capacity)) return false;
                string name = volume.ToString();   // \\?\Volume{...}\
                int start = name.IndexOf('{'), end = name.IndexOf('}');
                if (start < 0 || end < start) return false;
                using var settings = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + name.Substring(start, end - start + 1));
                return settings?.GetValue("NukeOnDelete") is 1;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }   // Windows still asks before it deletes for good
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, StringBuilder volumeName, int length);
    }
}
