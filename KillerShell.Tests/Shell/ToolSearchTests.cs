using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The title bar's tool search in a real window: open it, type a tool's name, press Enter.</summary>
[Trait("Category", "Window")]
public sealed class ToolSearchTests
{
    [Fact]
    public Task TypingAToolAndPressingEnterOpensIt() => RuntimeComponentProcess.Run(nameof(ToolSearchScenario), 120000);

    [Fact]
    public Task TheBoxFitsEveryThemeDirectionAndSize() => RuntimeComponentProcess.Run(nameof(ToolSearchLooksScenario), 180000);

    [Theory]
    [InlineData(true, false, false, false, true)]
    [InlineData(true, false, false, true, false)]   // a shell keeps Ctrl+K
    [InlineData(false, false, true, false, true)]
    [InlineData(false, false, true, true, true)]    // and Alt+K still opens the box from one
    [InlineData(true, false, true, false, false)]   // AltGr
    [InlineData(true, true, false, false, false)]
    [InlineData(false, false, false, false, false)]
    public void TheKeyThatOpensIt(bool ctrl, bool shift, bool alt, bool shell, bool opens)
        => Assert.Equal(opens, MainWindow.IsToolSearchChord(Key.K, ctrl, shift, alt, shell));
}

internal static class ToolSearchBox
{
    internal static void Open(MainWindow window)
    {
        Assert.True(PaneKeyboardScenario.Raise(window, Key.K, ModifierKeys.Control).Handled);
        ShellWindowFixture.PumpUntil(() => Popup(window).IsOpen && Input(window).IsKeyboardFocused);
    }

    internal static TextBox Input(MainWindow window) => (TextBox)window.FindName("ToolSearchInput");
    internal static Popup Popup(MainWindow window) => (Popup)window.FindName("ToolSearchPopup");
    internal static Border[] Rows(MainWindow window)
        => ((StackPanel)window.FindName("ToolSearchList")).Children.OfType<Border>().ToArray();

    internal static void Run(MainWindow window, string text)
    {
        Open(window);
        Input(window).Text = text;
        Assert.True(PaneKeyboardScenario.Raise(Input(window), Key.Enter, ModifierKeys.None).Handled);
        ShellWindowFixture.PumpUntil(() => !Popup(window).IsOpen);
    }

    /// <summary>The file search the way a person opens it: the title bar's button, then the first tool listed.</summary>
    internal static void OpenFileSearch(MainWindow window)
    {
        // A new width or app size queues a new window minimum, and the resize that follows closes the
        // box. Let it land before the click, as it has by the time a person reaches the button.
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        ShellWindowFixture.Click(window, "SearchPanelBtn");
        ShellWindowFixture.PumpUntil(() => Popup(window).IsOpen);
        Assert.Equal(ToolSearchCatalog.FileSearch, Rows(window)[0].Tag);
        Assert.True(PaneKeyboardScenario.Raise(Input(window), Key.Enter, ModifierKeys.None).Handled);
        ShellWindowFixture.PumpUntil(() => !Popup(window).IsOpen && ((Popup)window.FindName("TitleSearchPopup")).IsOpen);
    }

    /// <summary>The all-tabs tile of the button's right-click card, filled the way its ContextMenuOpening fills it.</summary>
    internal static void ChooseAllTabsScope(MainWindow window)
    {
        var card = window.SearchScopeCard(((Button)window.FindName("SearchPanelBtn")).ContextMenu);
        KillerShell.Controls.CardMenus.TileButton(card, "tabs")!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
}

public static class ToolSearchScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Activate();
        var files = window.Pane.ResultsList;
        Keyboard.Focus(files);
        var before = Keyboard.FocusedElement;
        int tabs = window.Pane.Tabs.Count;

