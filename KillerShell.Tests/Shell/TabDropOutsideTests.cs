using System;
using System.Collections.Generic;
using System.Windows.Interop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

/// <summary>A tab let go outside its window. With KillerShell's own desktop on, it stayed where it was: the desktop runs
/// the same program, so it was offered the tab, said nothing, and that was the end of it.</summary>
public sealed class TabDropOutsideTests
{
    private static readonly IntPtr Own = new(1), Other = new(2), Desktop = new(3), Foreign = new(4);

    private static IntPtr Target(IntPtr under) => MainWindow.WindowForTab(under, Own, takesTabs: window => window == Own || window == Other,
        sameProgram: window => window != Foreign);

    [Fact]
    public void OnlyAKillerShellWindowWithTabsIsATarget()
    {
        Assert.Equal(Other, Target(Other));
        Assert.Equal(IntPtr.Zero, Target(Desktop));   // the taskbar, a menu, a card and Settings are the same case
        Assert.Equal(IntPtr.Zero, Target(Foreign));
        Assert.Equal(IntPtr.Zero, Target(Own));
        Assert.Equal(IntPtr.Zero, Target(IntPtr.Zero));
    }

    [Theory]
    [InlineData(2, true, "hand")]
    [InlineData(2, false, "hand window")]   // it refused, or didn't answer
    [InlineData(0, true, "window")]
    public void ATabNobodyTakesGetsAWindowOfItsOwn(int other, bool takes, string happened)
    {
        var done = new List<string>();
        MainWindow.LetGo(new IntPtr(other), window => { done.Add("hand"); return takes; }, () => done.Add("window"));
        Assert.Equal(happened, string.Join(" ", done));
    }

    // Around a maximized window there is often nothing but a taskbar 40 high.
    [Theory]
    [InlineData(500, 730, false, false)]   // a little below an ordinary window is a slip of the hand
    [InlineData(500, 745, false, true)]
    [InlineData(-45, 100, false, true)]
    [InlineData(500, 730, true, true)]
    [InlineData(500, 704, true, false)]
    [InlineData(500, 300, true, false)]
    public void HowFarOutATabLetsGo(double x, double y, bool maximized, bool lets)
        => Assert.Equal(lets, MainWindow.IsOutside(new System.Windows.Point(x, y), new System.Windows.Size(1000, 700), maximized));

    // The new window is a process of its own, which draws for the first time.
    [Theory]
    [InlineData("--cwd")]
    [InlineData("--terminal-profile")]
    [InlineData("--edit")]
    public void AGraphicsDriverThatHangsDoesntLoseTheNewWindow(string kind)
        => Assert.True(DrawingGuard.StartsAgain(["--new-window", kind, @"C:\Files"]));
}

/// <summary>The mark on a real window, which another process reads.</summary>
[Trait("Category", "Window")]
public sealed class TabDropMarkTests
{
    [Fact]
    public void AWindowSaysThatItTakesTabs()
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { Check(); } catch (Exception error) { failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error); }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);   // a window needs one
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static void Check()
    {
        using var window = new HwndSource(new HwndSourceParameters("tabs") { WindowStyle = 0 });
        Assert.False(MainWindow.TakesTabs(window.Handle));
        MainWindow.MarkForTabs(window.Handle, true);
        Assert.True(MainWindow.TakesTabs(window.Handle));
        MainWindow.MarkForTabs(window.Handle, false);
        Assert.False(MainWindow.TakesTabs(window.Handle));
    }
}
