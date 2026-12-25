using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The pictures of files: one for each kind, whatever program opens it, in the color picked for the folders. Opens no window.</summary>
public sealed class DocumentIconsTests
{
    [Fact]
    public Task TheListShowsThemInTheColorPicked() => RuntimeComponentProcess.Run(nameof(DocumentIconScenario), 60000);

    /// <summary>The file list with its folders and files, for a look such as "Dark Blue".</summary>
    [EvidenceFact]
    public Task PicturesOfTheList() => RuntimeComponentProcess.Run(nameof(DocumentIconPictureScenario), 120000);
}

public static class DocumentIconScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            string? color = null;
            FolderColors.Saved = _ => color;
            IconCache.Opens = type => type is ".txt" or ".md" or ".chords";
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            var editor = new SearchTab("setlist.txt") { Editor = new EditorControl("") };
            foreach (string? picked in new[] { null, "Blue", "Yellow", "Black" })
            {
                color = picked;
                FolderColors.Refresh();
                string start = picked is null or "Black" ? "" : picked.ToLowerInvariant() + "_";
                Assert.Equal(start + "text_document_icon", Of("setlist.txt"));
                Assert.Equal(start + "markdown_document_icon", Of("README.md"));
                Assert.Equal(start + "script_document_icon", Of("backup.ps1"));
                Assert.Equal(start + "table_document_icon", Of("sales.csv"));
                Assert.Equal(start + "folder_icon", Name(IconCache.For(@"C:\a\b", 16, isDirectory: true)));
                Assert.Equal(start + "text_editor_icon", Name(TabFolderIconConverter.PictureOf(editor, 16, onDisk: false)));
            }
            // Another program opens all of these.
            color = "Red";
            FolderColors.Refresh();
            foreach (var (file, page) in new[] { ("rider.pdf", "pdf"), ("diary.epub", "book"), ("contract.djvu", "scan"), ("songs.knote", "note"), ("songs.kndb", "database"), ("gigs.kcal", "calendar"), ("merch.html", "html"), ("keys.reg", "settings"),
                ("stems.zip", "archive"), ("install.log", "log"), ("invoice.docx", "office"), ("demo take.mp3", "sound"), ("live clip.mp4", "video"), ("mixer.json", "data"), ("letter.eml", "mail"), ("crash.evtx", "event_log") })
                Assert.Equal("red_" + page + "_document_icon", Of(file));
            Assert.Equal("red_pdf_document_icon", Of("REPORT.PDF", 48));
            // Each in the size asked for as long as one is drawn for it, then a larger one.
            foreach (int size in new[] { 16, 20, 32, 48, 96 }) Assert.Equal(size > 48 ? 160 : size, ((BitmapSource)IconCache.For(@"C:\Music\stems.zip", size)!).PixelWidth);

            // A type without a picture has Windows', and the text page when KillerShell opens it, whose own icon Windows would show.
            Assert.Equal("", Of("notes.xyz"));
            Assert.Equal("red_text_document_icon", Of("song.chords"));

            // 98SE has pixel pages of its own for all of them, each in the size asked for, and takes no color.
            ThemeManager.LoadDict(Theme.SE98, Accent.Blue);
            Assert.Equal("98/text_editor_icon", Name(TabFolderIconConverter.PictureOf(editor, 16, onDisk: false)));
            foreach (int size in new[] { 16, 20, 32, 96 })
            {
                foreach (var (file, page) in new[] { ("setlist.txt", "text"), ("README.md", "markdown"), ("backup.ps1", "script"), ("sales.csv", "table"), ("report.pdf", "pdf"), ("stems.zip", "archive"), ("install.log", "log") })
                    Assert.Equal("98/" + page + "_document_icon", Of(file, size));
                Assert.Equal("98/folder_icon", Name(IconCache.For(@"C:\a\b", size, isDirectory: true)));
                Assert.Equal(size, ((BitmapSource)IconCache.For(@"C:\Music\setlist.txt", size)!).PixelWidth);
            }
        }
        finally { app.Shutdown(); }
    }

    private static string Of(string file, int size = 16) => Name(IconCache.For(@"C:\Music\" + file, size));

    private static string Name(ImageSource? picture) => PictureName.Of(picture);
}

public static class DocumentIconPictureScenario
{
    private static readonly string[] Files =
        ["Setlist.txt", "Install.log", "README.md", "settings.ini", "playlist.yml", "Sales 2026.csv", "Backup.ps1", "Tools.psm1", "Stage rider.pdf"];

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string[] look = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark Black").Split(' ');
        string home = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", Guid.NewGuid().ToString("N"), "Studio");
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            foreach (string folder in new[] { "Albums", "Lyrics", "Photos" }) Directory.CreateDirectory(Path.Combine(home, folder));
            foreach (string file in Files) File.WriteAllText(Path.Combine(home, file), "x");
            ThemeManager.GetSetting = key => key switch
            {
                "Theme" => look[0],
                "HomeFolder" => home,
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                _ => null,
            };
            ThemeManager.SetSetting = (_, _) => { };
            FolderColors.Saved = _ => look[1];
            FolderColors.Refresh();
            IconCache.Opens = type => App.TextExtensions.Contains(type);
            ThemeManager.Initialize();
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), look[0]), Accent.Blue);
            window = new MainWindow();
            var content = (FrameworkElement)window.Content;
            window.RootGrid.Opacity = 1;
            // As in a click's own turn, so what follows a wait comes back to this thread.
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            window.GoToFolder(home);
            var list = window.Pane.ResultsList;
            var size = new Size(1000, 620);
            for (int i = 0; i < 100 && list.Items.Count < Files.Length + 3; i++) Views.Pump(200);   // the folder is read in the background

            window.Pane.Tabs.Add(new SearchTab("Setlist.txt") { Editor = new EditorControl("") });
            window.NewTab_Click(window, new RoutedEventArgs());
            window.GoToFolder(home);
            for (int i = 0; i < 100 && list.Items.Count < Files.Length + 3; i++) Views.Pump(200);

            var settings = new KillerShell.Controls.AppSettingsDialog();
            settings.Open("general");
            window.ShowFolderColors(settings);
            var page = (FrameworkElement)settings.Content;
            page.Measure(new Size(760, 798));
            page.Arrange(new Rect(0, 0, 760, 798));
            page.UpdateLayout();
            if (look[0] != "SE98") Save(settings.FolderColorRows, 1,$"setting-{look[0]}-{look[1]}-100".ToLowerInvariant());
            settings.Close();
            foreach (double scale in new[] { 1.0, 1.25 })
            {
                foreach (var (name, details, step) in new[] { ("list", true, 16), ("large", true, 32), ("tiles", false, 16) })
                {
                    if (details) window.ViewDetails_Click(window, new RoutedEventArgs()); else window.ViewIcons_Click(window, new RoutedEventArgs());
                    window.Pane.ViewState.RowIconSize = step;
                    for (int i = 0; i < 6; i++)
                    {
                        Views.Pump(250);
                        VisualTreeHelper.SetRootDpi(content, new DpiScale(scale, scale));
                        content.Measure(size);
                        content.Arrange(new Rect(size));
                        content.UpdateLayout();
                    }
                    Assert.Equal(Files.Length + 3, list.Items.Count);
                    Save(list, scale, $"{name}-{look[0]}-{look[1]}-{scale * 100:0}".ToLowerInvariant());
                }
                Save(content, scale, $"window-{look[0]}-{look[1]}-{scale * 100:0}".ToLowerInvariant());
            }
        }
        finally
        {
            window?.Close();
            app.Shutdown();
            Directory.Delete(Path.GetDirectoryName(home), recursive: true);
        }
    }

    private static void Save(FrameworkElement part, double scale, string name)
    {
        if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is not { Length: > 0 } folder) return;
        var bitmap = new RenderTargetBitmap((int)(part.ActualWidth * scale), (int)(part.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var draw = back.RenderOpen()) draw.DrawRectangle((Brush)Application.Current.FindResource("BackgroundBrush"), null, new Rect(part.RenderSize));
        bitmap.Render(back);
        var drawn = new DrawingVisual();
        using (var draw = drawn.RenderOpen()) draw.DrawRectangle(new VisualBrush(part) { Stretch = Stretch.None }, null, new Rect(part.RenderSize));
        bitmap.Render(drawn);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
