using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What the New menu offers and makes. Nothing here reads the real registry.</summary>
public sealed class NewFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "KillerShell.NewFiles." + Guid.NewGuid().ToString("N"));

    public NewFilesTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    private static ShellNewKey Key(string extension, string? ownClass, string defaultClass, params (string Name, object Value)[] values)
        => new(extension, ownClass, defaultClass, values.ToDictionary(value => value.Name, value => value.Value, StringComparer.OrdinalIgnoreCase));

    private List<NewFileType> Offered(params ShellNewKey[] keys) => NewFiles.Offer(keys, extension => extension.TrimStart('.').ToUpperInvariant() + " thing", [_root]);

    private string Make(NewFileType type, string name)
    {
        string path = Path.Combine(_root, name);
        Assert.Null(NewFiles.Make(type, path));
        return path;
    }

    [Fact]
    public void AnAppsFileTypeIsOfferedByNameWithItsOwnTemplate()
    {
        File.WriteAllText(Path.Combine(_root, "blank.odt"), "a blank letter");

        var type = Assert.Single(Offered(Key(".odt", "Writer.1", "Writer.1", ("FileName", "blank.odt"))));

        Assert.Equal("ODT thing", type.Name);
        Assert.Equal("a blank letter", File.ReadAllText(Make(type, "Letter.odt")));
    }

    [Fact]
    public void TypesCanBeEmptyOrCarryTheirFirstBytes()
    {
        var types = Offered(
            Key(".rtf", null, "", ("Data", @"{\rtf1}")),
            Key(".bin", null, "", ("data", new byte[] { 1, 2, 3 })),
            Key(".bmp", "Paint.1", "Paint.1", ("NullFile", "")));

        Assert.Equal([".bin", ".bmp", ".rtf"], types.Select(type => type.Extension));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Make(types[0], "a.bin")));
        Assert.Empty(File.ReadAllBytes(Make(types[1], "a.bmp")));
        Assert.Equal(@"{\rtf1}", File.ReadAllText(Make(types[2], "a.rtf")));
    }

    [Fact]
    public void OnlyWhatCanBeMadeHereIsOffered()
    {
        Assert.Empty(Offered(
            Key(".contact", null, "", ("command", "wab.exe"), ("NullFile", "")),          // runs a program
            Key(".library-ms", null, "", ("Handler", "{c7ca6167}"), ("NullFile", "")),    // needs its own code
            Key(".vbk", "Backup.1", "Backup.1"),                                          // says nothing about how
            Key(".odt", "Writer.1", "Writer.1", ("FileName", "uninstalled.odt")),         // its template is gone
            Key(".doc", null, "", ("FileName", @"\\server\share\blank.doc")),             // would reach over the network
            Key(".xls", "Old.1", "New.1", ("NullFile", "")),                              // a program that no longer has the type
            Key(".txt", null, "", ("NullFile", "")),                                      // on the menu already
            Key(".zip", "CompressedFolder", "CompressedFolder", ("Data", new byte[] { 80, 75 }))));
    }

    [Fact]
    public void NothingIsEverWrittenOverAFileThatIsThere()
    {
        string there = Path.Combine(_root, "Mine.zip");
        File.WriteAllText(there, "keep");

        Assert.NotNull(NewFiles.Make(NewFiles.Zip("ZIP archive"), there));

        Assert.Equal("keep", File.ReadAllText(there));
        Assert.Equal("Mine (2).zip", NewFiles.FreeName(_root, "Mine.zip"));
        Assert.Equal("Other.zip", NewFiles.FreeName(_root, "Other.zip"));
    }

    [Fact]
    public void ANewZipOpensAndIsEmpty()
    {
        using var zip = ZipFile.OpenRead(Make(NewFiles.Zip("ZIP archive"), "New.zip"));
        Assert.Empty(zip.Entries);
    }

    [Fact]
    public void AShortcutPointsAtAFileAFolderOrAProgramWithArguments()
    {
        string file = Path.Combine(_root, "my notes.txt"), folder = Path.Combine(_root, "Photos");
        File.WriteAllText(file, "");
        Directory.CreateDirectory(folder);

        Assert.Equal(new ShortcutAim(file, "", "my notes.lnk"), NewFiles.Aim(file));
        Assert.Equal(new ShortcutAim(file, "", "my notes.lnk"), NewFiles.Aim("\"" + file + "\""));
        Assert.Equal(new ShortcutAim(folder, "", "Photos.lnk"), NewFiles.Aim(folder + "\\"));
        Assert.Equal(new ShortcutAim(file, "/x one", "my notes.lnk"), NewFiles.Aim("\"" + file + "\" /x one"));
        Assert.Equal("cmd.lnk", NewFiles.Aim("cmd /k dir")!.Name);
        Assert.True(File.Exists(NewFiles.Aim("cmd /k dir")!.Target));
        Assert.Null(NewFiles.Aim(Path.Combine(_root, "nothing here.txt")));
        Assert.Null(NewFiles.Aim("   "));

        string link = Path.Combine(_root, "link.lnk");
        Assert.Null(NewFiles.MakeShortcut(NewFiles.Aim(file)!, link));
        Assert.Equal(file, ShortcutTarget.RawPath(link));
        Assert.NotNull(NewFiles.MakeShortcut(NewFiles.Aim(folder)!, link));
        Assert.Equal(file, ShortcutTarget.RawPath(link));
    }

    [Fact]
    public void AWebAddressBecomesAnInternetShortcut()
    {
        var aim = NewFiles.Aim("https://killertools.net/pdf?page=1")!;
        string path = Path.Combine(_root, aim.Name);

        Assert.Null(NewFiles.MakeShortcut(aim, path));

        Assert.Equal("killertools.net.url", aim.Name);
        Assert.Equal("[InternetShortcut]\r\nURL=https://killertools.net/pdf?page=1\r\n", File.ReadAllText(path));
    }

    [Fact]
    public void ANewFileCanBeUndoneUntilSomethingIsWrittenInIt()
    {
        string path = Make(NewFiles.Zip("ZIP archive"), "New.zip");
        var step = new UndoStep(UndoKind.NewFile, [FileChange.Copied("", path, false)]);

        File.WriteAllText(path, "work");
        var kept = FileUndo.Run(step, null!, _ => throw new InvalidOperationException("nothing may be recycled"), _ => { }, CancellationToken.None);

        Assert.Single(kept.Failed);
        Assert.Equal("work", File.ReadAllText(path));
    }
}
