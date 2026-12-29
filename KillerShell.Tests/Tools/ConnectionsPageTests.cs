using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The Remote connections page: the list with its groups and search, and the card that adds and changes an entry. No window
// is shown and nothing is started, since what connects is the window's (Shell/RemoteTabs.cs).
public sealed class ConnectionsPageTests
{
    [Fact]
    public Task TheListCanBeSearchedAddedToChangedAndCleared() => RuntimeComponentProcess.Run(nameof(ConnectionsPageScenario), 120000);

    /// <summary>Pictures of the page over made up connections, for a look such as "Dark EnUS 100 900".</summary>
    [EvidenceFact]
    public Task PicturesOfThePage() => RuntimeComponentProcess.Run(nameof(ConnectionsPictureScenario), 120000);
}

public static class ConnectionsPageScenario
{
    private static string? _saved;
    private static RemoteConnections _list = null!;
    private static ConnectionsControl _page = null!;
    private static readonly List<string> Connected = [];
    private static readonly List<string> Asked = [];
    private static readonly List<string> Opened = [];
    private static string? _answer;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var failures = new List<string>();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            PcPage.Confirm = (_, question, _) => { Asked.Add(question); return true; };
            PcPage.OpenWindows = Opened.Add;
            Action[] cases =
            [
                EntriesStandUnderTheirGroups, TheSearchFindsNamesAddressesAndGroups, AnEmptyListSaysSo, AddingSavesWhatWasTyped,
                SshHasAUserAndRemoteDesktopAView, WhatCannotBeUsedIsNamedAndNothingIsSaved, ChangingKeepsTheNumber, AGroupIsCompletedAndSpelledOneWay,
                EnterSavesAndEscapeCancels, RemovingAsksFirst, ConnectGoesByNumberAndSaysWhatIsWrong, MissingProgramsAreNamedWhereTheyMatter,
                AnotherWindowsChangeShowsAndTheOpenCardStays, EverythingToPressHasAName, TheTilesFillTheirRowsAtEveryWidth, AGroupIsABlockOfItsOwn,
                TheRoomInAGroupAddsToIt, TheFormStandsUnderTheListAndTheImportUnderIt, ALongListTakesMoreColumns, AddKeepsWhatWasTypedForANewOne,
                NoRoomIsKeptForAScrollBarThatIsNotNeeded, TheTilesStayWhereTheyAreWhateverTheFormShows, TheTilesStayWhereTheyAreWhileAnImportIsOpen,
                NothingIsReadUntilItIsAskedForAndNothingAddedUntilItIsChosen, AllCanBeChosenAtOnceAndAnImportCalledOff, WhatCannotBeImportedIsSaid,
                AFileStaysLinked, AFileThatCannotBeUsedIsSaidWhenItIsSaved, AWarningGoesOnceItsReasonIsGone,
            ];
            foreach (var one in cases)
            {
                (_saved, _answer) = (null, null);
                foreach (var seen in new[] { Connected, Asked, Opened }) seen.Clear();
                RemoteConnections.Installed = _ => true;
                _list = new RemoteConnections(() => _saved, value => _saved = value);
                try { one(); }
                catch (Exception error) { failures.Add(one.Method.Name + ": " + error); }
            }
        }
        finally { app.Shutdown(); }
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    private static readonly RemoteConnection Desk = new() { Name = "Front desk", Address = "fairview-pc07" };
    private static readonly RemoteConnection Files = new() { Name = "File server", Address = "10.20.4.12", Port = 3390, Group = "Fairview", View = RemoteView.Window };
    private static readonly RemoteConnection Web = new() { Name = "Web server", Kind = RemoteKind.Ssh, Address = "10.20.4.10", User = "deploy", Group = "Fairview" };
    private static readonly RemoteConnection Backup = new() { Kind = RemoteKind.Ssh, Address = "backup.lab.example", Group = "Lab" };

    private static void EntriesStandUnderTheirGroups()
    {
        Open(Web, Backup, Files, Desk);
        Assert.Equal(["Front desk", "Fairview", "File server", "Web server", "Lab", "backup.lab.example"], Names());
        Assert.Contains("10.20.4.12:3390", Shown());
        var kinds = Parts<PcRow>().Where(row => MenuBarTabBlendScenario.Descendants<Button>(row).Any(button => AutomationProperties.GetAutomationId(button).StartsWith("Connect:")))
            .Select(row => MenuBarTabBlendScenario.Descendants<TextBlock>(row).Count(text => text.Text == "SSH" || text.Text == Words("Str_Remote_Desktop")));
        Assert.Equal([1, 1, 1, 1], kinds);
        Assert.Contains("deploy@10.20.4.10", Shown());
        Assert.Single(Shown(), text => text == "backup.lab.example");   // one without a name isn't named twice
    }

    private static void TheSearchFindsNamesAddressesAndGroups()
    {
        Open(Web, Backup, Files, Desk);
        Search("fairview server");
        Assert.Equal(["Fairview", "File server", "Web server"], Names());
        Search("10.20.4.10");
        Assert.Equal(["Fairview", "Web server"], Names());
        Search("nothing like it");
        Assert.Empty(Names());
        Assert.Contains(Words("Str_Remote_NoMatch"), Shown());
        Assert.DoesNotContain(Words("Str_Remote_None"), Shown());
        Press(Part<TextBox>("ConnectionSearch"), Key.Escape);
        Assert.Equal(6, Names().Count);
    }

    private static void AnEmptyListSaysSo()
    {
        Open();
        Assert.Contains(Words("Str_Remote_None"), Shown());
        Assert.DoesNotContain(Words("Str_Remote_NoSsh"), Shown());
    }

    private static void AddingSavesWhatWasTyped()
    {
        Open();
        Press("ConnectionAdd");
        Type("ConnectionName", "Web server");
        Choose("ConnectionKind", RemoteKind.Ssh);
        Type("ConnectionAddress", " 10.20.4.10 ");
        Type("ConnectionPort", "2222");
        Type("ConnectionUser", "deploy");
        Type("ConnectionGroup", "Fairview");
        Press("ConnectionSave");
        var entry = Assert.Single(_list.Load());
        Assert.Equal(new RemoteConnection { Id = entry.Id, Name = "Web server", Kind = RemoteKind.Ssh, Address = "10.20.4.10", Port = 2222, User = "deploy", Group = "Fairview" }, entry);
        Assert.Equal(["Fairview", "Web server"], Names());
        Assert.False(Editing());

        Press("ConnectionAdd");   // the card is empty again
        Assert.Equal(("", "", "", ""), (Part<TextBox>("ConnectionName").Text, Part<TextBox>("ConnectionAddress").Text, Part<TextBox>("ConnectionPort").Text, Part<TextBox>("ConnectionGroup").Text));
    }

    private static void SshHasAUserAndRemoteDesktopAView()
    {
        Open();
        Press("ConnectionAdd");
        Assert.Equal((false, true), (Is("ConnectionUser"), Is("ConnectionView")));
        Assert.Equal("3389", Hint("ConnectionPort"));
        Choose("ConnectionKind", RemoteKind.Ssh);
        Assert.Equal((true, false), (Is("ConnectionUser"), Is("ConnectionView")));
        Assert.Equal("22", Hint("ConnectionPort"));

        // A user name typed for SSH isn't kept for Remote Desktop, which can't be given one.
        Type("ConnectionUser", "deploy");
        Choose("ConnectionKind", RemoteKind.Desktop);
        Choose("ConnectionView", RemoteView.AllMonitors);
        Type("ConnectionAddress", "fairview-dc01");
        Press("ConnectionSave");
        var entry = Assert.Single(_list.Load());
        Assert.Equal((RemoteKind.Desktop, "", RemoteView.AllMonitors, 0), (entry.Kind, entry.User, entry.View, entry.Port));
    }

    private static void WhatCannotBeUsedIsNamedAndNothingIsSaved()
    {
        Open();
        Press("ConnectionAdd");
        Choose("ConnectionKind", RemoteKind.Ssh);
        foreach (var (address, port, user, text) in new[]
        {
            ("", "", "", "Str_Remote_BadAddress"),
            ("-oProxyCommand=calc", "", "", "Str_Remote_BadAddress"),
            ("web01:22", "", "", "Str_Remote_BadAddress"),
            ("web01", "0", "", "Str_Remote_BadPort"),
            ("web01", "22 -v", "", "Str_Remote_BadPort"),
            ("web01", "", "-oProxyCommand=calc", "Str_Remote_BadUser"),
        })
        {
            Type("ConnectionAddress", address);
            Type("ConnectionPort", port);
            Type("ConnectionUser", user);
            Press("ConnectionSave");
            Assert.Null(_saved);
            string[] problems = [.. new[] { "Str_Remote_BadAddress", "Str_Remote_BadPort", "Str_Remote_BadUser" }.Where(key => Shown().Contains(Words(key)))];
            Assert.Equal([text], problems);
            Assert.True(Part<TextBox>("ConnectionGroup").TranslatePoint(new Point(), Part<TextBox>("ConnectionUser")).Y < 45, "What is wrong with one field pushes the others apart.");
            Assert.Equal((address, port, user), (Part<TextBox>("ConnectionAddress").Text, Part<TextBox>("ConnectionPort").Text, Part<TextBox>("ConnectionUser").Text));
        }
        Type("ConnectionUser", "deploy");
        Press("ConnectionSave");
        Assert.Single(_list.Load());
        Press("ConnectionAdd");
        Assert.DoesNotContain(Words("Str_Remote_BadUser"), Shown());
    }

    private static void ChangingKeepsTheNumber()
    {
        Open(Web, Files);
        Press("Change:" + Files.Id);
        Assert.Equal((RemoteKind.Desktop, RemoteView.Window), (Chosen("ConnectionKind"), Chosen("ConnectionView")));
        Assert.Equal(("File server", "10.20.4.12", "3390", "Fairview"), (Part<TextBox>("ConnectionName").Text, Part<TextBox>("ConnectionAddress").Text, Part<TextBox>("ConnectionPort").Text, Part<TextBox>("ConnectionGroup").Text));
        Type("ConnectionAddress", "10.20.4.13");
        Type("ConnectionPort", "");
        Press("ConnectionSave");
        Assert.Equal([Web, Files with { Address = "10.20.4.13", Port = 0 }], _list.Load());
        Press("Change:" + Web.Id);
        Assert.Equal((RemoteKind.Ssh, "deploy"), (Chosen("ConnectionKind"), Part<TextBox>("ConnectionUser").Text));
        Press("ConnectionCancel");
        Assert.False(Editing());
        Assert.Equal(Web, _list.Find(Web.Id));
    }

    private static void AGroupIsCompletedAndSpelledOneWay()
    {
        Open(Web, Backup);
        Press("ConnectionAdd");
        var group = Part<TextBox>("ConnectionGroup");
        Insert(group, "f");
        Assert.Equal(("fairview", "airview"), (group.Text, group.SelectedText));
        Insert(group, "a");
        Assert.Equal(("fairview", "irview"), (group.Text, group.SelectedText));
        Insert(group, "x");
        Assert.Equal(("fax", ""), (group.Text, group.SelectedText));

        Type("ConnectionGroup", "FAIRVIEW");
        Type("ConnectionAddress", "web02");
        Press("ConnectionSave");
        Assert.Equal(["Fairview", "Web server", "web02", "Lab", "backup.lab.example"], Names());
        Assert.Equal("Fairview", _list.Load().Single(entry => entry.Address == "web02").Group);
    }

    private static void EnterSavesAndEscapeCancels()
    {
        Open();
        Press("ConnectionAdd");
        Type("ConnectionAddress", "web01");
        Press(Part<TextBox>("ConnectionAddress"), Key.Enter);
        Assert.Equal("web01", Assert.Single(_list.Load()).Address);
        Press("ConnectionAdd");
        Type("ConnectionAddress", "web02");
        Press(Part<TextBox>("ConnectionAddress"), Key.Escape);
        Assert.Equal("", Part<TextBox>("ConnectionAddress").Text);
        var saved = Assert.Single(_list.Load());

        Press("Change:" + saved.Id);
        Assert.True(Editing());
        Type("ConnectionAddress", "web02");
        Press(Part<TextBox>("ConnectionAddress"), Key.Escape);
        Assert.False(Editing());
        Assert.Equal(("", saved), (Part<TextBox>("ConnectionAddress").Text, Assert.Single(_list.Load())));
    }

    private static void RemovingAsksFirst()
    {
        Open(Web, Desk);
        PcPage.Confirm = (_, question, _) => { Asked.Add(question); return false; };
        try { Press("Remove:" + Web.Id); }
        finally { PcPage.Confirm = (_, question, _) => { Asked.Add(question); return true; }; }
        Assert.Equal(2, _list.Load().Count);
        Press("Remove:" + Web.Id);
        Assert.Equal([Desk], _list.Load());
        Assert.Equal(["Front desk"], Names());
        Assert.All(Asked, question => Assert.Contains("Web server", question));
        Assert.Equal(2, Asked.Count);
    }

    private static void ConnectGoesByNumberAndSaysWhatIsWrong()
    {
        Open(Web, Desk);
        Press("Connect:" + Desk.Id);
        Assert.Equal([Desk.Id], Connected);
        _answer = "Str_Remote_Failed";
        Press("Connect:" + Web.Id);
        Assert.Equal([Desk.Id, Web.Id], Connected);
        Assert.Contains(Words("Str_Remote_Failed"), Shown());
        _answer = null;
        Press("Connect:" + Web.Id);
        Assert.DoesNotContain(Words("Str_Remote_Failed"), Shown());
    }

    private static void AWarningGoesOnceItsReasonIsGone()
    {
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".rdp");
        var office = new RemoteConnection { Name = "Office", File = file };
        Open(office, Desk);
        _answer = "Str_Remote_FileGone";
        Press("Connect:" + office.Id);
        _page.Refresh();
        Settle();
        Assert.Contains(Words(_answer), Shown());   // still gone
        System.IO.File.WriteAllText(file, "");
        try
        {
            _page.Refresh();
            Settle();
            Assert.DoesNotContain(Words(_answer), Shown());
        }
        finally { System.IO.File.Delete(file); }

        // Windows said no, which nothing on this page can check again. It stays until the entry is changed.
        _answer = "Str_Remote_Failed";
        Press("Connect:" + Desk.Id);
        _page.Refresh();
        Settle();
        Assert.Contains(Words(_answer), Shown());
        Press("Change:" + Desk.Id);
        Type("ConnectionAddress", "fairview-pc08");
        Press("ConnectionSave");
        Assert.DoesNotContain(Words(_answer), Shown());
    }

    private static void MissingProgramsAreNamedWhereTheyMatter()
    {
        RemoteConnections.Installed = _ => false;
        Open(Desk);
        Assert.Contains(Words("Str_Remote_NoDesktop"), Shown());
        Assert.DoesNotContain(Words("Str_Remote_NoSsh"), Shown());
        Press("ConnectionAdd");
        Choose("ConnectionKind", RemoteKind.Ssh);
        Assert.Contains(Words("Str_Remote_NoSsh"), Shown());
        Press("ConnectionGetSsh");
        Assert.Equal(["optionalfeatures"], Opened);
        RemoteConnections.Installed = _ => true;   // installed in the meantime
        _page.Refresh();
        Settle();
        Assert.DoesNotContain(Words("Str_Remote_NoSsh"), Shown());
        Assert.DoesNotContain(Words("Str_Remote_NoDesktop"), Shown());
    }

    private static void AnotherWindowsChangeShowsAndTheOpenCardStays()
    {
        Open(Web);
        Press("ConnectionAdd");
        Type("ConnectionAddress", "web02");
        new RemoteConnections(() => _saved, value => _saved = value).Put(Desk);
        _page.Refresh();
        Settle();
        Assert.Equal(["Front desk", "Fairview", "Web server"], Names());
        Assert.Equal("web02", Part<TextBox>("ConnectionAddress").Text);
        Press("ConnectionSave");
        Assert.Equal(3, _list.Load().Count);
    }

    private static void EverythingToPressHasAName()
    {
        Open(Web, Desk);
        Press("ConnectionAdd");
        foreach (var part in Parts<Control>().Where(part => part is Button or TextBox or ComboBox && part.Focusable && part.TemplatedParent == null))
            Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(part)?.GetName()), AutomationProperties.GetAutomationId(part) + " has no name.");
        foreach (string kind in new[] { "Connect:", "Change:", "Remove:" })
            Assert.Equal("Web server", AutomationProperties.GetHelpText(Part<Button>(kind + Web.Id)));
    }

    // Every row from edge to edge, every tile as wide as the others, and what to press in the same place on each.
    private static void TheTilesFillTheirRowsAtEveryWidth()
    {
        string[] groups = ["", "Fairview", "Fairview", "Fairview", "Lab", "Lab", "", "Office", "Home"];
        foreach (int count in Enumerable.Range(1, groups.Length))
        {
            _saved = null;
            Open([.. groups.Take(count).Select((group, at) => new RemoteConnection { Name = "PC " + at, Address = "fairview-pc" + at, Group = group })]);
            foreach (var (wide, high) in new[] { (560, 400), (900, 590), (1100, 590), (1880, 920) })
            {
                Settle(wide, high);
                string where = count + " at " + wide + ": ";
                var view = Parts<ScrollViewer>().Single(view => view.Content is StackPanel);
                double edge = view.ViewportWidth - 8;   // beside a scroll bar, when there is one
                Assert.True(view.ScrollableHeight > 0 || Math.Abs(view.ViewportWidth - wide) < 0.5, where + "room for a scroll bar that isn't there");
                var tiles = Places("Connection:");
                Assert.Equal(count, tiles.Count);
                foreach (var tile in tiles.Concat(Places("GroupAdd:")))
                    Assert.True(Math.Abs(tile.Height - tiles[0].Height) < 1.5, where + "one tile is " + tile.Height + " high, another " + tiles[0].Height);
                foreach (var tile in tiles) Assert.True(Math.Abs(tile.Width - tiles[0].Width) < 1.5, where + "one tile is " + tile.Width + " wide, another " + tiles[0].Width);
                Assert.True(tiles[0].Width >= 240, where + "a tile is only " + tiles[0].Width + " wide.");
                foreach (var row in tiles.Concat(Places("GroupAdd:")).GroupBy(tile => Math.Round(tile.Top)))
                {
                    var across = row.OrderBy(tile => tile.Left).ToList();
                    Assert.True(Math.Abs(across[0].Left - 8) < 1.5, where + "a row begins at " + across[0].Left);
                    Assert.True(Math.Abs(across[across.Count - 1].Right - edge) < 1.5, where + "a row ends at " + across[across.Count - 1].Right);
                    for (int i = 1; i < across.Count; i++) Assert.True(across[i].Left - across[i - 1].Right is > 3 and < 5, where + "a gap of " + (across[i].Left - across[i - 1].Right));
                }
                foreach (string kind in new[] { "Connect:", "Change:", "Remove:" })
                    Assert.True(Parts<Button>().Where(button => AutomationProperties.GetAutomationId(button).StartsWith(kind)).Select(button =>
                    {
                        var at = button.TranslatePoint(new Point(), TileAround(button));
                        return (Math.Round(at.X), Math.Round(at.Y));
                    }).Distinct().Count() == 1, where + kind + " isn't in the same place on every tile.");
            }
        }

        static Border TileAround(DependencyObject part)
        {
            while (part is not Border border || !AutomationProperties.GetAutomationId(border).StartsWith("Connection:")) part = VisualTreeHelper.GetParent(part);
            return (Border)part;
        }
    }

    // Its name once at the left edge, its tiles right under it, and nothing of another group beside them.
    private static void AGroupIsABlockOfItsOwn()
    {
        var entries = Enumerable.Range(10, 8).Select(at => new RemoteConnection { Address = "pc" + at, Group = at < 14 ? "Fairview" : at < 16 ? "Lab" : "" });
        foreach (var (wide, high) in new[] { (560, 400), (900, 590), (1100, 590), (1880, 920) })
        {
            _saved = null;
            Open([.. entries]);
            Settle(wide, high);
            Assert.Equal(["pc16", "pc17", "Fairview", "pc10", "pc11", "pc12", "pc13", "Lab", "pc14", "pc15"], Names());
            var names = Parts<TextBlock>().Where(text => Visible(text) && text.FontSize == 13 && Plain(text.Text) is "Fairview" or "Lab").Select(text => text.TranslatePoint(new Point(0, text.ActualHeight), _page)).ToList();
            Assert.Equal(2, names.Count);
            Assert.All(names, name => Assert.InRange(name.X, 8, 10));
            var tops = Places("Connection:").Select(tile => tile.Top).ToList();
            Assert.InRange(tops[2] - names[0].Y, 0, 8);
            Assert.InRange(tops[6] - names[1].Y, 0, 8);
            Assert.True(tops[1] < names[0].Y && tops[5] < names[1].Y, "A tile stands beside another group's name.");
        }
    }

    // What a group's last row has left adds one to it.
    private static void TheRoomInAGroupAddsToIt()
    {
        Open(Web, Files, Backup, Desk);
        Settle(1100, 590);
        Assert.Equal(["GroupAdd:", "GroupAdd:Fairview", "GroupAdd:Lab"], Parts<Border>().Select(AutomationProperties.GetAutomationId).Where(id => id.StartsWith("GroupAdd:")));
        Type("ConnectionAddress", "web02");
        Press("AddTo:Fairview");
        Assert.Equal(("web02", "Fairview", false), (Part<TextBox>("ConnectionAddress").Text, Part<TextBox>("ConnectionGroup").Text, Editing()));
        Press("ConnectionSave");
        Assert.Equal("Fairview", _list.Load().Single(entry => entry.Address == "web02").Group);
        Press("Change:" + Web.Id);
        Press("AddTo:");
        Assert.Equal(("", "", false), (Part<TextBox>("ConnectionAddress").Text, Part<TextBox>("ConnectionGroup").Text, Editing()));
    }

    private static void TheFormStandsUnderTheListAndTheImportUnderIt()
    {
        foreach (var entries in new RemoteConnection[][] { [], [Desk], [Web, Files, Backup, Desk] })
        {
            _saved = null;
            Open(entries);
            Settle(900, 1200);
            double foot = Places("Connection:").Select(tile => tile.Bottom).DefaultIfEmpty(70).Max(), name = At<TextBox>("ConnectionName");
            Assert.InRange(name - foot, 0, 60);
            Assert.True(At<Button>("ImportDesktop") > At<Button>("ConnectionSave"));
            Assert.False(Editing());
            Assert.Equal(3, new[] { "Str_Remote_HowDesktop", "Str_Remote_HowSsh", "Str_Remote_HowPassword" }.Count(key => Shown().Contains(Words(key))));
        }

        // Beside a line that wraps, one that doesn't stays level with its glyph.
        Settle(900, 1200);
        var lines = new[] { "Str_Remote_HowDesktop", "Str_Remote_HowSsh", "Str_Remote_HowPassword" }.Select(key => Parts<TextBlock>().Single(text => text.Text == Words(key))).ToArray();
        lines[0].Text += " " + lines[0].Text;   // as long as in some languages
        Settle(900, 1200);
        Assert.NotEqual(lines[0].ActualHeight, lines[1].ActualHeight);
        Assert.All(lines, line => Assert.Equal(Middle((FrameworkElement)((DockPanel)line.Parent).Children[0]), Middle(line), 1.0));

        static double Middle(FrameworkElement part) => part.TranslatePoint(new Point(0, part.ActualHeight / 2), _page).Y;
        static double At<T>(string id) where T : FrameworkElement => Part<T>(id).TranslatePoint(new Point(), _page).Y;
    }

    // ───────────────────────────── Import ─────────────────────────────

    private static readonly List<string> Read = [];

    /// <summary>A page whose three sources are made up. Each reading of one is written down.</summary>
    private static void OpenWith(RemoteFound found, IReadOnlyList<string>? picked = null, params RemoteConnection[] entries)
    {
        Read.Clear();
        Open(entries);
        _page.Sources = new(() => { Read.Add("desktop"); return found; }, () => { Read.Add("ssh"); return found; }, _ => { Read.Add("files"); return picked ?? []; });
    }

    private static RemoteFound Pcs(int leftOut, params string[] addresses) => new([.. addresses.Select(address => new RemoteConnection { Address = address })], leftOut);

    private static List<string> Offered() => [.. Parts<CheckBox>().Where(Visible).Select(AutomationProperties.GetAutomationId).Where(id => id.StartsWith("Import:")).Select(id => id.Substring(7))];

    private static void Tick(string id)
    {
        var box = Part<CheckBox>(id);
        box.IsChecked = box.IsChecked != true;
        box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Settle();
    }

    private static void NothingIsReadUntilItIsAskedForAndNothingAddedUntilItIsChosen()
    {
        OpenWith(Pcs(0, "fs_01", "FAIRVIEW-PC07", "new02"), null, Desk);
        Settle(1100, 590);
        _page.Refresh();
        Assert.Empty(Read);
        Assert.False(Is("ImportAdd"));

        Press("ImportDesktop");
        Assert.Equal(["desktop"], Read);
        Assert.Equal(["fs_01", "new02"], Offered());   // what is in the list already isn't offered
        Assert.Contains("fs_01", Shown());             // and an underscore is no shortcut
        Assert.Equal([Desk], _list.Load());
        Tick("Import:new02");
        Press("ImportAdd");
        Assert.Equal(["fairview-pc07", "fs_01"], _list.Load().Select(entry => entry.Address));
        Assert.False(Is("ImportAdd"));
        Assert.Contains("fs_01", Names());
    }

    private static void AllCanBeChosenAtOnceAndAnImportCalledOff()
    {
        OpenWith(Pcs(0, "one", "two"));
        Press("ImportSsh");
        Assert.Equal(["ssh"], Read);
        Assert.True(Part<CheckBox>("ImportAll").IsChecked);
        Tick("ImportAll");
        Assert.All(["one", "two"], name => Assert.False(Part<CheckBox>("Import:" + name).IsChecked));
        Assert.False(Part<Button>("ImportAdd").IsEnabled);
        Tick("Import:two");
        Assert.True(Part<Button>("ImportAdd").IsEnabled);
        Tick("Import:one");
        Assert.True(Part<CheckBox>("ImportAll").IsChecked);

        // The keyboard goes back to what opened the list, which is gone with everything in it.
        var room = FocusManager.GetFocusScope(_page);
        FocusManager.SetFocusedElement(room, null);
        Press("ImportCancel");
        Assert.False(Is("ImportAdd"));
        Assert.Empty(_list.Load());
        Assert.Same(Part<Button>("ImportSsh"), FocusManager.GetFocusedElement(room));
        Press("ImportDesktop");
        FocusManager.SetFocusedElement(room, null);
        Press(Part<CheckBox>("ImportAll"), Key.Escape);
        Assert.False(Is("ImportAdd"));
        Assert.Same(Part<Button>("ImportDesktop"), FocusManager.GetFocusedElement(room));
    }

    private static void WhatCannotBeImportedIsSaid()
    {
        OpenWith(Pcs(3, "fairview-pc07"), null, Desk);
        Press("ImportDesktop");
        Assert.Empty(Offered());
        Assert.Contains(Words("Str_Remote_NothingNew"), Shown());
        Assert.Contains(string.Format(Words("Str_Remote_LeftOut"), 3), Shown());
        Assert.False(Is("ImportAdd"));
        Press("Remove:" + Desk.Id);   // and not after that, when it may not be true anymore
        Assert.DoesNotContain(Words("Str_Remote_NothingNew"), Shown());

        OpenWith(Pcs(2, "one"));
        Press("ImportDesktop");
        Assert.DoesNotContain(Words("Str_Remote_NothingNew"), Shown());
        Assert.Contains(string.Format(Words("Str_Remote_LeftOut"), 2), Shown());
        Assert.True(Is("ImportAdd"));
    }

    private static void AFileStaysLinked()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ks-page-" + Guid.NewGuid().ToString("N")), file = Path.Combine(folder, "Office.rdp");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(file, "full address:s:fairview-dc01");
            OpenWith(Pcs(0), [file]);
            Press("ImportFiles");
            Assert.Equal(["files"], Read);
            Assert.Contains("Office", Shown());
            Press("ImportAdd");
            var entry = Assert.Single(_list.Load());
            Assert.Equal(file, entry.File);
            Assert.Equal(["Office"], Names());
            Assert.Contains("Office.rdp", Shown());

            // The rest is the file's own, so there is only a name and a group to change.
            Press("Change:" + entry.Id);
            Assert.Equal((true, true, false, false, false, false, false), (Is("ConnectionName"), Is("ConnectionGroup"), Is("ConnectionKind"), Is("ConnectionAddress"), Is("ConnectionPort"), Is("ConnectionUser"), Is("ConnectionView")));
            Assert.Equal(file, Plain(Part<TextBox>("ConnectionFile").Text));
            Type("ConnectionName", "Main office");
            Type("ConnectionGroup", "Fairview");
            Press("ConnectionSave");
            Assert.Equal(entry with { Name = "Main office", Group = "Fairview" }, Assert.Single(_list.Load()));
            Assert.True(Is("ConnectionAddress"));
            Assert.False(Is("ConnectionFile"));

            Press("ImportFiles");
            Assert.Contains(Words("Str_Remote_NothingNew"), Shown());
        }
        finally { Directory.Delete(folder, true); }
    }

    // As another program could have written it into the registry.
    private static void AFileThatCannotBeUsedIsSaidWhenItIsSaved()
    {
        var bad = new RemoteConnection { Name = "Bad", File = "C:\\a\" /v:other.rdp" };
        _saved = RemoteConnections.Serialize([bad]);
        Open();
        Press("Change:" + bad.Id);
        Press("ConnectionSave");
        Assert.True(Editing());
        Assert.Contains(Words("Str_Remote_Unusable"), Shown());
    }

    private static void TheTilesStayWhereTheyAreWhileAnImportIsOpen()
    {
        OpenWith(Pcs(0, [.. Enumerable.Range(1, 30).Select(at => "pc" + at)]), null, Web, Files, Backup, Desk);
        Settle(900, 590);
        var before = Places("Connection:").Select(tile => tile.Left).ToList();
        Press("ImportDesktop");
        Settle(900, 590);
        Assert.Equal(before.Distinct().Count(), Places("Connection:").Select(tile => tile.Left).Distinct().Count());
    }

    // A short list uses the height there is, and a long one the width, so there is less to scroll.
    private static void ALongListTakesMoreColumns()
    {
        foreach (var (count, across) in new[] { (5, 3), (40, 4) })
        {
            _saved = null;
            Open([.. Enumerable.Range(10, count).Select(at => new RemoteConnection { Address = "pc" + at })]);
            Settle(1100, 590);
            Assert.Equal(across, Places("Connection:").Select(tile => Math.Round(tile.Left)).Distinct().Count());
        }
    }

    // A form that says what is wrong is taller, and one that changes an entry may be lower.
    private static void TheTilesStayWhereTheyAreWhateverTheFormShows()
    {
        Open(Web, Files, Backup, Desk, new RemoteConnection { Address = "fairview-dc01", Group = "Fairview" });
        Settle(900, 590);
        var before = Places("Connection:");
        Press("ConnectionSave");   // nothing typed
        Settle(900, 590);
        Assert.Contains(Words("Str_Remote_BadAddress"), Shown());
        Assert.Equal(before.Select(tile => tile.Top), Places("Connection:").Select(tile => tile.Top));
        Press("Change:" + Web.Id);
        Settle(900, 590);
        Assert.Equal(Columns(before), Columns(Places("Connection:")));

        static int Columns(List<Rect> tiles) => tiles.Select(tile => Math.Round(tile.Left)).Distinct().Count();
    }

    // Also at once, not only after the next change of size.
    private static void NoRoomIsKeptForAScrollBarThatIsNotNeeded()
    {
        foreach (var (wide, high) in new[] { (900, 590), (1100, 590), (1880, 920) })
        {
            _saved = null;
            foreach (var entry in new[] { Desk }) Assert.Equal(RemoteField.None, _list.Put(entry));
            _page = new ConnectionsControl(_list);
            _page.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
            _page.Refresh();
            Views.Pump(15);
            var size = new Size(wide, high);
            _page.Measure(size);
            _page.Arrange(new Rect(size));
            _page.UpdateLayout();
            var view = Parts<ScrollViewer>().Single(view => view.Content is StackPanel);
            Assert.Equal((0, wide), (view.ScrollableHeight, view.ViewportWidth));
        }
    }

    private static void AddKeepsWhatWasTypedForANewOne()
    {
        Open(Web);
        Type("ConnectionAddress", "web02");
        Press("ConnectionAdd");
        Assert.Equal("web02", Part<TextBox>("ConnectionAddress").Text);
        Press("Change:" + Web.Id);
        Press("ConnectionAdd");
        Assert.Equal(("", false), (Part<TextBox>("ConnectionAddress").Text, Editing()));
    }

    /// <summary>Where the boxes whose name begins so are on the page.</summary>
    private static List<Rect> Places(string id) => [.. Parts<Border>().Where(part => AutomationProperties.GetAutomationId(part).StartsWith(id) && Visible(part))
        .Select(part => new Rect(part.TranslatePoint(new Point(), _page), part.RenderSize))];

    // ───────────────────────────── Helpers ─────────────────────────────

    private static void Open(params RemoteConnection[] entries)
    {
        foreach (var entry in entries) Assert.Equal(RemoteField.None, _list.Put(entry));
        _page = new ConnectionsControl(_list) { Connect = id => { Connected.Add(id); return _answer; } };
        _page.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");   // the window's, whose words are wide
        _page.Refresh();
        Settle();
    }

    private static void Settle(double wide = 900, double high = 700)
    {
        var size = new Size(wide, high);
        for (int i = 0; i < 2; i++)
        {
            Views.Pump(15);
            _page.Measure(size);
            _page.Arrange(new Rect(size));
            _page.UpdateLayout();
        }
    }

    private static string Words(string key) => MainWindow.LocStatic(key);

    private static IEnumerable<T> Parts<T>() where T : DependencyObject => MenuBarTabBlendScenario.Descendants<T>(_page);

    private static T Part<T>(string id) where T : FrameworkElement => Parts<T>().Single(part => AutomationProperties.GetAutomationId(part) == id && Visible(part));

    private static bool Is(string id) => Parts<FrameworkElement>().Any(part => AutomationProperties.GetAutomationId(part) == id && Visible(part));

    // The form is always there. It is empty and adds one, until an entry is changed in it, which can be called off.
    private static bool Editing() => Is("ConnectionCancel");

    // IsVisible needs a window.
    private static bool Visible(DependencyObject? part)
    {
        for (; part != null; part = VisualTreeHelper.GetParent(part)) if (part is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static List<string> Shown() => [.. Parts<TextBlock>().Where(Visible).Select(text => Plain(text.Text)).Where(text => text.Length > 0)];

    /// <summary>The headings and the names of the tiles, in reading order.</summary>
    private static List<string> Names()
    {
        var names = new List<string>();
        foreach (var part in Parts<FrameworkElement>().Where(Visible))
            if (part is PcRow row && MenuBarTabBlendScenario.Descendants<Button>(row).Any(button => AutomationProperties.GetAutomationId(button).StartsWith("Connect:"))) names.Add(Plain(row.Title.Text));
            else if (part is TextBlock { FontSize: 13 } heading && heading.FontWeight == FontWeights.SemiBold) names.Add(Plain(heading.Text));
        return names;
    }

    private static string Plain(string text) => new([.. text.Where(c => c is not ((>= '\u2066' and <= '\u2069') or '\u200E' or '\u200F'))]);

    private static void Press(string id) { Views.Click(Part<Button>(id)); Settle(); }

    private static void Search(string words) { Part<TextBox>("ConnectionSearch").Text = words; Settle(); }

    private static void Type(string id, string text) => Part<TextBox>(id).Text = text;

    private static string? Hint(string id) => KillerFamily.Controls.InputContentHost.GetHint(Part<TextBox>(id));

    private static void Choose(string id, object value)
    {
        var box = Part<ComboBox>(id);
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().Single(item => value.Equals(item.Tag));
        Settle();
    }

    private static object? Chosen(string id) => (Part<ComboBox>(id).SelectedItem as ComboBoxItem)?.Tag;

    // As typed: over what is selected.
    private static void Insert(TextBox box, string text)
    {
        var typed = new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, text)) { RoutedEvent = UIElement.PreviewTextInputEvent };
        box.RaiseEvent(typed);
        if (typed.Handled) return;
        int at = box.SelectionStart;
        box.SelectedText = text;
        box.Select(at + text.Length, 0);
    }

    private static void Press(UIElement on, Key key)
    {
        on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new NoWindow(), 0, key) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        Settle();
    }

    // A key has to come from somewhere.
    private sealed class NoWindow : PresentationSource
    {
        public override Visual? RootVisual { get; set; }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }
}

