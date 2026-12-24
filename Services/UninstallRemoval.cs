using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace KillerShell.Services
{
    /// <summary>Removes the fixed image, the generated icons and verified publication recovery files.</summary>
    internal static class UninstallRemoval
    {
        // Raw inherited ACLs can retain generic rights instead of mapped file rights.
        private const uint GenericAll = 0x10000000;
        private const uint GenericWrite = 0x40000000;

        internal sealed class EnvironmentBoundary
        {
            internal Func<Environment.SpecialFolder, string> Folder = Environment.GetFolderPath;
            /// <summary>Stands in for the last step, which gets rid of the removed exe.</summary>
            internal Action<string>? Cleanup;
            internal Action<string> DeleteAtRestart = path =>
            {
                const uint delayUntilRestart = 0x4;
                if (!MoveFileEx(path, null, delayUntilRestart)) throw LastError();
            };
            internal Func<Process[]> Processes = () => Process.GetProcessesByName("KillerShell");
            internal Func<string, DirectorySecurity> ReadDirectorySecurity = path =>
                Directory.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access);
            internal Func<string, FileSecurity> ReadFileSecurity = path =>
                File.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access);
            internal Func<SecurityIdentifier?> ReadCreatorOwner = () =>
            {
                using var identity = WindowsIdentity.GetCurrent();
                return identity.Owner;
            };
            // This user's keeper and taskbar (Desktop/DesktopSession.cs).
            internal Func<Process, bool> IsDesktopProcess = Desktop.DesktopSession.IsMember;
            internal Func<string, bool> StopDesktop = image => Desktop.DesktopSession.Stop(image);
            internal Action<string> StartDesktop = image => Desktop.DesktopSession.Start(image);
            /// <summary>Runs once the app is gone, and never when the removal was refused or backed out.</summary>
            internal Action WhenRemoved = () => { };
        }

        /// <summary>What the user is told when an uninstall didn't go through.</summary>
        internal static string FailureMessage(Exception failure, Func<string, string> loc)
            => failure is StillRunningException ? loc("Str_Dlg_UninstallStillRunning")
                : string.Format(loc("Str_Dlg_UninstallFailed"), failure.Message);

        /// <summary>KillerShell itself is in the way. The code is what the uninstall exits with.</summary>
        internal sealed class StillRunningException : System.ComponentModel.Win32Exception
        {
            internal StillRunningException(int code = KillerFamily.Deployment.InstallerExitCodes.Busy) : base(code) { }
        }

        internal static void Remove(bool machine)
        {
            using var removal = Begin(machine);
            removal.Commit();
        }

        internal static Transaction Begin(bool machine, Process? authenticatedCoordinator = null)
            => Begin(machine, new EnvironmentBoundary(), authenticatedCoordinator);

        internal static Transaction Begin(bool machine, EnvironmentBoundary environment, Process? authenticatedCoordinator = null)
        {
            string parent = machine
                ? environment.Folder(Environment.SpecialFolder.ProgramFiles)
                : Path.Combine(environment.Folder(Environment.SpecialFolder.LocalApplicationData), "Programs");
            string directory = Path.Combine(parent, "KillerShell");
            string image = Path.Combine(directory, "KillerShell.exe");
            string[] icons = Array.ConvertAll(App.FileKinds, kind => Path.Combine(directory, kind.IconFile));
            RejectLinks(directory);
            if (machine) ValidateMachineSecurity(directory, parent, environment, validateRecoveryOwner: true);
            // The exe is often the program running this, and Windows moves a running exe but won't delete it.
            // A just-me one can stay in Temp, which is normally on the same drive and gets cleaned up. An
            // all-users one stays in Program Files, where only an administrator can touch it, until a restart.
            string imageParent = machine ? parent
                : Path.Combine(environment.Folder(Environment.SpecialFolder.LocalApplicationData), "Temp");
            Action<string> cleanup = environment.Cleanup ?? (path =>
            {
                try { File.Delete(path); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    if (machine) environment.DeleteAtRestart(path);
                }
            });
            var transaction = new Transaction(directory, image, parent, imageParent, cleanup, environment.WhenRemoved);
            if (!Directory.Exists(directory)) return transaction;
            var recoveries = RecoveryImages.Read(image);
            var ownedRecovery = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var recovery in recoveries)
            {
                recovery.Verify();
                ownedRecovery.Add(recovery.Record);
                ownedRecovery.Add(recovery.Image);
            }
            var leftovers = ExecutableDeployment.UninstallLeftovers(directory, Path.GetFileName(image));
            foreach (string name in leftovers) ownedRecovery.Add(Path.Combine(directory, name));
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                if (!string.Equals(entry, image, StringComparison.OrdinalIgnoreCase)
                    && !Array.Exists(icons, icon => string.Equals(entry, icon, StringComparison.OrdinalIgnoreCase))
                    && !ownedRecovery.Contains(entry))
                    throw new IOException("The installation contains unrelated files. They were preserved.");
            // The keeper and the taskbar run all the time and restart each other, so they are asked to
            // leave, and only once nothing else is in the way.
            bool desktop = false;
            foreach (var process in environment.Processes())
                using (process)
                {
                    if (process.Id == Process.GetCurrentProcess().Id) continue;
                    try
                    {
                        if (string.Equals(LoadedImage(process), image, StringComparison.OrdinalIgnoreCase)
                            && !IsAuthenticatedCoordinator(process, authenticatedCoordinator, image))
                        {
                            if (environment.IsDesktopProcess(process)) desktop = true;
                            else if (!HasClosed(process))
                                throw new StillRunningException();
                        }
                    }
                    catch (InvalidOperationException) { /* Exited before inspection. */ }
                    catch (System.ComponentModel.Win32Exception unreadable) when (unreadable is not StillRunningException)
                    {
                        // Open, and Windows won't say from where: as administrator, for one, or for another user.
                        throw new StillRunningException(unreadable.NativeErrorCode);
                    }
                }
            if (desktop)
            {
                if (!environment.StopDesktop(image))
                    throw new StillRunningException();
                transaction.RestartDesktop = environment.StartDesktop;
            }
            try
            {
                // Uninstall explicitly retires failed candidates too. Finish this before
                // detaching the installed image so cleanup failure leaves a working install.
                foreach (var recovery in recoveries) recovery.Remove();
                foreach (string name in leftovers)
                {
                    string path = Path.Combine(directory, name);
                    RejectLinks(path);
                    File.Delete(path);
                }
                foreach (string icon in icons) RejectLinks(icon);
                if (File.Exists(image))
                {
                    RejectLinks(image);
                    transaction.StageImage();
                }
                foreach (string icon in icons)
                    if (File.Exists(icon)) transaction.StageIcon(icon);
                Directory.Delete(directory, recursive: false);
                if (Directory.Exists(directory) || File.Exists(image))
                    throw new IOException("The installation could not be removed.");
                return transaction;
            }
            catch (Exception error)
            {
                transaction.Rollback(error);
                throw;
            }
        }

        /// <summary>The exe a process was started from. For its first few milliseconds a process has no
        /// module list yet and .NET throws a null reference, or the list has ntdll.dll and not the exe, so
        /// this asks again until the exe is there. One that is closing can't be read either, and the answer
        /// is null once it has. QueryFullProcessImageName is never early, but it gives the new name of an
        /// exe an update has renamed.</summary>
        internal static string? LoadedImage(Process process)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    string? image = process.MainModule?.FileName;
                    if (!string.Equals(Path.GetExtension(image), ".dll", StringComparison.OrdinalIgnoreCase)) return image;
                }
                catch (NullReferenceException) { /* no list yet */ }
                catch (System.ComponentModel.Win32Exception)
                {
                    if (HasClosed(process)) return null;
                    if (attempt >= 100) throw;
                }
                // Still no answer, so it can't be ruled out either.
                if (attempt >= 100) throw new System.ComponentModel.Win32Exception(KillerFamily.Deployment.InstallerExitCodes.Busy);
                System.Threading.Thread.Sleep(20);
                process.Refresh();   // the unfinished list is kept until then
            }
        }

        /// <summary>False for a program Windows won't say this about.</summary>
        private static bool HasClosed(Process process)
        {
            try { return process.HasExited; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        private static bool IsAuthenticatedCoordinator(Process candidate, Process? coordinator, string image)
        {
            if (coordinator == null || candidate.Id != coordinator.Id) return false;
            _ = coordinator.Handle;
            return !coordinator.HasExited && !candidate.HasExited
                && candidate.StartTime.ToUniversalTime().Ticks == coordinator.StartTime.ToUniversalTime().Ticks
                && string.Equals(coordinator.MainModule?.FileName, image, StringComparison.OrdinalIgnoreCase);
        }

        internal static void ValidateMachineImage(string expectedImage)
            => ValidateMachineImage(expectedImage, new EnvironmentBoundary());

        internal static void ValidateMachineImage(string expectedImage, EnvironmentBoundary environment)
        {
            string parent = environment.Folder(Environment.SpecialFolder.ProgramFiles);
            string directory = Path.Combine(parent, "KillerShell");
            if (!string.Equals(Path.GetFullPath(expectedImage), Path.Combine(directory, "KillerShell.exe"), StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("The uninstall image is outside the fixed machine installation.");
            RejectLinks(expectedImage);
            ValidateMachineSecurity(directory, parent, environment);
        }

        private static void ValidateMachineSecurity(string directory, string parent, EnvironmentBoundary environment,
            bool validateRecoveryOwner = false)
        {
            if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(directory)), Path.GetFullPath(parent), StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("The uninstall directory is outside its trusted parent.");
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            SecurityIdentifier? installer = null;
            try { installer = (SecurityIdentifier)new NTAccount("NT SERVICE", "TrustedInstaller").Translate(typeof(SecurityIdentifier)); }
            catch (IdentityNotMappedException) { }
            bool Trusted(IdentityReference? sid) => sid != null && (sid.Equals(system) || sid.Equals(administrators) || sid.Equals(installer));
            // The pre-elevation image check cannot know the later creating token.
            // Begin checks it before any removal can require newly created recovery objects.
            if (validateRecoveryOwner && !Trusted(environment.ReadCreatorOwner()))
                throw new UnauthorizedAccessException("Machine uninstall recovery requires a trusted creating owner.");
            var creatorOwner = new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null);
            const uint fileWrites = GenericAll | GenericWrite | (uint)(FileSystemRights.Write
                | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership);
            const uint pathControl = GenericAll | (uint)(FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
                | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership);
            for (string? item = directory; !string.IsNullOrEmpty(item); item = Path.GetDirectoryName(item))
            {
                if (!Directory.Exists(item)) continue;
                var security = environment.ReadDirectorySecurity(item);
                if (!Trusted(security.GetOwner(typeof(SecurityIdentifier))))
                    throw new UnauthorizedAccessException("The machine uninstall path is not owned by a trusted administrator or system principal.");
                bool installation = string.Equals(item, directory, StringComparison.OrdinalIgnoreCase);
                bool immediateParent = string.Equals(item, parent, StringComparison.OrdinalIgnoreCase);
                uint dangerous = pathControl;
                if (installation || immediateParent) dangerous |= fileWrites;
                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                {
                    if (rule.AccessControlType != AccessControlType.Allow || Trusted(rule.IdentityReference)) continue;
                    uint rights = unchecked((uint)rule.FileSystemRights);
                    bool effective = (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0;
                    // Rollback creates a directory and may recreate its icons. Moved files
                    // retain their ACLs; only the immediate parent's inheritance applies.
                    bool reachesDirectory = (rule.InheritanceFlags & InheritanceFlags.ContainerInherit) != 0;
                    bool reachesIcon = (rule.InheritanceFlags & InheritanceFlags.ObjectInherit) != 0
                        && (rule.PropagationFlags & PropagationFlags.NoPropagateInherit) == 0;
                    bool unsafeRecovery = immediateParent
                        && ((reachesDirectory && (rights & (fileWrites | pathControl)) != 0)
                            || (reachesIcon && (rights & fileWrites) != 0))
                        && !rule.IdentityReference.Equals(creatorOwner);
                    if ((effective && (rights & dangerous) != 0) || unsafeRecovery)
                        throw new UnauthorizedAccessException("The machine uninstall path permits changes by an untrusted principal.");
                }
            }
            foreach (string file in Directory.Exists(directory) ? Directory.EnumerateFiles(directory) : Array.Empty<string>())
            {
                RejectLinks(file);
                if (!File.Exists(file)) continue;
                var security = environment.ReadFileSecurity(file);
                if (!Trusted(security.GetOwner(typeof(SecurityIdentifier)))) throw new UnauthorizedAccessException("The uninstall file owner is not trusted.");
                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                    if (rule.AccessControlType == AccessControlType.Allow
                        && (unchecked((uint)rule.FileSystemRights) & fileWrites) != 0
                        && !Trusted(rule.IdentityReference)) throw new UnauthorizedAccessException("The uninstall file is writable by an untrusted principal.");
            }
        }

        internal sealed class Transaction : IDisposable
        {
            /// <summary>An icon that was moved out of the way, and its bytes once that file is deleted too.</summary>
            private sealed class DetachedIcon(string path, string detached)
            {
                internal readonly string Path = path, Detached = detached;
                internal byte[]? RecoveryBytes;
            }

            private readonly string _directory, _image, _parent, _imageParent;
            private readonly Action<string> _cleanup;
            private readonly Action _whenRemoved;
            private readonly List<DetachedIcon> _icons = [];
            private string? _detachedImage;
            private bool _finished;
            /// <summary>Set when the taskbar was stopped for this: a removal that backs out starts it again.</summary>
            internal Action<string>? RestartDesktop;
            internal string? RecoveryImagePath => _detachedImage != null && File.Exists(_detachedImage) ? _detachedImage : null;
            internal Transaction(string directory, string image, string parent, string imageParent, Action<string> cleanup, Action whenRemoved)
            { _directory=directory; _image=image; _parent=parent; _imageParent=imageParent; _cleanup=cleanup; _whenRemoved=whenRemoved; }
            internal void StageImage()
            {
                Directory.CreateDirectory(_imageParent);
                string destination = Path.Combine(_imageParent, ".KillerShell-uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
                // File.Move copies when Temp is on another drive, and leaves a running exe where it was.
                if (!MoveFileEx(_image, destination, 0)) throw LastError();
                _detachedImage = destination;
            }
            internal void StageIcon(string icon)
            {
                string destination = Path.Combine(_parent, ".KillerShell-uninstall-" + Guid.NewGuid().ToString("N") + ".ico");
                File.Move(icon, destination);
                _icons.Add(new DetachedIcon(icon, destination));
            }
            internal void Commit()
            {
                if (_finished) throw new InvalidOperationException("The uninstall transaction has already finished.");
                try
                {
                    if (Directory.Exists(_directory) || File.Exists(_directory) || File.Exists(_image)) throw new IOException("A replacement installation appeared. It was preserved.");
                    foreach (var icon in _icons)
                    {
                        icon.RecoveryBytes = File.ReadAllBytes(icon.Detached);
                        File.Delete(icon.Detached);
                    }
                    if (_detachedImage != null) _cleanup(_detachedImage);
                    _finished = true;
                }
                catch (Exception error) { Rollback(error); throw; }
                _whenRemoved();
            }
            internal void Rollback(Exception? original = null)
            {
                if (_finished) return;
                _finished = true;
                Exception? recoveryError = null;
                try
                {
                    RejectLinks(_directory);
                    if (_detachedImage != null || _icons.Count > 0) Directory.CreateDirectory(_directory);
                    if (_detachedImage != null && File.Exists(_detachedImage)) File.Move(_detachedImage, _image);
                }
                catch (Exception error) { recoveryError = error; }
                // Each on its own, so one that can't go back doesn't keep the others away.
                foreach (var icon in _icons)
                    try
                    {
                        RejectLinks(_directory);
                        if (File.Exists(icon.Detached)) File.Move(icon.Detached, icon.Path);
                        else if (icon.RecoveryBytes != null)
                        {
                            using var restored = new FileStream(icon.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                            restored.Write(icon.RecoveryBytes, 0, icon.RecoveryBytes.Length);
                            restored.Flush(true);
                        }
                    }
                    catch (Exception error) { recoveryError = recoveryError == null ? error : new AggregateException(recoveryError, error); }
                if (File.Exists(_image)) RestartDesktop?.Invoke(_image);
                if (recoveryError != null)
                    throw new IOException("Uninstall recovery is incomplete. Image recovery location: "
                        + (RecoveryImagePath ?? (File.Exists(_image) ? _image : "none"))
                        + ". Icon recovery location: " + (IconLocations() is { Length: > 0 } places ? places : "none") + ". " + original?.Message,
                        original == null ? recoveryError : new AggregateException(original, recoveryError));
            }
            private string IconLocations() => string.Join(", ", _icons
                .Select(icon => File.Exists(icon.Detached) ? icon.Detached : icon.Path).Where(File.Exists));
            public void Dispose() => Rollback();
        }

        private static void RejectLinks(string path)
        {
            for (string? item = path; !string.IsNullOrEmpty(item); item = Path.GetDirectoryName(item))
                if ((Directory.Exists(item) || File.Exists(item)) &&
                    (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException("Uninstall cannot traverse a linked installation path.");
        }

        private static IOException LastError()
        {
            int error = Marshal.GetLastWin32Error();
            return new IOException(new System.ComponentModel.Win32Exception(error).Message, unchecked((int)0x80070000) | error);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string source, string? destination, uint flags);
    }
}
