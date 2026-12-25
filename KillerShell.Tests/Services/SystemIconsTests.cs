using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>With the Killer icons turned off, files, folders, drives and the bin have Windows' own. Opens no window.</summary>
public sealed class SystemIconsTests
{
    [Fact]
    public Task TurnedOffEverythingHasWindowsIcon() => RuntimeComponentProcess.Run(nameof(SystemIconScenario), 60000);

    [Fact]
    public Task TheRowInSettingsTurnsThemInEveryListAndSavesIt() => RuntimeComponentProcess.Run(nameof(IconSwitchScenario), 120000);
}

public static class IconSwitchScenario
{
    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            var saved = new Dictionary<string, string>
            {
                ["EscQuit"] = "1", ["RememberTabs"] = "0", ["CheckForUpdatesOnStartup"] = "0", ["CloseToTray"] = "0", ["HomeFolder"] = Path.GetTempPath(), ["TreePanelOpen"] = "1", ["BookmarksOpen"] = "1",
            };
            ThemeManager.GetSetting = key => saved.TryGetValue(key, out string value) ? value : null;
            ThemeManager.SetSetting = (key, value) => saved[key] = value;
            FolderColors.Saved = _ => "Red";
            FolderColors.Refresh();
            MainWindow.DemoMode = true;
            // Made up, and every type in it has a picture in this theme.
            const string Home = @"C:\Users\Demo\Music\Switch";
            Assert.True(DemoFs.TryAddSessionEntry(Home, true, 0, new DateTime(2026, 11, 28)));
            Assert.True(DemoFs.TryAddSessionEntry(Home + @"\Albums", true, 0, new DateTime(2026, 11, 28)));
            foreach (string file in new[] { "Setlist.txt", "Rider.pdf", "Songs.knote" }) Assert.True(DemoFs.TryAddSessionEntry(Path.Combine(Home, file), false, 1500, new DateTime(2026, 11, 28)));
            ThemeManager.Initialize();
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            window = new MainWindow();
            var content = (FrameworkElement)window.Content;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            window.NewTab_Click(window, new RoutedEventArgs());          // a single tab has no strip
            window.GoToFolder(Home);
            for (int i = 0; i < 100 && window.Pane.ResultsList.Items.Count < 4; i++) Views.Pump(100);
            var dialog = new AppSettingsDialog();
            window.WireIconRow(dialog);
            window.ShowFolderColors(dialog);
            Assert.Equal((true, true), (dialog.KillerIconsBox.IsChecked == true, dialog.FolderColorRows.IsEnabled));
            All(killer: true);
            // The tables of programs show one for a made-up program of the demo.
            var program = new DataTemplate { VisualTree = PcTable.Program("Icon", "Name", "Name") };
            program.Seal();
            Assert.IsType<PixelImage>(Assert.Single(MenuBarTabBlendScenario.Descendants<Image>(program.LoadContent())));
            // The app's own icon, which has a picture for each size too, in the Run box.
            var shell = new RunDialog(null).RunIcon;
            Assert.Equal((typeof(AppIcon), Visibility.Visible), (shell.GetType(), shell.Visibility));

            dialog.KillerIconsBox.IsChecked = false;
            Assert.Equal(("0", false), (saved["KillerIcons"], dialog.FolderColorRows.IsEnabled));          // Windows' icons have no color to pick
            All(killer: false);

            // Another window turned them on again.
            saved["KillerIcons"] = "1";
            window.FolderColorArrived();
            All(killer: true);
            window.ShowFolderColors(dialog);
            Assert.Equal((true, true), (dialog.KillerIconsBox.IsChecked == true, dialog.FolderColorRows.IsEnabled));

            // Clear all Data forgets it, and they are on from the start.
            dialog.KillerIconsBox.IsChecked = false;
            saved.Remove("KillerIcons");
            Assert.True(KillerIcons.Refresh() && KillerIcons.Enabled);

            // Every folder and file in the lists, the tree, the saved places and the tab.
            void All(bool killer)
            {
                for (int i = 0; i < 6; i++)
                {
                    Views.Pump(200);
                    content.Measure(new Size(1000, 640));
                    content.Arrange(new Rect(0, 0, 1000, 640));
                    content.UpdateLayout();
                }
                // Windows' icons reach the edges of their picture, so at the size of the Killer ones the tree's folders would touch.
                Assert.All(new DependencyObject[] { window.FolderTree, window.BookmarksList }, part => Assert.Equal(killer ? 20 : 16, MenuBarTabBlendScenario.Descendants<PixelImage>(part).First().Width));
                foreach (var (what, part, least) in new (string, DependencyObject, int)[] { ("the list", window.Pane.ResultsList, 4), ("the tree", window.FolderTree, 3), ("the saved places", window.BookmarksList, 3), ("the tab", window.Pane.TabStrip, 1) })
                {
                    var pictures = MenuBarTabBlendScenario.Descendants<PixelImage>(part).Where(image => image.IsVisible || image.Source != null).Select(image => image.Source).Where(source => source != null).ToArray();
                    Assert.True(pictures.Length >= least, $"{what} has only {pictures.Length} icons");
                    var wrong = pictures.Select(PictureName.Of).Where(name => name.Length > 0 != killer);
                    Assert.True(!wrong.Any(), $"{what}, Killer icons {(killer ? "on" : "off")}: {string.Join(", ", wrong.Select(name => name.Length > 0 ? name : "Windows'"))}");
                }
                // Only a PixelImage shows the drawing for the pixels it covers. Any other one stretches the picture it was given.
                var stretched = MenuBarTabBlendScenario.Descendants<Image>(content).Concat(dialog.FolderColorSamples.Children.OfType<Image>()).Where(image => image is not PixelImage && PictureName.Of(image.Source).Length > 0);
                Assert.Equal("", string.Join(", ", stretched.Select(image => $"{image.Name} {PictureName.Of(image.Source)}")));
            }
        }
        finally
        {
            MainWindow.DemoMode = false;
            window?.Close();
            app.Shutdown();
        }
    }
}

