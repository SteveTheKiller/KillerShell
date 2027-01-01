using KillerShell.Controls;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Models;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class MenuBarTabBlendTests
{
    [Fact]
    public Task HidingTheMenuJoinsTheActiveTabToTheFileSurface()
        => RuntimeComponentProcess.Run(nameof(MenuBarTabBlendScenario));

    [Fact]
    public Task HiddenMenuTracksTheSelectedTerminalAndItsSkin()
        => RuntimeComponentProcess.Run(nameof(MenuBarTerminalBlendScenario));

    [Fact]
    public Task ReversingTheMenuAnimationKeepsTheTabAndRowTogether()
        => RuntimeComponentProcess.Run(nameof(MenuBarAnimationScenario));

    [Fact]
    public Task TheEditorBarSlidesLikeTheFolderBar()
        => RuntimeComponentProcess.Run(nameof(MenuBarEditorSlideScenario));

    [Fact]
    public Task EveryThemeTracksContentAndKeepsTheOtherPaneIndependent()
        => RuntimeComponentProcess.Run(nameof(MenuBarThemeScenario));

    [Fact]
    public Task IntermediateFramesLeaveSharedThemeBrushesMutable()
        => RuntimeComponentProcess.Run(nameof(MenuBarBrushOwnershipScenario));

    [Fact]
    public Task TrashPolkaNeverMarksATabAsAPopupSurface()
        => RuntimeComponentProcess.Run(nameof(TabMotifMarkScenario));
}

/// <summary>
/// ThemeMotif marks an element that loads painting the plain menu brush as a popup surface. A tab that reloaded while
/// active wore that brush, got marked, and kept a flat gray face with a stray piece of ink behind its icon until it was
/// closed. The tab has to shed the mark and keep its own face, see-through while inactive.
/// </summary>
public static class TabMotifMarkScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        ThemeManager.Apply(Theme.TrashPolka);
        var first = pane.Active!;
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.Active != first);
        window.UpdateLayout();
        var border = (TabSurfaceBorder)MenuBarTabBlendScenario.TabBorder(pane, first);
        Brush face = border.Background;

        ThemeMotif.SetBaseBrush(border, "MenuBackgroundBrush");
        ThemeMotif.SetPart(border, MotifPart.Popup);
        window.UpdateLayout();

        Assert.Equal(MotifPart.None, ThemeMotif.GetPart(border));
        Assert.Same(face, border.Background);
        Assert.Equal(0, ((SolidColorBrush)border.Background).Color.A);
    }
}

public static class MenuBarBrushOwnershipScenario
{
    public static void Run()
    {
        var menu = new SolidColorBrush(Colors.Red);
        var content = new SolidColorBrush(Colors.Blue);
        var border = new TabSurfaceBorder { MenuBackground = menu, ContentBackground = content, BlendProgress = 0.5 };
        Color halfway = MenuBarTabBlendScenario.Paint(border.Background);
        Assert.NotEqual(Colors.Red, halfway);
        Assert.NotEqual(Colors.Blue, halfway);
        Assert.False(menu.IsFrozen, "Blending a tab must not freeze the shared menu brush.");
        Assert.False(content.IsFrozen, "Blending a tab must not freeze the shared content brush.");
    }
}

