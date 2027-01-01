using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class ToolSurfaceTests
{
    [Fact]
    public Task ToolTablesMeetTheirSectionEdgesWithContinuousSquareHeaders()
        => RuntimeComponentProcess.Run(nameof(ToolTableSurfaceScenario));

    [Fact]
    public Task PerformanceCardsUseTheLighterContentSurfaceAndKeepRetroReadouts()
        => RuntimeComponentProcess.Run(nameof(PerformanceSurfaceScenario));

    [Fact]
    public Task ActiveTabMatchesItsAdjacentToolbarHeaderOrContent()
        => RuntimeComponentProcess.Run(nameof(ActiveTabSurfaceScenario));
}

public static class ToolTableSurfaceScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        MainWindow.DemoMode = true;
        var window = fixture.Window;
        var pane = window.Pane;
        var process = new ProcessListControl();
        var events = new EventViewerControl();
        var registry = new RegistryEditorControl();
        try
        {
            ThemeManager.ApplyAccent(Theme.Delirium, Accent.Teal);   // its list is lighter than its menus
            foreach (var theme in new[] { Theme.Delirium, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                Check(new SearchTab("Processes") { Procs = process }, process);
                Check(new SearchTab("Events") { Events = events }, events);
                Check(new SearchTab("Registry") { Registry = registry }, registry);
            }
        }
        finally { process.Shutdown(); events.Shutdown(); registry.Shutdown(); MainWindow.DemoMode = false; }

        void Check(SearchTab tab, Grid control)
        {
            pane.Tabs.Add(tab);
            MenuBarTabBlendScenario.SelectTab(pane, tab);
            var grid = MenuBarTabBlendScenario.Descendants<DataGrid>(control).Single();
            ShellWindowFixture.PumpUntil(() => grid.IsLoaded
                && MenuBarTabBlendScenario.Descendants<DataGridColumnHeader>(grid).All(header => header.IsLoaded));
            Assert.Equal(new Thickness(0), grid.Margin);
            var well = (Grid)grid.Parent;
            Assert.InRange(Math.Abs(grid.TranslatePoint(new Point(), well).X), 0, 0.1);
            Assert.InRange(Math.Abs(grid.ActualWidth - well.ActualWidth), 0, 0.1);
            Assert.InRange(Math.Abs(well.TranslatePoint(new Point(well.ActualWidth, 0), control).X - control.ActualWidth), 0, 0.1);
            // 98SE has one strip in the bar's own face behind all of the headings, and lines between the rows. Elsewhere each
            // heading is a piece of its own on the page, and the rows have no lines.
            bool classic = ThemeManager.Current == Theme.SE98;
            var band = MenuBarTabBlendScenario.Descendants<Border>(well).Single(b => b.Name == "ToolTableHeaderBand");
            Assert.Equal(classic, band.IsVisible);
            Assert.Equal(well.ActualWidth, band.ActualWidth, 1);
            Assert.Same(control.FindResource("ToolBarBrush"), band.Background);
            if (classic) Assert.Same(control.FindResource("PaneBorderBrush"), grid.HorizontalGridLinesBrush);
            else Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(grid.HorizontalGridLinesBrush).Color);
            Assert.Same(control.FindResource("ToolBarBrush"), pane.MenuBarShownBrush);
            var barFace = MenuBarTabBlendScenario.Descendants<Border>(control)
                .First(b => global::KillerShell.Controls.ThemeMotif.GetBaseBrush(b) == "ToolBarBrush" && b.Name != "ToolTableHeaderBand");
            Assert.Same(control.FindResource("ToolBarBrush"), barFace.Background);
            Assert.Same(control.FindResource("HeaderLineBrush"), band.BorderBrush);
            Assert.Equal(new CornerRadius(0), band.CornerRadius);
            var headers = MenuBarTabBlendScenario.Descendants<DataGridColumnHeader>(grid).Where(h => h.ActualWidth > 0).ToArray();
            Assert.NotEmpty(headers);
            foreach (var header in headers)
            {
                var face = (Border)header.Template.FindName("hdrBg", header);
                Assert.Equal(new CornerRadius(0), face.CornerRadius);
                Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(face.Background).Color);
                Assert.IsType<global::KillerShell.Controls.HeadFace>(face);
            }
        }
    }
}

public static class PerformanceSurfaceScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var pane = fixture.Window.Pane;
        var performance = new PerformanceMonitorControl(_ => Task.FromResult(PerformanceHardwareInfo.Empty));
        var tab = new SearchTab("Performance") { Perf = performance };
        pane.Tabs.Add(tab);
        try
        {
            MenuBarTabBlendScenario.SelectTab(pane, tab);
            // The summary strip is a FillRowsPanel (d3ce560); a UniformGrid search finds a card's insides.
            ShellWindowFixture.PumpUntil(() => MenuBarTabBlendScenario.Descendants<FillRowsPanel>(performance)
                .Any(g => g.Children.Count > 0));
            ThemeManager.ApplyAccent(Theme.Delirium, Accent.Teal);
            foreach (var theme in new[] { Theme.Delirium, Theme.SE98, Theme.Dark })
            {
                ThemeManager.Apply(theme);
                fixture.Window.UpdateLayout();
                Assert.Same(performance.FindResource("MenuBackgroundBrush"), performance.Background);
                var strip = MenuBarTabBlendScenario.Descendants<FillRowsPanel>(performance).First(g => g.Children.Count > 0);
                var card = Assert.IsType<Border>(strip.Children[0]);
                Assert.Same(Application.Current.FindResource(theme == Theme.SE98 ? "MonitorCellBrush" : "ListPaneBrush"), card.Background);
            }
        }
        finally { performance.Shutdown(); }
    }
}