        // An empty box lists the tools; Down moves on; Esc closes the box, gives the keyboard back
        // and is not read as the window's own Esc, which would offer to quit.
        ToolSearchBox.Open(window);
        Assert.Equal(new[] { ToolSearchCatalog.FileSearch, "processes" }, ToolSearchBox.Rows(window).Take(2).Select(row => (string)row.Tag));
        Assert.True(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.Down, ModifierKeys.None).Handled);
        Assert.Equal(Brushes.Transparent, ToolSearchBox.Rows(window)[0].Background);
        Assert.NotEqual(Brushes.Transparent, ToolSearchBox.Rows(window)[1].Background);
        Assert.True(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.Escape, ModifierKeys.None).Handled);
        ShellWindowFixture.PumpUntil(() => !ToolSearchBox.Popup(window).IsOpen);
        Assert.Equal(Visibility.Visible, ((Button)window.FindName("SearchPanelBtn")).Visibility);
        Assert.Same(before, Keyboard.FocusedElement);
        Assert.True(window.IsVisible);

        // Typing keys stay in the box instead of running the window's commands.
        ToolSearchBox.Open(window);
        Assert.False(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.Back, ModifierKeys.None).Handled);
        Assert.False(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.A, ModifierKeys.Control).Handled);
        ToolSearchBox.Input(window).Text = "zzqx";
        Assert.Equal(ToolSearchCatalog.FileSearch, Assert.Single(ToolSearchBox.Rows(window)).Tag);
        Assert.True(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.K, ModifierKeys.Control).Handled);
        ShellWindowFixture.PumpUntil(() => !ToolSearchBox.Popup(window).IsOpen);
        Assert.Equal(tabs, window.Pane.Tabs.Count);

        // The one button opens the tool search, whose first tool is the file search. While that is
        // open the same button closes it, and each title bar flyout closes the other.
        var search = (Popup)window.FindName("TitleSearchPopup");
        ToolSearchBox.OpenFileSearch(window);
        ShellWindowFixture.Click(window, "SearchPanelBtn");
        ShellWindowFixture.PumpUntil(() => !search.IsOpen);
        Assert.False(ToolSearchBox.Popup(window).IsOpen);
        ToolSearchBox.OpenFileSearch(window);
        ToolSearchBox.Open(window);
        Assert.False(search.IsOpen);
        PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.E, ModifierKeys.Control);
        ShellWindowFixture.PumpUntil(() => !ToolSearchBox.Popup(window).IsOpen && search.IsOpen);
        // The panel hangs from its button, which was hidden until this moment.
        var fileSearch = (Button)window.FindName("SearchPanelBtn");
        var surface = (FrameworkElement)window.FindName("TitleSearchSurface");
        ShellWindowFixture.PumpUntil(() => fileSearch.IsVisible && Math.Abs(surface.PointToScreen(new Point(surface.ActualWidth, 0)).X
            - fileSearch.PointToScreen(new Point(fileSearch.ActualWidth, 0)).X) <= 2);
        // Pressed again from inside the panel, the same key closes it.
        ShellWindowFixture.PumpUntil(() => surface.IsKeyboardFocusWithin);
        Assert.True(PaneKeyboardScenario.Raise(surface, Key.E, ModifierKeys.Control).Handled);
        ShellWindowFixture.PumpUntil(() => !search.IsOpen);

        ToolSearchBox.Run(window, "task manager");
        ShellWindowFixture.PumpUntil(() => window.Pane.Active?.IsProcessList == true);
        ToolSearchBox.Run(window, "text editor");
        ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Editor != null);
        ToolSearchBox.Run(window, "storage analyzer");
        ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Storage != null);
    }
}

