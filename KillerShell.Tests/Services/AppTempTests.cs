using System;
using System.IO;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Services;

[Collection("Bundled module startup")]
public sealed class AppTempTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "ks-apptemp-" + Guid.NewGuid().ToString("N"));

    public AppTempTests()
    {
        Directory.CreateDirectory(_base);
        MainWindow.ElevatedBase = _base;
    }

    public void Dispose()
    {
        MainWindow.ElevatedBase = null;
        try { Directory.Delete(_base, recursive: true); } catch { }
    }

    [Fact]
    public void AnElevatedWindowNeverUsesAFolderTheUserCanWrite()
    {
        // On a host test run the folder this process makes is owned by the user, so it fails
        // the admin-only check and the elevated temp root refuses rather than falls back.
        string? root = null;
        try { root = AppTemp.Root(elevated: true); } catch (IOException) { }

        if (root != null) Assert.True(AdminOnlyFolder.IsAdminOnly(root));
        Assert.False(root != null && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)
                     && !AdminOnlyFolder.IsAdminOnly(root));
    }

    [Fact]
    public void AnUnelevatedWindowUsesTheUsersTemp()
    {
        Assert.Equal(Path.GetTempPath(), AppTemp.Root(elevated: false));
    }

    [Fact]
    public void ArchiveAndRecoveryTempFilesGoThroughAppTemp()
    {
        string dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "KillerShell.csproj"))) dir = Path.GetDirectoryName(dir)!;
        foreach (string file in new[] { "Services/ArchiveProvider.cs", "Services/SafeFileWrite.cs" })
            Assert.DoesNotContain("Path.GetTempPath()", File.ReadAllText(Path.Combine(dir, file)));
    }
}
