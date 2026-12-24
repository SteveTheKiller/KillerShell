using System;
using System.IO;
using System.Linq;
using System.Text;
using KillerShell.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Services;

// What an import finds in Remote Desktop's history, in .rdp files and in an SSH config. Everything here is made up: a key of
// the tests' own and files in the temp folder. After each reading the source has to be what it was.
public sealed class RemoteImportTests : IDisposable
{
    private readonly string _root = @"Software\KillerShell-Tests\Import-" + Guid.NewGuid().ToString("N");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ks-import-" + Guid.NewGuid().ToString("N"));

    public RemoteImportTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_root, false);
        Directory.Delete(_folder, true);
    }

    // ───────────────────────────── Remote Desktop's history ─────────────────────────────

    [Fact]
    public void TheHistoryIsReadFromBothPlacesNewestFirst()
    {
        var found = History(
            [("MRU10", "last"), ("MRU2", "10.20.4.12:3390"), ("MRU0", "fairview-dc01"), ("MRU1", "10.20.4.11:3389"), ("MRU3", "[2001:db8::10]:3390"), ("MRU4", "2001:db8::11")],
            "FAIRVIEW-DC01", "10.20.4.12", "older");
        Assert.Equal(["fairview-dc01", "10.20.4.11", "10.20.4.12:3390", "[2001:db8::10]:3390", "2001:db8::11", "last", "older"], found.Entries.Select(entry => entry.Place));
        Assert.All(found.Entries, entry => Assert.Equal((RemoteKind.Desktop, "", "", RemoteField.None), (entry.Kind, entry.Name, entry.User, RemoteConnections.Problem(entry))));
        Assert.Equal(0, found.LeftOut);
    }

    [Fact]
    public void WhatIsNoAddressInTheHistoryIsCounted()
    {
        var found = History([("MRU0", "server /admin"), ("MRU1", "-v"), ("MRU2", "server:99999"), ("MRU3", "server:"), ("MRU4", ""), ("MRU5", 7), ("MRUx", "no"), ("Other", "no"), ("MRU6", "good"), ("MRU7", "GOOD")]);
        Assert.Equal(["good"], found.Entries.Select(entry => entry.Address));
        Assert.Equal(4, found.LeftOut);
    }

    [Fact]
    public void NoHistoryIsNothing()
    {
        Assert.Empty(RemoteImport.FromHistory(null).Entries);
        Assert.Empty(History([]).Entries);
    }

    private RemoteFound History((string Name, object Value)[] recent, params string[] servers)
    {
        using var client = Registry.CurrentUser.CreateSubKey(_root);
        using (var key = client.CreateSubKey("Default")) foreach (var (name, value) in recent) key.SetValue(name, value);
        foreach (string server in servers) using (var key = client.CreateSubKey(@"Servers\" + server)) key.SetValue("UsernameHint", @"FAIRVIEW\jane");
        string before = Everything(client);
        RemoteFound found;
        using (var asRead = Registry.CurrentUser.OpenSubKey(_root)) found = RemoteImport.FromHistory(asRead);
        Assert.Equal(before, Everything(client));
        return found;

        static string Everything(RegistryKey key) => string.Join("\n", key.GetValueNames().OrderBy(name => name).Select(name => name + "=" + key.GetValue(name))
            .Concat(key.GetSubKeyNames().Select(name => { using var below = key.OpenSubKey(name); return name + "{" + (below == null ? "" : Everything(below)) + "}"; })));
    }

    // ───────────────────────────── .rdp files ─────────────────────────────

    [Fact]
    public void AFileStaysWhereItIsAndIsLinked()
    {
        string windows = Put("office.rdp", "screen mode id:i:2\r\nfull address:s:fairview-dc01\r\nusername:s:FAIRVIEW\\jane\r\n", Encoding.Unicode);
        string typed = Put("Büro 2.RDP", "FULL ADDRESS:s: 10.20.4.12:3390 \n", new UTF8Encoding(false));
        var found = Files(windows, typed);
        Assert.Equal([windows, typed], found.Entries.Select(entry => entry.File));
        Assert.Equal(["office", "Büro 2"], found.Entries.Select(entry => entry.Title));
        Assert.All(found.Entries, entry => Assert.Equal(("", "", "", RemoteField.None), (entry.Name, entry.Address, entry.User, RemoteConnections.Problem(entry))));
        Assert.Equal(0, found.LeftOut);
    }

    [Fact]
    public void ABrokenFileIsCounted()
    {
        string good = Put("good.rdp", "full address:s:fairview-dc01", Encoding.Unicode);
        var found = Files(Put("empty.rdp", "", Encoding.ASCII), Put("nothing.rdp", "full address:s:\r\nusername:s:jane", Encoding.ASCII), Put("other.rdp", "alternate full address:s:x", Encoding.ASCII),
            Put("text.txt", "full address:s:x", Encoding.ASCII), Put("large.rdp", "full address:s:x\r\n" + new string(' ', 2 << 20), Encoding.ASCII), Path.Combine(_folder, "gone.rdp"), good, good.ToUpperInvariant());
        Assert.Equal([good], found.Entries.Select(entry => entry.File));
        Assert.Equal(6, found.LeftOut);
    }

    [Fact]
    public void AFileThatIsInUseCanBeRead()
    {
        string file = Put("office.rdp", "full address:s:fairview-dc01", Encoding.Unicode);
        using var used = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        Assert.Single(RemoteImport.FromFiles([file]).Entries);
    }

    private RemoteFound Files(params string[] paths) => Unchanged(() => RemoteImport.FromFiles(paths));

    // ───────────────────────────── SSH's config ─────────────────────────────

    [Fact]
    public void EveryNamedHostIsFoundAndNothingElse()
    {
        var found = Config("""
            # Host comment
            Host web01
                HostName 10.20.4.10
                User deploy
                Port 2222
                HostKeyAlias nothost
            HOST db01 db02	db*
              ProxyCommand calc.exe
            Host=equal
            host = "quoted" !never one? plain # Host after
            Host *
              User jane
            Match host other exec "calc.exe"
              Host inmatch
            Include conf.d/*
              Host last
            """);
        Assert.Equal(["web01", "db01", "db02", "equal", "quoted", "plain", "inmatch", "last"], found.Entries.Select(entry => entry.Address));
        Assert.All(found.Entries, entry => Assert.Equal((RemoteKind.Ssh, 0, "", "", RemoteField.None), (entry.Kind, entry.Port, entry.User, entry.Name, RemoteConnections.Problem(entry))));
        Assert.Equal(0, found.LeftOut);
    }

    [Fact]
    public void ANameThatSshCouldMistakeForMoreIsCounted()
    {
        var found = Config("Host -oProxyCommand=calc \"two words\" web/01 sérver good $(calc) GOOD\r\nHost\r\nHost \"\"\r\nHost \"open\r\n");
        Assert.Equal(["good", "open"], found.Entries.Select(entry => entry.Address));
        Assert.Equal(5, found.LeftOut);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALineEndAndAMarkAtTheStartMakeNoDifference(bool mark)
    {
        string file = Path.Combine(_folder, "config");
        File.WriteAllText(file, "Host web01\r\n\r\n\tHostName x\r\nHost db01", new UTF8Encoding(mark));
        Assert.Equal(["web01", "db01"], RemoteImport.FromConfig(file).Entries.Select(entry => entry.Address));
    }

    [Fact]
    public void NoConfigOrOneThatIsNoTextIsNothing()
    {
        Assert.Empty(RemoteImport.FromConfig(Path.Combine(_folder, "nowhere", "config")).Entries);
        Assert.Empty(RemoteImport.FromConfig(_folder).Entries);
        string file = Path.Combine(_folder, "config");
        File.WriteAllBytes(file, [.. Enumerable.Range(0, 4096).Select(i => (byte)(i * 37))]);
        Assert.Empty(RemoteImport.FromConfig(file).Entries);
        File.WriteAllText(file, "Host web01\n" + new string('#', 2 << 20));
        Assert.Empty(RemoteImport.FromConfig(file).Entries);
    }

    private RemoteFound Config(string text)
    {
        string file = Put("config", text, new UTF8Encoding(false));
        return Unchanged(() => RemoteImport.FromConfig(file));
    }

    // ───────────────────────────── What is new ─────────────────────────────

    [Fact]
    public void WhatIsInTheListAlreadyIsLeftOut()
    {
        RemoteConnection[] have =
        [
            new() { Address = "Fairview-DC01", Port = 3389 }, new() { Address = "10.20.4.12", Port = 3390 }, new() { Address = "web01", Kind = RemoteKind.Ssh, User = "root", Port = 2222 },
            new() { File = @"C:\Work\office.rdp" },
        ];
        RemoteConnection[] found =
        [
            new() { Address = "fairview-dc01" }, new() { Address = "10.20.4.12" }, new() { Address = "web01" }, new() { Address = "WEB01", Kind = RemoteKind.Ssh },
            new() { File = @"c:\work\OFFICE.rdp" }, new() { File = @"C:\Work\other.rdp" },
        ];
        Assert.Equal([found[1], found[2], found[5]], RemoteConnections.New(found, have));
    }

    [Fact]
    public void AllThatIsTakenIsWrittenAtOnce()
    {
        string? saved = null;
        int writes = 0;
        RemoteConnections List() => new(() => saved, value => { saved = value; writes++; });
        List().Put(new() { Address = "one" });
        List().Add([new() { Address = "ONE" }, new() { Address = "two" }, new() { Address = "-v" }, new() { Address = "three" }, new() { Address = "three" }]);
        Assert.Equal((2, "one two three"), (writes, string.Join(" ", List().Load().Select(entry => entry.Address))));
        List().Add([new() { Address = "two" }]);
        Assert.Equal(2, writes);
    }

    [Fact]
    public void TheDemoFindsMadeUpOnes()
    {
        foreach (var found in new[] { RemoteSources.Demo.Desktop(), RemoteSources.Demo.Ssh() })
        {
            Assert.NotEmpty(found.Entries);
            Assert.All(found.Entries, entry => Assert.Equal(RemoteField.None, RemoteConnections.Problem(entry)));
        }
        Assert.Empty(RemoteSources.Demo.Pick(null));
    }

    // ───────────────────────────── Helpers ─────────────────────────────

    private string Put(string name, string text, Encoding encoding)
    {
        string file = Path.Combine(_folder, name);
        File.WriteAllText(file, text, encoding);
        File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        return file;
    }

    /// <summary>Reads, and makes sure that every byte and time in the folder is what it was.</summary>
    private RemoteFound Unchanged(Func<RemoteFound> read)
    {
        string before = Everything();
        var found = read();
        Assert.Equal(before, Everything());
        return found;

        string Everything() => string.Join("\n", Directory.GetFiles(_folder).OrderBy(file => file).Select(file => file + " " + File.GetLastWriteTimeUtc(file).Ticks + " " + Convert.ToBase64String(File.ReadAllBytes(file))));
    }
}
