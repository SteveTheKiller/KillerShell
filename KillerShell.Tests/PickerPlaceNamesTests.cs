using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests;

/// <summary>The names the pickers give drives, folders and file types, in the app's language.</summary>
public sealed class PickerPlaceNamesTests
{
    // A drive with no name of its own showed .NET's word for its type, "C:  Fixed", in every language.
    [Theory]
    [InlineData(@"C:\", "", DriveType.Fixed, "Local Disk (C:)")]
    [InlineData(@"C:\", null, DriveType.Fixed, "Local Disk (C:)")]
    [InlineData(@"D:\", " Data ", DriveType.Fixed, "D:  Data")]
    [InlineData(@"E:\", "", DriveType.Removable, "E:")]
    [InlineData(@"F:\", "", DriveType.CDRom, "F:")]
    [InlineData(@"Z:\", "", DriveType.Network, "Z:")]
    public void ADriveWithNoNameIsNotNamedAfterItsType(string drive, string? volume, DriveType type, string expected)
        => Assert.Equal(expected, KillerShell.Controls.PickerPlace.DriveLabel(drive, volume, type, "Local Disk").Replace("\u200E", ""));

    // Inside Arabic or Hebrew the colon took the other side, and "(C:)" drew as "(:C)".
    [Fact]
    public void TheDriveLetterKeepsItsColonInsideARightToLeftName()
        => Assert.Equal("דיסק מקומי (\u200EC:\u200E)", KillerShell.Controls.PickerPlace.DriveLabel(@"C:\", "", DriveType.Fixed, "דיסק מקומי"));

    [Fact]
    public void EveryLanguageNamesThePickersPlacesAndFileTypes()
    {
        string[] files = Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml");
        Assert.Equal(28, files.Length);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        string Value(string file, string key) => XDocument.Load(file).Root!.Elements()
            .Single(element => (string?)element.Attribute(x + "Key") == key).Value;

        foreach (string file in files)
        {
            string language = Path.GetFileNameWithoutExtension(file);
            Assert.NotEqual("", Value(file, "Str_QA_Music"));
            Assert.NotEqual("", Value(file, "Str_QA_Videos"));
            Assert.Contains("{0}", Value(file, "Str_FD_FilesOfType"));
            if (language == "en-US") continue;
            Assert.NotEqual("Local Disk", Value(file, "Str_QA_LocalDisk"));
            Assert.NotEqual("{0} files", Value(file, "Str_FD_FilesOfType"));
        }
    }

    [Fact]
    public void TheExportWindowsNameTheirFileTypesInTheAppsLanguage()
        => Assert.DoesNotMatch("Filter\\s*=\\s*\"", File.ReadAllText(Path.Combine(Root(), "Shell", "Export.cs")));

    private static string Root([CallerFilePath] string path = "") => Path.GetDirectoryName(Path.GetDirectoryName(path)!)!;
}
