using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Services
{
    /// <summary>Hold the entire local path against renames from review through recovery.</summary>
    internal sealed class ElevatedSaveTarget : IDisposable
    {
        private const uint OpenReparsePoint = 0x00200000;
        private const uint BackupSemantics = 0x02000000;
        private const uint WriteThrough = 0x80000000;
        private const uint ReadAttributes = 0x80;
        private const uint GenericReadWrite = 0xC0000000;
        private const uint VolumeNameNt = 2;
        private readonly List<SafeFileHandle> _parents = new();
        private readonly string _requested, _ntPath;
        internal FileStream Stream { get; private set; } = null!;

        private ElevatedSaveTarget(string requested, string ntPath)
        {
            _requested = requested;
            _ntPath = ntPath;
        }

        internal static ElevatedSaveTarget Open(string path)
        {
            // Direct, unambiguous local DOS names only. Do not resolve relative paths, UNC
            // shares, alternate data streams, device names or mounted substitute drives.
            if (path.Length > 259 || !Regex.IsMatch(path, @"^[a-zA-Z]:\\[^:/]+$")
                || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.Contains("*") || path.Contains("?"))
                throw new InvalidDataException();
            foreach (char c in path)
                if (char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                    throw new InvalidDataException();
            foreach (string part in path.Substring(3).Split('\\'))
                if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal)
                    || part.EndsWith(" ", StringComparison.Ordinal)
                    || Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw new InvalidDataException();

            string drive = path.Substring(0, 3);
            if (new DriveInfo(drive).DriveType != DriveType.Fixed
                || !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();

            string volume;
            using (var root = OpenExisting(drive, ReadAttributes, BackupSemantics))
                volume = FinalName(root, VolumeNameNt);
            if (!Regex.IsMatch(volume, @"^\\Device\\HarddiskVolume[0-9]+\\$")) throw new InvalidDataException();
            ElevatedSaveTarget? result = new ElevatedSaveTarget(path, volume + path.Substring(3));
            try
            {
                for (int i = 3; i < path.Length; i++)
                {
                    if (path[i] != '\\') continue;
                    var folder = OpenExisting(path.Substring(0, i), ReadAttributes, BackupSemantics);
                    result._parents.Add(folder);
                    if (!SafeFileWrite.GetFileInformationByHandle(folder, out var info)
                        || ((FileAttributes)info.FileAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint))
                            != FileAttributes.Directory) throw new InvalidDataException();
                }
                SafeFileHandle? file = OpenExisting(path, GenericReadWrite, WriteThrough);
                try
                {
                    result.Stream = new FileStream(file, FileAccess.ReadWrite);
                    file = null; // The stream owns the handle.
                }
                finally { file?.Dispose(); }
                var opened = result;
                result = null;
                return opened;
            }
            finally { result?.Dispose(); }
        }

        private static SafeFileHandle OpenExisting(string path, uint access, uint flags)
        {
            var handle = CreateFileW(@"\\?\" + path, access, FileShare.Read, IntPtr.Zero, FileMode.Open,
                flags | OpenReparsePoint, IntPtr.Zero);
            if (!handle.IsInvalid) return handle;
            int code = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (code == 2 || code == 3)
                throw new FileNotFoundException(string.Format(LocaleManager.Loc("Str_Status_EdPathNotFound"), path));
            throw new Win32Exception(code);
        }

        internal string Verify()
        {
            var file = Stream.SafeFileHandle;
            if (!SafeFileWrite.GetFileInformationByHandle(file, out var info) || info.NumberOfLinks != 1
                || ((FileAttributes)info.FileAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint
                    | FileAttributes.Device | FileAttributes.Offline)) != 0
                || Stream.Length > ElevatedSave.MaximumBytes) throw new InvalidDataException();
            string resolved = FinalName(file, 0);
            if (!string.Equals(resolved, @"\\?\" + _requested, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(FinalName(file, VolumeNameNt), _ntPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            return resolved.Substring(4);
        }

        private static string FinalName(SafeFileHandle file, uint flags)
        {
            var buffer = new StringBuilder(512);
            uint length = GetFinalPathNameByHandleW(file, buffer, buffer.Capacity, flags);
            if (length == 0 || length >= buffer.Capacity) throw new InvalidDataException();
            return buffer.ToString();
        }

        public void Dispose()
        {
            try { Stream?.Dispose(); }
            finally { foreach (var folder in _parents) folder.Dispose(); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
            IntPtr security, FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, int count, uint flags);
    }
}
