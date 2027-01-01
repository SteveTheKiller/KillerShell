using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ThemeNameTests
{
    [Fact]
    public void TrashPolkaHasItsOwnNameInEveryLanguage()
    {
        string[] english = [.. Locales().Where(l => l.Name != "en-US" && l.Texts["Str_Theme_TrashPolka"] == "Trash Polka").Select(l => l.Name)];
        Assert.True(english.Length == 0, "Still English in: " + string.Join(", ", english));
    }

    // The storage report's color dots are named after the themes, in the language it is saved in.
    [Fact]
    public void TheStorageReportNamesItsThemesWithTheAppsOwnTexts()
    {
        var palettes = StorageHtmlExporter.LoadPalettes();
        string[] themes = [.. Enum.GetNames(typeof(Theme)).Select(name => "Str_Theme_" + name).OrderBy(key => key)];
        Assert.Equal(themes, palettes.Select(palette => palette.NameKey).OrderBy(key => key));
        foreach (var (name, texts) in Locales())
            foreach (var palette in palettes)
                Assert.True(texts.ContainsKey(palette.NameKey), name + " has no " + palette.NameKey);
    }

    private static IEnumerable<(string Name, Dictionary<string, string> Texts)> Locales()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Strings", "tr-TR.xaml"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (string file in Directory.GetFiles(Path.Combine(dir!, "Strings"), "*.xaml"))
            yield return (Path.GetFileNameWithoutExtension(file), XDocument.Load(file).Root!.Elements()
                .Where(e => e.Attribute(x + "Key") != null)
                .GroupBy(e => (string)e.Attribute(x + "Key")!).ToDictionary(g => g.Key, g => g.Last().Value));
    }
}
