using System;
using System.IO;

namespace KillerShell.Services
{
    /// <summary>KillerShell's own icon on the desktop. The box in the install dialog decides about it. Where nobody was
    /// asked, as in a silent install, it stays the way it is.</summary>
    internal static class DesktopIcon
    {
        /// <summary>Puts the icon there or takes it away. Null means nobody was asked.</summary>
        internal static void Set(string link, bool? wanted, string target)
        {
            if (wanted == true) App.CreateShortcut(link, target);
            else if (wanted == false)
                try { File.Delete(link); } catch { /* best effort, like putting it there */ }
        }

        /// <summary>Runs a removal that takes the icon along with the copy it belongs to, and gives the icon to the copy
        /// that stays. When the removal fails, the icon is back as it was.</summary>
        internal static void HandOver(string link, string target, Action remove)
        {
            bool there = File.Exists(link);
            byte[]? icon = null;
            if (there)
                try { icon = File.ReadAllBytes(link); } catch { /* it can still be made new */ }
            try { remove(); }
            catch
            {
                if (icon != null && !File.Exists(link))
                    try { File.WriteAllBytes(link, icon); } catch { /* the removal's own error matters more */ }
                throw;
            }
            if (there) App.CreateShortcut(link, target);
        }
    }
}
