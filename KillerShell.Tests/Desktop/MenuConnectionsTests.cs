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

    internal static string? Saved(string key) => Settings.TryGetValue(key, out string value) ? value : null;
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
                ItsCardPinsItToTheMenuAndTheTaskbar, PinsHaveTheNamesOfToday, ARemovedOneStaysPinnedAndSaysSo, WhatAPinSaysIsNeverStarted, ThePinnedButtonsCardConnects,
                TheIconsFollowTheTheme,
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
        var card = Lay(BarConnections.Refused("Front desk", "Str_Remote_NoDesktop", () => page = true));
        var texts = MenuBarTabBlendScenario.Descendants<TextBlock>(card).Select(text => text.Text).ToList();
        Assert.Contains("Front desk", texts);
        Assert.True(card.ActualWidth > 276, "The card is too narrow to read: " + card.ActualWidth);
        Assert.Contains("Windows' Remote Desktop Connection isn't installed on this PC.", texts);
        Press(card, "Remote connections");
        Assert.True(page);
    }

    private static void ItsCardPinsItToTheMenuAndTheTaskbar()
    {
        Settings[TaskPins.Setting] = @"notes|C:\Apps\Notes.exe|Notes";   // as the versions before this one saved them
        Settings[LauncherList.PinsSetting] = "Notepad||Notepad";
        Used(Desk, Web);
        var menu = new Menu(center: true);
        var web = menu.Find("web server").First().Row.App!;
        var card = Lay(menu.CardOf(web));
        Assert.Equal(["Connect", "Remote connections", "Pin to launcher", "Pin to taskbar"], Names(card));
        Press(card, "Pin to launcher");
        Press(Lay(menu.CardOf(web)), "Pin to taskbar");

        var pin = new TaskApp("connection:" + Web.Id, "Web server", RemoteConnections.Program(RemoteKind.Ssh));
        Assert.Equal([new TaskApp("notes", "Notes", @"C:\Apps\Notes.exe"), pin], TaskPins.Load(Saved(TaskPins.Setting)));
        Assert.Equal([new TaskApp("Notepad", "Notepad", ""), pin], TaskPins.Load(Saved(LauncherList.PinsSetting)));
        menu.Find("");
        menu.Fill();
        // Once is enough: a pinned one isn't among the ones used last too.
        Assert.Equal(["Notepad", "Web server"], menu.Tiles("LauncherPin").Select(AutomationProperties.GetName));
        Assert.Equal(["Front desk"], menu.Tiles("LauncherConnection").Select(AutomationProperties.GetName));
        menu.Tiles("LauncherPin")[1].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([Web.Id], Tabs);

        Press(Lay(menu.CardOf(web)), "Unpin from launcher");
        Press(Lay(menu.CardOf(web)), "Unpin from taskbar");
        Assert.Equal(("Notepad||Notepad", @"notes|C:\Apps\Notes.exe|Notes"), (Saved(LauncherList.PinsSetting), Saved(TaskPins.Setting)));
        menu.Leave();
    }

    private static void PinsHaveTheNamesOfToday()
    {
        TaskApp notes = new("notes", "Notes", @"C:\Apps\Notes.exe"), pin = new("connection:" + Web.Id, "Web server", RemoteConnections.Program(RemoteKind.Ssh));
        Save(Web with { Name = "New name", Kind = RemoteKind.Desktop, User = "" });
        Assert.Equal([notes, new TaskApp(pin.Id, "New name", Mstsc)], BarConnections.Today([notes, pin], Saved));
        Settings[LauncherList.PinsSetting] = TaskPins.Save([pin]);
        var menu = new Menu(center: false);
        Assert.Equal("New name", AutomationProperties.GetName(menu.Tiles("LauncherPin").Single()));
        menu.Leave();
    }

    private static void ARemovedOneStaysPinnedAndSaysSo()
    {
        var pin = new TaskApp("connection:" + Web.Id, "Web server", RemoteConnections.Program(RemoteKind.Ssh));
        Settings[LauncherList.PinsSetting] = TaskPins.Save([pin]);
        Save(Desk);
        Assert.Equal([pin], BarConnections.Today([pin], Saved));
        var menu = new Menu(center: true);
        Assert.Equal("Web server", AutomationProperties.GetName(menu.Tiles("LauncherPin").Single()));
        Assert.DoesNotContain(menu.Find("web server"), line => line.Row.App?.Connection != null);   // only the pin is left of it

        Assert.Equal("Str_Remote_Gone", Open(BarConnections.NumberIn(pin.Id)!));
        var gone = BarConnections.OfPin(pin, [])!;
        var card = Lay(menu.RefusedCard(gone, "Str_Remote_Gone"));
        Assert.Equal(["Remote connections", "Unpin from launcher"], Names(card));
        Press(card, "Unpin from launcher");
        Assert.Equal("", Saved(LauncherList.PinsSetting));
        Assert.Empty(menu.Tiles("LauncherPin"));
        // One that wasn't pinned, removed while the menu was open: nothing to unpin, and pressing must not pin it.
        Assert.Equal(["Remote connections"], Names(Lay(menu.RefusedCard(gone, "Str_Remote_Gone"))));
        Assert.Empty(Tabs);
        menu.Leave();
    }

    // 98SE has a terminal of its own time, and the menu lives as long as the taskbar.
    private static void TheIconsFollowTheTheme()
    {
        Used(Web);
        var menu = new Menu(center: true);
        try
        {
            var dark = Icon();
            Assert.Same(IconCache.Art("term_icon", 32), dark);
            ThemeManager.LoadDict(Theme.SE98, null);
            menu.Fill();
            Assert.Same(IconCache.Art("term_icon", 32), Icon());
            Assert.NotSame(dark, Icon());
        }
        finally { ThemeManager.LoadDict(Theme.Dark, Accent.Blue); }
        menu.Leave();

        System.Windows.Media.ImageSource? Icon()
        {
            Views.Pump(400);
            return MenuBarTabBlendScenario.Descendants<Image>(menu.Tiles("LauncherConnection").Single()).Single().Source;
        }
    }

    // Any program of this account can write a pin.
    private static void WhatAPinSaysIsNeverStarted()
    {
        foreach (string id in new[] { "connection:" + Web.Id, "connection:", "connection:x --edit y" })
            Assert.Empty(TaskCard.WaysToStart(new TaskApp(id, "Web server", @"C:\Windows\System32\calc.exe")));
        Assert.Equal([@"shell:AppsFolder\notes", @"C:\Apps\Notes.exe"], TaskCard.WaysToStart(new TaskApp("notes", "Notes", @"C:\Apps\Notes.exe")));
        Assert.Equal([@"shell:AppsFolder\notes"], TaskCard.WaysToStart(new TaskApp("notes", "Notes", "")));
    }

    private static void ThePinnedButtonsCardConnects()
    {
        int starts = 0;
        var opened = (BarCard)Activator.CreateInstance(typeof(BarCard), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, [IntPtr.Zero], null)!;
        var pin = new TaskApp("connection:" + Web.Id, "Web server", RemoteConnections.Program(RemoteKind.Ssh));
        var card = Lay(TaskCard.Build(opened, new TaskGroup(TaskGroups.KeyOf(pin), pin, []), null, () => starts++));
        Assert.Equal(["Connect", "Remote connections", "Unpin from taskbar"], Names(card));
        Press(card, "Connect");
        Assert.Equal(0, starts);   // only once the card is gone, because it may have to open another
        opened.RunNext();
        opened.RunNext();
        Assert.Equal(1, starts);
    }

    internal static ContextMenu Lay(ContextMenu card)
    {
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
        return card;
    }

    private static IEnumerable<string> Names(ContextMenu card) => MenuBarTabBlendScenario.Descendants<ButtonBase>(card).Select(AutomationProperties.GetName).Where(name => name.Length > 0);

    private static void Press(ContextMenu card, string name)
    {
        MenuBarTabBlendScenario.Descendants<ButtonBase>(card).Single(tile => AutomationProperties.GetName(tile) == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Views.Pump(100);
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

        internal ContextMenu CardOf(InstalledApp app) => _launcher.CardOf(app);
        internal ContextMenu RefusedCard(InstalledApp app, string why) => _launcher.RefusedCard(app, why);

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
                var menu = new MenuConnectionsScenario.Menu(center, killers, new LauncherSources(() => [.. windows.Take(open)], Clipboard: () => (_, _) => { }), apps);
                Take(menu, name);
                if (name is "center-few" or "bar")
                {
                    menu.Find("fairview");
                    menu.Lay();
                    Take(menu, name + "-found");
                }
                menu.Leave();
            }
            Card("no-ssh", BarConnections.Refused("Web server", "Str_Remote_NoSsh", () => { }));
            Card("gone", BarConnections.Refused("Web server", "Str_Remote_Gone", () => { }, BarConnections.Unpin("Str_Taskbar_Unpin", () => { })));

            var connections = BarConnections.All(MenuConnectionsScenario.Saved).Where(one => one.Name is "Web server" or "Front desk" or "Backup").ToList();
            MenuConnectionsScenario.Set(LauncherList.PinsSetting, TaskPins.Save([.. apps.Take(3).Select(one => one.InMenu), .. connections.Take(2).Select(one => one.InMenu)]));
            foreach (var (name, center) in new[] { ("pinned-center", true), ("pinned-bar", false) })
            {
                var menu = new MenuConnectionsScenario.Menu(center, 3, new LauncherSources(() => [.. windows.Take(1)], Clipboard: () => (_, _) => { }), apps);
                Take(menu, name);
                if (center) { var of = menu.CardOf(connections[0]); Views.Pump(400); Card("menu", of); }
                menu.Leave();
            }

            var icons = new WindowIcons();
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Height = 48, FlowDirection = LayoutDirection.Current };
            bar.SetResourceReference(Panel.BackgroundProperty, "FooterBackgroundBrush");
            var shape = new BarShape(BarEdge.Bottom, 48);
            foreach (var pin in new[] { apps[0].OnBar, apps[2].OnBar }.Concat(connections.Select(one => one.OnBar)))
            {
                var button = new TaskButton { Width = 48, Height = 44, Margin = new Thickness(1, 2, 1, 2) };
                button.Fit(shape);
                button.Take(new TaskGroup(TaskGroups.KeyOf(pin), pin, []), IntPtr.Zero);
                icons.Ask(IntPtr.Zero, pin, shape.IconSize, found => button.Dispatcher.BeginInvoke(new Action(() => button.Icon = found)));
                bar.Children.Add(button);
            }
            for (int i = 0; i < 3; i++)
            {
                Views.Pump(300);
                bar.Measure(new Size(400, 48));
                bar.Arrange(new Rect(0, 0, 400, 48));
                bar.UpdateLayout();
            }
            Views.Save(bar, "taskbar-" + string.Join("-", look).ToLowerInvariant());
            var opened = (BarCard)Activator.CreateInstance(typeof(BarCard), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, [IntPtr.Zero], null)!;
            var last = (TaskButton)bar.Children[bar.Children.Count - 1];
            Card("taskbar", TaskCard.Build(opened, last.Group, last.Icon, () => { }));
        }
        finally { app.Shutdown(); }

        void Card(string name, ContextMenu card)
        {
            card.FlowDirection = LayoutDirection.Current;   // which it has from what it opens on
            MenuConnectionsScenario.Lay(card);
            foreach (var root in MenuBarTabBlendScenario.Descendants<Grid>(card).Where(part => part.Name == "MenuRoot")) { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; }
            Views.Save(card, "card-" + name + "-" + string.Join("-", look).ToLowerInvariant());
        }

        void Take(MenuConnectionsScenario.Menu menu, string name)
        {
            menu.Content.FlowDirection = LayoutDirection.Current;   // which its window has from Windows' side
            Views.Pump(700);   // the icons come in
            menu.Lay();
            Views.Save(menu.Content, name + "-" + string.Join("-", look).ToLowerInvariant());
        }
    }
}