public static class ConnectionsPictureScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            LayoutDirection.Install();
            RemoteConnections.Installed = path => !path.EndsWith("ssh.exe", StringComparison.OrdinalIgnoreCase) || Environment.GetEnvironmentVariable("KILLERSHELL_UI_NOSSH") == null;
            foreach (string look in (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS 100 900").Split(','))
            {
                string[] wanted = look.Trim().Split(' ');
                var theme = (Theme)Enum.Parse(typeof(Theme), wanted[0]);
                double scale = double.Parse(wanted[2], CultureInfo.InvariantCulture) / 100, wide = double.Parse(wanted[3], CultureInfo.InvariantCulture);
                ThemeManager.LoadDict(theme, Accent.Blue);
                LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), wanted[1]));
                ThemeManager.LoadDict(theme, Accent.Blue);   // a new language loads the current theme again
                double high = wanted.Length > 4 ? double.Parse(wanted[4], CultureInfo.InvariantCulture) : 590;
                foreach (string state in new[] { "list", "one", "none", "many", "wrong", "change", "import", "nothing", "linked" })
                {
                    var made = RemoteConnections.Demo();
                    var entries = RemoteConnections.Sorted(made.Load()).ToList();
                    if (state is "one" or "none") foreach (var entry in entries.Skip(state == "one" ? 1 : 0)) made.Remove(entry.Id);
                    if (state == "many") for (int i = 0; i < 30; i++) made.Put(new RemoteConnection { Name = "Station " + (i + 1), Address = "fairview-pc" + (i + 10), Group = i < 14 ? "Fairview" : "Harbor clinic" });
                    var linked = new RemoteConnection { File = @"C:\Users\demo\Documents\Customers\Harbor clinic.rdp", Group = "Lab" };
                    if (state == "linked") made.Put(linked);
                    var page = new ConnectionsControl(made) { FlowDirection = LayoutDirection.Current, Sources = RemoteSources.Demo };
                    if (state == "nothing") page.Sources = RemoteSources.Demo with { Desktop = () => new([], 2) };
                    // What a pane has under every tool page.
                    var room = new Grid { Width = wide, Height = high, Children = { page } };
                    room.SetResourceReference(Panel.BackgroundProperty, "MenuBackgroundBrush");
                    TextOptions.SetTextFormattingMode(room, TextFormattingMode.Display);
                    room.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
                    if (scale != 1) VisualTreeHelper.SetRootDpi(room, new DpiScale(scale, scale));
                    page.Refresh();
                    Lay();
                    if (state is "change" or "linked" or "import" or "nothing")
                    {
                        string press = state switch { "change" => "Change:" + entries[0].Id, "linked" => "Change:" + linked.Id, _ => "ImportDesktop" };
                        Views.Click(MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == press));
                        Lay();
                    }
                    if (state == "wrong")
                    {
                        var kind = MenuBarTabBlendScenario.Descendants<ComboBox>(page).Single(box => AutomationProperties.GetAutomationId(box) == "ConnectionKind");
                        kind.SelectedIndex = 1;
                        Lay();
                        Views.Click(MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == "ConnectionSave"));
                        Lay();
                    }
                    Views.Save(room, $"connections-{state}-{string.Join("-", wanted)}".ToLowerInvariant(), scale);

                    void Lay()
                    {
                        Views.Pump(150);
                        room.Measure(new Size(wide, high));
                        room.Arrange(new Rect(0, 0, wide, high));
                        room.UpdateLayout();
                    }
                }
            }
        }
        finally { app.Shutdown(); }
    }
}
