using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A maximized window fills the work area of the screen it is on. With screens of different sizes Windows
/// proposes another size: too big from the maximize button, and the other screen's when Win+Shift+an arrow moves it.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class MaximizedBoundsTests
{
    [Fact]
    public Task AMaximizedWindowFillsTheScreenItIsOn()
        => RuntimeComponentProcess.Run(nameof(MaximizedBoundsScenario));
}

public static class MaximizedBoundsScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        MainWindow window = fixture.Window;
        IntPtr hwnd = new WindowInteropHelper(window).Handle;

        foreach (Bounds work in WorkAreas())
        {
            var place = new Bounds { Left = work.Left + 40, Top = work.Top + 40, Right = work.Left + 940, Bottom = work.Top + 640 };
            Propose(hwnd, place.Left, place.Top, place.Width, place.Height);
            Settles(hwnd, place, "placed");

            window.WindowState = WindowState.Maximized;
            Settles(hwnd, work, "maximized");

            // What Windows proposed on a 2560x1440 screen beside a 1920x1080 main one, and on the way back.
            Propose(hwnd, work.Left, work.Top, work.Width + 640, work.Height + 68);
            Settles(hwnd, work, "proposed too big");
            Propose(hwnd, work.Left - 7, work.Top - 7, work.Width + 640, work.Height + 360);
            Settles(hwnd, work, "proposed the bigger screen's size, 7 px off");
            Propose(hwnd, work.Left, work.Top, work.Width - 640, work.Height - 360);
            Settles(hwnd, work, "proposed the smaller screen's size");

            window.WindowState = WindowState.Normal;
            Settles(hwnd, place, "restored");

            // Only a maximized window is held to its screen. Anyone may stretch a normal one past the edge.
            Propose(hwnd, work.Left, work.Top, work.Width + 10, 600);
            Settles(hwnd, new Bounds { Left = work.Left, Top = work.Top, Right = work.Right + 10, Bottom = work.Top + 600 }, "stretched");
        }
    }

    private static void Settles(IntPtr hwnd, Bounds expected, string what)
        => ShellWindowFixture.PumpUntil(() => Near(Now(hwnd), expected),
            diagnostic: () => what + ": wanted " + expected + ", got " + Now(hwnd));

    // On a screen with another scale, Windows converts the numbers it gives this process and can round one either way.
    private static bool Near(Bounds a, Bounds b)
        => Math.Abs(a.Left - b.Left) <= 1 && Math.Abs(a.Top - b.Top) <= 1
            && Math.Abs(a.Right - b.Right) <= 1 && Math.Abs(a.Bottom - b.Bottom) <= 1;

    private static Bounds Now(IntPtr hwnd)
    {
        Assert.True(GetWindowRect(hwnd, out Bounds bounds));
        return bounds;
    }

    private static void Propose(IntPtr hwnd, int left, int top, int width, int height)
        => Assert.True(SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height, 0x0014)); // no z-order change, no activation

    private static List<Bounds> WorkAreas()
    {
        var found = new List<Bounds>();
        MonitorSeen each = (IntPtr monitor, IntPtr _, ref Bounds _, IntPtr _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info)) found.Add(info.Work);
            return true;
        };
        Assert.True(EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, each, IntPtr.Zero));
        Assert.NotEmpty(found);
        return found;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public override readonly string ToString() => Left + "," + Top + " " + Width + "x" + Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor, Work;
        public uint Flags;
    }

    private delegate bool MonitorSeen(IntPtr monitor, IntPtr dc, ref Bounds bounds, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorSeen each, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