public static class MenuBarThemeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active != null && right.Active.IsBrowsing);
        window.Pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.FocusPane(pane);
        var folder = pane.Active;
        var terminal = new TerminalControl(TerminalSkin.Default);
        var tab = new SearchTab("Terminal") { Term = terminal };
        pane.Tabs.Add(tab);
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            terminal.RefreshTheme();
            MenuBarTabBlendScenario.SelectTab(pane, tab);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            LandArtwork(window);
            var border = MenuBarTabBlendScenario.TabBorder(pane, tab);
            Color original = MenuBarTabBlendScenario.Paint(border.Background);
            Color rightOriginal = MenuBarTabBlendScenario.Paint(MenuBarTabBlendScenario.TabBorder(right, right.Active).Background);
            Capture(pane, theme + "-menu");
            window.SetMenuBar(pane, hidden: true, animate: false, persist: false);
            window.UpdateLayout();
            border = MenuBarTabBlendScenario.TabBorder(pane, tab);
            Assert.Equal(MenuBarTabBlendScenario.Paint((Brush)pane.FindResource("TerminalBackgroundBrush")),
                MenuBarTabBlendScenario.Paint(border.Background));
            Assert.Equal(rightOriginal, MenuBarTabBlendScenario.Paint(MenuBarTabBlendScenario.TabBorder(right, right.Active).Background));
            Assert.Equal(Visibility.Visible, right.LocationRow.Visibility);
            Capture(pane, theme + "-terminal");
            MenuBarTabBlendScenario.SelectTab(pane, folder);
            var folderBorder = MenuBarTabBlendScenario.TabBorder(pane, folder);
            Assert.Equal(MenuBarTabBlendScenario.Paint((Brush)pane.FindResource("ListPaneBrush")),
                MenuBarTabBlendScenario.Paint(folderBorder.Background));
            Capture(pane, theme + "-files");
            MenuBarTabBlendScenario.SelectTab(pane, tab);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            LandArtwork(window);
            Assert.Equal(original, MenuBarTabBlendScenario.Paint(MenuBarTabBlendScenario.TabBorder(pane, tab).Background));
        }
    }

    // Trash Polka composes its artwork in the background, so a bar and its tab are a plain shade until it lands.
    private static void LandArtwork(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
        ShellWindowFixture.PumpUntil(() => KillerShell.Controls.ThemeMotif.ComposesPending == 0);
        window.UpdateLayout();
    }

    private static void Capture(FilePane pane, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        pane.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => { }));
        pane.UpdateLayout();
        int width = (int)Math.Ceiling(pane.ActualWidth);
        int height = Math.Min(180, (int)Math.Ceiling(pane.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pane);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}

public static class MenuBarAnimationScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        ThemeManager.ApplyAccent(Theme.Delirium, Accent.Teal);   // its list is lighter than its menus
        ThemeManager.Apply(Theme.Delirium);
        var pane = (FilePane)window.FindName("LeftPane");
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        var tab = MenuBarTabBlendScenario.TabBorder(pane, pane.Active);
        Color original = MenuBarTabBlendScenario.Paint(tab.Background);
        var settled = System.Diagnostics.Stopwatch.StartNew();
        ShellWindowFixture.PumpUntil(() => settled.ElapsedMilliseconds >= 300);
        double openHeight = pane.LocationRow.ActualHeight;
        Assert.True(openHeight > 1, "The menu must be laid out before the animation starts.");
        window.SetMenuBar(pane, hidden: true, animate: true, persist: false);
        double before = pane.LocationRow.Height;
        Color halfway = MenuBarTabBlendScenario.Paint(tab.Background);
        Assert.True(before > 0);
        window.SetMenuBar(pane, hidden: false, animate: true, persist: false);
        Assert.InRange(Math.Abs(pane.LocationRow.Height - before), 0, 1);
        Assert.Equal(halfway, MenuBarTabBlendScenario.Paint(tab.Background));
        ShellWindowFixture.PumpUntil(() => double.IsNaN(pane.LocationRow.Height));
        Assert.Equal(original, MenuBarTabBlendScenario.Paint(tab.Background));
        Assert.Equal(Visibility.Visible, pane.LocationRow.Visibility);
        Assert.InRange(Math.Abs(pane.LocationRow.ActualHeight - openHeight), 0, 1);
    }
}