public static class ToolSearchLooksScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Activate();
        window.Left = SystemParameters.WorkArea.Left;
        window.Top = SystemParameters.WorkArea.Top;
        window.Width = 1000;
        window.Height = 620;
        LayoutDirection.Install();
        window.UpdateLayout();

        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98, Theme.TrashPolka })
        {
            ThemeManager.Apply(theme);
            ShellWindowFixture.PumpUntil(() => true);
            RightToLeftWindowScenario.Capture(window, "toolsearch-closed-" + theme);
            Look(window, "", "empty-" + theme);
            Look(window, "task", "task-" + theme);
        }
        ThemeManager.Apply(Theme.Dark);
        foreach (double scale in new[] { 1.1, 1.25 })
        {
            window.ApplyAppScale(scale);
            Look(window, "terminal", "scale-" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        window.ApplyAppScale(1);

        // The app size changes while the list is open, and the list goes along.
        ToolSearchBox.Open(window);
        var list = (FrameworkElement)window.FindName("ToolSearchCard");
        ShellWindowFixture.PumpUntil(() => list.IsVisible && list.ActualHeight > 0);
        foreach (double scale in new[] { 1.25, 0.8, 1 })
        {
            window.ApplyAppScale(scale);
            ShellWindowFixture.PumpUntil(() => Math.Abs(list.TransformToAncestor(PresentationSource.FromVisual(list)!.RootVisual)
                .TransformBounds(new Rect(0, 0, 1, 1)).Height - scale) < 0.01);
            var input = (FrameworkElement)window.FindName("ToolSearchBox");
            Point box = input.PointToScreen(new Point(0, input.ActualHeight)), top = list.PointToScreen(new Point(0, 0));
            Assert.True(Math.Abs(box.X - top.X) <= 2 && Math.Abs(box.Y - top.Y) <= 3, "at " + scale + " the box ends at " + box + " and the list starts at " + top);
        }
        Assert.True(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.Escape, ModifierKeys.None).Handled);
        ShellWindowFixture.PumpUntil(() => !ToolSearchBox.Popup(window).IsOpen);

        // The narrowest window, with the Administrator tag in the same row.
        var tag = (FrameworkElement)window.FindName("ElevatedTag");
        tag.Visibility = Visibility.Visible;
        window.Width = window.MinWidth;
        Look(window, "", "narrow-admin");
        tag.Visibility = Visibility.Collapsed;
        window.Width = 1000;
        Look(window, "", "wide-again");

        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        Look(window, "", "arabic");
        LocaleManager.Apply(Locale.De);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
        Look(window, "event", "german");

        // The popup kept the narrow window's width through a resize and a turn to right to left,
        // which cut the list's edge off on the next open.
        tag.Visibility = Visibility.Visible;
        window.Width = window.MinWidth;
        LocaleManager.Apply(Locale.EnUS);
        Look(window, "", "narrow-again");
        tag.Visibility = Visibility.Collapsed;
        window.Width = 1000;
        LocaleManager.Apply(Locale.HeIL);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        Look(window, "", "hebrew-after-narrow");
        LocaleManager.Apply(Locale.EnUS);
    }

    // The window with the open list where it sits on screen. The list lives in a window of its own.
    private static void Capture(MainWindow window, Visual card, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var content = (FrameworkElement)window.Content;
        Visual list = card;
        while (VisualTreeHelper.GetParent(list) is Visual parent) list = parent;
        var size = new Rect(((FrameworkElement)list).RenderSize);
        bool rightToLeft = window.FlowDirection == FlowDirection.RightToLeft;
        var corner = content.PointToScreen(new Point(rightToLeft ? content.ActualWidth : 0, 0));
        var place = list.PointToScreen(new Point(0, 0));
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            if (rightToLeft) context.PushTransform(new ScaleTransform(-1, 1, content.ActualWidth / 2, 0));
            context.DrawImage(Render(content, content.ActualWidth, content.ActualHeight), new Rect(content.RenderSize));
            if (rightToLeft) context.Pop();
            context.DrawImage(Render(list, size.Right, size.Bottom),
                new Rect(place.X - corner.X, place.Y - corner.Y, Math.Ceiling(size.Right), Math.Ceiling(size.Bottom)));
        }
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Render(drawing, content.ActualWidth, content.ActualHeight)));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }

    private static RenderTargetBitmap Render(Visual visual, double width, double height)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    private static void Look(MainWindow window, string text, string name)
    {
        window.UpdateLayout();
        ShellWindowFixture.PumpUntil(() => true);
        var content = (FrameworkElement)window.Content;
        var fileSearch = (FrameworkElement)window.FindName("SearchPanelBtn");
        var buttonPlace = fileSearch.TransformToVisual(content).TransformBounds(new Rect(fileSearch.RenderSize));
        ToolSearchBox.Open(window);
        ToolSearchBox.Input(window).Text = text;
        ShellWindowFixture.PumpUntil(() => ToolSearchBox.Rows(window).All(row => row.ActualHeight > 0));
        var box = (FrameworkElement)window.FindName("ToolSearchBox");
        var card = (FrameworkElement)window.FindName("ToolSearchCard");
        Capture(window, card, "toolsearch-" + name);

        // The box stays clear of the wordmark.
        var logo = (FrameworkElement)window.FindName(((FrameworkElement)window.FindName("LogoBar")).IsVisible ? "LogoBar" : "PlainTitle");
        // Measured inside the content, which reads left to right before the window mirrors it.
        var boxPlace = box.TransformToVisual(content).TransformBounds(new Rect(box.RenderSize));
        var logoPlace = logo.TransformToVisual(content).TransformBounds(new Rect(logo.RenderSize));
        Assert.True(logoPlace.Right <= boxPlace.Left, name + ": the box covers the wordmark");
        // It takes the file search button's place instead of sitting beside it.
        Assert.False(fileSearch.IsVisible, name + ": the file search button is still beside the box");
        Assert.True(boxPlace.Left <= buttonPlace.Left && boxPlace.Right >= buttonPlace.Left + buttonPlace.Width / 2,
            name + ": box " + boxPlace + ", button was at " + buttonPlace);
        // And the row still ends inside the window, so Close stays in reach.
        var row = (FrameworkElement)((FrameworkElement)window.FindName("ToolSearchHost")).Parent;
        var rowPlace = row.TransformToVisual(content).TransformBounds(new Rect(row.RenderSize));
        Assert.True(rowPlace.Right <= content.ActualWidth + 0.5, name + ": the title bar buttons end at " + rowPlace.Right);

        // The list lines up with the box it hangs from.
        var first = card.PointToScreen(new Point(0, 0));
        var edge = box.PointToScreen(new Point(0, box.ActualHeight));
        Assert.True(System.Math.Abs(first.X - edge.X) <= 2 && System.Math.Abs(first.Y - edge.Y) <= 2, name + ": list at " + first + ", box edge at " + edge);

        // Nothing of it is cut off by the popup that holds it, and it is at least as wide as the box.
        var clip = LayoutInformation.GetLayoutClip(card)?.Bounds ?? new Rect(card.RenderSize);
        Assert.True(clip.Width >= card.ActualWidth - 1 && clip.Height >= card.ActualHeight - 1, name + ": the list is cut to " + clip + " of " + card.RenderSize);
        var far = card.PointToScreen(new Point(card.ActualWidth, 0));
        Assert.True(Math.Abs(far.X - first.X) >= box.ActualWidth - 1, name + ": the list runs from " + first.X + " to " + far.X);
        double start = content.PointToScreen(new Point(0, 0)).X, end = content.PointToScreen(new Point(content.ActualWidth, 0)).X;
        Assert.True(Math.Min(first.X, far.X) >= Math.Min(start, end) && Math.Max(first.X, far.X) <= Math.Max(start, end),
            name + ": the list runs from " + first.X + " to " + far.X + " in a window from " + start + " to " + end);

        PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), Key.Escape, ModifierKeys.None);
        ShellWindowFixture.PumpUntil(() => !ToolSearchBox.Popup(window).IsOpen);
        Assert.True(fileSearch.IsVisible, name + ": the file search button did not come back");
    }
}
