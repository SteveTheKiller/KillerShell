using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class RightToLeftWindowTests
{
    [Fact]
    public Task SwitchingToArabicTurnsTheOpenWindowAndKeepsPathsLeftToRight()
        => RuntimeComponentProcess.Run(nameof(RightToLeftWindowScenario), 120000);
}

/// <summary>
/// A language switch turns the window that is already open, and the fields that hold paths and
/// commands keep reading left to right inside it. With KILLERSHELL_UI_EVIDENCE set, the window is
/// saved as a picture at each step so the mirrored layout can be looked at.
/// </summary>
public static class RightToLeftWindowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1280;
        window.Height = 800;
        LayoutDirection.Install();
        var left = (FilePane)window.FindName("LeftPane");
        window.UpdateLayout();
        Assert.Equal(FlowDirection.LeftToRight, window.FlowDirection);
        Capture(window, "en-files");

        // A left-to-right switch, to compare what a live switch leaves in the old language.
        LocaleManager.Apply(Locale.De);
        window.UpdateLayout();
        Assert.Equal(FlowDirection.LeftToRight, window.FlowDirection);
        Capture(window, "de-files");

        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        window.UpdateLayout();
        foreach (string name in new[] { "AddressBox", "RootPathBox" })
            Assert.Equal(FlowDirection.LeftToRight, ((FrameworkElement)left.FindName(name)).FlowDirection);
        Assert.Equal(FlowDirection.LeftToRight, ((FrameworkElement)window.FindName("FooterCopyright")).FlowDirection);
        Capture(window, "ar-files");

        // The language menu lists the 26 languages KillerShell ships, each behind its own flag.
        var menu = (System.Windows.Controls.ContextMenu)window.FindName("LangMenu");
        ShellWindowFixture.Click(window, "LangButton");
        ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.IsLoaded);
        menu.UpdateLayout();
        int rows = 0;
        foreach (var radio in Descendants<System.Windows.Controls.RadioButton>(menu))
        {
            rows++;
            string code = ((System.Windows.Controls.TextBlock)((System.Windows.Controls.Grid)radio.Content).Children[2]).Text;
            Assert.DoesNotContain(code, new[] { "hi-IN", "id-ID" });
        }
        Assert.Equal(26, rows);
        // A menu turns itself inside its own popup, so its picture already reads the right way.
        Capture(menu, FlowDirection.LeftToRight, "ar-language-menu");
        menu.IsOpen = false;

        foreach (Theme theme in new[] { Theme.Light, Theme.SE98, Theme.TrashPolka })
        {
            ThemeManager.Apply(theme);
            window.UpdateLayout();
            Capture(window, "ar-files-" + theme);
        }
        ThemeManager.Apply(Theme.Dark);

        var right = (FilePane)window.FindName("RightPane");
        window.ToggleDualPane();
        ShellWindowFixture.PumpUntil(() => right.Active != null && right.Active.IsBrowsing);
        var terminal = new TerminalControl(TerminalSkin.Default);
        left.Tabs.Add(new SearchTab("Terminal") { Term = terminal });
        window.UpdateLayout();
        MenuBarTabBlendScenario.SelectTab(left, left.Tabs[left.Tabs.Count - 1]);
        window.UpdateLayout();
        Assert.Equal(FlowDirection.LeftToRight, terminal.FlowDirection);
        Capture(window, "ar-dual-terminal");

        LocaleManager.Apply(Locale.EnUS);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
    }

    private static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    // The window itself sits at opacity 0 in tests, so draw its content, which is fully opaque.
    private static void Capture(Window window, string name)
        => Capture((FrameworkElement)window.Content, window.FlowDirection, name);

    private static void Capture(FrameworkElement root, FlowDirection direction, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        ShellWindowFixture.PumpUntil(() => true);
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        // WPF mirrors a right-to-left window at its top, above the content drawn here, so turn the
        // picture the same way to show what is on screen.
        BitmapSource picture = direction == FlowDirection.RightToLeft
            ? new TransformedBitmap(bitmap, new ScaleTransform(-1, 1))
            : bitmap;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
