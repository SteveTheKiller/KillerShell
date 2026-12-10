using System.IO;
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
    }

    private static string Read(params string[] parts)
    {
        var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "KillerShell.csproj")))
            directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, Path.Combine(parts)));
    }
}
