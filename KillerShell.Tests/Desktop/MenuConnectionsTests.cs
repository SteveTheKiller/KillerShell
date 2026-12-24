using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The saved connections in the KillerShell menu. The menu is built and never shown, and stand-ins take the place of what it
// starts, so nothing opens. The connections are made up.
public sealed class MenuConnectionsTests
{
    [Fact]
    public Task TheMenuHasTheSavedConnectionsAndOpensThem() => RuntimeComponentProcess.Run(nameof(MenuConnectionsScenario), 120000);

    /// <summary>The menu in the middle of the screen and beside the bar, for a look such as "Dark EnUS".</summary>
    [EvidenceFact]
    public Task PicturesOfTheMenu() => RuntimeComponentProcess.Run(nameof(MenuConnectionsPictureScenario), 120000);
}

public static class MenuConnectionsScenario
{
    private static readonly string Mstsc = Path.Combine(Environment.SystemDirectory, "mstsc.exe");
    private static readonly RemoteConnection
        Desk = new() { Name = "Front desk", Address = "fairview-pc07" },
        Files = new() { Name = "File server", Address = "10.20.4.12", Port = 3390, Group = "Fairview" },
        Web = new() { Name = "Web server", Kind = RemoteKind.Ssh, Address = "10.20.4.10", User = "deploy", Group = "Fairview" },
        Backup = new() { Kind = RemoteKind.Ssh, Address = "backup.lab.example", Group = "Lab" },
        Lab = new() { Name = "Lab PC", Address = "lab-pc01", Group = "Lab" };

    private static readonly Dictionary<string, string> Settings = [];
    private static readonly List<RemoteStart> Programs = [];
    private static readonly List<string> Tabs = [];

