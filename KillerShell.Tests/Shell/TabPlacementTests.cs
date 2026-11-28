using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TabPlacementTests
{
    [Fact]
    public Task PlacementWorksFromShortcutsAndEveryTabSurfaceAndSurvivesRestart()
        => RuntimeComponentProcess.Run(nameof(TabPlacementScenario));

    [Fact]
    public Task BottomActiveTabOpensIntoTheDetailsPanel()
        => RuntimeComponentProcess.Run(nameof(DetailsTabJoinScenario));
}

// With the tabs below the details panel, the panel's bottom rule ran straight across the active
// tab, a red line between the tab and the surface it belongs to.
public static class DetailsTabJoinScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = window.Pane;
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.TabStrip.Items.Count == 2 && pane.Active.IsBrowsing);
        pane.ResultsList.Focus();
        Assert.True(PaneKeyboardScenario.Raise(pane.ResultsList, Key.Down, ModifierKeys.Alt | ModifierKeys.Shift).Handled);
        Assert.True(window.TabsAtBottom);
        for (int i = 0; i < 3 && !(pane.DetailsPaneOpen && !pane.DetailsPaneOnRight); i++)
            window.DetailsPaneToggle_Click(pane);
        Assert.True(pane.DetailsPaneOpen && !pane.DetailsPaneOnRight, "Details must sit at the bottom, on the strip.");
        // The location row moves down with bottom tabs and sits between the panel and the strip, so the panel meets the
        // tabs only with the bar put away (Alt+M).
        window.SetMenuBar(pane, hidden: true, animate: false, persist: false);

        var edge = pane.DetailsPaneBottomEdge;
        foreach (int index in new[] { 1, 0 })
        {
            var active = (SearchTab)pane.TabStrip.Items[index];
            var other = (SearchTab)pane.TabStrip.Items[1 - index];
            if (!ReferenceEquals(pane.Active, active))
                Assert.True(PaneKeyboardScenario.Raise(pane.ResultsList, Key.Tab, ModifierKeys.Control).Handled);
            ShellWindowFixture.PumpUntil(() => ReferenceEquals(pane.Active, active) && edge.IsVisible && edge.ActualWidth > 0
                && pane.PaneStatusBar.Visibility != Visibility.Visible);
            ShellWindowFixture.PumpUntil(() => !Paints(edge, CenterOver(pane, active, edge)) && Paints(edge, CenterOver(pane, other, edge)),
                diagnostic: () => "active=" + CenterOver(pane, active, edge) + "; other=" + CenterOver(pane, other, edge)
                    + "; clip=" + (edge.Clip?.Bounds.ToString() ?? "none") + "; width=" + edge.ActualWidth);
        }
    }

    private static double CenterOver(FilePane pane, SearchTab tab, FrameworkElement edge)
    {
        var container = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(tab);
        return container.TranslatePoint(new Point(container.ActualWidth / 2, 0), edge).X;
    }

    private static bool Paints(Border edge, double x)
        => edge.Clip?.FillContains(new Point(x, edge.ActualHeight / 2)) ?? true;
}

