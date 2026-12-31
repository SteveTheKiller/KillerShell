using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A closed tab is gone whether its fade runs, is lost on the way or never starts.</summary>
public sealed class TabCloseMotionTests
{
    [Fact]
    public Task AClosedTabIsGoneWhateverHappensToItsFade()
        => RuntimeComponentProcess.Run(nameof(TabCloseMotionScenario), 120000);
}

public static class TabCloseMotionScenario
{
    public static void Run()
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0", ["Theme"] = "Dark" });
        var pane = it.Window.Pane;
        while (pane.Tabs.Count < 4) it.Window.NewTab_Click(it.Window, new RoutedEventArgs());
        it.Settle(300);

        // The open tab, whose fade something else takes over halfway.
        var open = pane.Tabs[3];
        it.Window.SwitchToTab(open);
        it.Settle(300);
        var chip = (UIElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(open);
        Close(open);
        FadeLoss.Lose(chip);   // WindowCloseMotionTests.cs
        it.Settle(600);
        Assert.DoesNotContain(open, pane.Tabs);
        Assert.Equal(3, pane.Tabs.Count);

        bool enabled = Anim.Enabled;
        Anim.Enabled = false;
        try
        {
            var other = pane.Tabs[0];
            Close(other);
            Assert.DoesNotContain(other, pane.Tabs);   // before the call returned
            Close(pane.Tabs[1]);
            Assert.Single(pane.Tabs);
        }
        finally { Anim.Enabled = enabled; }

        void Close(SearchTab tab) => typeof(MainWindow).GetMethod("CloseTab", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(it.Window, new object[] { tab, false });
    }
}
