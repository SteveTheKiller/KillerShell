using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace KillerShell.Services
{
    /// <summary>Dragging files out of KillerShell, and what a drop of files means.</summary>
    internal static class FileDrag
    {
        private const int Copy = 1, Move = 2;

        /// <summary>
        /// Drags files until they are dropped, and answers with what the target did with them: nothing, a copy or a move.
        /// </summary>
        /// <remarks>
        /// The shell's own data object, the one Explorer drags with (ShellDataObject.cs). A hand-built object carrying only
        /// CF_HDROP and text satisfied Explorer and most apps but not Microsoft Teams, which refused every file it was given
        /// that way. NativeDataObject stays as the fallback for a path the shell cannot parse. It is a real native-COM
        /// IDataObject rather than System.Windows.Forms.DataObject because the WinForms one's SetData throws
        /// NotImplementedException, so the shell's IDragSourceHelper could not write its drag-image formats onto it
        /// (hr=0x80004001).
        ///
        /// Native ole32 DoDragDrop, not System.Windows.DragDrop.DoDragDrop: WPF re-wraps whatever it is handed in its own
        /// System.Windows.DataObject, which would throw away the shell's data object and its SetData behavior. Calling ole32
        /// directly keeps the shell's drag-image writes and our own data on the exact same object the drag loop uses.
        /// </remarks>
        /// <param name="copyOnly">For files that only stand in for the real ones, where a move would leave those behind. With
        /// both offered, the drop target decides, so holding Shift over Explorer moves the files.</param>
        internal static int Start(string[] paths, bool copyOnly = false)
        {
            System.Runtime.InteropServices.ComTypes.IDataObject? data = ShellDataObject.Create(paths);
            NativeDataObject? native = null;
            if (data == null)
            {
                native = new NativeDataObject();
                try
                {
                    native.SetHGlobal(NativeDataObject.CF_HDROP, NativeDataObject.BuildHDrop(paths));
                    native.SetHGlobal(NativeDataObject.CF_UNICODETEXT, NativeDataObject.BuildUnicodeText(string.Join(Environment.NewLine, paths)));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DragDiag] FileDrag: BuildHDrop/BuildUnicodeText THREW: {ex}");
                    native.ReleaseAll();   // the first SetHGlobal may already hold a global
                    return 0;              // before attaching the drag image, so no orphaned shell window is left behind
                }
                data = native;
            }

            // The file's own icon at half opacity, following the cursor, the same thing Explorer shows. One icon even for a
            // drag of several files: which one to show for a dozen mixed types is not worth guessing at.
            var helper = DragImage.Attach(data, IconCache.For(paths[0], 48, Directory.Exists(paths[0])));
            try
            {
                int hr = NativeDragDrop.DoDragDrop(data, new SimpleDropSource(), copyOnly ? Copy : Copy | Move, out int effect);
                System.Diagnostics.Debug.WriteLine($"[DragDiag] DoDragDrop returned: hr=0x{hr:X8}, effect={effect}");
                return effect;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DragDiag] DoDragDrop THREW: {ex}");
                return 0;
            }
            finally
            {
                // Only after DoDragDrop returns, and in this order. The helper wrapper goes first; then the data object lets go
                // of every medium the shell stored on it during the drag, and THAT is what destroys the layered drag-image
                // window: the shell object that owns the window is referenced through those media's pUnkForRelease, so until they
                // are released its refcount never reaches zero and the drag icon sits on screen until the app exits. That was
                // the ghost, on every external drop. For the shell's object, dropping our RCW is that release; a drop target
                // that still holds its own reference keeps the data readable until it is done.
                helper?.Dispose();
                if (native != null) native.ReleaseAll();
                else Marshal.FinalReleaseComObject(data);
            }
        }

        /// <summary>Whether a drop moves the files. Explorer's rule: Shift moves, Ctrl copies, and with neither it is a move within
        /// a drive and a copy to another, which is what makes dragging to another drive feel safe and dragging within one feel
        /// like rearranging.</summary>
        internal static bool Moves(string source, string target, DragDropEffects allowed, bool ctrl, bool shift)
            => shift || (!ctrl && (allowed & DragDropEffects.Move) != 0 && SameRoot(source, target));

        /// <summary>True for a folder and everything below it. Dropping a folder there would never finish.</summary>
        internal static bool IsInside(string candidate, string ancestor)
        {
            try
            {
                string a = Path.GetFullPath(ancestor).TrimEnd(Path.DirectorySeparatorChar);
                string c = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
                return c.Equals(a, StringComparison.OrdinalIgnoreCase)
                    || c.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool SameRoot(string a, string b)
        {
            try { return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }
}
