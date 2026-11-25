using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace KillerShell.Services
{
    /// <summary>
    /// Folders an elevated KillerShell trusts to hold code it runs or files it writes: owned by
    /// Administrators, SYSTEM or TrustedInstaller, never a reparse point, and writable by nobody
    /// else.
    /// </summary>
    /// <remarks>
    /// %ProgramData% lets any user create a subfolder, and the creator owns it. A medium process
    /// can therefore make %ProgramData%\KillerShell before the user ever elevates, so a folder
    /// that already exists is checked rather than assumed. A folder that fails the check is
    /// never repaired or used: the caller gets null and runs without it.
    /// </remarks>
    internal static class AdminOnlyFolder
    {
        private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
        private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
        private static readonly SecurityIdentifier TrustedInstaller =
            new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

        // Any right that lets the holder change what is in the folder or who controls it.
        private const FileSystemRights WriteRights =
            FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
            | FileSystemRights.WriteAttributes | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete
            | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

        // Generic rights as they can appear raw in an ACE: GENERIC_ALL and GENERIC_WRITE.
        private const int GenericWriteBits = unchecked((int)0x10000000) | 0x40000000;

        private static bool IsTrusted(IdentityReference? id)
            => id is SecurityIdentifier sid && (sid == Administrators || sid == LocalSystem || sid == TrustedInstaller);

        internal static bool IsAdminOnly(string path)
        {
            try
            {
                var info = new DirectoryInfo(path);
                if (!info.Exists) return false;
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return false;

                var security = info.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
                if (!IsTrusted(security.GetOwner(typeof(SecurityIdentifier)))) return false;

                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                {
                    if (rule.AccessControlType != AccessControlType.Allow) continue;
                    if ((rule.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;   // not this folder
                    bool writes = (rule.FileSystemRights & WriteRights) != 0
                               || ((int)rule.FileSystemRights & GenericWriteBits) != 0;
                    if (writes && !IsTrusted(rule.IdentityReference)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Creates (or accepts) <paramref name="parts"/> under <paramref name="baseDir"/>, one
        /// level at a time, and returns the full path only when every level is admin-only.
        /// </summary>
        internal static string? Ensure(string baseDir, params string[] parts)
        {
            string at = baseDir;
            foreach (string part in parts)
            {
                at = Path.Combine(at, part);
                try
                {
                    if (!Directory.Exists(at)) Directory.CreateDirectory(at, NewFolderSecurity());
                }
                catch { return null; }

                // Checked after creating, too: a folder made by someone else between the
                // existence check and the create is accepted by CreateDirectory without its ACL.
                if (!IsAdminOnly(at)) return null;
            }
            return at;
        }

        private static DirectorySecurity NewFolderSecurity()
        {
            var security = new DirectorySecurity();
            security.SetOwner(Administrators);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            const InheritanceFlags both = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(Administrators, FileSystemRights.FullControl, both,
                PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(LocalSystem, FileSystemRights.FullControl, both,
                PropagationFlags.None, AccessControlType.Allow));
            return security;
        }
    }
}