    private static string? Saved(string key) => Settings.TryGetValue(key, out string value) ? value : null;
    private static string? Open(string number) => BarConnections.Open(Saved, (key, value) => Settings[key] = value, number, IntPtr.Zero);
    private static IReadOnlyList<string> Recent => LauncherList.Recent(Saved(RemoteConnections.RecentSetting));

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        var app = RuntimeComponentProcess.StartApplication();
        var failures = new List<string>();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            MainWindow.StartProgram = Programs.Add;
            BarConnections.OpenTab = Tabs.Add;
            RemoteConnections.Installed = _ => true;
            Action[] cases =
            [
                RemoteDesktopStartsAndIsRemembered, SshGoesToATab, OnlyTheNumberOfASavedEntryOpensAnything, WhatCannotOpenSaysWhy,
                ATabGoesToTheWindowInFrontOrToANewOne, TheMenuShowsTheOnesUsedLast, BesideTheBarTheyAreOneRow, ATileOpensItsConnection,
                TheyShareARowWithTheKillerAppsWhereBothFit, TheMenuFindsThem, ThePageOpensFromTheMenu, TheCardSaysWhyAndLeadsToThePage,
            ];
            foreach (var one in cases)
            {
                Settings.Clear();
                Programs.Clear();
                Tabs.Clear();
                Save(Desk, Files, Web, Backup, Lab);
                try { one(); }
                catch (Exception error) { failures.Add(one.Method.Name + ": " + error); }
            }
        }
        finally { app.Shutdown(); }
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    private static void Save(params RemoteConnection[] entries) => Settings[RemoteConnections.Setting] = RemoteConnections.Serialize(entries);
    private static void Used(params RemoteConnection[] entries)
    {
        foreach (var entry in entries) Settings[RemoteConnections.RecentSetting] = LauncherList.Remember(Saved(RemoteConnections.RecentSetting), entry.Id);
    }

    private static void RemoteDesktopStartsAndIsRemembered()
    {
        Assert.Null(Open(Files.Id));
        Assert.Null(Open(Desk.Id));
        Assert.Equal([new RemoteStart(Mstsc, "/v:10.20.4.12:3390 /f"), new RemoteStart(Mstsc, "/v:fairview-pc07 /f")], Programs);
        Assert.Equal([Desk.Id, Files.Id], Recent);
        Assert.Empty(Tabs);
    }

    private static void SshGoesToATab()
    {
        Assert.Null(Open(Web.Id));
        Assert.Equal([Web.Id], Tabs);
        Assert.Empty(Programs);
    }

    // A pin, or a program of this account that writes one, can hold anything.
    private static void OnlyTheNumberOfASavedEntryOpensAnything()
    {
        foreach (string number in new[] { "", "x", Guid.NewGuid().ToString("N"), Web.Id + " --terminal-profile x", " " + Web.Id, Web.Id.ToUpperInvariant() + "\"", Desk.Address })
            Assert.Equal("Str_Remote_Gone", Open(number));
        Save(Web with { Address = "-oProxyCommand=calc" });
        Assert.Equal("Str_Remote_Unusable", Open(Web.Id));
        Assert.Empty(Tabs);
        Assert.Empty(Programs);
        Assert.Empty(Recent);
    }

    private static void WhatCannotOpenSaysWhy()
    {
        try
        {
            RemoteConnections.Installed = _ => false;
            Assert.Equal(("Str_Remote_NoSsh", "Str_Remote_NoDesktop"), (Open(Web.Id), Open(Desk.Id)));
            RemoteConnections.Installed = _ => true;
            MainWindow.StartProgram = _ => throw new System.ComponentModel.Win32Exception(5);
            Assert.Equal("Str_Remote_Failed", Open(Desk.Id));
        }
        finally { (RemoteConnections.Installed, MainWindow.StartProgram) = (_ => true, Programs.Add); }
        Assert.Empty(Tabs);
        Assert.Empty(Recent);
    }

    private static void ATabGoesToTheWindowInFrontOrToANewOne()
    {
        var asked = new List<string>();
        var started = new List<string>();
        BarConnections.OpenTabIn(Web.Id, arguments => { asked.Add(arguments); return true; }, started.Add);
        Assert.Equal(["--connection " + Web.Id], asked);
        Assert.Empty(started);
        BarConnections.OpenTabIn(Web.Id, _ => false, started.Add);
        Assert.Equal(["--new-window --connection " + Web.Id], started);
    }

    private static void TheMenuShowsTheOnesUsedLast()
    {
        foreach (bool center in new[] { true, false })
        {
            Settings.Remove(RemoteConnections.RecentSetting);
            var menu = new Menu(center);
            Assert.Empty(menu.Tiles("LauncherConnection"));
            Assert.DoesNotContain("Remote connections", menu.Headings);

            Used(Backup, Desk, Web);
            menu.Fill();
            // One without a name goes by its address.
            Assert.Equal(["Web server", "Front desk", "backup.lab.example"], menu.Tiles("LauncherConnection").Select(AutomationProperties.GetName));
            Assert.Contains("Remote connections", menu.Headings);
            Assert.Equal("deploy@10.20.4.10", menu.Tiles("LauncherConnection")[0].ToolTip);

            Save(Desk with { Name = "Reception" }, Web);   // renamed, and one removed
            menu.Fill();
            Assert.Equal(["Web server", "Reception"], menu.Tiles("LauncherConnection").Select(AutomationProperties.GetName));
            Save(Desk, Files, Web, Backup, Lab);
            menu.Leave();
        }
    }

    private static void BesideTheBarTheyAreOneRow()
    {
        Used(Desk, Files, Web, Backup, Lab);
        var beside = new Menu(center: false);
        Assert.Equal(["Lab PC", "backup.lab.example", "Web server"], beside.Tiles("LauncherConnection").Select(AutomationProperties.GetName));
        beside.Leave();
        var middle = new Menu(center: true);
        Assert.Equal(5, middle.Tiles("LauncherConnection").Count);
        Assert.Single(middle.Tiles("LauncherConnection").Select(tile => middle.Place(tile).Y).Distinct());
        middle.Leave();
    }

    private static void ATileOpensItsConnection()
    {
        Used(Web, Desk);
        var menu = new Menu(center: true);
        menu.Tiles("LauncherConnection")[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([new RemoteStart(Mstsc, "/v:fairview-pc07 /f")], Programs);
        menu.Tiles("LauncherConnection")[1].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([Web.Id], Tabs);
        menu.Leave();
    }

    private static void TheyShareARowWithTheKillerAppsWhereBothFit()
    {
        Used(Web, Desk);
        foreach (var (killers, together) in new[] { (2, true), (4, true), (7, false) })
        {
            var menu = new Menu(center: true, killers);
            var connections = menu.Tiles("LauncherConnection");
            var apps = menu.Tiles("LauncherKiller");
            Assert.Equal((2, killers), (connections.Count, apps.Count));
            Assert.Equal(together, menu.Place(connections[0]).Y == menu.Place(apps[0]).Y);
            var all = connections.Concat(apps).Select(menu.Place).ToList();
            Assert.All(all, tile => Assert.True(tile.Left >= 0 && tile.Right <= menu.Width, killers + ": a tile leaves the menu at " + tile));
            for (int i = 0; i < all.Count; i++)
                for (int other = i + 1; other < all.Count; other++)
                    Assert.True(Rect.Intersect(all[i], all[other]) is { IsEmpty: true } or { Width: < 1 } or { Height: < 1 }, killers + ": two tiles overlap.");
            menu.Leave();
        }
    }

    private static void TheMenuFindsThem()
    {
        foreach (bool center in new[] { true, false })
        {
            var menu = new Menu(center);
            foreach (var (typed, expected) in new[] { ("front", "Front desk"), ("pc07", "Front desk"), ("10.20.4.12", "File server"), ("web fairview", "Web server"), ("fairview deploy", "Web server") })
                Assert.Equal(expected, menu.Find(typed).First().Name);
            Assert.Equal(["File server", "Web server"], menu.Find("fairview").Where(line => line.Row.App?.Connection?.Group == "Fairview").Select(line => line.Name).OrderBy(name => name));
            // Beside the bar the list is too narrow for the address as well.
            Assert.Equal(center ? "deploy@10.20.4.10" : "", menu.Find("web server").First().Row.Detail);
            Assert.Equal("", menu.Find("backup.lab").First().Row.Detail);   // it is the name already
            menu.Leave();
        }
    }

    private static void ThePageOpensFromTheMenu()
    {
        var menu = new Menu(center: false);
        Assert.Equal("Remote connections", AutomationProperties.GetName(menu.Tiles("Launcher_connections").Single()));
        Assert.Equal("--connections", menu.Find("remote connections").First().Row.Tool?.Arguments);
        menu.Leave();
    }

    private static void TheCardSaysWhyAndLeadsToThePage()
    {
        bool page = false;
        var card = BarConnections.Refused("Front desk", "Str_Remote_NoDesktop", () => page = true);
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
        var texts = MenuBarTabBlendScenario.Descendants<TextBlock>(card).Select(text => text.Text).ToList();
        Assert.Contains("Front desk", texts);
        Assert.True(card.ActualWidth > 276, "The card is too narrow to read: " + card.ActualWidth);
        Assert.Contains("Windows' Remote Desktop Connection isn't installed on this PC.", texts);
        MenuBarTabBlendScenario.Descendants<ButtonBase>(card).Single(tile => AutomationProperties.GetName(tile) == "Remote connections").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Views.Pump(100);
        Assert.True(page);
    }

    /// <summary>The menu as it fills itself for a screen of 1920x1080, laid out without its window.</summary>
    internal sealed class Menu
    {
        private static readonly DesktopNative.Rect Screen = new() { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        private static readonly string[] Killers = ["Killendar", "KillerBench", "KillerMCP", "KillerNotes", "KillerPDF", "KillerScan", "KillerShot"];

        private readonly Launcher _launcher;
        private readonly bool _center;

        internal Menu(bool center, int killers = 0, LauncherSources? sources = null, IEnumerable<InstalledApp>? apps = null)
        {
            _center = center;
            InstalledApp[] all = [.. apps ?? [new("Notepad", "Notepad", @"C:\Windows\System32\notepad.exe")], .. Killers.Take(killers).Select(name => new InstalledApp(name, name, ""))];
            _launcher = new Launcher(new InstalledApps(all), Saved, (key, value) => Settings[key] = value, sources);
            Fill();
        }

        internal FrameworkElement Content => (FrameworkElement)_launcher.Content;
        internal double Width { get; private set; }

        internal void Fill()
        {
            _launcher.Fill(Screen, _center);
            Lay();
        }

        internal void Lay()
        {
            var size = _center ? _launcher.AroundTiles() is var place ? new Size(place.Width, place.Height) : default : new Size(640, 660);
            Width = size.Width;
            Content.Measure(size);
            Content.Arrange(new Rect(size));
            Content.UpdateLayout();
        }

        internal List<Button> Tiles(string id) => [.. MenuBarTabBlendScenario.Descendants<Button>(Content).Where(button => AutomationProperties.GetAutomationId(button) == id)];

        internal IEnumerable<string> Headings => MenuBarTabBlendScenario.Descendants<TextBlock>(Content).Where(text => text.FontWeight == FontWeights.Bold).Select(text => text.Text);

        internal Rect Place(FrameworkElement tile) => new(tile.TranslatePoint(new Point(), Content), tile.RenderSize);

        internal IReadOnlyList<Launcher.Line> Find(string typed)
        {
            MenuBarTabBlendScenario.Descendants<TextBox>(Content).Single(box => AutomationProperties.GetAutomationId(box) == "LauncherSearch").Text = typed;
            return [.. MenuBarTabBlendScenario.Descendants<ListBox>(Content).Single().Items.Cast<Launcher.Line>()];
        }

        internal void Leave() => _launcher.Leave();
    }

    /// <summary>Fills the settings for pictures: the demo's connections, of which these were used last.</summary>
    internal static void Demo(params string[] used)
    {
        var entries = RemoteConnections.Demo().Load();
        Save([.. entries]);
        Used([.. used.Select(name => entries.Single(entry => entry.Name == name))]);
    }

    internal static void Set(string key, string value) => Settings[key] = value;
}

public static class MenuConnectionsPictureScenario
{
    private static readonly (string Name, string File)[] Programs =
    [
        ("Notepad", "notepad.exe"), ("Paint", "mspaint.exe"), ("Command Prompt", "cmd.exe"), ("Task Manager", "taskmgr.exe"), ("Character Map", "charmap.exe"),
        ("System Information", "msinfo32.exe"), ("Event Viewer", "eventvwr.exe"), ("Disk Cleanup", "cleanmgr.exe"),
    ];

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string[] look = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS").Split(' ');
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), look[1]));
            ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), look[0]), Accent.Blue);
            RemoteConnections.Installed = _ => true;
            InstalledApp[] apps = [.. Programs.Select(program => new InstalledApp(program.Name, program.Name, Path.Combine(Environment.SystemDirectory, program.File)))];
            MenuConnectionsScenario.Demo("Backup", "File server", "Web server", "Front desk");
            MenuConnectionsScenario.Set(LauncherList.PinsSetting, TaskPins.Save([.. apps.Take(5).Select(one => new TaskApp(one.Id, one.Name, one.Target))]));
            var windows = apps.Skip(4).Select(one => new OpenWindow(IntPtr.Zero, one.Name, IntPtr.Zero, false, new TaskApp(one.Id, one.Name, one.Target))).ToList();
            foreach (var (name, center, killers, open) in new[] { ("center-few", true, 3, 1), ("center-many", true, 7, 4), ("center-alone", true, 0, 1), ("bar", false, 3, 0) })
            {
                var menu = new MenuConnectionsScenario.Menu(center, killers, new LauncherSources(() => [.. windows.Take(open)]), apps);
                Take(menu, name);
                if (name is "center-few" or "bar")
                {
                    menu.Find("fairview");
                    menu.Lay();
                    Take(menu, name + "-found");
                }
                menu.Leave();
            }
            var card = BarConnections.Refused("Web server", "Str_Remote_NoSsh", () => { });
            card.FlowDirection = LayoutDirection.Current;   // which it has from the tile it opens on
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            foreach (var root in MenuBarTabBlendScenario.Descendants<Grid>(card).Where(part => part.Name == "MenuRoot")) { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; }
            Views.Save(card, "card-" + string.Join("-", look).ToLowerInvariant());
        }
        finally { app.Shutdown(); }

        void Take(MenuConnectionsScenario.Menu menu, string name)
        {
            menu.Content.FlowDirection = LayoutDirection.Current;   // which its window has from Windows' side
            Views.Pump(700);   // the icons come in
            menu.Lay();
            Views.Save(menu.Content, name + "-" + string.Join("-", look).ToLowerInvariant());
        }
    }
}
