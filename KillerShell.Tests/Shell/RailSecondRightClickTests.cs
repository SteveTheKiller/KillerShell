using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A second right click at the same place on the icon rail closes the card the first one opened. The window is built
/// and never shown, and the card only says that it opened, so nothing comes on screen.</summary>
public sealed class RailSecondRightClickTests
{
    [Fact]
    public Task ASecondRightClickOnTheRailDoesNotOpenItsCardAgain() => RuntimeComponentProcess.Run(nameof(RailSecondRightClickScenario), 120000);
}

public static class RailSecondRightClickScenario
{
    public static void Run()
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0" });
        var window = it.Window;
        var faults = new List<string>();
        int time = 1000;
        foreach (var (at, other, what) in new (FrameworkElement, FrameworkElement, string)[]
        {
            (window.IconRail, window.TerminalRailBtn, "the empty rail"), (window.TerminalRailBtn, window.SystemToolsRailBtn, "the terminal icon"),
            (window.NewDocRailBtn, window.IconRail, "the editor icon"), (window.SystemToolsRailBtn, window.TerminalRailBtn, "the System Tools icon"),
        })
        {
            Check(!Released(at, null), $"the first right click on {what} opened nothing");
            var card = Opened();
            Check(Released(at, card), $"a second right click on {what} opened the card again");
            Check(!Released(at, null), $"a third right click on {what} opened nothing");
            card = Opened();
            Check(!Released(other, card), $"after {what}, a right click on another place opened nothing");
            Opened().RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
        }
        // In compact mode the window's card opens with its corner under the pointer, so the second click can land on the card.
        foreach (var (moved, closes) in new[] { (new Vector(0, 0), true), (new Vector(3, 3), true), (new Vector(40, 0), false), (new Vector(0, 40), false) })
        {
            var card = new ContextMenu();
            var pointer = new Point(20, 300);
            MainWindow.CloseWhereItOpened(card, () => pointer);
            pointer += moved;
            var up = Press(Mouse.PreviewMouseUpEvent);
            card.RaiseEvent(up);
            Check(up.Handled == closes, $"a right click on the card, {moved} from where it opened, {(closes ? "left it open" : "closed it")}");
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));

        void Check(bool right, string fault) { if (!right) faults.Add(fault); }

        // One right click. The press first closes the card that is open, as Windows tells it. True when the release is kept
        // from whatever would open a card.
        bool Released(FrameworkElement on, ContextMenu? open)
        {
            time += 1000;
            open?.RaiseEvent(Press(Mouse.PreviewMouseDownOutsideCapturedElementEvent));
            open?.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
            on.RaiseEvent(Press(Mouse.PreviewMouseDownEvent));
            var up = Press(Mouse.PreviewMouseUpEvent);
            on.RaiseEvent(up);
            return up.Handled;
        }

        MouseButtonEventArgs Press(RoutedEvent what) => new(Mouse.PrimaryDevice, time, MouseButton.Right) { RoutedEvent = what };

        static ContextMenu Opened()
        {
            var card = new ContextMenu();
            card.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            return card;
        }
    }
}
