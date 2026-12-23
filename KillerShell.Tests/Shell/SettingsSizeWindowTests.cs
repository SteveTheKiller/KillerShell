using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SettingsSizeWindowTests
{
    [Fact]
    public Task TheSettingsWindowOpensAsBigAsItsPagesNeedAndKeepsASizeSetByHand()
        => RuntimeComponentProcess.Run(nameof(SettingsSizeScenario), 240000);
}

/// <summary>Every page of the Settings window in every language, at the size it opens with and at Windows' scaling of 100, 110 and
/// 125 percent. With KILLERSHELL_UI_EVIDENCE set, the height each page needs is written down and a few pages are saved.</summary>
public static class SettingsSizeScenario
{
    private const double Roomy = 1000, Slack = 40;

    /// <summary>Windows pages with lists that are as long as the PC makes them. They scroll in any window.</summary>
    private static readonly string[] Lists = ["installed", "startup", "network", "background", "privacy", "update", "printers", "bluetooth"];

    /// <summary>The languages that need the most room at 100 percent. The other scalings try only these.</summary>
    private static readonly Locale[] Longest = [Locale.RuRU, Locale.KkKZ, Locale.UkUA, Locale.SvSE, Locale.HuHU];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var window = fixture.Window;
        App.SetSetting(MainWindow.SettingsSizeSetting, "");
        string? evidence = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (evidence is { Length: > 0 }) Directory.CreateDirectory(evidence);
        window.ShowAppSettings();
        var dialog = MainWindow.PcSettingsWindow!;
        ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
        double wide = dialog.Width, high = dialog.Height;
        var content = (FrameworkElement)dialog.Content;
        foreach (var page in dialog.Settings.Pages) { dialog.OpenWindowsPage(page.Id); Views.Pump(150); }   // each reads what it shows

        var faults = new List<string>();
        var heights = new List<(double Height, string Page)>();
        foreach (double scale in new[] { 1, 1.1, 1.25 })
        {
            VisualTreeHelper.SetRootDpi(dialog, new DpiScale(scale, scale));
            foreach (Locale locale in scale == 1 ? [.. Enum.GetValues(typeof(Locale)).Cast<Locale>()] : Longest)
            {
                LocaleManager.Apply(locale);
                window.RelocalizeDynamicUi();
                Views.Pump(50);
                foreach (var tab in dialog.SettingsTabs.Children.OfType<RadioButton>().Take(6))
                {
                    dialog.OpenKillerShellTab(tab);
                    Check(tab.Name);
                }
                foreach (var page in dialog.Settings.Pages)
                {
                    dialog.OpenWindowsPage(page.Id);
                    Views.Pump(page.Id is "installed" or "startup" ? 150 : 50);   // what it shows is read in the background, and its boxes fit themselves after that
                    Check(page.Id);
                }

                void Check(string page)
                {
                    if (scale > 1)
                        foreach (var text in Parts(dialog.SettingsPane).Concat(Parts(dialog.SettingsTabs)).OfType<TextBlock>()) text.InvalidateMeasure();   // words that didn't change are still as wide as at 100 percent
                    faults.AddRange(CutAt(wide).Select(cut => $"{locale} {page} at {scale:P0}: {cut}"));
                    Lay(wide);
                    double height = 0;
                    foreach (var scroller in Parts(dialog.SettingsPane).OfType<ScrollViewer>().Where(scroller => scroller.Content is FrameworkElement && scroller.ActualHeight > 200).Take(1))
                        height = content.ActualHeight - scroller.ViewportHeight + ((FrameworkElement)scroller.Content).DesiredSize.Height;
                    heights.Add((Math.Ceiling(height), $"{page} {locale} {scale:P0}"));
                }
            }
            content.Width = double.NaN;
            if (!string.IsNullOrEmpty(evidence)) Pictures(scale);
        }
        VisualTreeHelper.SetRootDpi(dialog, new DpiScale(1, 1));
        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();
        dialog.Close();
        if (!string.IsNullOrEmpty(evidence))
            File.WriteAllLines(Path.Combine(evidence, "settings-needs.txt"), heights.OrderByDescending(need => need.Height).Select(need => $"{need.Height:0}  {need.Page}").Concat(faults));
        Assert.True(faults.Count == 0, $"It opens {wide:0} wide. " + string.Join("\n", faults.Take(12)));
        Assert.Equal(760, wide);   // the width that was settled on, a quarter less than the 1000 before
        var tall = heights.Where(need => !Lists.Contains(need.Page.Split(' ')[0])).OrderByDescending(need => need.Height).First();
        Assert.True(high >= tall.Height && high < tall.Height + Slack, $"It opens {high:0} high, and {tall.Page} needs {tall.Height:0}.");

