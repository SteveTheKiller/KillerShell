using System;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The main window closes whether its fade runs, is lost on the way or never starts. The fade on a window that is
/// really shown is in WindowCloseTests.</summary>
public sealed class WindowCloseMotionTests
{
    [Fact]
    public Task TheWindowClosesWithAnimationsOff()
        => RuntimeComponentProcess.Run(nameof(WindowCloseMotionOffScenario), 120000);

    [Fact]
    public Task TheWindowClosesWhenItsFadeIsLost()
        => RuntimeComponentProcess.Run(nameof(WindowCloseFadeLostScenario), 120000);
}

internal static class FadeLoss
{
    /// <summary>Takes a running fade away for good. WPF still raises its Completed until the memory cleanup has collected it,
    /// and never after that.</summary>
    internal static void Lose(UIElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}

public static class WindowCloseMotionOffScenario
{
    public static void Run()
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0", ["Theme"] = "Dark" });
        bool closed = false;
        it.Window.Closed += (_, _) => closed = true;
        bool enabled = Anim.Enabled;
        Anim.Enabled = false;
        try
        {
            it.Window.Close();
            Assert.True(closed, "With animations off the window is still open after Close returned.");
        }
        finally { Anim.Enabled = enabled; }
    }
}

public static class WindowCloseFadeLostScenario
{
    public static void Run()
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0", ["Theme"] = "Dark" });
        bool closed = false;
        it.Window.Closed += (_, _) => closed = true;
        it.Window.Close();
        FadeLoss.Lose(it.Window);
        it.Settle(800);
        Assert.True(closed, "The window lost its fade and stayed open.");
    }
}
