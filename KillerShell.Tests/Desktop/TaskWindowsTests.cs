using System;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Which windows the taskbar shows, in what order, and what a click on one does.</summary>
public sealed class TaskWindowsTests
{
    private static WindowFacts Ordinary() => new() { Visible = true, Title = "Notes", ClassName = "Notepad" };

    [Fact]
    public void AnOrdinaryWindowGetsAButton() => Assert.True(TaskWindows.GetsButton(Ordinary()));

    [Fact]
    public void WindowsThatArePartOfSomethingElseDoNot()
    {
        Assert.False(TaskWindows.GetsButton(Ordinary() with { Visible = false }));
        Assert.False(TaskWindows.GetsButton(Ordinary() with { Title = "" }));
        Assert.False(TaskWindows.GetsButton(Ordinary() with { Owned = true }));
        Assert.False(TaskWindows.GetsButton(Ordinary() with { ToolWindow = true }));
        Assert.False(TaskWindows.GetsButton(Ordinary() with { NeverActivates = true }));
        Assert.False(TaskWindows.GetsButton(Ordinary() with { Cloaked = true }));
    }

    [Fact]
    public void AWindowMarkedAsAnAppWindowGetsOneAnyway()
    {
        Assert.True(TaskWindows.GetsButton(Ordinary() with { Owned = true, AppWindow = true }));
        Assert.True(TaskWindows.GetsButton(Ordinary() with { NeverActivates = true, AppWindow = true }));
        Assert.False(TaskWindows.GetsButton(Ordinary() with { Cloaked = true, AppWindow = true }));
    }

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void ExplorersOwnSurfacesDoNot(string className)
        => Assert.False(TaskWindows.GetsButton(Ordinary() with { ClassName = className }));

    [Fact]
    public void ButtonsKeepTheirPlacesAndNewWindowsGoLast()
    {
        IntPtr a = new(1), b = new(2), c = new(3), d = new(4);
        // Windows lists them front to back, so the order changes with every click.
        Assert.Equal([a, b, c], TaskWindows.Order([a, b, c], [c, a, b]));
        Assert.Equal([a, c, d], TaskWindows.Order([a, b, c], [d, c, a]));
        // Several at once, as at the first look: the one at the back opened first.
        Assert.Equal([c, b, a], TaskWindows.Order([], [a, b, c]));
    }

    [Fact]
    public void AClickSwitchesToAWindowAndMinimizesTheOneInFront()
    {
        Assert.Equal(TaskClick.Activate, TaskWindows.Click(inFront: false, minimized: false));
        Assert.Equal(TaskClick.Minimize, TaskWindows.Click(inFront: true, minimized: false));
        Assert.Equal(TaskClick.Restore, TaskWindows.Click(inFront: false, minimized: true));
        Assert.Equal(TaskClick.Restore, TaskWindows.Click(inFront: true, minimized: true));
    }
}
