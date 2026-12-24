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
                AnotherWindowsChangeShowsAndTheOpenCardStays, EverythingToPressHasAName, AWideTabUsesItsWidth,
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
            Assert.True(Editing());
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
        Assert.False(Editing());
        Assert.Single(_list.Load());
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

    private static void AWideTabUsesItsWidth()
    {
        Open(Web, Files, Backup, Desk);
        foreach (var (wide, across) in new[] { (460, 1), (900, 2), (1400, 3) })
        {
            Settle(wide);
            double one = Place(Files), two = Place(Web);
            Assert.Equal(across > 1, two > one + 100);
            foreach (var button in Parts<Button>().Where(button => button.IsVisible || button.ActualWidth > 0))
            {
                double right = button.TranslatePoint(new Point(button.ActualWidth, 0), _page).X;
                Assert.True(right <= wide + 0.5, AutomationProperties.GetAutomationId(button) + " ends at " + right.ToString(CultureInfo.InvariantCulture) + " of " + wide);
            }
        }

        static double Place(RemoteConnection entry) => Part<Button>("Connect:" + entry.Id).TranslatePoint(new Point(), _page).X;
    }

    // ───────────────────────────── Helpers ─────────────────────────────

    private static void Open(params RemoteConnection[] entries)
    {
        foreach (var entry in entries) Assert.Equal(RemoteField.None, _list.Put(entry));
        _page = new ConnectionsControl(_list) { Connect = id => { Connected.Add(id); return _answer; } };
        _page.Refresh();
        Settle();
    }

    private static void Settle(double wide = 900)
    {
        Views.Pump(30);
        var size = new Size(wide, 700);
        _page.Measure(size);
        _page.Arrange(new Rect(size));
        _page.UpdateLayout();
    }

    private static string Words(string key) => MainWindow.LocStatic(key);

    private static IEnumerable<T> Parts<T>() where T : DependencyObject => MenuBarTabBlendScenario.Descendants<T>(_page);

    private static T Part<T>(string id) where T : FrameworkElement => Parts<T>().Single(part => AutomationProperties.GetAutomationId(part) == id && Visible(part));

    private static bool Is(string id) => Parts<FrameworkElement>().Any(part => AutomationProperties.GetAutomationId(part) == id && Visible(part));

    private static bool Editing() => Is("ConnectionSave");

    // IsVisible needs a window.
    private static bool Visible(DependencyObject? part)
    {
        for (; part != null; part = VisualTreeHelper.GetParent(part)) if (part is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static List<string> Shown() => [.. Parts<TextBlock>().Where(Visible).Select(text => Plain(text.Text)).Where(text => text.Length > 0)];

    /// <summary>The headings and the names of the rows, from top to bottom.</summary>
    private static List<string> Names()
    {
        var names = new List<string>();
        foreach (var part in Parts<FrameworkElement>().Where(Visible))
            if (part is PcRow row && MenuBarTabBlendScenario.Descendants<Button>(row).Any(button => AutomationProperties.GetAutomationId(button).StartsWith("Connect:"))) names.Add(Plain(row.Title.Text));
            else if (part is TextBlock { FontSize: 14 } heading && heading.FontWeight == FontWeights.SemiBold) names.Add(Plain(heading.Text));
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
                foreach (string state in new[] { "list", "add", "desktop" })
                {
                    var page = new ConnectionsControl(RemoteConnections.Demo()) { FlowDirection = LayoutDirection.Current };
                    // What a pane has under every tool page.
                    var room = new Grid { Width = wide, Height = 620, Children = { page } };
                    room.SetResourceReference(Panel.BackgroundProperty, "MenuBackgroundBrush");
                    TextOptions.SetTextFormattingMode(room, TextFormattingMode.Display);
                    room.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
                    if (scale != 1) VisualTreeHelper.SetRootDpi(room, new DpiScale(scale, scale));
                    page.Refresh();
                    Lay();
                    if (state != "list")
                    {
                        Views.Click(MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == "ConnectionAdd"));
                        Lay();
                    }
                    if (state == "add")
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
                        room.Measure(new Size(wide, 620));
                        room.Arrange(new Rect(0, 0, wide, 620));
                        room.UpdateLayout();
                    }
                }
            }
        }
        finally { app.Shutdown(); }
    }
}
