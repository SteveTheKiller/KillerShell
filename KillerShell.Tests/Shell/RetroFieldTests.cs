using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// Win98 text fields and dropdowns stand 22px and its push buttons 23px. The search panel stood every row
// at 32 on 98SE too; it takes the Win98 heights there and keeps 32 on every other theme. A Win98 text field
// is sunken on a gray face. A tabbed 98SE pane zeroes its PaneBevel* thicknesses to stand its wells down,
// and the field bevel used the same keys, so every text field inside the pane lost its bevel with them.
[Trait("Category", "Window")]
public sealed class RetroFieldTests
{
    [Fact]
    public Task TheSearchPanelRowsStandAtTheWin98Heights()
        => RuntimeComponentProcess.Run(nameof(RetroSearchRowScenario));

    [Fact]
    public Task ATextFieldInATabbedPaneKeepsItsSunkenBevel()
        => RuntimeComponentProcess.Run(nameof(RetroFieldBevelScenario));
}

public static class RetroSearchRowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var popup = (Popup)window.FindName("TitleSearchPopup");
        var surface = (FrameworkElement)window.FindName("TitleSearchSurface");
        var search = (FrameworkElement)window.FindName("SearchButton");
        ShellWindowFixture.Click(window, "SearchPanelBtn");
        ShellWindowFixture.PumpUntil(() => popup.IsOpen);

        foreach (var (theme, field, action) in new[] { (Theme.SE98, 22.0, 23.0), (Theme.Dark, 32.0, 32.0), (Theme.SE98, 22.0, 23.0) })
        {
            ThemeManager.Apply(theme);
            for (int pass = 0; pass < 3; pass++)
                surface.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => surface.UpdateLayout()));
            Assert.True(Math.Abs(search.ActualHeight - action) < 0.01, $"{theme}: Search is {search.ActualHeight}px, not {action}");
            var patterns = Descendants(surface).OfType<TextBox>().Where(t => t.Name == "PatternTextBox" && t.IsVisible).ToList();
            Assert.NotEmpty(patterns);
            foreach (var box in patterns)
                Assert.True(Math.Abs(box.ActualHeight - field) < 0.01, $"{theme}: a term field is {box.ActualHeight}px, not {field}");
        }
    }

    internal static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }
}

public static class RetroFieldBevelScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var pane = fixture.Window.Pane;
        ThemeManager.Apply(Theme.SE98);
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.TabStrip.Items.Count == 2 && pane.Active.IsBrowsing);
        Assert.Equal(new Thickness(0), (Thickness)pane.Resources["PaneBevelLightThickness"]);

        var box = pane.AddressBox;
        box.Visibility = Visibility.Visible;
        for (int pass = 0; pass < 3; pass++)
            pane.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => pane.UpdateLayout()));
        Assert.True(box.ActualWidth > 20 && box.ActualHeight > 10, "The address field did not lay out");

        // Rendered through the pane: a bitmap of the box alone draws it at its layout offset.
        Rect r = box.TransformToAncestor(pane).TransformBounds(new Rect(box.RenderSize));
        int pw = (int)Math.Ceiling(pane.ActualWidth), ph = (int)Math.Ceiling(pane.ActualHeight);
        var bitmap = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pane);
        var px = new byte[pw * ph * 4];
        bitmap.CopyPixels(px, pw * 4, 0);
        int ox = (int)Math.Round(r.Left), oy = (int)Math.Round(r.Top), w = (int)Math.Round(r.Width), h = (int)Math.Round(r.Height);
        string At(int x, int y) { int i = ((oy + y) * pw + ox + x) * 4; return $"#{px[i + 2]:x2}{px[i + 1]:x2}{px[i]:x2}"; }

        // Sunken: #808080 then #000000 along the top and left, #ffffff then #dfdfdf along the bottom and right.
        // Sides read just under the top edge, clear of the path text on the middle row.
        int mx = w / 2, my = 3;
        string edges = $"top {At(mx, 0)} {At(mx, 1)} {At(mx, 2)}, left {At(0, my)} {At(1, my)} {At(2, my)}, "
                     + $"bottom {At(mx, h - 1)} {At(mx, h - 2)} {At(mx, h - 3)}, right {At(w - 1, my)} {At(w - 2, my)} {At(w - 3, my)}";
        Assert.True(At(mx, 0) == "#808080" && At(mx, 1) == "#000000" && At(0, my) == "#808080" && At(1, my) == "#000000"
                    && At(mx, h - 1) == "#ffffff" && At(mx, h - 2) == "#dfdfdf" && At(w - 1, my) == "#ffffff" && At(w - 2, my) == "#dfdfdf",
            $"The address field is not sunken ({w}x{h}): {edges}");
    }
}
