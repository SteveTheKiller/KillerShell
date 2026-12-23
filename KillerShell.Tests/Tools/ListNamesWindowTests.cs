using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class ListNamesWindowTests
{
    [Fact]
    public Task TheListsOfProgramsInSettingsShowWholeNamesAtItsFirstSize() => RuntimeComponentProcess.Run(nameof(ListNamesScenario), 120000);
}

/// <summary>Installed apps, Startup and Default apps in the Settings window at the size it opens with, in English, Russian and German
/// and at Windows' scaling of 100, 110 and 125 percent. The names are ones people have. With KILLERSHELL_UI_EVIDENCE set, pictures are saved.</summary>
public static class ListNamesScenario
{
    private static readonly string[] TooLong = ["Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.42.34438"];

    public static void Run()
    {
        InstalledAppsPage.Source = () =>
        [
            new("7-Zip 26.00 (x64)", "Igor Pavlov", "26.00", 5_872_000, null, "7z.exe", "", ""),
            new("Adobe Acrobat Reader", "Adobe Systems Incorporated", "23.008.20533", 564_500_000, new DateTime(2026, 3, 4), "a.exe", "", ""),
            new("AVC Encoder Video Extension", "Microsoft Corporation", "1.1.57.0", 0, new DateTime(2026, 11, 13), "", "Avc", ""),
            new("Local AI Manager for Microsoft 365", "Microsoft Corporation", "0.20.65.0", 0, new DateTime(2026, 11, 20), "", "Ai", ""),
            new(TooLong[0], "Microsoft Corporation", "14.42.34438.0", 21_200_000, new DateTime(2026, 10, 23), "c.exe", "", ""),
            new("Portable tool", "", "", 0, null, "p.exe", "", ""),
            new("Visual Studio Professional 2026", "Microsoft Corporation", "18.2.11412.55", 3_071_000_000, new DateTime(2026, 12, 23), "v.exe", "", ""),
        ];
        string system = Environment.SystemDirectory;
        StartupPage.Source = () =>
        [
            new("Adobe Acrobat Synchronizer", "\"C:\\Program Files\\Adobe\\Acrobat DC\\Acrobat\\AdobeCollabSync.exe\"", StartupPlace.UserRun, "Sync", true, "C:\\Program Files\\Adobe\\Acrobat DC\\Acrobat\\AdobeCollabSync.exe"),
            new("Chat", "\"C:\\Users\\me\\AppData\\Local\\Chat\\chat.exe\" --background", StartupPlace.UserRun, "Chat"),
            new("Docker Desktop", "docker.exe", StartupPlace.UserRun, "Docker", false, "C:\\Program Files\\Docker\\Docker\\Docker Desktop.exe"),
            new("Windows Security notification icon", "%windir%\\system32\\SecurityHealthSystray.exe", StartupPlace.MachineRun, "SecurityHealth", true, system + "\\charmap.exe"),
        ];
        DefaultAppsPage.Source = () => [new("http", "Mozilla Firefox Developer Edition"), new("mailto", "Outlook (new)"), new(".pdf", "Adobe Acrobat Reader"), new(".txt", "Visual Studio Professional 2026", system + "\\notepad.exe")];
        string[] names = [.. InstalledAppsPage.Source().Select(one => one.Name).Concat(StartupPage.Source().Select(one => one.Name)).Concat(DefaultAppsPage.Source().Select(one => one.Name)).Except(TooLong)];

        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        App.SetSetting(MainWindow.SettingsSizeSetting, "");
        fixture.Window.ShowAppSettings();
        var dialog = MainWindow.PcSettingsWindow!;
        ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
        double wide = dialog.Width;

        var faults = new List<string>();
        foreach (double scale in new[] { 1, 1.1, 1.25 })
        {
            VisualTreeHelper.SetRootDpi(dialog, new DpiScale(scale, scale));
            foreach (var locale in new[] { Locale.EnUS, Locale.RuRU, Locale.De })
                foreach (string page in new[] { "installed", "startup", "apps" })
                {
                    Show(page, locale, Theme.Dark);
                    Look(page, locale, scale);
                    Save($"{page}-{locale}-{scale * 100:0}", scale);
                }
        }
        VisualTreeHelper.SetRootDpi(dialog, new DpiScale(1, 1));

        // The publisher, the version and the folder are there too, and a row without them has its name in the middle.
        Show("installed", Locale.EnUS, Theme.Dark);
        Says("installed", "Adobe Systems Incorporated", "23.008.20533");
        double Off(string name) { var text = Named(name).First(); return text.TranslatePoint(new Point(0, text.ActualHeight / 2), Ancestor<DataGridRow>(text)).Y - Ancestor<DataGridRow>(text).ActualHeight / 2; }
        if (Math.Abs(Off("Portable tool")) > 2) faults.Add($"Portable tool is {Off("Portable tool"):0.0} off the middle of its row");
        Show("startup", Locale.EnUS, Theme.Dark);
        Says("startup", "C:\\Program Files\\Docker\\Docker");

        // A selected row in the theme with the darkest one, and a window that reads the other way.
        foreach (string page in new[] { "installed", "startup" })
            foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.Light), (Locale.Ar, Theme.Dark) })
            {
                Show(page, locale, theme);
                MenuBarTabBlendScenario.Descendants<DataGrid>(dialog.Settings.Page).Single().SelectedIndex = 1;
                Views.Pump(100);
                Views.Save((FrameworkElement)dialog.Content, $"{page}-{locale}-{theme}");
            }

        // In a wide window everything has a column again, so the list can be sorted by any of them.
        foreach (double width in new[] { 1100, wide })
        {
            dialog.Width = width;
            foreach (string page in new[] { "installed", "startup" })
            {
                Show(page, Locale.EnUS, Theme.Dark);
                Look(page, Locale.EnUS, 1);
                int columns = MenuBarTabBlendScenario.Descendants<DataGrid>(dialog.Settings.Page).Single().Columns.Count(column => column.Visibility == Visibility.Visible);
                int wanted = (page == "installed" ? 5 : 4) - (width == wide ? page == "installed" ? 2 : 1 : 0);
                if (columns != wanted) faults.Add($"{page} at {width:0} has {columns} columns, not {wanted}");
                Save($"{page}-{(width > wide ? "wide" : "narrow-again")}", 1);
            }
        }
        dialog.Close();
        Assert.True(faults.Count == 0, $"At {wide:0} wide:\n" + string.Join("\n", faults));

        void Show(string page, Locale locale, Theme theme)
        {
            if (LocaleManager.Current != locale) { LocaleManager.Apply(locale); fixture.Window.RelocalizeDynamicUi(); }
            if (ThemeManager.Current != theme) ThemeManager.Apply(theme);
            dialog.OpenWindowsPage(page);
            Views.Pump(250);   // it is read in the background
            foreach (var text in MenuBarTabBlendScenario.Descendants<TextBlock>(dialog.Settings.Page)) text.InvalidateMeasure();   // or words keep the width of the last scaling
            dialog.UpdateLayout();
        }

        void Look(string page, Locale locale, double scale)
        {
            string[] expected = page == "installed" ? [.. InstalledAppsPage.Source().Select(one => one.Name)] : page == "startup" ? [.. StartupPage.Source().Select(one => one.Name)] : [.. DefaultAppsPage.Source().Select(one => one.Name)];
            foreach (string name in expected.Intersect(names))
            {
                var shown = Named(name).ToList();
                if (shown.Count == 0) faults.Add($"{page} {locale} at {scale:P0}: {name} isn't there");
                foreach (var text in shown.Where(SettingsSizeScenario.IsCut)) faults.Add($"{page} {locale} at {scale:P0}: {name} has {text.ActualWidth:0}");
            }
        }

        IEnumerable<TextBlock> Named(string name) => MenuBarTabBlendScenario.Descendants<TextBlock>(dialog.Settings.Page).Where(text => text.IsVisible && Plain(text.Text) == name);

        void Says(string page, params string[] words)
        {
            var said = MenuBarTabBlendScenario.Descendants<TextBlock>(dialog.Settings.Page).Where(text => text.IsVisible)
                .Select(text => Plain(new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text)).ToList();
            faults.AddRange(words.Where(word => !said.Any(line => line.Contains(word))).Select(word => $"{page} doesn't say {word}"));
        }

        void Save(string name, double scale)
        {
            string? evidence = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
            if (string.IsNullOrEmpty(evidence)) return;
            Directory.CreateDirectory(evidence);
            Views.Pump(200);
            var picture = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth * scale), (int)Math.Ceiling(dialog.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(dialog);
            var file = new PngBitmapEncoder();
            file.Frames.Add(BitmapFrame.Create(picture));
            using var stream = File.Create(Path.Combine(evidence, name + ".png"));
            file.Save(stream);
        }
    }

    private static T Ancestor<T>(DependencyObject at) where T : DependencyObject
    {
        while (at is not T) at = VisualTreeHelper.GetParent(at);
        return (T)at;
    }

    private static string Plain(string text) => new([.. text.Where(letter => letter < 0x2000 || letter > 0x206F)]);
}
