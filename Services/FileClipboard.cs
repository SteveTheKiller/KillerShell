using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;

namespace KillerShell.Services
{
    /// <summary>Files on the clipboard, the way Explorer puts them there, so a cut in one program pastes in the other.</summary>
    internal static class FileClipboard
    {
        internal const string Effect = "Preferred DropEffect";

        /// <summary>A cut is a copy that asks to be moved. Nothing happens to the files until they are pasted, which is why a
        /// cut that is never pasted does no harm. False while another program has the clipboard.</summary>
        internal static bool Put(IEnumerable<string> files, bool cut)
        {
            try
            {
                var list = new StringCollection();
                foreach (string file in files) list.Add(file);
                var data = new DataObject();
                data.SetFileDropList(list);

                // Without this the receiving program picks its own idea of copy or move.
                data.SetData(Effect, new MemoryStream(BitConverter.GetBytes((int)(cut ? DragDropEffects.Move : DragDropEffects.Copy))));
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch { return false; }
        }

        internal static bool HasFiles()
        {
            try { return Clipboard.ContainsFileDropList(); }
            catch { return false; }
        }

        /// <summary>The files waiting to be pasted, which can be none, or null while another program has the clipboard.</summary>
        internal static string[]? Read(out bool cut)
        {
            cut = false;
            try
            {
                if (!Clipboard.ContainsFileDropList()) return [];
                string[] files = [.. Clipboard.GetFileDropList().Cast<string>().Where(path => path != null)];

                // No note about it means copy, which is the safe reading.
                if (Clipboard.GetDataObject()?.GetData(Effect) is MemoryStream note)
                {
                    var bytes = new byte[4];
                    note.Position = 0;
                    cut = note.Read(bytes, 0, 4) == 4 && ((DragDropEffects)BitConverter.ToInt32(bytes, 0) & DragDropEffects.Move) != 0;
                }
                return files;
            }
            catch { return null; }
        }
    }
}
