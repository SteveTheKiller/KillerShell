using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Pictures of videos and documents in a real window, drawn by the real helper and by one that hangs.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class FileThumbnailViewTests
{
    [Fact]
    public Task DocumentsAndVideosShowTheirPictures()
        => RuntimeComponentProcess.Run(nameof(FileThumbnailViewScenario), 120000);

    [Fact]
    public Task AHelperThatHangsLeavesTheWindowWorking()
        => RuntimeComponentProcess.Run(nameof(StuckThumbnailScenario), 120000);
}

public static class FileThumbnailViewScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "1" });
        string folder = Thumbs.Folder(fixture.Root);
        Thumbs.Pdf(Path.Combine(folder, "Paper.pdf"));
        Thumbs.Word(Path.Combine(folder, "Letter.docx"));
        File.WriteAllText(Path.Combine(folder, "Broken.mp4"), "not a video");
        string film = Directory.Exists(@"C:\Windows\SystemApps")
            ? Directory.EnumerateDirectories(@"C:\Windows\SystemApps", "Microsoft.Windows.CloudExperienceHost*")
                .Select(app => Path.Combine(app, "media", "oobe-intro.mp4")).FirstOrDefault(File.Exists) ?? "" : "";
        if (film.Length > 0) File.Copy(film, Path.Combine(folder, "Film.mp4"));

        var pane = Thumbs.Open(fixture, folder);
        // The size tells the page from the type's icon, which is square.
        Thumbs.Until(() => Thumbs.Tile(pane, "Paper.pdf").Source is BitmapSource { PixelHeight: 96, PixelWidth: 64 } page && Thumbs.MiddleColor(page) is { R: > 200, G: < 60, B: < 60 }, 40);
        // Only Office draws a document's saved preview, so there is nothing to wait for without it.
        if (Type.GetTypeFromProgID("Word.Application") != null)
            Thumbs.Until(() => Thumbs.Tile(pane, "Letter.docx").Source is BitmapSource { PixelHeight: 96, PixelWidth: 72 } letter && Thumbs.MiddleColor(letter) is { G: > 150, R: < 60 }, 40);
        if (film.Length > 0) Thumbs.Until(() => Thumbs.Tile(pane, "Film.mp4").Source is BitmapSource { PixelWidth: > 90 } frame && frame.PixelWidth > frame.PixelHeight, 40);
        Assert.NotNull(Thumbs.Tile(pane, "Broken.mp4").Source);
        Views.Pump(500);
        Views.Save((FrameworkElement)fixture.Window.Content, "thumbs-icons");

        pane.ResultsList.SelectedItem = pane.ResultsList.Items.Cast<Models.SearchResult>().Single(r => r.FileName == "Paper.pdf");
        if (!pane.DetailsPaneOpen) fixture.Window.DetailsPaneToggle_Click(pane);
        fixture.Window.UpdateDetailsPaneForSelection(pane);
        Thumbs.Until(() => pane.DetailsPreviewImage.Visibility == Visibility.Visible && pane.DetailsPreviewImage.Source is BitmapSource { PixelHeight: > 200 }, 40);
        Views.Pump(500);
        Views.Save((FrameworkElement)fixture.Window.Content, "thumbs-details");

        // Nothing holds on to a file once it has been drawn.
        Views.Pump(6000);
        foreach (string file in Directory.GetFiles(folder)) File.Delete(file);
    }
}

public static class StuckThumbnailScenario
{
    public static void Run()
    {
        int started = 0;
        FileThumbnails.Shared = new FileThumbnails(_ =>
        {
            started++;
            return new ProcessStartInfo("ping.exe", "-n 90 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true };
        }, TimeSpan.FromSeconds(2));
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "1" });
        string folder = Thumbs.Folder(fixture.Root);
        Thumbs.Pdf(Path.Combine(folder, "Paper.pdf"));
        Thumbs.Pdf(Path.Combine(folder, "Second.pdf"));
        var pane = Thumbs.Open(fixture, folder);
        Thumbs.Until(() => started > 0, 10);

