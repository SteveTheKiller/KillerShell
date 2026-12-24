using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class BidiTextTests
{
    private const char Lrm = '‎', Rlm = '‏';

    // In a right-to-left window a trailing bracket is neutral and joins the Arabic side, so
    // "Local Disk (C:)" drew as "(:Local Disk (C". A mark of the name's own direction at both
    // ends keeps the whole name one island, which is what Explorer does.
    [Theory]
    [InlineData("Local Disk (C:)")]
    [InlineData("Program Files (x86)")]
    [InlineData("(draft) notes.txt")]
    [InlineData("2026 report.pdf")]
    public void ALeftToRightNameIsWrappedInLeftToRightMarks(string name)
        => Assert.Equal(Lrm + name + Lrm, BidiText.Isolate(name));

    // Beside Settings' sliders: "px 48" and "×1" in a window that reads right to left.
    [Fact]
    public void ASlidersNumberKeepsItsUnitBehindIt()
        => Assert.Equal((Lrm + "48 px" + Lrm, Lrm + "1\u00D7" + Lrm), (KillerShell.Shell.MainWindow.PixelText(48), KillerShell.Shell.MainWindow.SpeedText(1)));

    // A 24-hour date has no letter to go by, so its order comes from the Windows format that wrote it.
    [Theory]
    [InlineData("de-DE", false)]
    [InlineData("en-US", false)]
    [InlineData("he-IL", true)]
    [InlineData("ar-EG", true)]
    public void ADateReadsTheWayItsFormatDoes(string culture, bool rightToLeft)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            string date = KillerShell.Models.SearchResult.DateLabel(new System.DateTime(2026, 12, 13, 18, 45, 0));
            string mark = rightToLeft ? "" : Lrm.ToString();
            Assert.Equal(mark + date + mark, BidiText.DateConverter.Convert(date, typeof(string), null, null));
            Assert.Equal("", BidiText.DateConverter.Convert("", typeof(string), null, null));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("مستندات (1)")]   // Arabic
    [InlineData("מסמכים (1)")]         // Hebrew
    public void ARightToLeftNameIsWrappedInRightToLeftMarks(string name)
        => Assert.Equal(Rlm + name + Rlm, BidiText.Isolate(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026")]
    [InlineData("(1)")]
    public void TextWithNoLetterIsLeftAlone(string? text)
        => Assert.Equal(text, BidiText.Isolate(text));

    [Fact]
    public void TheConverterIsolatesStringsAndPassesAnythingElseThrough()
    {
        var converter = BidiText.Converter;
        Assert.Equal(Lrm + "Docs" + Lrm, converter.Convert("Docs", typeof(string), null, null));
        Assert.Equal(42, converter.Convert(42, typeof(object), null, null));
    }

    [Fact]
    public void EveryNameTheTreeListsAndTabsShowIsIsolated()
    {
        string tree = Read("Shell", "MainWindow.xaml"), pane = Read("Controls", "FilePane.xaml");
        Assert.DoesNotContain("Text=\"{Binding NameLabel, Mode=OneWay}\"", tree);
        Assert.DoesNotContain("Text=\"{Binding NameLabel, Mode=OneWay}\"", pane);
        Assert.DoesNotContain("Text=\"{Binding Title}\"", pane);
        // "78 KB" drew as "KB 78", and a date and its time changed places.
        Assert.DoesNotMatch("\\{Binding SizeLabel(?!, Mode=OneWay, Converter=\\{x:Static svc:BidiText\\.Converter\\})", pane);
        Assert.DoesNotMatch("\\{Binding (Modified|Created|DateTaken)Label(?!, Mode=OneWay, Converter=\\{x:Static svc:BidiText\\.DateConverter\\})", pane);
    }

    [Fact]
    public void ThePromptForAFileThatExistsMarksItsPathSizeAndDate()
    {
        var modified = new DateTime(2026, 12, 13, 18, 45, 0);
        string nl = Environment.NewLine;
        Assert.Equal(Lrm + @"D:\Old (1)\a.txt" + Lrm + nl + Lrm + "12 B   2026-12-13 18:45" + Lrm,
            FileOpDialog.Describe(@"D:\Old (1)\a.txt", 12, modified, isDirectory: false));
        Assert.Equal(Lrm + @"D:\Old (1)" + Lrm + nl + Lrm + "2026-12-13 18:45" + Lrm,
            FileOpDialog.Describe(@"D:\Old (1)", 0, modified, isDirectory: true));
    }

    // Copying rows has to give the plain text, so a marked column names an unmarked one for the clipboard.
    [Theory]
    [InlineData("EventViewerControl.cs", "Str_Col_EvtTime")]
    [InlineData("ProcessListControl.cs", "Str_Col_ProcCpu")]
    public void TheToolListsMarkTheirColumnsAndCopyThemPlain(string file, string numbers)
    {
        string source = Read("Tools", file);
        Assert.Contains("Converter = marks ?? BidiText.Converter", source);
        Assert.Contains("ClipboardContentBinding = new Binding(bindingPath)", source);
        Assert.Matches("Col\\(\"" + numbers + "\"[^;]*BidiText\\.NumberConverter\\)", source);
        Assert.Contains("ClipboardContentBinding = new Binding(bindingPath)", Read("Tools", "RegistryEditorControl.cs"));
    }

    // The pickers write every date the same way, 2026-12-13 18:45, whatever Windows is set to.
    [Fact]
    public void ThePickersMarkTheirNamesSizesAndDates()
    {
        string rows = Read("Controls", "Controls.xaml"), dialog = Read("Controls", "FileDialog.xaml"), folders = Read("Controls", "FolderPickerDialog.xaml");
        Assert.DoesNotMatch("\\{Binding (Size|Modified)Label\\}", rows);
        Assert.DoesNotMatch("Text=\"\\{Binding Name\\}\" Style=\"\\{StaticResource (Picker|Tree)Name\\}\"", rows + dialog);
        Assert.DoesNotContain("Text=\"{Binding Label}\"", dialog + folders);
        Assert.Equal(Lrm + "2026-12-13 18:45" + Lrm, BidiText.NumberConverter.Convert("2026-12-13 18:45", typeof(string), null, null));
        Assert.Equal("", BidiText.NumberConverter.Convert("", typeof(string), null, null));
    }

    // A dot takes its side from its neighbors, so ".bat" in an Arabic sentence drew as "bat." without a mark before it.
    // Str_Fo_NewFileName is the name a new file really gets, so it carries no marks.
    [Theory]
    [InlineData("ar")]
    [InlineData("he-IL")]
    [InlineData("fa-IR")]
    [InlineData("ur-PK")]
    public void AFileTypeInsideARightToLeftSentenceKeepsItsDotInFront(string locale)
    {
        var strings = System.Xml.Linq.XDocument.Parse(Read("Strings", locale + ".xaml")).Root!.Elements()
            .Where(e => (string)e.Attributes().First(a => a.Name.LocalName == "Key") != "Str_Fo_NewFileName");
        Assert.DoesNotContain(strings.Select(e => e.Value), text => Regex.IsMatch(text, "(?<![A-Za-z0-9*;." + Lrm + @"])\.[A-Za-z][A-Za-z0-9]+"));
        Assert.Contains("BidiText.Isolate(ext)", Read("Shell", "AssociationsCard.cs"));
    }

    private static string Read(params string[] parts)
    {
        var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "KillerShell.csproj")))
            directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, Path.Combine(parts)));
    }
}
