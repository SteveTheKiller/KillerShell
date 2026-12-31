using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class LauncherEscapeTests
{
    [Fact]
    public Task EscapeClosesTheCardFirstAndLeavesNoHintBehind()
        => RuntimeComponentProcess.Run(nameof(LauncherEscapeScenario), 120000);
}

/// <summary>Real Escape presses, sent to the KillerShell menu while it has the keyboard and one of its cards is open.</summary>
public static class LauncherEscapeScenario
{
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr wide, IntPtr low);

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        LauncherScenario.Open(DesktopNative.Screens().First(s => s.IsMain), new BarShape(BarEdge.Bottom, 48), (bar, launcher) =>
        {
            foreach (string id in new[] { "LauncherRailTheme", "LauncherRailLanguage", "LauncherPower" })
            {
                if (!launcher.IsUp) Press(Inside<Button>(bar).Single(button => AutomationProperties.GetAutomationId(button) == "BarMenu"));
                var opener = Inside<Button>(launcher).Single(button => AutomationProperties.GetAutomationId(button) == id);
                opener.Focus();
                Press(opener);
                var card = Cards().Single();
                if (id == "LauncherRailTheme")
                {
                    Press(Inside<Button>(card).Single(dot => AutomationProperties.GetName(dot) == "Green"));
                    ThemeManager.Apply(Theme.Dark);   // as the bar does once a color is saved
                }
                var hint = new ToolTip { Content = opener.ToolTip, PlacementTarget = opener, IsOpen = true };   // what WPF makes of a hint's words
                Pump(200);

                Escape(launcher);
                Assert.True((launcher.IsUp, card.IsOpen) == (true, false), $"{id}: the first Escape left the menu {(launcher.IsUp ? "open" : "closed")} and its card {(card.IsOpen ? "open" : "closed")}.");
                Escape(launcher);
                Assert.False(launcher.IsUp, id + ": the second Escape left the menu open.");
                Assert.False(hint.IsOpen || Open<ToolTip>().Any(tip => tip.IsOpen), id + ": the hint stayed.");
                hint.IsOpen = true;
                Pump(200);
                Assert.False(hint.IsOpen, id + ": a hint came up without its menu.");
            }
        });
    }

    private static void Escape(Window on)
    {
        IntPtr window = new WindowInteropHelper(on).Handle;
        PostMessage(window, 0x0100, new IntPtr(0x1B), new IntPtr(0x00010001));
        PostMessage(window, 0x0101, new IntPtr(0x1B), new IntPtr(unchecked((int)0xC0010001)));
        Pump(400);
    }

    private static void Press(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(500);
    }

    private static IEnumerable<ContextMenu> Cards() => Open<ContextMenu>().Where(menu => menu.IsOpen);

    private static IEnumerable<T> Open<T>() where T : DependencyObject
        => PresentationSource.CurrentSources.OfType<PresentationSource>().Select(source => source.RootVisual).OfType<DependencyObject>().SelectMany(Inside<T>);

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }
}
