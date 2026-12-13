using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerShell.Services;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Windows' own right-click menu fills some submenus only as they open, and asks the window to pass that on.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class WindowsMenuTests
{
    [Fact]
    public Task SubmenusFillAsTheyOpen()
        => RuntimeComponentProcess.Run(nameof(WindowsMenuScenario), 60000);
}

public static class WindowsMenuScenario
{
    private const uint InitMenuPopup = 0x117, GetMenuHandle = 0x1E1;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        string file = Path.Combine(fixture.Root, "note.txt");
        File.WriteAllText(file, "x");
        fixture.Window.Topmost = true;
        IntPtr owner = new WindowInteropHelper(fixture.Window).Handle;

        int filled = 0, stillEmpty = 0;
        bool opened = false;
        // The menu holds this thread until it closes, and its own message loop still runs the timer.
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            IntPtr shown = FindWindow("#32768", null);
            if (shown == IntPtr.Zero) return;
            timer.Stop();
            opened = true;
            IntPtr menu = SendMessage(shown, GetMenuHandle, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < GetMenuItemCount(menu); i++)
            {
                IntPtr submenu = GetSubMenu(menu, i);
                if (submenu == IntPtr.Zero || GetMenuItemCount(submenu) > 1) continue;
                SendMessage(owner, InitMenuPopup, submenu, (IntPtr)i);
                if (GetMenuItemCount(submenu) > 1) filled++; else stillEmpty++;
            }
            EndMenu();
        };
        timer.Start();
        Assert.True(ShellContextMenu.Show(fixture.Window, [file]));
        timer.Stop();
        Assert.True(opened, "the menu never opened");
        Assert.True(filled > 0, $"nothing filled in, {stillEmpty} submenus still empty");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string type, string? title);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll")] private static extern IntPtr GetSubMenu(IntPtr menu, int index);
    [DllImport("user32.dll")] private static extern bool EndMenu();
}
