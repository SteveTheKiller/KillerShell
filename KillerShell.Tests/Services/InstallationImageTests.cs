using System;
using System.IO;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class InstallationImageTests
{
    // The Install button takes the same per-folder lease as the silent install and the update
    // helpers, so an install and an update of one folder never publish over each other.
    [Fact]
    public void TheInteractiveInstallRefusesWhileTheFolderIsLeased()
    {
        string folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "lease-" + Guid.NewGuid().ToString("N"));
        using var held = new System.Threading.ManualResetEventSlim();
        using var release = new System.Threading.ManualResetEventSlim();
        var holder = new System.Threading.Thread(() =>
        {
            using (KillerFamily.Deployment.InstallerExitCodes.Acquire("KillerShell", folder))
            {
                held.Set();
                release.Wait(TimeSpan.FromSeconds(30));
            }
        });
        holder.Start();
        try
        {
            Assert.True(held.Wait(TimeSpan.FromSeconds(10)));
            bool installed = false;
            Assert.ThrowsAny<Exception>(() => App.InstallUnderLease(folder, () => installed = true));
            Assert.False(installed);
        }
        finally
        {
            release.Set();
            holder.Join();
        }

        bool ran = false;
        App.InstallUnderLease(folder, () => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public void LockedBackupStillPublishesAndRetainsBothImages()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string source = Path.Combine(root, "candidate.exe");
        string target = Path.Combine(root, "KillerShell.exe");
        File.WriteAllText(source, "complete candidate");
        File.WriteAllText(target, "previous image");
        string? backup = null;
        try
        {
            // The backup is held open, as the image of a still-running previous copy is, so it
            // cannot be retired. Publication must still succeed and report the leftover.
            string? warning = InstallationImage.Publish(source, target, path =>
            {
                backup = path;
                using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                File.Delete(path);
            });

            Assert.NotNull(backup);
            Assert.Equal("previous image", File.ReadAllText(backup!));
            Assert.Equal("complete candidate", File.ReadAllText(target));
            Assert.Equal("complete candidate", File.ReadAllText(source));
            Assert.NotNull(warning);
            Assert.Contains("Recovery image: " + backup, warning);
            Assert.Contains("Installation image was published", warning);

            // Once the old copy has exited, the next publish retires the backup.
            Assert.Null(InstallationImage.Publish(source, target));
            Assert.False(File.Exists(backup), "The retained backup was not retired once it was free.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void FailedInstallationCopyPreservesThePreviousExecutable()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string source = Path.Combine(root, "candidate.exe");
        string target = Path.Combine(root, "KillerShell.exe");
        byte[] previous = System.Text.Encoding.ASCII.GetBytes(new string('O', 8192));
        byte[] candidate = System.Text.Encoding.ASCII.GetBytes(new string('N', 16384));
        try
        {
            File.WriteAllBytes(source, candidate);
            File.WriteAllBytes(target, previous);
            using (var held = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                held.Lock(4096, 4096);
                try { Assert.ThrowsAny<IOException>(() => InstallationImage.Publish(source, target)); }
                finally { held.Unlock(4096, 4096); }
            }
            Assert.Equal(previous, File.ReadAllBytes(target));
            string recovery = Assert.Single(Directory.GetFiles(root, "KillerShell.exe.new-*"));
            Assert.Equal(candidate, File.ReadAllBytes(recovery));

            InstallationImage.Publish(source, target);

            Assert.Equal(candidate, File.ReadAllBytes(target));
            Assert.Empty(Directory.GetFiles(root, "KillerShell.exe.old-*"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    // The elevated silent install checks the signature of the running image it holds open, and that
    // stream is opened from a handle. On .NET Framework such a stream's Name is the text "[Unknown]",
    // so checking that name rejected every signed release (1625) and broke the winget validation.
    // The path checked has to be the held file's own.
    [Fact]
    public void TheSignatureCheckReadsTheHeldFileItself()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "held.exe");
        File.WriteAllText(file, "held image bytes");
        try
        {
            using (var byPath = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var held = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(
                       DuplicateReadHandle(byPath.SafeFileHandle), true), FileAccess.Read))
            {
                string path = InstallationImage.SignaturePath(held);
                Assert.NotEqual("[Unknown]", path);
                // Readable while the held handle denies writers, and it is the same file.
                Assert.Equal("held image bytes", File.ReadAllText(path));
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    // Readiness check for the silent install (winget's validation runs exactly this). The release exe
    // is only signed inside release.ps1, so this runs the whole publish step on another program that
    // carries an embedded Authenticode signature, held open from a handle the way the running image
    // is, with that program's publisher standing in for ours. 1.7.0 failed here with 1625.
    [Fact]
    public void TheSilentInstallPublishesARealSignedImageHeldFromAHandle()
    {
        string signed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        Assert.True(File.Exists(signed), "The readiness check needs an Authenticode-signed exe at " + signed + ".");
        string publisher = CodeSignature.GetVerifiedSigner(signed).subject;
        Assert.NotEqual("(not signed)", publisher);

        string root = Path.Combine(Path.GetTempPath(), "KillerShell-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string target = Path.Combine(root, "KillerShell.exe");
        try
        {
            using (var byPath = new FileStream(signed, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Null(InstallationImage.PublishHeldImage(HeldFromHandle(byPath), target,
                    signer => signer.valid && CodeSignature.SamePublisher(signer.subject, publisher)));
            }
            Assert.Equal(File.ReadAllBytes(signed), File.ReadAllBytes(target));

            // A signer the check does not trust publishes nothing.
            File.Delete(target);
            using (var byPath = new FileStream(signed, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Throws<System.Security.SecurityException>(() =>
                    InstallationImage.PublishHeldImage(HeldFromHandle(byPath), target, _ => false));
            }
            Assert.False(File.Exists(target));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static FileStream HeldFromHandle(FileStream byPath)
        => new(new Microsoft.Win32.SafeHandles.SafeFileHandle(DuplicateReadHandle(byPath.SafeFileHandle), true), FileAccess.Read);

    private static IntPtr DuplicateReadHandle(Microsoft.Win32.SafeHandles.SafeFileHandle source)
    {
        IntPtr process = GetCurrentProcess();
        if (!DuplicateHandle(process, source.DangerousGetHandle(), process, out IntPtr copy, 0, false, 2 /* DUPLICATE_SAME_ACCESS */))
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        return copy;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess,
        out IntPtr target, uint access, bool inherit, uint options);

    [Fact]
    public void FreshInstallationPublishesTheCompleteCandidate()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "candidate.exe");
            string target = Path.Combine(root, "KillerShell.exe");
            File.WriteAllText(source, "complete candidate image");

            InstallationImage.Publish(source, target);

            Assert.Equal("complete candidate image", File.ReadAllText(target));
            Assert.Empty(Directory.GetFiles(root, "KillerShell.exe.new-*"));
            Assert.Empty(Directory.GetFiles(root, "KillerShell.exe.old-*"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
