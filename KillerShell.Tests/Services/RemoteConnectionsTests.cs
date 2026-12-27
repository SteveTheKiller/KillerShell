using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// The saved connections and what is started for them. Nothing here starts a program or touches the registry.
public sealed class RemoteConnectionsTests
{
    private const int Wide = 1920, High = 1040;
    private static readonly string System32 = Environment.SystemDirectory;

    private string? _saved;
    private int _writes;

    private RemoteConnections List() => new(() => _saved, value => { _saved = value; _writes++; });

    private static RemoteConnection Pc(string address = "fairview-dc01", int port = 0, RemoteView view = RemoteView.Full)
        => new() { Name = "Domain controller", Kind = RemoteKind.Desktop, Address = address, Port = port, View = view };

    private static RemoteConnection Server(string address = "10.20.4.10", int port = 0, string user = "")
        => new() { Name = "Web server", Kind = RemoteKind.Ssh, Address = address, Port = port, User = user };

    public static IEnumerable<object[]> HostileAddresses() => new[]
    {
        "", " ", "-oProxyCommand=calc", "-v", "/v:other", "server /admin", "server -oProxyCommand=calc", "\"server\"", "'server'", "server\"",
        "server&calc", "server|calc", "server;calc", "server>file", "server<file", "server^", "server%PATH%", "$(calc)", "`calc`", "server\n", "server\r\ncalc",
        "\nserver", "server\0", "server\t", "server\u00A0", "server\u2028", "s\u0435rver", "\u0441\u0435\u0440\u0432\u0435\u0440", "\uFF11\uFF10.0.0.1", "\u0661\u0662.0.0.1",
        "m\u00FCller", ".server", "server/admin", @"\\server\share", "user@server", "server:3390", "[::1]", "[::1]:22", "::1%12", ":::", "1::2::3", "12345::", "server\u202E",
        "server,22","server=1", "server*", "server?", "server#1", "server(1)", "server{1}", "server!", "server~1", "server+1",
        new string('a', 254),
    }.Select(address => new object[] { address });

    public static IEnumerable<object[]> HostileUsers() => new[]
    {
        "-oProxyCommand=calc", "-l", "jane doe","\"root\"", "root\"", "'root'", "root&calc", "root|calc", "root;calc", "root>file", "root\n", "root\r\n", "\nroot",
        "root\0", "r\u043E\u043Et", "\u0440\u0443\u0442", "j\u00F6rg", "root$", "$(id)", "`id`", "%USERNAME%", "%r", "root*", "root/x", "root:pw", @"DOMAIN\", @"\root", "@root", ".root", "+root",
        new string('a', 105),
    }.Select(user => new object[] { user });

    [Theory]
    [MemberData(nameof(HostileAddresses))]
    public void AHostileAddressIsNeitherSavedNorStarted(string address)
    {
        foreach (var entry in new[] { Pc(address), Server(address) })
        {
            Assert.Equal(RemoteField.Address, List().Put(entry));
            Assert.Equal(0, _writes);
            NotStarted(entry);
        }
    }