public static class TabPlacementScenario
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "shell-tab-placement-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app = RuntimeComponentProcess.StartApplication();
        var settings = new Dictionary<string, string>
        {
            ["HomeFolder"] = root, ["EscQuit"] = "quit", ["RememberTabs"] = "0",
            ["CheckForUpdatesOnStartup"] = "0", ["CloseToTray"] = "0",
            // A fresh profile opens the What's new card, which is modal and holds every shortcut until it closes.
            ["ShowWhatsNew"] = "0"
        };
        ThemeManager.GetSetting = key => settings.TryGetValue(key, out string value) ? value : null;
        ThemeManager.SetSetting = (key, value) => settings[key] = value;
        ThemeManager.Initialize();
        MainWindow? window = null;
        try
        {
            window = Open();
            var left = (FilePane)window.FindName("LeftPane");
            var right = (FilePane)window.FindName("RightPane");
            window.ToggleDualPane();
            ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
            window.FocusPane(left);
            for (int index = 0; index < 8; index++) left.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ShellWindowFixture.PumpUntil(() => left.TabOverflowBtn.IsVisible);
            window.UpdateLayout();
            double stripRight = left.TabStripHost.TranslatePoint(new Point(left.TabStripHost.ActualWidth, 0), left.TabBar).X;
            double overflowLeft = left.TabOverflowBtn.TranslatePoint(new Point(), left.TabBar).X;
            Assert.True(stripRight <= overflowLeft + 1,
                "The tab strip must leave room for both the New Tab and overflow buttons.");
            AssertPlacement(window, bottom: false);
            Assert.True(PaneKeyboardScenario.Raise(window, Key.Down, ModifierKeys.Alt | ModifierKeys.Shift).Handled,
                "Alt+Shift+Down must move the tabs to the bottom.");
            AssertPlacement(window, bottom: true);

            var active = MenuBarTabBlendScenario.TabBorder(left, left.Active);
            foreach (var target in new FrameworkElement[] { active, left.TabBar, left.NewTabBtn, left.TabOverflowBtn })
            {
                Choose(window, target, "Str_Layout_TabsTop");
                AssertPlacement(window, bottom: false);
                Choose(window, target, "Str_Layout_TabsBottom");
                AssertPlacement(window, bottom: true);
            }
            Assert.True(PaneKeyboardScenario.Raise(window, Key.Up, ModifierKeys.Alt | ModifierKeys.Shift).Handled,
                "Alt+Shift+Up must move the tabs to the top.");
            AssertPlacement(window, bottom: false);
            foreach (var theme in new[] { Theme.Sepulchre, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                PaneKeyboardScenario.Raise(window, Key.Down, ModifierKeys.Alt | ModifierKeys.Shift);
                AssertPlacement(window, bottom: true);
                Assert.Equal(0, left.ResultsPane.Margin.Top);
                Assert.True(left.ResultsPane.Margin.Bottom < 0, $"{theme}: the pane must tuck under bottom tabs.");
                // The pane's corner under the active tab stays square; the other end of the band
                // takes the tabs' 3px softening, or none on a flat theme (Tabs.cs TabSideCorners).
                double soft = Math.Min(3.0, Application.Current.TryFindResource("PaneCornerRadiusValue") is double r ? r : 6.0);
                Assert.Equal(left.Active.IsFirst ? 0 : soft, left.ResultsPane.CornerRadius.BottomLeft);
                Assert.Equal(left.Active.IsLast ? 0 : soft, left.ResultsPane.CornerRadius.BottomRight);
                var selected = MenuBarTabBlendScenario.TabBorder(left, left.Active);
                Assert.Equal(0, selected.Margin.Top);
                // 98SE's bevel is square, so its face is too: a rounded face left the corner open to the neighbour's outline.
                // Every other theme takes KillerPDF's 8px active-tab corner.
                double tabRadius = theme == Theme.SE98 ? 0 : 8;
                Assert.Equal(tabRadius, selected.CornerRadius.TopLeft);
                Assert.Equal(tabRadius, selected.CornerRadius.TopRight);
            }
            // Off whole device rows the pane tucks one stroke further under the tabs (KillerUI TabTuck), and an app size
            // step has to land it on the new size, not the one before. This desktop runs at 100% Windows scaling.
            ThemeManager.Apply(Theme.Sepulchre);
            window.UpdateLayout();
            double whole = left.ResultsPane.Margin.Bottom;
            window.ApplyAppScale(1.24);
            window.UpdateLayout();
            window.UpdateLayout();
            Assert.Equal(whole - left.ResultsPane.BorderThickness.Bottom, left.ResultsPane.Margin.Bottom, 3);
            window.ApplyAppScale(1.0);
            window.UpdateLayout();
            window.UpdateLayout();
            Assert.Equal(whole, left.ResultsPane.Margin.Bottom, 3);
            Assert.Contains(settings, pair => pair.Key.StartsWith("WindowView.")
                && pair.Key.EndsWith(".TabsAtBottom") && pair.Value == "1");
            Close(window);
            window = Open();
            AssertPlacement(window, bottom: true);
            PaneKeyboardScenario.Raise(window, Key.Up, ModifierKeys.Alt | ModifierKeys.Shift);
            AssertPlacement(window, bottom: false);
        }
        finally
        {
            if (window?.IsVisible == true) Close(window);
            app.Shutdown();
            SynchronizationContext.SetSynchronizationContext(previousContext);
            Directory.Delete(root, true);
        }
    }

    private static MainWindow Open()
    {
        var window = new MainWindow { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        ShellWindowFixture.PumpUntil(() => window.Pane.Active.IsBrowsing);
        return window;
    }

    private static void Close(MainWindow window)
    {
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.Close();
        ShellWindowFixture.PumpUntil(() => closed);
    }

    private static void AssertPlacement(MainWindow window, bool bottom)
    {
        window.UpdateLayout();
        foreach (var pane in new[] { (FilePane)window.FindName("LeftPane"), (FilePane)window.FindName("RightPane") })
        {
            Assert.Equal(bottom ? 2 : 0, Grid.GetRow(pane.TabBar));
            Assert.Equal(1, Grid.GetRow(pane.ResultsPane));
            if (!pane.IsVisible || !pane.TabBar.IsVisible) continue;
            double tabTop = pane.TabBar.TranslatePoint(new Point(), pane).Y;
            double contentTop = pane.ResultsPane.TranslatePoint(new Point(), pane).Y;
            Assert.True(bottom ? tabTop > contentTop : tabTop < contentTop,
                $"Tabs {(bottom ? "below" : "above")} the content: tab bar at {tabTop}, content at {contentTop}.");
            var face = MenuBarTabBlendScenario.TabBorder(pane, pane.Active);
            double faceTop = face.TranslatePoint(new Point(), pane).Y;
            double faceBottom = face.TranslatePoint(new Point(0, face.ActualHeight), pane).Y;
            Assert.Equal(bottom, faceTop > faceBottom);
            var title = MenuBarTabBlendScenario.Descendants<TextBlock>(face).Single(item => item.Name == "tabLbl");
            var close = MenuBarTabBlendScenario.Descendants<Button>(face).Single(item => item.Name == "tabClose");
            foreach (var content in new FrameworkElement[] { title, close })
                Assert.True(content.TranslatePoint(new Point(0, content.ActualHeight), pane).Y
                    > content.TranslatePoint(new Point(), pane).Y, "Tab labels and controls must stay upright.");
            var hit = pane.InputHitTest(close.TranslatePoint(new Point(close.ActualWidth / 2, close.ActualHeight / 2), pane))
                as DependencyObject;
            while (hit != null && !ReferenceEquals(hit, close)) hit = VisualTreeHelper.GetParent(hit);
            Assert.Same(close, hit);
        }
    }

    private static void Choose(MainWindow window, FrameworkElement target, string key)
    {
        DependencyObject? current = target;
        ContextMenu? menu = null;
        while (current != null && menu == null)
        {
            menu = (current as FrameworkElement)?.ContextMenu;
            current = VisualTreeHelper.GetParent(current);
        }
        Assert.NotNull(menu);
        menu!.PlacementTarget = target;
        menu.IsOpen = true;
        ShellWindowFixture.PumpUntil(() => menu.IsOpen);
        // The tab card's two placement tiles, clicked the way the user does.
        var top = KillerShell.Controls.CardMenus.TileButton(menu, "tabstop");
        var bottom = KillerShell.Controls.CardMenus.TileButton(menu, "tabsbottom");
        Assert.NotNull(top);
        Assert.NotNull(bottom);
        (key == "Str_Layout_TabsTop" ? top : bottom)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        menu.IsOpen = false;
    }
}
