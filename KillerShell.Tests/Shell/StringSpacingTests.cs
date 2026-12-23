using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Markup;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests.Shell;

// XAML collapses a run of spaces inside a string resource unless the element asks to keep it.
// The Storage scan counts are joined to the size with two spaces in code, so the counts'
// own two-space separator has to survive loading in every language, or the status line
// reads "1 folders 2 files  48 B" with its parts run together.
public sealed class StringSpacingTests
{
    [Fact]
    public void TheScanCountsKeepTheirTwoSpaceSeparatorInEveryLanguage()
    {
        string folder = Path.Combine(FindRepoRoot(), "Strings");
        foreach (string file in Directory.GetFiles(folder, "*.xaml"))
        {
            var loaded = (ResourceDictionary)XamlReader.Parse(File.ReadAllText(file));
            string counts = (string)loaded["Str_Storage_ScanCounts"];
            Assert.True(counts.Contains("  "), Path.GetFileName(file) + " loads the scan counts as \"" + counts + "\".");
        }
    }

    // A line break inside a text becomes a space the same way, one written as &#x0A; too. English says how many there are.
    [Fact]
    public void EveryTextKeepsItsLineBreaksInEveryLanguage()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        string folder = Path.Combine(FindRepoRoot(), "Strings");
        var breaks = XDocument.Load(Path.Combine(folder, "en-US.xaml"), LoadOptions.PreserveWhitespace).Root!.Elements()
            .Select(text => (Key: (string)text.Attribute(xaml + "Key")!, Count: Breaks(text.Value.Trim()))).ToList();
        var lost = new List<string>();
        foreach (string file in Directory.GetFiles(folder, "*.xaml"))
        {
            var loaded = (ResourceDictionary)XamlReader.Parse(File.ReadAllText(file));
            lost.AddRange(breaks.Where(text => loaded[text.Key] is string words && Breaks(words) != text.Count).Select(text => $"{Path.GetFileName(file)} {text.Key}"));
        }
        Assert.True(breaks.Count(text => text.Count > 0) >= 8, "The English texts have fewer line breaks than they had.");
        Assert.True(lost.Count == 0, $"{lost.Count} texts lose their line breaks:\n" + string.Join("\n", lost));

        static int Breaks(string text) => text.Count(letter => letter == '\n');
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "KillerShell.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("KillerShell repository root not found.");
    }
}