public static class SystemIconScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.SetSetting = (_, _) => { };
            FolderColors.Saved = _ => null;
            IconCache.Opens = type => type is ".txt" or ".md";
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), system = Environment.GetFolderPath(Environment.SpecialFolder.Windows).Substring(0, 3);
            foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
            {
                ThemeManager.LoadDict(theme, Accent.Blue);
                KillerIcons.Set(true);
                string look = IconCache.Look;
                var killer = Shown().Select(one => PictureName.Of(one.Picture)).ToArray();
                Assert.DoesNotContain("", killer);
                Assert.Equal(theme == Theme.SE98, IconCache.PeriodArt("my_pc_icon") != null);

                KillerIcons.Set(false);
                Assert.NotEqual(look, IconCache.Look);          // or the open windows keep what they show
                foreach (var (what, picture) in Shown())
                {
                    Assert.True(picture != null, $"{theme}: {what} has no icon");
                    Assert.True(PictureName.Of(picture) == "", $"{theme}: {what} still has {PictureName.Of(picture)}");
                }
                Assert.Null(IconCache.PeriodArt("my_pc_icon"));          // the page has a glyph for it then

                // Told apart, as Windows does.
                var folder = Folder(@"C:\a\b");
                foreach (var other in new[] { Folder(documents), Folder(system), IconCache.ForComputer(32), IconCache.ForRecycleBin(32) }) Assert.False(Same(folder, other));
                Assert.False(Same(Folder(system), IconCache.ForComputer(32)));

                // A server may not answer, or answer with an icon from somewhere else, so it isn't asked.
                Assert.Same(folder, Folder(@"\\server\share\folder"));
                Assert.Same(folder, IconCache.ForOpenFolder(@"C:\a\b", 32));          // Windows shows a closed one there
                Assert.Same(IconCache.ForComputer(32), Folder(@"\\server"));

                // A tab for one of KillerShell's own tools isn't a file.
                Assert.EndsWith("text_editor_icon", PictureName.Of(Tab(new SearchTab("setlist.txt") { Editor = new EditorControl("") })));
                KillerIcons.Set(true);
                Assert.Equal(killer, Shown().Select(one => PictureName.Of(one.Picture)));
            }

            (string What, ImageSource? Picture)[] Shown() =>
            [
                ("a text file", IconCache.For(@"C:\a\setlist.txt", 16)), ("a large text file", IconCache.For(@"C:\a\setlist.txt", 48)), ("a PDF", IconCache.For(@"C:\a\rider.pdf", 16)),
                ("a folder", IconCache.For(@"C:\a\b", 16, isDirectory: true)), ("a large folder", IconCache.For(@"C:\a\b", 96, isDirectory: true)), ("Documents", Folder(documents)),
                ("a drive", Folder(system)), ("This PC", Folder(MainWindow.ThisPc)), ("This PC in the sidebar", IconCache.ForComputer(16)),
                ("the tab of This PC", Tab(Browsing(MainWindow.ThisPc))), ("the tab of a folder", Tab(Browsing(@"C:\a\b"))), ("a folder in the overflow list", IconCache.ForAnyFolder(16)), ("the bin", IconCache.ForRecycleBin(16)),
            ];
        }
        finally { app.Shutdown(); }
    }

    private static ImageSource? Folder(string path) => IconCache.For(path, 32, isDirectory: true);
    private static ImageSource? Tab(SearchTab tab) => TabFolderIconConverter.PictureOf(tab, 16, onDisk: false);
    private static SearchTab Browsing(string folder) => new(Path.GetFileName(folder)) { IsBrowsing = true, CurrentFolder = folder };

    private static bool Same(ImageSource? one, ImageSource? other) => Pixels(one).SequenceEqual(Pixels(other));

    private static byte[] Pixels(ImageSource? picture)
    {
        var source = new FormatConvertedBitmap((BitmapSource)picture!, PixelFormats.Bgra32, null, 0);
        var all = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(all, source.PixelWidth * 4, 0);
        return all;
    }
}
