using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Services
{
    /// <summary>Tells whether two handles or paths lead to the same file.</summary>
    internal readonly record struct FileIdentity(ulong Volume, ulong Low, ulong High, ulong Size, long Written)
    {
        /// <summary>Lets a test stand in for a drive whose driver has no FILE_ID_INFO.</summary>
        [ThreadStatic] internal static bool WithoutFileIdInfo;

        internal static FileIdentity? Read(SafeFileHandle handle)
        {
            const int fileIdInfo = 18;
            if (handle.IsInvalid) return null;
            if (!WithoutFileIdInfo && GetFileInformationByHandleEx(handle, fileIdInfo, out var full,
                    (uint)Marshal.SizeOf<FileIdInformation>()) && (full.Low != 0 || full.High != 0))
                return new FileIdentity(full.Volume, full.Low, full.High, 0, 0);

            // FAT32 and others only answer the older query. Their index is a place in a folder, which
            // another file can take over, so a file's size and date have to match as well.
            const uint directory = 0x10;
            if (!GetFileInformationByHandle(handle, out var basic)) return null;
            ulong index = ((ulong)basic.IndexHigh << 32) | basic.IndexLow;
            if (index == 0) return null;
            bool folder = (basic.Attributes & directory) != 0;
            return new FileIdentity(basic.VolumeSerial, index, 0,
                folder ? 0 : ((ulong)basic.SizeHigh << 32) | basic.SizeLow,
                folder ? 0 : ((long)basic.Written.dwHighDateTime << 32) | (uint)basic.Written.dwLowDateTime);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileIdInformation
        {
            // FILE_ID_INFO carries the full 128-bit identifier used by ReFS.
            internal ulong Volume, Low, High;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleInformation
        {
            internal uint Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            internal uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass,
            out FileIdInformation information, uint size);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleInformation information);
    }
}