/// <summary>
/// Alt+M on a document tab glides the editor bar shut and open, the way it glides the folder bar: the bar's
/// height and the top of the text both pass through in-between positions instead of jumping.
/// </summary>
public static class MenuBarEditorSlideScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        ThemeManager.Apply(Theme.TrashPolka);
        var pane = (FilePane)window.FindName("LeftPane");
        var editor = new KillerShell.Editing.EditorControl("slide-test.txt");
        var tab = new SearchTab("Document") { Editor = editor };
        var folder = pane.Active;
        pane.Tabs.Add(tab);
        var report = new System.Collections.Generic.List<string>();

        // Alt+M the way a person presses it: the document focused, tabs on top and along the bottom. Some frame has to
        // draw the bar partly open; a snap goes straight from one end to the other. The folder bar is the control. The
        // frames are what counts, because a busy PC can take longer than the whole slide to reach any one moment in it.
        void Settle(int ms)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ShellWindowFixture.PumpUntil(() => clock.ElapsedMilliseconds >= ms);
        }

        string Check(string what, FrameworkElement row, bool hidden)
        {
            var heights = new System.Collections.Generic.List<double>();
            void Frame(object? sender, EventArgs e) => heights.Add(row.Visibility == Visibility.Visible ? row.Height : 0);
            CompositionTarget.Rendering += Frame;
            window.SetMenuBar(pane, hidden, animate: true, persist: false);
            Settle(500);
            CompositionTarget.Rendering -= Frame;
            bool moving = heights.Any(height => height is > 0.01 and < 32.9);   // a snap has only 0 and the full 33
            return $"{what} {(hidden ? "hide" : "show")}: " + string.Join(" ", heights.Select(height => height.ToString("0.#"))) + (moving ? "" : "  <-- snapped");
        }

        foreach (bool bottom in new[] { false, true })
        {
            window.SetTabPlacement(bottom, persist: false);
            string where = bottom ? "tabs below" : "tabs on top";

            MenuBarTabBlendScenario.SelectTab(pane, tab);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
            window.UpdateLayout();
            Settle(300);
            System.Windows.Input.Keyboard.Focus(editor.TextArea);
            Settle(100);
            report.Add(Check(where + ", editor", pane.EditorBarRow, hidden: true));
            report.Add(Check(where + ", editor", pane.EditorBarRow, hidden: false));

            MenuBarTabBlendScenario.SelectTab(pane, folder);
            window.UpdateLayout();
            Settle(300);
            report.Add(Check(where + ", folder", pane.LocationRow, hidden: true));
            report.Add(Check(where + ", folder", pane.LocationRow, hidden: false));
        }

        Assert.False(report.Any(line => line.Contains("snapped")), string.Join(Environment.NewLine, report));
    }
}

public static class MenuBarTerminalBlendScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        ThemeManager.Apply(Theme.SE98);
        var pane = (FilePane)window.FindName("LeftPane");
        var folder = pane.Active;
        var terminal = new TerminalControl(TerminalSkin.Default);
        var tab = new SearchTab("Terminal") { Term = terminal };
        pane.Tabs.Add(tab);
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        MenuBarTabBlendScenario.SelectTab(pane, tab);
        Assert.True(pane.TerminalHost.IsVisible);
        var menu = (ContextMenu)pane.FindResource("BarMenu");
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, menu));
        KillerShell.Controls.CardMenus.TileButton(menu, "hidemenubar")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.TerminalBarRow.Visibility == Visibility.Collapsed);
        var border = MenuBarTabBlendScenario.TabBorder(pane, tab);
        Assert.Equal(Colors.Black, MenuBarTabBlendScenario.Paint(border.Background));
        var title = MenuBarTabBlendScenario.Descendants<TextBlock>(border).Single(text => text.Name == "tabLbl");
        var close = MenuBarTabBlendScenario.Descendants<Button>(border).Single(button => button.Name == "tabClose");
        void FindCurrentTerminalTab()
        {
            // Selection and layout can rebuild the tab's item template.
            border = MenuBarTabBlendScenario.TabBorder(pane, tab);
            title = MenuBarTabBlendScenario.Descendants<TextBlock>(border).Single(text => text.Name == "tabLbl");
            close = MenuBarTabBlendScenario.Descendants<Button>(border).Single(button => button.Name == "tabClose");
        }
        Color terminalText = MenuBarTabBlendScenario.Paint((Brush)pane.FindResource("TerminalForegroundBrush"));
        ShellWindowFixture.PumpUntil(() =>
            {
                FindCurrentTerminalTab();
                return terminalText == MenuBarTabBlendScenario.Paint(title.Foreground)
                    && terminalText == MenuBarTabBlendScenario.Paint(close.Foreground);
            },
            diagnostic: () => "Blend=" + pane.MenuBarBlend + "; active=" + tab.IsActive + "; terminal=" + tab.IsTerminal
                + "; text=" + pane.MenuBarContentForeground + "; title=" + title.Foreground + "; close=" + close.Foreground);
        Assert.True(terminalText == MenuBarTabBlendScenario.Paint(title.Foreground), "The terminal tab title must use readable terminal text.");
        Assert.True(terminalText == MenuBarTabBlendScenario.Paint(close.Foreground),
            "The terminal tab close button must use readable terminal text: " + close.Foreground
            + "; source=" + DependencyPropertyHelper.GetValueSource(close, Control.ForegroundProperty).BaseValueSource);

        terminal.SetSkin(TerminalSkin.Lcd);
        ShellWindowFixture.PumpUntil(() =>
        {
            FindCurrentTerminalTab();
            return MenuBarTabBlendScenario.Paint(border.Background) == Color.FromRgb(10, 20, 12);
        });
        Assert.Equal(Color.FromRgb(10, 20, 12), MenuBarTabBlendScenario.Paint(border.Background));

        MenuBarTabBlendScenario.SelectTab(pane, folder);
        ShellWindowFixture.PumpUntil(() => pane.ResultsList.IsVisible);
        var folderBorder = MenuBarTabBlendScenario.TabBorder(pane, folder);
        FindCurrentTerminalTab();
        Assert.Equal(Colors.White, MenuBarTabBlendScenario.Paint(folderBorder.Background));
        Assert.NotEqual(Colors.Black, MenuBarTabBlendScenario.Paint(border.Background));
    }
}

public static class MenuBarTabBlendScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        ThemeManager.ApplyAccent(Theme.Delirium, Accent.Teal);   // its list is lighter than its menus
        ThemeManager.Apply(Theme.Delirium);
        var pane = (FilePane)window.FindName("LeftPane");
        // Use the visible New Tab action so the strip has two live tab templates.
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.TabStrip.Items.Count == 2);
        window.UpdateLayout();
        Border active = TabBorder(pane, pane.Active);
        Border inactive = TabBorder(pane, pane.Tabs.First(tab => tab != pane.Active));
        Color initial = Paint(active.Background);
        Color other = Paint(inactive.Background);
        Color content = Paint((Brush)pane.FindResource("ListPaneBrush"));
        Assert.NotEqual(content, initial);

        var menu = (ContextMenu)pane.FindResource("BarMenu");
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, menu));
        KillerShell.Controls.CardMenus.TileButton(menu, "hidemenubar")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.LocationRow.Visibility == Visibility.Collapsed);

        Assert.Equal(content, Paint(active.Background));
        Assert.Equal(other, Paint(inactive.Background));
    }

    internal static Border TabBorder(FilePane pane, object tab)
        => Descendants<Border>(pane.TabStrip)
            .Single(border => border.Name == "tabBd" && ReferenceEquals(border.DataContext, tab));

    internal static void SelectTab(FilePane pane, SearchTab tab)
    {
        var window = (KillerShell.Shell.MainWindow)Window.GetWindow(pane);
        // What a click on the tab does. Setting the model alone would leave the old tab's content up.
        window.FocusPane(pane);
        TitlePathInputScenario.Invoke(window, "CaptureTab", pane.Active);
        TitlePathInputScenario.Invoke(window, "ActivateTab", tab, true);
        window.UpdateLayout();
    }

    internal static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    internal static Color Paint(Brush brush)
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
            context.DrawRectangle(brush, null, new Rect(0, 0, 8, 8));
        var bitmap = new RenderTargetBitmap(8, 8, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(4, 4, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }
}
