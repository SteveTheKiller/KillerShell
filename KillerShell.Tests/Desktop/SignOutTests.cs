using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class SignOutTests
{
    [Fact]
    public Task ACanceledSignOutLeavesTheDesktopRunning()
        => RuntimeComponentProcess.Run(nameof(SignOutScenario));
}

/// <summary>Sends a real application the messages Windows sends at sign-out. It shows nothing and signs nobody out.</summary>
public static class SignOutScenario
{
    private const int QueryEndSession = 0x11, EndSession = 0x16;

    private delegate bool Each(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(int thread, Each each, IntPtr state);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        int left = 0;
        bool exited = false;
        app.Exit += (_, _) => exited = true;
        // WPF makes the window that hears about sign-out when it runs.
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            DesktopStart.LeaveAtSignOut(app, () => left++);

            // Another program says no, so Windows asks and then says it is not happening.
            Assert.All(Send(QueryEndSession, 0), answer => Assert.NotEqual(IntPtr.Zero, answer));
            Send(EndSession, 0);
            Pump();
            Assert.Equal((0, false), (left, exited));

            Send(QueryEndSession, 0);
            Send(EndSession, 1);
            Assert.Equal(1, left);
            app.Shutdown();
        }));
        app.Run();
    }

    private static List<IntPtr> Send(int message, int wParam)
    {
        var windows = new List<IntPtr>();
        EnumThreadWindows(GetCurrentThreadId(), (window, _) => { windows.Add(window); return true; }, IntPtr.Zero);
        return windows.ConvertAll(window => SendMessage(window, message, (IntPtr)wParam, IntPtr.Zero));
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
