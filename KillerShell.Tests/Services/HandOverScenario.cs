using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What a launch does before it ends, up to the message it sends the open window (FolderToTabTests).</summary>
public static class HandOverScenario
{
    public static void Run()
    {
        string[] launch = ["--new-window", @"C:\Windows\."];
        string sent = "";
        Assert.False(TrayWake.ComesForward(launch));
        Assert.True(FolderToTab.TryHandOver(launch, global::KillerShell.Shell.MainWindow.IsElevated, (tab, _) => { sent = tab; return true; }, () => false));
        Assert.Equal("--cwd \"C:\\Windows\"", sent);
        Assert.False(Draws(), "Handing over started WPF's drawing.");
        _ = new WriteableBitmap(1, 1, 96, 96, PixelFormats.Bgra32, null);
        Assert.True(Draws(), "This check doesn't see WPF's drawing start.");
    }

    // WPF keeps its connection to the drawing thread in the dispatcher, from the first picture on.
    private static bool Draws()
        => typeof(Dispatcher).GetProperty("Reserved0", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Dispatcher.CurrentDispatcher) != null;
}
