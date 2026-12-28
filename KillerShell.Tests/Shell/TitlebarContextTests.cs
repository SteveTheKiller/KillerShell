using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TitlebarContextTests
{
    [Fact]
    public Task ToolbarAddressKeepsEditingWhileTitleAndSearchDoNotResizePanes()
        => RuntimeComponentProcess.Run(nameof(TitlebarContextScenario));
}

public static class TitlebarContextScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        var title = (ContentControl)window.FindName("TitleContextHost");
        Assert.Same(left.LocationRow, left.ScopeBar.Parent);
        Assert.False(title.IsHitTestVisible);
        Assert.Equal(KillerShell.Shell.MainWindow.TabKindTitle(left.Active), ((TextBlock)title.Content).Text);
        Assert.Null(window.FindName("DensityBtn"));
        Assert.NotNull(left.FileDensityBtn);

        string destination = Path.Combine(fixture.Root, "address-target");
        Directory.CreateDirectory(destination);
        PaneKeyboardScenario.Raise(left.ResultsList, Key.L, ModifierKeys.Control);
        ShellWindowFixture.PumpUntil(() => left.AddressBox.IsKeyboardFocusWithin);
        left.AddressBox.Text = destination;
        left.AddressBox.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(left.AddressBox), 0, Key.Enter)
            { RoutedEvent = Keyboard.KeyDownEvent });
        ShellWindowFixture.PumpUntil(() => left.Active.CurrentFolder == destination);
        Assert.Equal(destination, left.ScopePathLabel.Text);
        left.RecentsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => left.RecentsMenu.IsOpen);
        left.RecentsMenu.IsOpen = false;

        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.IsVisible && right.Active != null);
        // Measuring during the opening slide would compare a width on the way with the settled one.
        ShellWindowFixture.Tiles(window).Land();
        window.UpdateLayout();
        window.FocusPane(right);
        Assert.Same(right.LocationRow, right.ScopeBar.Parent);
        Assert.Equal(Visibility.Visible, left.ScopeBar.Visibility);
        Assert.Equal(KillerShell.Shell.MainWindow.TabKindTitle(right.Active), ((TextBlock)title.Content).Text);

        var terminal = new SearchTab("Terminal") { Term = new TerminalControl(TerminalSkin.Default) };
        var editor = new SearchTab("Editor") { Editor = new EditorControl("") };
        foreach (var tab in new[] { terminal, editor })
        {
            window.FocusPane(left);
            right.Tabs.Add(tab);
            right.Active = tab;
            window.FocusPane(right);
            Assert.Equal(KillerShell.Shell.MainWindow.TabKindTitle(tab), ((TextBlock)title.Content).Text);
            Assert.NotNull(right.TermPathHost.Parent);
            Assert.NotNull(right.EditorPathHost.Parent);
            int before = right.ViewState.Density;
            (tab.Term != null ? right.TermDensityBtn : right.EditorDensityBtn).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((before + 1) % 5, right.ViewState.Density);
        }

        double paneWidth = right.ActualWidth;
        var search = (Button)window.FindName("SearchPanelBtn");
        // The new tab takes the keyboard a moment after it opens, which would close the box again.
        ShellWindowFixture.PumpUntil(() => right.IsKeyboardFocusWithin);
        ToolSearchBox.OpenFileSearch(window);
        var popup = (Popup)window.FindName("TitleSearchPopup");
        window.UpdateLayout();
        Assert.Equal(paneWidth, right.ActualWidth, 2);
        Assert.Equal(0, ((ColumnDefinition)window.FindName("SearchCol")).ActualWidth);
        var popupGrid = Assert.IsType<Grid>(popup.Child);
        var viewport = (ScrollViewer)window.FindName("TitleSearchViewport");
        window.Height = 520;
        foreach (double scale in new[] { 1.5, 2.5 })
        {
            window.ApplyAppScale(scale);
            window.UpdateLayout();
            popupGrid.UpdateLayout();
            // The popup takes the title bar's size from the button it hangs from.
            Rect InPopup(Rect part) => popupGrid.TransformToAncestor(PresentationSource.FromVisual(popupGrid)!.RootVisual).TransformBounds(part);
            ShellWindowFixture.PumpUntil(() => Math.Abs(InPopup(new Rect(0, 0, 1, 1)).Height - scale) < 0.01 && viewport.ActualHeight > 0);
            // Its right edge stays under the button's, unless it is too wide for that and stops at the screen's left edge.
            double button = search.PointToScreen(new Point(search.ActualWidth, 0)).X, box = popupGrid.PointToScreen(new Point(popupGrid.ActualWidth, 0)).X;
            Assert.True(Math.Abs(button - box) <= 4 || popupGrid.PointToScreen(new Point(0, 0)).X <= SystemParameters.VirtualScreenLeft + 10 * scale,
                "at " + scale + " the button ends at " + button + " and the box at " + box);
            Assert.Equal(TextFormattingMode.Ideal, TextOptions.GetTextFormattingMode(popupGrid));
            Assert.Equal(TextRenderingMode.Grayscale, TextOptions.GetTextRenderingMode(popupGrid));
            Assert.True(InPopup(new Rect(popupGrid.RenderSize)).Height <= window.ActualHeight,
                "The scaled search form must fit the available height.");
            Assert.True(viewport.ExtentHeight <= viewport.ViewportHeight + viewport.ScrollableHeight + 1,
                "The complete form must fit or remain reachable by scrolling in a short window.");
            viewport.ScrollToEnd();
            viewport.UpdateLayout();
            Assert.Equal(viewport.ScrollableHeight, viewport.VerticalOffset, 2);
        }
        popup.IsOpen = false;
        window.ApplyAppScale(1);
        // The right-click card, filled the way its ContextMenuOpening fills it.
        var card = window.SearchScopeCard(search.ContextMenu);
        foreach (string scope in new[] { "window", "tabs", "computer" })
            Assert.NotNull(KillerShell.Controls.CardMenus.TileButton(card, scope));
    }
}
