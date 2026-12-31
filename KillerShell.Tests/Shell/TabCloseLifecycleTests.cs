using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class TabCloseLifecycleTests
{
    [Fact]
    public Task HiddenImmediateAndWindowCloseCompleteOwnedToolCleanup()
        => RuntimeComponentProcess.Run(nameof(TabCloseLifecycleScenario));
}

public static class TabCloseLifecycleScenario
{
    public static void Run()
    {
        var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        var pending = new TaskCompletionSource<PerformanceHardwareInfo>();
        int started = 0, canceled = 0;
        var tool = new PerformanceMonitorControl(token =>
        {
            started++;
            token.Register(() => { canceled++; pending.TrySetCanceled(); });
            return pending.Task;
        });
        var tab = new SearchTab("Closing performance") { Perf = tool };        try
        {
            // A pane on its own hides a lone tab's strip, so a tab added behind it has no item container: its close
            // must finish synchronously.
            var hidden = new SearchTab("Unrealized tool") { Events = new EventViewerControl() };
            left.Tabs.Add(hidden);
            Assert.Null(left.TabStrip.ItemContainerGenerator.ContainerFromItem(hidden));
            window.CloseTab_Click(new Button { Tag = hidden }, new RoutedEventArgs(Button.ClickEvent));
            Assert.DoesNotContain(hidden, left.Tabs);
            Assert.Null(hidden.Events);
            Assert.Same(left, window.Pane);

            window.SplitPane();
            window.FocusPane(left);

            ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
            right.Tabs.Add(tab);
            right.Active = tab;
            window.FocusPane(left);
            window.FocusPane(right);
            window.UpdateLayout();
            ShellWindowFixture.PumpUntil(() => started == 1);
            ShellWindowFixture.PumpUntil(() => right.TabStrip.ItemContainerGenerator.ContainerFromItem(tab) != null);
            Console.WriteLine("client_area_animation=" + SystemParameters.ClientAreaAnimation);
            window.CloseTab_Click(new Button { Tag = tab }, new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains(tab, right.Tabs);
            window.FocusPane(left);
            // Dispose closes the actual window while the tab's fade is still running. The window is closed first, and
            // the tab goes when its own fade ends.
            fixture.ClosedWhen = () => !right.Tabs.Contains(tab);        }
        finally { fixture.Dispose(); }
        Assert.DoesNotContain(tab, right.Tabs);
        Assert.Null(tab.Perf);
        Assert.Equal(1, started);
        Assert.Equal(1, canceled);
        Assert.True(pending.Task.IsCanceled);
        Assert.False(tool.IsSampling);
    }
}