        int ticks = 0;
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) => ticks++, Dispatcher.CurrentDispatcher);
        Views.Pump(3000);
        timer.Stop();
        Assert.True(ticks > 30, "the window only got " + ticks + " turns in three seconds");
        Assert.NotNull(Thumbs.Tile(pane, "Paper.pdf").Source);
        Assert.NotNull(Thumbs.Tile(pane, "Second.pdf").Source);
        Assert.Equal(1, started);
    }
}

internal static class Thumbs
{
    internal static string Folder(string root) => Directory.CreateDirectory(Path.Combine(root, "Papers")).FullName;

    internal static FilePane Open(ShellWindowFixture fixture, string folder)
    {
        var pane = (FilePane)fixture.Window.FindName("LeftPane");
        fixture.Window.Width = 1100;
        fixture.Window.Height = 700;
        fixture.Window.GoToFolder(folder);
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == folder && pane.Active.StatusKey == "Str_Status_Listed");
        Views.Pump(500);
        return pane;
    }

    internal static void Until(Func<bool> met, int seconds)
    {
        var clock = Stopwatch.StartNew();
        while (!met())
        {
            Assert.True(clock.Elapsed.TotalSeconds < seconds, "the picture never came");
            Views.Pump(100);
        }
    }

    internal static Image Tile(FilePane pane, string name)
    {
        var row = pane.ResultsList.Items.Cast<Models.SearchResult>().Single(r => r.FileName == name);
        return Inside(pane.ResultsList.ItemContainerGenerator.ContainerFromItem(row)).First(image => TileArt.GetPath(image) != null);
    }

    private static IEnumerable<Image> Inside(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Image image) yield return image;
            foreach (var deeper in Inside(child)) yield return deeper;
        }
    }

    /// <summary>The middle pixel, as it looks on white.</summary>
    internal static Color MiddleColor(BitmapSource picture)
    {
        var visual = new DrawingVisual();
        var area = new Rect(0, 0, picture.PixelWidth, picture.PixelHeight);
        using (var context = visual.RenderOpen()) { context.DrawRectangle(Brushes.White, null, area); context.DrawImage(picture, area); }
        var drawn = new RenderTargetBitmap(picture.PixelWidth, picture.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        drawn.Render(visual);
        byte[] pixel = new byte[4];
        drawn.CopyPixels(new Int32Rect(picture.PixelWidth / 2, picture.PixelHeight / 2, 1, 1), pixel, 4, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }

    /// <summary>One page with a red block in the middle.</summary>
    internal static void Pdf(string path)
    {
        const string Ink = "1 0 0 rg 20 20 160 260 re f  ";
        string[] parts = ["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]/Contents 4 0 R>>", $"<</Length {Ink.Length}>>\nstream\n{Ink}\nendstream"];
        var text = new StringBuilder("%PDF-1.4\n");
        var starts = new List<int>();
        for (int i = 0; i < parts.Length; i++)
        {
            starts.Add(text.Length);
            text.Append(i + 1).Append(" 0 obj").Append(parts[i]).Append("\nendobj\n");
        }
        int table = text.Length;
        text.Append("xref\n0 5\n0000000000 65535 f \n");
        foreach (int start in starts) text.Append(start.ToString("D10")).Append(" 00000 n \n");
        text.Append("trailer<</Size 5/Root 1 0 R>>\nstartxref\n").Append(table).Append("\n%%EOF");
        File.WriteAllText(path, text.ToString(), Encoding.ASCII);
    }

    /// <summary>A document that carries a green preview, the way Word saves one.</summary>
    internal static void Word(string path)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Put("[Content_Types].xml", "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
        Put("_rels/.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/><Relationship Id=\"r2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail\" Target=\"docProps/thumbnail.jpeg\"/></Relationships>");
        Put("word/document.xml", "<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body/></w:document>");
        byte[] pixels = [.. Enumerable.Range(0, 120 * 160).SelectMany(_ => new byte[] { 0, 200, 0, 255 })];
        var picture = new JpegBitmapEncoder();
        picture.Frames.Add(BitmapFrame.Create(BitmapSource.Create(120, 160, 96, 96, PixelFormats.Bgr32, null, pixels, 480)));
        using var held = new MemoryStream();
        picture.Save(held);
        using var entry = zip.CreateEntry("docProps/thumbnail.jpeg").Open();
        held.WriteTo(entry);

        void Put(string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(text);
        }
    }
}
