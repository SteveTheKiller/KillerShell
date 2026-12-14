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
using KillerShell.Tests.Services;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Reading a document in the details strip of a real window, through the real helper. With KILLERSHELL_UI_EVIDENCE set, it is saved as pictures.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class DocumentPreviewTests
{
    [Fact]
    public Task DocumentsCanBeReadWithoutOpeningThem()
        => RuntimeComponentProcess.Run(nameof(DocumentPreviewScenario), 180000);
}

public static class DocumentPreviewScenario
{
    public static void Run()
    {
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture();
        string folder = Thumbs.Folder(fixture.Root);
        Samples.Pdf(Path.Combine(folder, "Paper.pdf"), [.. Enumerable.Range(0, 60).Select(i => (200, 300, i % 2 == 0 ? "1 0 0" : "0 0 1"))]);
        Samples.Word(Path.Combine(folder, "Letter.docx"), paragraphs: 80);
        Samples.Excel(Path.Combine(folder, "Budget.xlsx"), rows: 200);
        File.WriteAllLines(Path.Combine(folder, "Long.log"), Enumerable.Range(1, 9000).Select(i => $"{i:D5}  the job ran"));
        File.WriteAllText(Path.Combine(folder, "Broken.docx"), "not a document");
        var pane = Thumbs.Open(fixture, folder);
        fixture.Window.DetailsPaneToggle_Click(pane);   // below
        fixture.Window.DetailsPaneToggle_Click(pane);   // on the right
        Assert.True(pane.DetailsPaneOnRight);

        // A PDF draws the pages in view and leaves the rest for later.
        Select("Paper.pdf");
        Until(() => Pages().Count > 0 && Pages().All(page => page.Source != null));
        Assert.InRange(Pages().Count, 1, 6);
        Assert.Equal(Visibility.Collapsed, pane.DetailsPreviewImage.Visibility);
        Assert.True(Thumbs.MiddleColor((BitmapSource)Pages()[0].Source) is { R: > 200, B: < 60 });
        Views.Save((FrameworkElement)fixture.Window.Content, "preview-pdf");
        Scroll().ScrollToEnd();
        Until(() => Scroll().VerticalOffset > 1000 && Pages().Count > 0 && Pages().All(page => page.Source != null));
        Assert.True(Thumbs.MiddleColor((BitmapSource)Pages().Last().Source) is { B: > 200, R: < 60 });
        Assert.InRange(Pages().Count, 1, 6);

        Select("Letter.docx");
        Until(() => Words().Any(text => text.StartsWith("Trip to the coast", StringComparison.Ordinal)));
        Assert.Equal(0, Scroll().VerticalOffset);
        Views.Save((FrameworkElement)fixture.Window.Content, "preview-word");
        Scroll().ScrollToEnd();
        Until(() => Words().Any(text => text.StartsWith("Paragraph 80.", StringComparison.Ordinal)));

        Select("Budget.xlsx");
        Until(() => Words().Contains("Rent"));
        var sheets = Inside<ComboBox>(pane.DetailsDocument).Single();
        Assert.True(sheets.IsVisible);
        Views.Save((FrameworkElement)fixture.Window.Content, "preview-excel");
        sheets.SelectedIndex = 1;
        Until(() => Words().Contains("typed in place"));

        Select("Long.log");
        Until(() => Words().Contains("00001  the job ran"));
        Scroll().ScrollToEnd();
        Until(() => Words().Contains(fixture.Window.FindResource("Str_Preview_Partial")));
        Views.Save((FrameworkElement)fixture.Window.Content, "preview-text-end");

        // A file that can't be read keeps its icon, and so does a selection of two.
        Select("Broken.docx");
        Views.Pump(1500);
        Assert.False(pane.DetailsDocument.IsVisible);
        Assert.Equal(Visibility.Visible, pane.DetailsPreviewIcon.Visibility);

        // Arrowing through files quickly ends on the last one.
        foreach (string name in new[] { "Paper.pdf", "Long.log", "Budget.xlsx", "Letter.docx" }) Select(name);
        Until(() => Words().Any(text => text.StartsWith("Trip to the coast", StringComparison.Ordinal)));
        Views.Pump(800);
        Assert.Contains(Words(), text => text.StartsWith("Trip to the coast", StringComparison.Ordinal));

        // Below the list, and in the languages that stretch or turn the window around.
        fixture.Window.DetailsPaneToggle_Click(pane);   // off
        if (pane.DetailsPaneOpen) fixture.Window.DetailsPaneToggle_Click(pane);
        while (!pane.DetailsPaneOpen || pane.DetailsPaneOnRight) fixture.Window.DetailsPaneToggle_Click(pane);
        Until(() => Words().Any(text => text.StartsWith("Trip to the coast", StringComparison.Ordinal)));
        Views.Pump(500);
        Views.Save((FrameworkElement)fixture.Window.Content, "preview-below");
        while (!pane.DetailsPaneOnRight) fixture.Window.DetailsPaneToggle_Click(pane);
        foreach (var locale in new[] { Locale.De, Locale.Ar })
        {
            LocaleManager.Apply(locale);
            Select("Budget.xlsx");
            Until(() => Words().Contains("Rent"));
            Views.Pump(500);
            Views.Save((FrameworkElement)fixture.Window.Content, $"preview-excel-{locale}".ToLowerInvariant());
            // In a strip too narrow for the sheet, the first column is still the one that shows.
            double wide = pane.DetailsPaneWidth;
            pane.DetailsPane.Width = pane.DetailsPaneWidth = 210;
            Until(() => Scroll().ScrollableWidth > 20);
            Views.Pump(300);
            Assert.InRange(Left("Item"), 0, 12);
            Assert.True(Whole(pane.DetailsModifiedText) && Whole(pane.DetailsCreatedText), "a date is cut off");
            Assert.Null(Scroll().Template.FindName("Corner", Scroll()));   // Windows paints it white in every theme
            Views.Save((FrameworkElement)fixture.Window.Content, $"preview-narrow-{locale}".ToLowerInvariant());
            pane.DetailsPane.Width = pane.DetailsPaneWidth = wide;
        }
        Select("Letter.docx");
        Until(() => Words().Any(text => text.StartsWith("Trip to the coast", StringComparison.Ordinal)));
        Views.Pump(500);
        Views.Save((FrameworkElement)fixture.Window.Content, "preview-word-ar");
        Assert.True(Left("Nested") > Left("First") + 10, "the nested item lost its indent");
        LocaleManager.Apply(Locale.EnUS);
        foreach (var theme in new[] { Theme.Light, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            foreach (var (name, word) in new[] { ("Letter.docx", "First"), ("Budget.xlsx", "Rent") })
            {
                Select(name);
                Until(() => Words().Contains(word));
                Views.Pump(500);
                Views.Save((FrameworkElement)fixture.Window.Content, $"preview-{Path.GetExtension(name).Substring(1)}-{theme}".ToLowerInvariant());
            }
        }
        ThemeManager.Apply(Theme.Dark);

        // At a larger app size, a page is drawn again at that size instead of being stretched.
        foreach (double scale in new[] { 1.1, 1.25 })
        {
            fixture.Window.ApplyAppScale(scale);
            foreach (string name in new[] { "Paper.pdf", "Budget.xlsx", "Letter.docx" })
            {
                Select(name);
                Until(() => name switch
                {
                    "Paper.pdf" => Pages().Count > 0 && Pages().All(page => page.Source is BitmapSource drawn && drawn.PixelWidth >= OnScreen(page) - 1),
                    "Budget.xlsx" => Words().Contains("Rent"),
                    _ => Words().Contains("First"),
                });
                Views.Pump(500);
                Views.Save((FrameworkElement)fixture.Window.Content, $"preview-{Path.GetExtension(name).Substring(1)}-{scale * 100:0}");
            }
        }
        fixture.Window.ApplyAppScale(1);

        // Nothing holds on to a file that has been read.
        foreach (string file in Directory.GetFiles(folder)) File.Delete(file);

        void Select(string name)
        {
            pane.ResultsList.SelectedItem = pane.ResultsList.Items.Cast<Models.SearchResult>().Single(r => r.FileName == name);
            fixture.Window.UpdateDetailsPaneForSelection(pane);
        }

        void Until(Func<bool> met) => Thumbs.Until(() => pane.DetailsDocument.IsVisible && met(), 40);
        ScrollViewer Scroll() => Inside<ScrollViewer>(pane.DetailsDocument).First(each => each.TemplatedParent is ItemsControl and not ComboBox);
        static double OnScreen(Image page) => Math.Abs(page.PointToScreen(new Point(page.ActualWidth, 0)).X - page.PointToScreen(new Point(0, 0)).X);
        // How far a piece of text starts from the left edge of the list on screen, whichever way the window reads.
        double Left(string words)
        {
            var text = Inside<TextBlock>(pane.DetailsDocument).First(each => new System.Windows.Documents.TextRange(each.ContentStart, each.ContentEnd).Text == words);
            return text.PointToScreen(new Point(0, 0)).X - Math.Min(Scroll().PointToScreen(new Point(0, 0)).X, Scroll().PointToScreen(new Point(Scroll().ActualWidth, 0)).X);
        }

        // Text on one line that is wider than its box is clipped. Wrapped text is never wider.
        static bool Whole(TextBlock text)
        {
            var line = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize };
            line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return line.DesiredSize.Width <= text.ActualWidth + 1 || text.ActualHeight > line.DesiredSize.Height * 1.5;
        }

        List<Image> Pages() => [.. Inside<Image>(pane.DetailsDocument)];
        List<string> Words() => [.. Inside<TextBlock>(pane.DetailsDocument).Select(text => string.IsNullOrEmpty(text.Text)
            ? new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text : text.Text)];
    }

    private static IEnumerable<T> Inside<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }
}
