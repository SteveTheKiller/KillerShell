using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The open tab of the Settings window has a soft shadow above and below it, and its page and the file pane have one
/// along their whole side, in every theme with soft shadows. None lies on the page or where the tab runs into it, and 98SE
/// has none at all. Trash Polka has it around the page alone. Nothing is shown, but each makes a native window.</summary>
[Trait("Category", "Window")]
public sealed class TabAndPaneShadowTests
{
    [Fact]
    public Task TheSettingsTabAndItsPageCastAnEvenShadow() => RuntimeComponentProcess.Run(nameof(SettingsShadowScenario), 240000);

    [Fact]
    public Task TheFilePaneCastsAnEvenShadowDownItsSide() => RuntimeComponentProcess.Run(nameof(FilePaneShadowScenario), 240000);

    [EvidenceFact]
    public Task Pictures() => RuntimeComponentProcess.Run(nameof(ShadowPicturesScenario), 240000);
}

/// <summary>A native window without the visible style, behind a window that is never shown. The page's shadow looks for its open tab only among parts that are
/// loaded and visible, and without a surface none is.</summary>
internal static class Hidden
{
    internal static HwndSource Behind(FrameworkElement content, double width, double height)
        => new(new HwndSourceParameters("Shadows") { Width = (int)width, Height = (int)height, WindowStyle = 0 }) { RootVisual = content };
}

/// <summary>The Settings window with its first and a middle tab open, and the main window with two tabs, on top and below, at
/// 100% and 125%.</summary>
public static class ShadowPicturesScenario
{
    public static void Run()
    {
        using var it = new RailWindow([]);
        using var behind = Hidden.Behind(it.Content, it.Room.Width, it.Room.Height);
        it.Window.NewTab_Click(it.Window, new RoutedEventArgs());
        KillerShell.Tools.WifiPage.Store = () => new WifiStandIn(true);
        KillerShell.Tools.NetworkPage.Source = () => SettingsLook.Cable;
        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.Mourning, Theme.TrashPolka, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            it.Settle(300);
            foreach (double scale in new[] { 1, 1.25 })
            {
                foreach (bool below in new[] { true, false })
                {
                    it.Window.SetTabPlacement(below, persist: false);
                    it.Settle(300);
                    Views.Save(it.Content, $"main-{(below ? "below-" : "")}{theme}-{scale * 100}", scale);
                }
                foreach (string page in new[] { "general", "update" })
                {
                    var look = new SettingsLook(page);
                    look.Dialog.OpenTall(1032);
                    using var screen = Hidden.Behind((FrameworkElement)look.Dialog.Content, look.Dialog.Width, look.Dialog.Height);
                    look.Settle(100);
                    Views.Save((FrameworkElement)look.Dialog.Content, $"settings-{page}-{theme}-{scale * 100}", scale);
                    look.Close();
                }
            }
        }
    }
}

/// <summary>How much darker each pixel is with the theme's pane shadow than without it.</summary>
internal sealed class ShadowMap
{
    private readonly byte[] _with, _without;
    private readonly int _wide;

    internal ShadowMap(FrameworkElement view, Action settle)
    {
        settle();
        (_with, _wide) = Read(view);
        var shades = MenuBarTabBlendScenario.Descendants<PaneShade>(view).ToList();
        Assert.NotEmpty(shades);
        shades.ForEach(shade => shade.Opacity = 0);
        (_without, _) = Read(view);
        shades.ForEach(shade => shade.ClearValue(UIElement.OpacityProperty));
    }

    internal int this[double x, double y] => _without[((int)y * _wide + (int)x) * 4 + 1] - _with[((int)y * _wide + (int)x) * 4 + 1];

    /// <summary>The percent of the light that the shadow takes away, which doesn't depend on how dark the picture under it is.</summary>
    internal int Percent(double x, double y) => 100 * this[x, y] / Math.Max(1, (int)_without[((int)y * _wide + (int)x) * 4 + 1]);

    internal int Most => _with.Zip(_without, (with, without) => Math.Abs(with - without)).Max();

    private static (byte[], int) Read(FrameworkElement view)
    {
        var picture = Views.Picture(view);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return (pixels, picture.PixelWidth);
    }
}