public static class ActiveTabSurfaceScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = window.Pane;
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ThemeManager.ApplyAccent(Theme.Delirium, Accent.Teal);
        ThemeManager.Apply(Theme.Delirium);
        var folder = pane.Active;
        var terminal = new TerminalControl(TerminalSkin.Lcd);
        var editor = new EditorControl("surface-test.txt");
        var processes = new ProcessListControl();
        MainWindow.DemoMode = true;
        try
        {
            pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            Matches(folder, pane.LocationRow.Background);
            window.SetMenuBar(pane, hidden: true, animate: false, persist: false);
            Matches(folder, pane.ResultsSurface.Background);   // the headings lie on the list's own paper
            pane.ViewIconsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Matches(folder, pane.ResultsSurface.Background);

            var document = new SearchTab("Document") { Editor = editor };
            pane.Tabs.Add(document);
            MenuBarTabBlendScenario.SelectTab(pane, document);
            Matches(document, editor.Background);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            Matches(document, pane.EditorBarRow.Background);

            var shell = new SearchTab("Terminal") { Term = terminal };
            pane.Tabs.Add(shell);
            MenuBarTabBlendScenario.SelectTab(pane, shell);
            Matches(shell, pane.TerminalBarRow.Background);
            window.SetMenuBar(pane, hidden: true, animate: false, persist: false);
            Matches(shell, terminal.ScreenBackground);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            // Bottom tabs take the bars down with them, so a bottom tab still joins its bar; only with the bar
            // put away does it meet the page's foot.
            PlaceTabs(bottom: true);
            Assert.Equal(1, Grid.GetRow(pane.TerminalBarRow));
            Matches(shell, pane.TerminalBarRow.Background);
            window.SetMenuBar(pane, hidden: true, animate: false, persist: false);
            Matches(shell, terminal.ScreenBackground);
            var terminalTitle = MenuBarTabBlendScenario.Descendants<TextBlock>(MenuBarTabBlendScenario.TabBorder(pane, shell))
                .Single(text => text.Name == "tabLbl");
            Assert.Same(Application.Current.FindResource("TabMarkerTextBrush"), terminalTitle.Foreground);   // on the marker stroke, not on the screen's color
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);

            MenuBarTabBlendScenario.SelectTab(pane, folder);
            pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(Dock.Bottom, DockPanel.GetDock(pane.LocationRow));
            Matches(folder, pane.LocationRow.Background);
            MenuBarTabBlendScenario.SelectTab(pane, document);
            Assert.Equal(1, Grid.GetRow(pane.EditorBarRow));
            Matches(document, pane.EditorBarRow.Background);
            PlaceTabs(bottom: false);
            Assert.Equal(Dock.Top, DockPanel.GetDock(pane.LocationRow));
            Assert.Equal(0, Grid.GetRow(pane.EditorBarRow));
            Matches(document, pane.EditorBarRow.Background);

            var task = new SearchTab("Processes") { Procs = processes };
            pane.Tabs.Add(task);
            MenuBarTabBlendScenario.SelectTab(pane, task);
            // An admin tool's tab joins its filter bar, the folder bar's menu tier, not the page under the rows.
            var toolBar = (Brush)processes.FindResource("ToolBarBrush");
            Matches(task, toolBar);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            Matches(task, toolBar);
            // The filter bar follows a bottom tab row, under the table and its status line, and comes back up. Its
            // controls keep 4px on every side but the one facing the table's header, as the folder bar does.
            var filterBar = processes.Children.OfType<Grid>().Single(g => Grid.GetRow(g) == 0 && Grid.GetRowSpan(g) == 1);
            var barContent = filterBar.Children.OfType<Grid>().Single();
            Assert.Equal(new Thickness(4, 4, 4, 0), barContent.Margin);
            PlaceTabs(bottom: true);
            Assert.Equal(processes.RowDefinitions.Count - 1, Grid.GetRow(filterBar));
            Assert.Equal(new Thickness(4, 0, 4, 4), barContent.Margin);
            Matches(task, toolBar);
            PlaceTabs(bottom: false);
            Assert.Equal(0, Grid.GetRow(filterBar));
            Assert.Equal(new Thickness(4, 4, 4, 0), barContent.Margin);
        }
        finally { processes.Shutdown(); terminal.Close(); MainWindow.DemoMode = false; }

        void Matches(SearchTab tab, Brush expected)
        {
            window.UpdateLayout();
            Assert.Same(expected, MenuBarTabBlendScenario.TabBorder(pane, tab).Background);
        }

        void PlaceTabs(bool bottom)
        {
            var menu = pane.TabBar.ContextMenu;
            menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            KillerShell.Controls.CardMenus.TileButton(menu, bottom ? "tabsbottom" : "tabstop")!
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }
}
