using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>Windows' own copy, move, rename and delete, for items that may not be on a disk: the Recycle Bin and phones.</summary>
    internal static class ShellOperation
    {
        internal const uint Silent = 0x4, RenameOnCollision = 0x8, NoConfirmation = 0x10, NoConfirmMakeFolder = 0x200, NoErrorUi = 0x400;

        /// <summary>Runs what <paramref name="queue"/> puts in line. False when some of it was stopped or skipped. Needs an STA thread.</summary>
        internal static bool Run(uint flags, IntPtr window, Action<IFileOperation> queue)
        {
            var operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"))!)!;
            try
            {
                Marshal.ThrowExceptionForHR(operation.SetOperationFlags(flags));
                if (window != IntPtr.Zero) Marshal.ThrowExceptionForHR(operation.SetOwnerWindow(window));
                queue(operation);
                int done = operation.PerformOperations();
                if (operation.GetAnyOperationsAborted(out bool aborted) == 0 && aborted) return false;
                Marshal.ThrowExceptionForHR(done);
                return true;
            }
            finally { Marshal.ReleaseComObject(operation); }
        }

        /// <summary>The shell's folders expect an STA thread, and the callers are on background threads that aren't.</summary>
        internal static T OnShellThread<T>(Func<T> work)
        {
            T result = default!;
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { result = work(); }
                catch (Exception ex) { failure = ex; }
            }) { IsBackground = true, Name = "Windows shell" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return failure == null ? result : throw new IOException(failure.Message, failure);
        }

        // The members called here, with the ones between them standing in for their places.
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IFileOperation
        {
            [PreserveSig] int Advise();
            [PreserveSig] int Unadvise();
            [PreserveSig] int SetOperationFlags(uint flags);
            [PreserveSig] int SetProgressMessage();
            [PreserveSig] int SetProgressDialog();
            [PreserveSig] int SetProperties();
            [PreserveSig] int SetOwnerWindow(IntPtr window);
            [PreserveSig] int ApplyPropertiesToItem();
            [PreserveSig] int ApplyPropertiesToItems();
            [PreserveSig] int RenameItem(ShellItems.IShellItem2 item, [MarshalAs(UnmanagedType.LPWStr)] string name, IProgressSink? sink);
            [PreserveSig] int RenameItems();
            [PreserveSig] int MoveItem(ShellItems.IShellItem2 item, ShellItems.IShellItem2 folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IProgressSink? sink);
            [PreserveSig] int MoveItems();
            [PreserveSig] int CopyItem(ShellItems.IShellItem2 item, ShellItems.IShellItem2 folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IProgressSink? sink);
            [PreserveSig] int CopyItems();
            [PreserveSig] int DeleteItem(ShellItems.IShellItem2 item, IProgressSink? sink);
            [PreserveSig] int DeleteItems();
            [PreserveSig] int NewItem(ShellItems.IShellItem2 folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IProgressSink? sink);
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }

        [ComImport, Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int result);
            [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr name);
            [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr made);
            [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
            [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr made);
            [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
            [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr made);
            [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
            [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr made);
            [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr name);
            [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr made);
            [PreserveSig] int UpdateProgress(uint total, uint soFar);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }

        /// <summary>How one queued item went. A folder answers for everything in it, so one file that failed or was skipped shows.</summary>
        internal sealed class Outcome : IProgressSink
        {
            private const int UserSkipped = 0x00270005;   // COPYENGINE_S_USER_IGNORED: a success code for something that didn't happen

            internal bool Ran { get; private set; }
            internal bool Skipped { get; private set; }
            internal int Error { get; private set; }
            internal bool Done => Ran && !Skipped && Error >= 0;
            /// <summary>Where a moved or copied item really went, which a clash can make a numbered name.</summary>
            internal string? Made { get; private set; }

            private int NoteMade(int result, IntPtr made)
            {
                if (result >= 0 && made != IntPtr.Zero && Marshal.GetObjectForIUnknown(made) is ShellItems.IShellItem2 item)
                {
                    try { if (item.Name(ShellItems.FileSystemPath) is { Length: > 0 } path) Made = path; }
                    finally { Marshal.ReleaseComObject(item); }
                }
                return Note(result);
            }

            private int Note(int result)
            {
                Ran = true;
                if (result == UserSkipped) Skipped = true;
                else if (result < 0 && Error >= 0) Error = result;
                return 0;
            }

            public int StartOperations() => 0;
            public int FinishOperations(int result) => 0;
            public int PreRenameItem(uint flags, IntPtr item, IntPtr name) => 0;
            public int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr made) => Note(result);
            public int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name) => 0;
            public int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr made) => NoteMade(result, made);
            public int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name) => 0;
            public int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr made) => Note(result);
            public int PreDeleteItem(uint flags, IntPtr item) => 0;
            public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr made) => Note(result);
            public int PreNewItem(uint flags, IntPtr folder, IntPtr name) => 0;
            public int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr made) => Note(result);
            public int UpdateProgress(uint total, uint soFar) => 0;
            public int ResetTimer() => 0;
            public int PauseTimer() => 0;
            public int ResumeTimer() => 0;
        }
    }
}
