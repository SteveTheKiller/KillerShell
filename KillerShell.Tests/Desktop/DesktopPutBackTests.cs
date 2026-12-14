using System;
using System.Diagnostics;
using System.Threading;
using KillerShell.Desktop;
using KillerShell.Tests.Safety;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The real keeper, taskbar and desktop, on a test VM: however they end, Windows' own desktop comes back.</summary>
[Trait("Category", "Window")]
public sealed class DesktopPutBackTests
{
    private static readonly string Image = typeof(App).Assembly.Location;

    [ChangesWindowsFact]
    public void AfterTheyAreAskedToLeave() => Check(withWindow: false, () =>
    {
        using var exit = Start(DesktopSession.ExitArgument);
        Assert.True(exit.WaitForExit(30000));
        Assert.Equal(0, exit.ExitCode);
    });

    /// <summary>Nothing of them is left to put it back, so the KillerShell window that is still open has to.</summary>
    [ChangesWindowsFact]
    public void AfterBothAreEndedWhileAWindowIsOpen() => Check(withWindow: true, () =>
    {
        Thread.Sleep(15000);   // past the one look a starting window takes
        EndBoth();
    });

    private static void Check(bool withWindow, Action leave)
    {
        Assert.False(DesktopSession.IsRunning(), "A KillerShell taskbar is already running here.");
        string? before = App.GetSetting(Desks.Setting);
        Process? window = null;
        App.SetSetting(Desks.Setting, "1");
        try
        {
            Start(DesktopSession.KeeperArgument).Dispose();
            Assert.True(Within(60, () => WindowsDesktop.Real.IsHidden), "Windows' own desktop was never hidden.");
            if (withWindow) window = Start("--new-window");
            leave();
            Assert.True(Within(40, () => !WindowsDesktop.Real.IsHidden), "Windows' own desktop is still hidden.");
            Assert.False(DesktopSession.IsRunning());
        }
        finally
        {
            if (window != null) { End(window); window.Dispose(); }
            EndBoth();
            App.SetSetting(Desks.Setting, before ?? "");
            WindowsTaskbar.PutBackIfNobodyElseWill();
        }
    }

    private static Process Start(string arguments) => Process.Start(new ProcessStartInfo(Image, arguments) { UseShellExecute = false })!;

    /// <summary>Each starts the other again when it finds it gone, so this goes on until neither is there.</summary>
    private static void EndBoth()
    {
        for (int quiet = 0; quiet < 10; quiet++)
        {
            foreach (var process in Process.GetProcessesByName("KillerShell"))
                using (process)
                    if (DesktopSession.IsMember(process)) { End(process); quiet = 0; }
            Thread.Sleep(100);
        }
    }

    private static void End(Process process)
    {
        try { process.Kill(); process.WaitForExit(5000); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
    }

    private static bool Within(int seconds, Func<bool> done)
    {
        var waited = Stopwatch.StartNew();
        while (!done())
        {
            if (waited.Elapsed.TotalSeconds > seconds) return false;
            Thread.Sleep(200);
        }
        return true;
    }
}