        // A size set by hand is the one it opens with from then on, and just looking at it doesn't count as one.
        window.ShowAppSettings();
        dialog = MainWindow.PcSettingsWindow!;
        Assert.Equal((wide, high), (dialog.Width, dialog.Height));
        dialog.Close();
        Assert.True(string.IsNullOrEmpty(App.GetSetting(MainWindow.SettingsSizeSetting)));
        window.ShowAppSettings();
        dialog = MainWindow.PcSettingsWindow!;
        (dialog.Width, dialog.Height) = (wide + 60, high + 40);
        dialog.UpdateLayout();
        dialog.SizedByHand!();
        dialog.Close();
        window.ShowAppSettings();
        dialog = MainWindow.PcSettingsWindow!;
        Assert.Equal((wide + 60, high + 40), (dialog.Width, dialog.Height));
        dialog.Close();
        App.SetSetting(MainWindow.SettingsSizeSetting, "a size nobody wrote");
        window.ShowAppSettings();
        Assert.Equal(wide, MainWindow.PcSettingsWindow!.Width);
        MainWindow.PcSettingsWindow!.Close();
        App.SetSetting(MainWindow.SettingsSizeSetting, "");

        // The content alone is laid out in each width. Resizing the window itself thousands of times takes minutes.
        void Lay(double width)
        {
            content.Width = width;
            content.UpdateLayout();
            for (int i = 0; i < 2; i++)   // tables and boxes settle a moment later
            {
                dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                content.UpdateLayout();
            }
        }

        // What is cut off there and wouldn't be with more room. A long name of a device ends in dots at any width.
        List<string> CutAt(double width)
        {
            Lay(width);
            var cut = Cut(dialog).ToList();
            if (cut.Count == 0) return cut;
            Lay(Roomy);
            return [.. cut.Except(Cut(dialog))];
        }

        void Pictures(double scale)
        {
            foreach (var (locale, page) in new[] { (Locale.EnUS, "general"), (Locale.RuRU, "installed"), (Locale.EnUS, "startup") })
            {
                LocaleManager.Apply(locale);
                window.RelocalizeDynamicUi();
                if (page == "general") dialog.OpenKillerShellTab(dialog.GeneralTab);
                else dialog.OpenWindowsPage(page);
                Save($"size-{page}-{scale * 100:0}");
                if (scale > 1) continue;
                (dialog.Width, dialog.Height) = (Roomy, 640);
                Save($"size-{page}-before");
                (dialog.Width, dialog.Height) = (wide, high);
            }

            void Save(string name)
            {
                Views.Pump(400);
                dialog.UpdateLayout();
                var picture = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth * scale), (int)Math.Ceiling(dialog.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                picture.Render(dialog);
                var file = new PngBitmapEncoder();
                file.Frames.Add(BitmapFrame.Create(picture));
                using var stream = File.Create(Path.Combine(evidence!, name + ".png"));
                file.Save(stream);
            }
        }
    }

    /// <summary>What the page in view doesn't show whole: words cut off or ending in dots, and anything past its right side. In the
    /// tables of programs a program's own words may end in dots, since their columns share the width and have tooltips.</summary>
    private static IEnumerable<string> Cut(AppSettingsDialog dialog)
    {
        var pane = dialog.SettingsPane;
        foreach (var part in Parts(pane).Concat(Parts(dialog.SettingsTabs)))
        {
            if (part is ScrollViewer { ScrollableWidth: > 1, ComputedHorizontalScrollBarVisibility: Visibility.Visible } scroller) yield return "scrolls sideways " + scroller.Name;
            if (part is not TextBlock { Text.Length: > 0 } text) continue;
            var at = text.TransformToAncestor(pane.IsAncestorOf(text) ? pane : dialog.SettingsTabs).TransformBounds(new Rect(text.RenderSize));
            double edge = pane.IsAncestorOf(text) ? pane.ActualWidth : dialog.SettingsTabs.ActualWidth;
            if (at.Right > edge + 1 || at.Left < -1) yield return "outside " + text.Text;
            if (text.TextWrapping != TextWrapping.NoWrap || OfAProgram(text)) continue;
            if (IsCut(text)) yield return "cut " + text.Text;
        }
    }

    /// <summary>Whether a line of words is longer than the room it has.</summary>
    internal static bool IsCut(TextBlock text)
    {
        var whole = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight, FontStyle = text.FontStyle, FlowDirection = text.FlowDirection };
        TextOptions.SetTextFormattingMode(whole, TextFormattingMode.Display);
        VisualTreeHelper.SetRootDpi(whole, VisualTreeHelper.GetDpi(text));
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return whole.DesiredSize.Width > text.ActualWidth + text.Padding.Left + text.Padding.Right + 1.5;
    }

    private static bool OfAProgram(DependencyObject at)
    {
        while (at != null && at is not DataGridCell) at = VisualTreeHelper.GetParent(at);
        return at is DataGridCell { Column: { Width.IsStar: true, SortMemberPath: not "User" } };
    }

    private static IEnumerable<FrameworkElement> Parts(DependencyObject at)
    {
        if (at is UIElement { IsVisible: false }) yield break;
        if (at is FrameworkElement part) yield return part;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            foreach (var deeper in Parts(VisualTreeHelper.GetChild(at, i))) yield return deeper;
    }
}
