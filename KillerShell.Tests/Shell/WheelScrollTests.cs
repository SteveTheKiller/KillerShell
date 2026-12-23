using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// One wheel notch moved a pixel-scrolled view 48px (WPF's stock step) and the file list a single row, so a
/// long folder or a settings page took far too much spinning. A notch now moves 40px a line of Windows' wheel
/// setting, 120px at the default 3, while views that scroll by item keep their three items.
/// </summary>
[Trait("Category", "Window")]
public sealed class WheelScrollTests
{
    [Fact]
    public Task ANotchMovesThreeWheelLinesInEveryPixelScrolledView()
        => RuntimeComponentProcess.Run(nameof(WheelScrollScenario));

    /// <summary>A row that scrolls out of view leaves the window, and WPF looks up what is under the pointer only
    /// after the input that is already waiting. A notch in that gap went to the old row and was lost.</summary>
    [Fact]
    public Task ANotchCountsWhenTheRowUnderThePointerHasJustScrolledAway()
        => RuntimeComponentProcess.Run(nameof(WheelOverGoneRowScenario));

    [Fact]
    public void TheAppRegistersTheWheelStepAtStartup()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) dir = dir.Parent;
        string app = File.ReadAllText(Path.Combine(dir!.FullName, "App.xaml.cs"));
        Assert.Contains("WheelScroll.Register();", app);
    }
}

public static class WheelOverGoneRowScenario
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wheel, IntPtr place);

    public static void Run()
    {
        KillerFamily.Controls.WheelScroll.Register();
        FiveNotches(() => new Border { Height = 100, Background = Brushes.Gray });
        // Text made of runs, like a search result with its match marked: the pointer is over a run, not over a visual.
        FiveNotches(() => new TextBlock(new Run("MMMMMMMMMMMMMMMM")) { Height = 100, FontSize = 80, Background = Brushes.Gray });
    }

    private static void FiveNotches(Func<UIElement> row)
    {
        var rows = new StackPanel();
        for (int i = 0; i < 200; i++) rows.Children.Add(row());
        UIElement? Over()
        {
            var over = Mouse.DirectlyOver is Run run ? run.Parent as UIElement : Mouse.DirectlyOver as UIElement;
            return over != null && rows.Children.Contains(over) ? over : null;
        }
        var view = new ScrollViewer { Content = rows };
        var window = new Window { Width = 400, Height = 500, Left = 60, Top = 60, Topmost = true, ShowInTaskbar = false, Content = view, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Show();
        try
        {
            window.Activate();
            var middle = view.PointToScreen(new Point(150, 250));
            Assert.True(SetCursorPos((int)middle.X, (int)middle.Y));
            var hwnd = new WindowInteropHelper(window).Handle;
            var place = new IntPtr(((int)middle.Y << 16) | ((int)middle.X & 0xffff));

            for (int i = 0; i < 5; i++)
            {
                // The row under the pointer is taken out, as a list does with a row that has left the view.
                ShellWindowFixture.PumpUntil(() => Over() != null);
                int over = rows.Children.IndexOf(Over());
                rows.Children.RemoveAt(over);
                rows.Children.Insert(over, row());
                window.UpdateLayout();
                SendMessage(hwnd, 0x020A, new IntPtr(-120 << 16), place);   // WM_MOUSEWHEEL, before any waiting work
                window.UpdateLayout();
            }

            Assert.Equal(5 * 120, view.VerticalOffset, 1);
        }
        finally { window.Close(); }
    }
}

public static class WheelScrollScenario
{
    public static void Run()
    {
        KillerFamily.Controls.WheelScroll.Register();

        var plain = new ScrollViewer { CanContentScroll = false, Content = new Border { Height = 4000 } };
        var files = new ListBox { ItemsSource = Enumerable.Range(0, 600).ToList() };
        var panel = new FrameworkElementFactory(typeof(VirtualizingWrapPanel));
        panel.SetValue(VirtualizingWrapPanel.ItemWidthProperty, 400.0);
        panel.SetValue(VirtualizingWrapPanel.ItemHeightProperty, 26.0);
        files.ItemsPanel = new ItemsPanelTemplate(panel);
        ScrollViewer.SetCanContentScroll(files, true);
        VirtualizingPanel.SetScrollUnit(files, ScrollUnit.Pixel);
        ScrollViewer.SetHorizontalScrollBarVisibility(files, ScrollBarVisibility.Disabled);
        var tree = new ListBox { ItemsSource = Enumerable.Range(0, 600).ToList() };
        VirtualizingPanel.SetScrollUnit(tree, ScrollUnit.Pixel);
        var byItem = new ListBox { ItemsSource = Enumerable.Range(0, 600).ToList() };

        var grid = new UniformGrid4(plain, files, tree, byItem);
        var window = new Window { Width = 1700, Height = 500, Left = 0, Top = 0, ShowInTaskbar = false, Content = grid, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Show();
        try
        {
            ShellWindowFixture.PumpUntil(() => Scroller(files)?.ScrollableHeight > 0 && Scroller(byItem)?.ScrollableHeight > 0);
            window.UpdateLayout();

            Assert.Equal(120, Notch(plain, (Border)plain.Content), 1);
            Assert.Equal(120, Notch(Scroller(files)!, Inner(files)), 1);
            Assert.Equal(120, Notch(Scroller(tree)!, Inner(tree)), 1);
            // Item scrolling keeps WPF's three items a notch: its offset counts items, not pixels.
            Assert.Equal(3, Notch(Scroller(byItem)!, Inner(byItem)), 1);
        }
        finally { window.Close(); }
    }

    private static double Notch(ScrollViewer sv, UIElement target)
    {
        double before = sv.VerticalOffset;
        target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.MouseWheelEvent });
        sv.UpdateLayout();
        return sv.VerticalOffset - before;
    }

    private static UIElement Inner(ItemsControl list)
        => Descendants(list).OfType<ListBoxItem>().First(i => i.IsVisible);

    private static ScrollViewer? Scroller(ItemsControl list) => Descendants(list).OfType<ScrollViewer>().FirstOrDefault();

    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private sealed class UniformGrid4 : System.Windows.Controls.Primitives.UniformGrid
    {
        public UniformGrid4(params UIElement[] children)
        {
            Columns = children.Length;
            foreach (var c in children) Children.Add(c);
        }
    }
}
