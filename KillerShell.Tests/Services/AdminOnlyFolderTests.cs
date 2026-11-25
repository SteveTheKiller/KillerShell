using System;
using System.IO;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// An elevated KillerShell runs PowerShell code and writes temp files only from folders that a
// medium-integrity process cannot write. %ProgramData% lets any user create a subfolder and own
// it, so an existing folder is trusted only when an administrator or SYSTEM owns it and nobody
// else can write it.
public sealed class AdminOnlyFolderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ks-admin-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path.Combine(_dir, "link"))) Directory.Delete(Path.Combine(_dir, "link"));
            Directory.Delete(_dir, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void AFolderTheUserCreatedIsNotTrusted()
    {
        Directory.CreateDirectory(_dir);

        Assert.False(AdminOnlyFolder.IsAdminOnly(_dir));
    }

    [Fact]
    public void System32IsTrusted()
    {
        Assert.True(AdminOnlyFolder.IsAdminOnly(Environment.GetFolderPath(Environment.SpecialFolder.System)));
    }

    [Fact]
    public void AJunctionToSystem32IsNotTrusted()
    {
        Directory.CreateDirectory(_dir);
        string link = Path.Combine(_dir, "link");
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe",
            "/c mklink /J \"" + link + "\" \"" + Environment.GetFolderPath(Environment.SpecialFolder.System) + "\"")
        { CreateNoWindow = true, UseShellExecute = false };
        using (var p = System.Diagnostics.Process.Start(psi)!) p.WaitForExit();
        Assert.True(Directory.Exists(link));

        Assert.False(AdminOnlyFolder.IsAdminOnly(link));
    }

    [Fact]
    public void AMissingFolderIsNotTrusted()
    {
        Assert.False(AdminOnlyFolder.IsAdminOnly(Path.Combine(_dir, "nope")));
    }

    [UnelevatedFact]
    public void EnsureRefusesAFolderAnUnelevatedUserCreates()
    {
        // Unelevated, the new folder's owner is this user, so the check after creating it fails
        // and the caller gets nothing to run code from. Elevated, the same call yields a folder
        // owned by Administrators (checked on the lab VM).
        Assert.Null(AdminOnlyFolder.Ensure(_dir, "Modules", "1.0"));
    }

    [ElevatedFact]
    public void EnsureGivesAnAdminOnlyFolderWhenElevated()
    {
        Directory.CreateDirectory(_dir);

        string? made = AdminOnlyFolder.Ensure(_dir, "KillerShell", "Elevated");

        Assert.NotNull(made);
        Assert.True(AdminOnlyFolder.IsAdminOnly(made!));
    }

    [ElevatedFact]
    public void EnsureRefusesAFolderAPlainUserMadeFirstEvenWhenElevated()
    {
        // The pre-created %ProgramData%\KillerShell case: inherited Users write access stands in
        // for the folder a medium process made and still controls.
        Directory.CreateDirectory(Path.Combine(_dir, "KillerShell"));
        var sec = new DirectoryInfo(Path.Combine(_dir, "KillerShell")).GetAccessControl();
        sec.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null),
            System.Security.AccessControl.FileSystemRights.Modify, System.Security.AccessControl.AccessControlType.Allow));
        new DirectoryInfo(Path.Combine(_dir, "KillerShell")).SetAccessControl(sec);

        Assert.Null(AdminOnlyFolder.Ensure(_dir, "KillerShell", "Elevated"));
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class ElevatedFactAttribute : FactAttribute
{
    public ElevatedFactAttribute()
    {
        using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (!new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            Skip = "Needs an elevated test run (lab VM).";
    }
}

/// <summary>A fact about what an unelevated process gets; an elevated run cannot observe it.</summary>
public sealed class UnelevatedFactAttribute : FactAttribute
{
    public UnelevatedFactAttribute()
    {
        using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            Skip = "Needs an unelevated test run.";
    }
}
