using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The footer's links in the real window: each one is a keyboard stop, the version opens About
/// and PORTABLE opens the install window.</summary>
[Trait("Category", "Window")]
public sealed class FooterLinkWindowTests
{
    [Fact]
    public Task TheFootersLinksDoWhatTheySay() => RuntimeComponentProcess.Run(nameof(FooterLinkScenario));
}

public static class FooterLinkScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        foreach (string name in new[] { "VersionLabel", "PortableBadge", "FooterCopyright" })
        {
            var link = (TextBlock)window.FindName(name);
            Assert.True(FooterLink.GetIsLink(link), name + " has no link states.");
            Assert.True(link.Focusable, name + " is not a keyboard stop.");
        }

        // The install window is modal, so it is closed from inside its own message loop.
        bool asked = false;
        var closer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        closer.Tick += (_, _) =>
        {
            foreach (Window open in Application.Current.Windows)
                if (open is ConfirmDialog dialog) { asked = true; closer.Stop(); dialog.Close(); return; }
        };
        closer.Start();
        Click(window, "PortableBadge");
        closer.Stop();
        Assert.True(asked, "PORTABLE did not open the install window.");

        Click(window, "VersionLabel");
        Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("AboutOverlay")).Visibility);
    }

    private static void Click(Window window, string name)
        => ((UIElement)window.FindName(name)).RaiseEvent(new RoutedEventArgs(FooterLink.ClickEvent));
}