    [Theory]
    [MemberData(nameof(HostileUsers))]
    public void AHostileUserIsNeitherSavedNorStarted(string user)
    {
        Assert.Equal(RemoteField.User, List().Put(Server(user: user)));
        Assert.Equal(0, _writes);
        NotStarted(Server(user: user));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void APortThatIsNoneIsNeitherSavedNorStarted(int port)
    {
        Assert.Equal(RemoteField.Port, List().Put(Pc(port: port)));
        Assert.Equal(RemoteField.Port, List().Put(Server(port: port)));
        Assert.Equal(0, _writes);
        NotStarted(Pc(port: port));
        NotStarted(Server(port: port));
    }

    public static IEnumerable<object[]> HostileFiles() => new[]
    {
        "office.rdp", "C:office.rdp", @"\office.rdp", "C:/office.rdp", @"C:\x\..\office.rdp", @"C:\.\office.rdp", @"C:\\office.rdp", @"C:\office", @"C:\office.txt", @"C:\office.rdp.exe",
        @"C:\.rdp", "C:\\office.rdp\" /v:other", "\"C:\\office.rdp\"", @"\\?\C:\office.rdp", @"\\.\C:\office.rdp", @"\\server\office.rdp", @"\\\server\share\office.rdp",
        @"C:\office.txt:other.rdp", @"C:\office*.rdp", @"C:\a|b.rdp", @"C:\a<b.rdp", "C:\\office\n.rdp", "C:\\office\0.rdp", "C:\\office\u202Epdr.rdp", @"/edit C:\office.rdp", @"-C:\office.rdp",
        @" C:\office.rdp", @"C:\office.rdp ", @"C:\office.rdp.", @"C:\work \office.rdp", @"1:\office.rdp", @"https://server/office.rdp", @"file:\\server\share\office.rdp",
        @"C:\" + new string('a', 260) + ".rdp",
    }.Select(file => new object[] { file });

    [Theory]
    [MemberData(nameof(HostileFiles))]
    public void AHostileFileIsNeitherSavedNorStarted(string file)
    {
        Assert.Equal(RemoteField.File, List().Put(new() { File = file }));
        Assert.Equal(0, _writes);
        NotStarted(new() { File = file });
        NotStarted(new() { File = file, Address = "fairview-dc01" });   // the address must not take its place
        Assert.NotNull(new RemoteConnection { File = file }.Title);     // it is still listed
    }

    [Theory]
    [InlineData(@"C:\Users\demo\Documents\office.rdp")]
    [InlineData(@"D:\Remote desktops\Büro 1 & 2 (100%).RDP")]
    [InlineData(@"\\fileserver\share$\Kunden\Удалённый.rdp")]
    public void AFileIsOpenedAsItIsWithNothingAdded(string file)
        => Starts(new() { File = file, View = RemoteView.AllMonitors }, Path.Combine(System32, "mstsc.exe"), "\"" + file + "\"");

    [Fact]
    public void AnEntryWithAFileKeepsNothingBesideIt()
    {
        List().Put(new() { File = @"C:\Work\office.rdp", Address = "fairview-dc01", Port = 3390, User = "jane", View = RemoteView.Window, Group = "Fairview" });
        var saved = Assert.Single(List().Load());
        Assert.Equal((@"C:\Work\office.rdp", "", 0, "", RemoteView.Full, "Fairview"), (saved.File, saved.Address, saved.Port, saved.User, saved.View, saved.Group));
        Assert.Equal(("office", @"C:\Work\office.rdp"), (saved.Title, saved.Place));
        Assert.True(RemoteConnections.Matches(saved, "work office"));
        List().Put(saved with { Kind = RemoteKind.Ssh, Address = "web01" });
        Assert.Equal("", Assert.Single(List().Load()).File);
    }

    [Fact]
    public void AFileThatIsGoneIsNamed()
    {
        string file = Path.Combine(Path.GetTempPath(), "ks-" + Guid.NewGuid().ToString("N") + ".rdp");
        var before = RemoteConnections.Installed;
        try
        {
            RemoteConnections.Installed = _ => true;
            Assert.Equal("Str_Remote_FileGone", RemoteConnections.Trouble(new() { File = file }));
            File.WriteAllText(file, "full address:s:fairview-dc01");
            Assert.Null(RemoteConnections.Trouble(new() { File = file }));
            Assert.Null(RemoteConnections.Trouble(new() { File = @"\\nowhere.invalid\share\office.rdp" }));   // asking a share that is gone can take half a minute
        }
        finally { RemoteConnections.Installed = before; File.Delete(file); }
    }

    // Spaces at the ends are taken off when an entry is saved, so in the registry they are somebody else's.
    [Fact]
    public void ASpaceInTheRegistryIsNotStarted()
    {
        foreach (var entry in new[] { Pc("server "), Server(" server"), Server(user: " "), Server(user: "root ") }) NotStarted(entry);
    }

    // As if another program had written it into the registry behind KillerShell's back.
    private void NotStarted(RemoteConnection entry)
    {
        string before = _saved ?? string.Empty;
        try { _saved = RemoteConnections.Serialize([entry]); }
        catch (ArgumentException) { return; }   // a character that can't even be written down
        Assert.Null(List().Command(entry.Id, Wide, High));
        _saved = before;
    }

    [Theory]
    [InlineData("0", 0, false)]
    [InlineData("", 0, true)]
    [InlineData("  ", 0, true)]
    [InlineData("22", 22, true)]
    [InlineData(" 3390 ", 3390, true)]
    [InlineData("65535", 65535, true)]
    [InlineData("65536", 0, false)]
    [InlineData("99999999999999999999", 0, false)]
    [InlineData("-22", 0, false)]
    [InlineData("+22", 0, false)]
    [InlineData("2 2", 0, false)]
    [InlineData("22\n-v", 0, false)]
    [InlineData("0x16", 0, false)]
    [InlineData("1,022", 0, false)]
    [InlineData("\u0662\u0662", 0, false)]   // Arabic digits
    [InlineData("\uFF12\uFF12", 0, false)]   // full width digits
    public void APortIsReadFromPlainDigitsOnly(string typed, int port, bool good)
        => Assert.Equal((good, port), (RemoteConnections.TryPort(typed, out int read), read));

    [Theory]
    [InlineData("fairview-dc01")]
    [InlineData("fs_01")]
    [InlineData("_gateway")]
    [InlineData("server.fairview.example")]
    [InlineData("10.20.4.10")]
    [InlineData("::1")]
    [InlineData("2001:db8::10")]
    [InlineData("::ffff:10.20.4.10")]
    public void AnOrdinaryAddressIsSavedAsItIs(string address)
    {
        Assert.Equal(RemoteField.None, List().Put(Server(address)));
        Assert.Equal(address, Assert.Single(List().Load()).Address);
    }

    [Theory]
    [InlineData("root")]
    [InlineData("jane.doe")]
    [InlineData("svc_backup-2")]
    [InlineData(@"FAIRVIEW\jane")]
    [InlineData("jane@fairview.example")]
    [InlineData("jane+lab")]
    public void AnOrdinaryUserIsSavedAsItIs(string user)
    {
        Assert.Equal(RemoteField.None, List().Put(Server(user: user)));
        Assert.Equal(user, Assert.Single(List().Load()).User);
    }

    [Theory]
    [InlineData("name\nwith a break")]
    [InlineData("bell\a")]
    [InlineData("turned\u202Earound")]
    public void ANameOrGroupHasNoHiddenCharacters(string text) => NoNameOrGroup(text);

    // The list is saved as XML, which can't hold these, and saving one ended KillerShell. InlineData can't hold half a character.
    [Fact]
    public void ANameOrGroupHasNoBrokenCharacters()
    {
        foreach (string text in new[] { "none\uFFFE", "none\uFFFF", "half \uD83D", "\uDE00 half", "\uDE00\uD83D" }) NoNameOrGroup(text);
        Assert.Equal(RemoteField.File, List().Put(new() { File = "C:\\office\uD83D.rdp" }));
        Assert.Equal(RemoteField.None, List().Put(Pc() with { Name = "Whole \uD83D\uDE00" }));
        Assert.Equal("Whole \uD83D\uDE00", Assert.Single(List().Load()).Name);
    }

    private void NoNameOrGroup(string text)
    {
        Assert.Equal(RemoteField.Name, List().Put(Pc() with { Name = text }));
        Assert.Equal(RemoteField.Group, List().Put(Pc() with { Group = text }));
        Assert.Equal(RemoteField.Name, List().Put(Pc() with { Name = new string('a', 101) }));
        Assert.Equal(RemoteField.Group, List().Put(Pc() with { Group = new string('a', 101) }));
        Assert.Equal(0, _writes);
    }

    // ───────────────────────────── What is started ─────────────────────────────

    [Theory]
    [InlineData("fairview-dc01", 0, "Full", "/v:fairview-dc01 /f")]
    [InlineData("fairview-dc01", 3390, "Full", "/v:fairview-dc01:3390 /f")]
    [InlineData("fairview-dc01", 0, "AllMonitors", "/v:fairview-dc01 /f /multimon")]
    [InlineData("10.20.4.10", 3390, "AllMonitors", "/v:10.20.4.10:3390 /f /multimon")]
    [InlineData("fairview-dc01", 0, "Window", "/v:fairview-dc01 /w:1536 /h:832")]
    [InlineData("2001:db8::10", 0, "Full", "/v:[2001:db8::10] /f")]
    [InlineData("2001:db8::10", 3390, "Full", "/v:[2001:db8::10]:3390 /f")]
    public void RemoteDesktopIsWindowsOwnProgramWithExactlyThis(string address, int port, string view, string arguments)
        => Starts(Pc(address, port, (RemoteView)Enum.Parse(typeof(RemoteView), view)), Path.Combine(System32, "mstsc.exe"), arguments);

    [Theory]
    [InlineData("10.20.4.10", 0, "", "-- 10.20.4.10")]
    [InlineData("10.20.4.10", 2222, "", "-p 2222 -- 10.20.4.10")]
    [InlineData("10.20.4.10", 0, "root", "-l root -- 10.20.4.10")]
    [InlineData("10.20.4.10", 2222, @"FAIRVIEW\jane", @"-p 2222 -l FAIRVIEW\jane -- 10.20.4.10")]
    [InlineData("2001:db8::10", 22, "root", "-p 22 -l root -- 2001:db8::10")]
    public void SshIsWindowsOwnProgramWithExactlyThis(string address, int port, string user, string arguments)
        => Starts(Server(address, port, user), Path.Combine(System32, "OpenSSH", "ssh.exe"), arguments);

    private void Starts(RemoteConnection entry, string program, string arguments)
    {
        Assert.Equal(RemoteField.None, List().Put(entry));
        var start = List().Command(entry.Id, Wide, High);
        Assert.NotNull(start);
        Assert.Equal((program, arguments), (start!.Program, start.Arguments));
    }

    [Fact]
    public void AWindowIsFourFifthsOfTheScreenAndNeverTooSmallToUse()
    {
        var entry = Pc(view: RemoteView.Window);
        List().Put(entry);
        Assert.EndsWith(" /w:800 /h:600", List().Command(entry.Id, 640, 480)!.Arguments);
        Assert.EndsWith(" /w:8192 /h:8192", List().Command(entry.Id, 20000, 20000)!.Arguments);
        Assert.EndsWith(" /w:1092 /h:600", List().Command(entry.Id, 1366, 728)!.Arguments);
    }

    [Fact]
    public void AnUnknownNumberStartsNothing()
    {
        List().Put(Pc());
        foreach (string id in new[] { "", "nothing", Guid.NewGuid().ToString("N"), "fairview-dc01", "Domain controller" })
            Assert.Null(List().Command(id, Wide, High));
        _saved = null;
        Assert.Null(List().Command(Pc().Id, Wide, High));
    }

    // ───────────────────────────── The list ─────────────────────────────

    [Fact]
    public void EveryFieldComesBack()
    {
        var entry = new RemoteConnection
        {
            Name = "Büro <1> & \"2\"", Kind = RemoteKind.Ssh, Address = "web01", Port = 2222, User = "root", Group = "Fairview", View = RemoteView.Window,
        };
        Assert.Equal(RemoteField.None, List().Put(entry));
        Assert.Equal(entry, Assert.Single(List().Load()));
    }

    [Fact]
    public void SpacesAroundWhatWasTypedAreLeftOut()
    {
        List().Put(Server(" web01 ", user: " root ") with { Name = " Web ", Group = " Lab " });
        var saved = Assert.Single(List().Load());
        Assert.Equal(("Web", "web01", "root", "Lab"), (saved.Name, saved.Address, saved.User, saved.Group));
    }

    [Fact]
    public void WithoutANameItsAddressStandsInForIt()
        => Assert.Equal(("fairview-dc01", "Domain controller"), ((Pc() with { Name = "" }).Title, Pc().Title));

    // Windows' program can't be given one, so none is kept that nobody would ever see.
    [Fact]
    public void RemoteDesktopKeepsNoUserName()
    {
        Assert.Equal(RemoteField.None, List().Put(Pc() with { User = "-oProxyCommand=calc" }));
        Assert.Equal("", Assert.Single(List().Load()).User);
    }

    [Fact]
    public void AChangeReplacesTheEntryInItsPlace()
    {
        var first = Pc("one");
        List().Put(first);
        List().Put(Pc("two"));
        List().Put(first with { Address = "three" });
        Assert.Equal(["three", "two"], List().Load().Select(entry => entry.Address));
    }

    // Every KillerShell window is a program of its own, with its page open maybe since yesterday.
    [Fact]
    public void AWindowNeverBringsBackWhatAnotherOneChanged()
    {
        RemoteConnections here = List(), there = List();
        var mine = Pc("mine");
        here.Put(mine);
        Assert.Single(here.Load());
        there.Put(Pc("theirs"));
        there.Remove(mine.Id);
        here.Put(Pc("new"));
        Assert.Equal(["theirs", "new"], here.Load().Select(entry => entry.Address));
        _saved = null;   // Clear all Data
        here.Put(Pc("after"));
        Assert.Equal(["after"], there.Load().Select(entry => entry.Address));
    }

    [Fact]
    public void RemovingWhatIsGoneWritesNothing()
    {
        List().Put(Pc());
        List().Remove("nothing");
        Assert.Equal(1, _writes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("<connections>")]
    [InlineData("<connections><connection/></connections>")]
    [InlineData("<connections><connection id=\"0123456789abcdef0123456789abcdef\" kind=\"7\" address=\"x\"/></connections>")]
    [InlineData("<connections><connection id=\"0123456789abcdef0123456789abcdef\" kind=\"Telnet\" address=\"x\"/></connections>")]
    [InlineData("<!DOCTYPE a [<!ENTITY b SYSTEM \"file:///c:/windows/win.ini\">]><connections><connection id=\"0123456789abcdef0123456789abcdef\" kind=\"Ssh\" address=\"&b;\"/></connections>")]
    public void WhatCannotBeReadIsAnEmptyList(string? saved)
    {
        _saved = saved;
        Assert.Empty(List().Load());
    }

    [Fact]
    public void ABadPortInTheRegistryIsNotTakenForTheUsualOne()
    {
        string id = Guid.NewGuid().ToString("N");
        _saved = "<connections><connection id=\"" + id + "\" kind=\"Ssh\" address=\"x\" port=\"-oProxyCommand=calc\"/></connections>";
        Assert.Single(List().Load());
        Assert.Null(List().Command(id, Wide, High));
    }

    // The elevated copy that an all-users uninstall starts may run as an administrator's account, whose list isn't meant.
    [Theory]
    [InlineData(true, 0, "/uninstall")]
    [InlineData(true, 0, "/uninstall-silent")]
    [InlineData(false, 0, "/uninstall", "--uninstall-relay", "x")]
    [InlineData(false, 0, "/uninstall-silent", "--uninstall-relay", "x")]
    [InlineData(false, 1223, "/uninstall")]
    [InlineData(false, 1618, "/uninstall-silent")]
    public void AnUninstallTakesTheListOfTheAccountThatStartedIt(bool gone, int result, params string[] arguments)
    {
        Assert.Equal(gone, RemoteConnections.GoWith(result, arguments, copyStays: false));
        Assert.False(RemoteConnections.GoWith(result, arguments, copyStays: true));
    }

    [Fact]
    public void OnlyTheListIsForgotten()
    {
        string root = @"Software\KillerShell-Tests\Connections-" + Guid.NewGuid().ToString("N");
        try
        {
            using var settings = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root);
            settings.SetValue(RemoteConnections.Setting, "<connections/>");
            settings.SetValue(RemoteConnections.RecentSetting, Guid.NewGuid().ToString("N"));
            settings.SetValue("Theme", "Dark");
            // A pinned one has its name in the pin. The apps beside it stay as they are, in their order.
            string pin = "connection:" + Guid.NewGuid().ToString("N"), notes = @"notes|C:\Apps\Notes.exe|Notes", mail = @"mail|C:\Apps\Mail.exe|Mail";
            settings.SetValue("TaskbarPins", notes + "\n" + pin + "|x|Web server\n" + mail);
            settings.SetValue("LauncherPins", pin + "|x|Web server");
            settings.SetValue("TaskbarOrder", "app " + pin + "\napp mail\napp notes");
            RemoteConnections.Forget(settings);
            Assert.Equal(["LauncherPins", "TaskbarOrder", "TaskbarPins", "Theme"], settings.GetValueNames().OrderBy(name => name, StringComparer.Ordinal));
            Assert.Equal((notes + "\n" + mail, "", "app mail\napp notes"), (settings.GetValue("TaskbarPins"), settings.GetValue("LauncherPins"), settings.GetValue("TaskbarOrder")));
            RemoteConnections.Forget(settings);
            RemoteConnections.Forget(null);
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }

    // The number of an entry goes into the arguments of another KillerShell window.
    [Fact]
    public void AnEntryWhoseNumberIsNoneIsLeftOut()
    {
        string id = Guid.NewGuid().ToString("N");
        foreach (string bad in new[] { "a", "", "--edit C:\\x", id + " ", " " + id, id.Substring(1), Guid.NewGuid().ToString("D") })
        {
            _saved = "<connections><connection id=\"" + bad + "\" kind=\"Ssh\" address=\"x\"/></connections>";
            Assert.Empty(List().Load());
        }
        _saved = "<connections><connection id=\"" + id + "\" kind=\"Ssh\" address=\"x\"/><connection id=\"" + id + "\" kind=\"Ssh\" address=\"y\"/></connections>";
        Assert.Equal("x", Assert.Single(List().Load()).Address);
    }

    [Theory]
    [InlineData("Ssh", "web01", 0, "", "web01")]
    [InlineData("Ssh", "web01", 2222, "root", "root@web01:2222")]
    [InlineData("Ssh", "2001:db8::10", 22, "", "[2001:db8::10]:22")]
    [InlineData("Desktop", "fairview-dc01", 3390, "", "fairview-dc01:3390")]
    public void ItsPlaceIsWrittenTheUsualWay(string kind, string address, int port, string user, string place)
        => Assert.Equal(place, new RemoteConnection { Kind = (RemoteKind)Enum.Parse(typeof(RemoteKind), kind), Address = address, Port = port, User = user }.Place);

    [Fact]
    public void TheListIsUngroupedFirstThenByGroupAndName()
    {
        foreach (var (name, group) in new[] { ("b", "Lab"), ("z", ""), ("a", "lab"), ("c", "Home"), ("Y", "") })
            List().Put(Pc() with { Name = name, Group = group });
        Assert.Equal(["Y", "z", "c", "a", "b"], RemoteConnections.Sorted(List().Load()).Select(entry => entry.Name));
    }

    [Fact]
    public void NumbersInNamesCount()
    {
        foreach (string name in new[] { "Station 10", "Station 2", "station 1" }) List().Put(Pc() with { Name = name });
        Assert.Equal(["station 1", "Station 2", "Station 10"], RemoteConnections.Sorted(List().Load()).Select(entry => entry.Name));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("web", true)]
    [InlineData("WEB srv", false)]
    [InlineData("10.20", true)]
    [InlineData("root fairview", true)]
    [InlineData("2222", true)]
    [InlineData("nothing", false)]
    public void TheSearchLooksForEveryWordInAnyField(string words, bool found)
        => Assert.Equal(found, RemoteConnections.Matches(Server(port: 2222, user: "root") with { Group = "Fairview" }, words));

    [Fact]
    public void TheMadeUpOnesNeverReachTheRealList()
    {
        var demo = RemoteConnections.Demo();
        Assert.NotEmpty(demo.Load());
        Assert.All(demo.Load(), entry => Assert.Equal(RemoteField.None, RemoteConnections.Problem(entry)));
        Assert.All(demo.Load(), entry => Assert.Null(demo.Command(entry.Id, Wide, High)));
        demo.Put(Pc("added"));
        Assert.Contains(demo.Load(), entry => entry.Address == "added");
        Assert.Equal(0, _writes);
    }
}
