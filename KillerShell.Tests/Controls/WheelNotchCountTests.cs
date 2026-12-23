using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerFamily.Controls;
using Xunit;

namespace KillerShell.Tests.Controls;

/// <summary>A view reports its new place only after it is laid out again, so while the app is busy several wheel
/// notches can arrive in between. Each one has to count, or a long list crawls however hard the wheel is spun.
/// Nothing here opens a window: the views are laid out in memory.</summary>
public sealed class WheelNotchCountTests
{
    [Fact]
    public void NotchesThatArriveTogether_MoveAsFarAsOneAtATime() => OnUiThread(() =>
    {
        var one = View(new Border { Height = 4000 });
        for (int i = 0; i < 5; i++) { Notch(one, -120); one.UpdateLayout(); }

        var together = View(new Border { Height = 4000 });
        for (int i = 0; i < 5; i++) Notch(together, -120);
        together.UpdateLayout();

        Assert.True(one.VerticalOffset > 0);
        Assert.Equal(one.VerticalOffset, together.VerticalOffset, 1);
    });

    [Fact]
    public void TurningBackBeforeTheViewCatchesUp_EndsWhereItStarted() => OnUiThread(() =>
    {
        var view = View(new Border { Height = 4000 });
        view.ScrollToVerticalOffset(1000);
        view.UpdateLayout();

        Notch(view, -120); Notch(view, -120); Notch(view, 120); Notch(view, 120);
        view.UpdateLayout();

        Assert.Equal(1000, view.VerticalOffset, 1);
    });

    [Fact]
    public void NotchesPastTheEnd_AreNotOwedOnTheWayBack() => OnUiThread(() =>
    {
        var view = View(new Border { Height = 700 });
        for (int i = 0; i < 40; i++) Notch(view, -120);
        view.UpdateLayout();
        Assert.Equal(view.ScrollableHeight, view.VerticalOffset, 1);

        for (int i = 0; i < 40; i++) Notch(view, -120);
        Notch(view, 120);
        view.UpdateLayout();
        Assert.True(view.VerticalOffset < view.ScrollableHeight - 1);
    });

    [Fact]
    public void AMoveMadeAnotherWay_IsWhereTheNextNotchStarts() => OnUiThread(() =>
    {
        var view = View(new Border { Height = 4000 });
        Notch(view, -120);
        view.UpdateLayout();
        double notch = view.VerticalOffset;

        view.ScrollToVerticalOffset(2000);   // the scrollbar, or a key
        view.UpdateLayout();
        view.InvalidateArrange();
        Notch(view, -120);
        view.UpdateLayout();
        Assert.Equal(2000 + notch, view.VerticalOffset, 1);

        view.ScrollToVerticalOffset(0);
        view.UpdateLayout();
        Notch(view, -120);
        view.UpdateLayout();
        Assert.Equal(notch, view.VerticalOffset, 1);
    });

    [Fact]
    public void SidewaysNotchesThatArriveTogether_AllCount() => OnUiThread(() =>
    {
        ScrollViewer Wide() => View(new Border { Width = 4000 }, sideways: true);
        var one = Wide();
        for (int i = 0; i < 4; i++) { Notch(one, -120); one.UpdateLayout(); }
        var together = Wide();
        for (int i = 0; i < 4; i++) Notch(together, -120);
        together.UpdateLayout();

        Assert.True(one.HorizontalOffset > 0);
        Assert.Equal(one.HorizontalOffset, together.HorizontalOffset, 1);
    });

    private static ScrollViewer View(FrameworkElement content, bool sideways = false)
    {
        var view = new ScrollViewer
        {
            Content = content,
            Width = 300,
            Height = 300,
            HorizontalScrollBarVisibility = sideways ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = sideways ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
        };
        view.Measure(new Size(300, 300));
        view.Arrange(new Rect(0, 0, 300, 300));
        view.UpdateLayout();
        return view;
    }

    private static void Notch(ScrollViewer view, int delta)
        => ((UIElement)view.Content).RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.MouseWheelEvent });

    private static void OnUiThread(Action test)
    {
        ExceptionDispatchInfo? failed = null;
        var thread = new Thread(() =>
        {
            try { WheelScroll.Register(); test(); }
            catch (Exception ex) { failed = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failed?.Throw();
    }
}
