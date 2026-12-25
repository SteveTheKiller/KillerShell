using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Draws the file list, the tiles, the tree with an open branch and the file picker. Opens no window.</summary>
public sealed class KillerIconPictures
{
    /// <summary>For a look such as "SE98 125": the theme and the monitor's scale, then a folder color if one is wanted, or "Off"
    /// for Windows' own icons.</summary>
    [EvidenceFact]
    public Task OfTheWindowAndThePicker() => RuntimeComponentProcess.Run(nameof(KillerIconPictureScenario), 180000);
}

public static class KillerIconPictureScenario
{
    private const string Home = @"C:\Users\Demo\Music\Studio";          // made up, in the demo folders
    private static readonly string[] Folders = ["Albums", "Lyrics", "Photos"];
    private static readonly string[] Files =
        ["Setlist.txt", "README.md", "settings.ini", "Sales 2026.csv", "Backup.ps1", "Merch page.html", "Stage rider.pdf", "Tour diary.epub", "Old contract.djvu", "Lyrics.knote", "All songs.kndb",
         "Gigs.kcal", "Demo take.mp3", "Live clip.mp4", "Stems.zip", "Invoice.docx", "Install.log", "Mixer.exe", "Plugin.dll"];
    private static readonly DateTime Day = new(2026, 11, 28, 20, 15, 0);

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string[] look = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "SE98 100").Split(' ');
        double scale = double.Parse(look[1]) / 100;
        string end = "-" + string.Join("-", look).ToLowerInvariant();
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            ThemeManager.GetSetting = key => key switch
            {
                "Theme" => look[0],
                "HomeFolder" => Path.GetTempPath(),
                "TreePanelOpen" => "1",
                "TreePanelWidth" => "210",
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                _ => null,
            };
            ThemeManager.SetSetting = (_, _) => { };
            FolderColors.Saved = _ => look.ElementAtOrDefault(2);
            FolderColors.Refresh();
            MainWindow.DemoMode = true;
            Assert.True(DemoFs.TryAddSessionEntry(Home, true, 0, Day));
            foreach (string folder in Folders) Assert.True(DemoFs.TryAddSessionEntry(Path.Combine(Home, folder), true, 0, Day));
            foreach (string file in Files) Assert.True(DemoFs.TryAddSessionEntry(Path.Combine(Home, file), false, file.Length * 1500, Day));
            IconCache.Opens = type => App.TextExtensions.Contains(type);
            // As App does it at the start.
            KillerIcons.FileOf = name => FolderColors.FileOf(name, FolderColors.Current);
            KillerIcons.Set(!look.Contains("Off"));
            ThemeManager.Initialize();
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), look[0]), Accent.Blue);
            window = new MainWindow();
            var content = (FrameworkElement)window.Content;
            window.RootGrid.Opacity = 1;
            // As in a click's own turn, so what follows a wait comes back to this thread.
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            var list = window.Pane.ResultsList;
            window.GoToFolder(MainWindow.ThisPc);
            window.Pane.Tabs.Add(new SearchTab("Setlist.txt") { Editor = new KillerShell.Editing.EditorControl("") });
            window.NewTab_Click(window, new RoutedEventArgs());
            window.GoToFolder(Home);
            for (int i = 0; i < 100 && list.Items.Count < Files.Length + Folders.Length; i++) Views.Pump(100);
            window.Pane.ViewState.DateGroups = false;
            // Its own branch in the tree, open.
            Views.Pump(1000);
            foreach (var root in window.FolderTree.Items.OfType<KillerShell.Shell.FolderNode>()) Open(root);
            foreach (var (name, icons, size) in new[] { ("list16", false, 16), ("list32", false, 32), ("tiles48", true, 48), ("tiles96", true, 96) })
            {
                if (icons) { window.ViewIcons_Click(window, new RoutedEventArgs()); window.Pane.ViewState.TileSize = size; }
                else { window.ViewDetails_Click(window, new RoutedEventArgs()); window.Pane.ViewState.RowIconSize = size; }
                Settle(content, new Size(980, 680), scale);
                Assert.Equal(Files.Length + Folders.Length, list.Items.Count);
                Views.Save(content, name + end, scale);
            }
            var run = (FrameworkElement)new RunDialog(null).Content;
            run.Opacity = 1;
            Settle(run, new Size(460, 220), scale);
            Views.Save(run, "run" + end, scale);
            var settings = new SettingsLook("general");
            PretendPc.FillOwn(settings.Dialog);
            settings.Dialog.Height = 764;
            window.ShowFolderColors(settings.Dialog);
            for (int i = 0; i < 3; i++)
            {
                VisualTreeHelper.SetRootDpi((Visual)settings.Dialog.Content, new DpiScale(scale, scale));
                Repaint((DependencyObject)settings.Dialog.Content);
                settings.Settle();
            }
            Views.Save((FrameworkElement)settings.Dialog.Content, "settings" + end, scale);
            DrawPicker(scale, end);          // last, because closing it ends the app
        }
        finally
        {
            MainWindow.DemoMode = false;
            window?.Close();
            app.Shutdown();
        }
    }

    private static void Open(KillerShell.Shell.FolderNode node)
    {
        if (node.Path == Home) node.IsExpanded = true;
        foreach (var child in node.Children.Where(child => Home.StartsWith(child.Path, StringComparison.OrdinalIgnoreCase)).ToArray()) Open(child);
    }

    private static void DrawPicker(double scale, string end)
    {
        var picker = new FileDialog(FileDialogMode.Open) { Title = "Open", Filter = "All files|*.*", InitialDirectory = Home };
        picker.DirectoryListingReader = (_, _, _) => new PickerListingResult(
            [.. Folders.Select(folder => new KillerShell.Controls.PickerEntry(folder, Path.Combine(Home, folder), true, 0, Day)),
             .. Files.Select(file => new KillerShell.Controls.PickerEntry(file, Path.Combine(Home, file), false, file.Length * 1500, Day))], true, true);
        picker.FolderExistsProbe = _ => true;
        picker.Prepare();
        for (int i = 0; i < 100 && !picker.IsDirectoryListingAvailable; i++) Views.Pump(100);
        var content = (FrameworkElement)picker.Content;
        ((UIElement)picker.FindName("RootFade")).Opacity = 1;
        foreach (string view in new[] { "List", "Icons", "Details" })
        {
            ((Button)picker.FindName("View" + view + "Btn")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Settle(content, new Size(860, 560), scale);
            Assert.Equal(Files.Length + Folders.Length, ((ItemsControl)picker.FindName("FileList")).Items.Count);
            Views.Save(content, "picker-" + view.ToLowerInvariant() + end, scale);
        }
        picker.Close();
    }

    private static void Settle(FrameworkElement content, Size size, double scale)
    {
        for (int i = 0; i < 8; i++)
        {
            Views.Pump(200);
            VisualTreeHelper.SetRootDpi(content, new DpiScale(scale, scale));
            Repaint(content);
            content.Measure(size);
            content.Arrange(new Rect(size));
            content.UpdateLayout();
        }
    }

    // Windows tells the app about a scale, but not the PowerShell this runs in.
    private static void Repaint(DependencyObject at)
    {
        if (at is PixelImage icon) icon.InvalidateVisual();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Repaint(VisualTreeHelper.GetChild(at, i));
    }
}
