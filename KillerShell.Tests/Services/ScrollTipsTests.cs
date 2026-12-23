using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests;

/// <summary>A tooltip is a window of its own, and opening one makes the app wait for the screen. Tiles that slide past a
/// resting pointer must not open theirs. Nothing here opens a window: the event that asks whether a tip may open is
/// raised by hand.</summary>
public sealed class ScrollTipsTests
{
    [Fact]
    public void ATipStaysShutWhileItsViewScrolls_AndMayOpenOnceTheViewRests() => OnUiThread(() =>
    {
        var (view, tile) = Scrolling();
        Assert.True(MayOpen(tile));

        view.ScrollToVerticalOffset(300); view.UpdateLayout();
        Assert.False(MayOpen(tile));

        Wait(600);
        Assert.True(MayOpen(tile));
    });

    [Fact]
    public void AViewThatRests_KeepsItsTipsWhileAnotherOneScrolls() => OnUiThread(() =>
    {
        var (view, _) = Scrolling();
        var (_, elsewhere) = Scrolling();
        view.ScrollToVerticalOffset(300); view.UpdateLayout();
        Assert.True(MayOpen(elsewhere));
    });

    // A folder that opens or a window that is resized changes the size of the view, not its place.
    [Fact]
    public void AViewThatOnlyChangesSize_KeepsItsTips() => OnUiThread(() =>
    {
        var (view, tile) = Scrolling();
        ((StackPanel)view.Content).Children.Add(new Border { Height = 500 });
        view.UpdateLayout();
        Assert.True(MayOpen(tile));
    });

    private static (ScrollViewer View, Border Tile) Scrolling()
    {
        ScrollTips.Register();
        var tile = new Border { Height = 100, ToolTip = "a path" };
        var rows = new StackPanel();
        rows.Children.Add(tile);
        for (int i = 0; i < 40; i++) rows.Children.Add(new Border { Height = 100 });
        var view = new ScrollViewer { Content = rows, Width = 400, Height = 300 };
        view.Measure(new Size(400, 300)); view.Arrange(new Rect(0, 0, 400, 300)); view.UpdateLayout();
        return (view, tile);
    }

    private static bool MayOpen(FrameworkElement tile)
    {
        var asked = (ToolTipEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs), BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { true }, null)!;
        tile.RaiseEvent(asked);
        return !asked.Handled;
    }

    private static void Wait(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ContextIdle) { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void OnUiThread(Action test)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try { test(); } catch (Exception e) { failed = e; }
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (failed != null) ExceptionDispatchInfo.Capture(failed).Throw();
    }
}
