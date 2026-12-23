using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A window that names an app belongs to that app on KillerShell's taskbar. One that only names its own file, as
/// KillerShell's do for Windows' taskbar, stays with its program and with the program's pin.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class WindowAppIdWindowTests
{
    [Fact]
    public Task AWindowNamingItsOwnFileStaysWithItsProgram() => RuntimeComponentProcess.Run(nameof(WindowAppIdScenario));
}

public static class WindowAppIdScenario
{
    public static void Run()
    {
        TaskApp plain = Of(null);
        Assert.Equal("Killer.Test.App", Of("Killer.Test.App").Id);
        Assert.Equal(plain.Id, Of(PackageIdentity.TaskbarId(Process.GetCurrentProcess().MainModule!.FileName)).Id);
    }

    /// <summary>Asked about a window of its own each time, because the answer is remembered while a window is open.</summary>
    private static TaskApp Of(string? id)
    {
        var window = new Window { Width = 200, Height = 100 };
        IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
        using var apps = new WindowApps(() => { });
        try
        {
            if (id != null) WindowAppId.Set(handle, id);
            Assert.Equal(id ?? "", WindowAppId.Of(handle));
            TaskApp found = TaskApp.Unknown;
            ShellWindowFixture.PumpUntil(() => (found = apps.Of(handle)).Known);
            if (id != null) WindowAppId.Set(handle, null);
            Assert.Equal("", WindowAppId.Of(handle));
            return found;
        }
        finally { window.Close(); }
    }
}
