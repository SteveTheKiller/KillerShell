using System;
using System.IO;
using System.Reflection;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// A .lnk's icon is drawn from the link itself, and the shell fetches a remote icon location or
// a remote target to draw it. Listing a folder must not reach out to \\host\share for that.
public sealed class ShortcutIconTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ks-lnk-" + Guid.NewGuid().ToString("N"));

    public ShortcutIconTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string Shortcut(string name, string target, string? icon)
    {
        string path = Path.Combine(_dir, name);
        var shellType = Type.GetTypeFromProgID("WScript.Shell")!;
        object shell = Activator.CreateInstance(shellType)!;
        object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
        var linkType = link.GetType();
        linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
        if (icon != null) linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { icon });
        linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        return path;
    }

    [Fact]
    public void ARemoteIconLocationIsNotResolved()
    {
        string lnk = Shortcut("remote-icon.lnk", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\notepad.exe",
                              @"\\ks-icon.invalid\share\x.ico,0");

        Assert.True(IconCache.ShortcutReachesRemote(lnk));
    }

    [Fact]
    public void ARemoteTargetIsNotResolved()
    {
        string lnk = Shortcut("remote-target.lnk", @"\\ks-icon.invalid\share\tool.exe", null);

        Assert.True(IconCache.ShortcutReachesRemote(lnk));
    }

    [Fact]
    public void ALocalShortcutKeepsItsOwnIcon()
    {
        string lnk = Shortcut("local.lnk", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\notepad.exe", null);

        Assert.False(IconCache.ShortcutReachesRemote(lnk));
    }
}
