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
        var corner = (FooterCorner)window.FindName("FooterCell");
        foreach (var link in new[] { corner.VersionText, corner.PortableText, corner.Copyright })
        {
            Assert.True(FooterLink.GetIsLink(link), link.Text + " has no link states.");
            Assert.True(link.Focusable, link.Text + " is not a keyboard stop.");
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
        corner.PortableText.RaiseEvent(new RoutedEventArgs(FooterLink.ClickEvent));
        closer.Stop();
        Assert.True(asked, "PORTABLE did not open the install window.");

        // Enter on a link is the link's: the window sees the key first, and Enter nearly everywhere else starts a search.
        var version = corner.VersionText;
        Assert.False(Enter(UIElement.PreviewKeyDownEvent), "The window took Enter from the version link.");
        Assert.True(Enter(UIElement.KeyDownEvent), "Enter did nothing on the version link.");
        Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("AboutOverlay")).Visibility);

        bool Enter(RoutedEvent which)
        {
            var key = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(version)!, 0, System.Windows.Input.Key.Enter) { RoutedEvent = which };
            version.RaiseEvent(key);
            return key.Handled;
        }
    }
}