public static class SettingsShadowScenario
{
    public static void Run() => SettingsSidebarScenario.With(() =>
    {
        var faults = new List<string>();
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            foreach (string page in new[] { "general", "taskbar", "about" })
            {
                WifiPages();
                var look = new SettingsLook(page);
                var dialog = look.Dialog;
                dialog.Resources["GrainOpacity"] = 0.0;
                // White behind it, so that the shadow is seen as well in a black theme as in a light one.
                foreach (string key in new[] { "BackgroundBrush", "OverlayWindowBrush" }) dialog.Resources[key] = System.Windows.Media.Brushes.White;
                dialog.OpenTall(1032);   // room for every tab, or the list could scroll between the two pictures
                using var screen = Hidden.Behind((FrameworkElement)dialog.Content, dialog.Width, dialog.Height);
                look.Settle(50);
                var root = (FrameworkElement)dialog.Content;
                var shade = new ShadowMap(root, () => look.Settle(50));
                var tab = dialog.SettingsTabs.Children.OfType<RadioButton>().Single(one => one.IsChecked == true);
                Rect open = Place(tab), pane = Place(dialog.SettingsPane);
                string where = $"{theme}, {page}";
                if (theme == Theme.SE98) { Say(shade.Most == 0, $"{where}: this theme has no soft shadows, and there is one"); look.Close(); continue; }

                double beside = pane.Left - 3, middle = pane.Top + pane.Height / 2;
                if (Math.Abs(middle - open.Top) < 40) middle += 90;
                int full = shade[beside, middle];
                Say(full > 0, $"{where}: the page casts no shadow to its left");
                for (double y = pane.Top + 10; y < pane.Bottom - 10; y += 3)
                    if (y < open.Top - 11 || y > open.Bottom + 11)
                        Say(Math.Max(shade[beside, y], shade[beside, y + 1]) >= full * 0.6,   // a tab's divider covers one row of it
                            $"{where}: beside the page the shadow is {shade[beside, y]} at {y - pane.Top:0} from its top, and {full} in the middle");
                // Trash Polka's window is black, and its shadow stays around the page alone.
                if (theme == Theme.TrashPolka) { look.Close(); continue; }
                double across = open.Left + open.Width / 2;
                Say(shade[across, open.Top - 2] > 0, $"{where}: there is no shadow above the open tab");
                Say(shade[open.Left - 3, open.Top + open.Height / 2] > 0, $"{where}: the shadow is cut off at the open tab's left edge");
                if (open.Bottom + 3 < pane.Bottom) Say(shade[across, open.Bottom + 1] > 0, $"{where}: there is no shadow below the open tab");
                for (double x = open.Left + 12; x < pane.Left + 40; x += 4)
                    Say(Math.Abs(shade[x, open.Top + open.Height / 2]) <= 1, $"{where}: a shadow of {shade[x, open.Top + open.Height / 2]} lies on the tab, the join or the page, at {x - pane.Left:0} from the page's side");
                if (page == "general")
                    for (double x = open.Left + 40; x < pane.Left + 60; x += 4)
                        Say(Math.Abs(Above(x) - Above(pane.Left + 150)) <= 12,   // where the slant covers half a pixel, the darkest whole one lies one further out
                            $"{where}: above the tab and the page the shadow is {Above(x)} at {x - pane.Left:0} from the page's side, and {Above(pane.Left + 150)} further along");
                look.Close();

                Rect Place(FrameworkElement part) => part.TransformToAncestor(root).TransformBounds(new Rect(part.RenderSize));
                void Say(bool right, string fault) { if (!right) faults.Add(fault); }
                // The open tab is cut crooked, so the shadow is darkest at another height above each part of it.
                int Above(double x) => Enumerable.Range((int)Math.Min(open.Top, pane.Top) - 12, 24).Max(y => shade[x, y]);
            }
        }
        Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults.Take(40)));
    });

    private static void WifiPages()
    {
        KillerShell.Tools.WifiPage.Store = () => new WifiStandIn(true);
        KillerShell.Tools.NetworkPage.Source = () => SettingsLook.Cable;
    }
}

public static class FilePaneShadowScenario
{
    public static void Run()
    {
        var faults = new List<string>();
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0" });
        using var behind = Hidden.Behind(it.Content, it.Room.Width, it.Room.Height);
        var window = it.Window;
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            window.Resources["GrainOpacity"] = 0.0;
            window.Resources["BackgroundBrush"] = System.Windows.Media.Brushes.White;
            it.Settle(100);
            var shade = new ShadowMap(it.Content, () => it.Settle(100));
            var pane = window.Pane.ResultsPane;
            Rect page = pane.TransformToAncestor(it.Content).TransformBounds(new Rect(pane.RenderSize));
            if (theme == Theme.SE98) { if (shade.Most != 0) faults.Add($"{theme}: this theme has no soft shadows, and there is one"); continue; }
            double beside = page.Left - 2;
            int full = shade.Percent(beside, page.Top + page.Height * 0.55);
            if (full <= 0) faults.Add($"{theme}: the pane casts no shadow to its left");
            int[] top = [.. Enumerable.Range(10, 14).Select(down => shade.Percent(beside, page.Top + down))];
            if (top.Any(one => one < full * 0.75)) faults.Add($"{theme}: down the pane's side the shadow starts with {string.Join(" ", top)}, and has {full} in the middle");
        }
        Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults));
    }
}
