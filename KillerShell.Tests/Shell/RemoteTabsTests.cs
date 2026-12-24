using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

// What a saved connection does in a window: SSH in a tab, Remote Desktop in Windows' own program. The window is built but
// never shown, and stand-ins take the place of both programs, so nothing is started.
public sealed class RemoteTabsTests
{
    [Fact]
    public Task ASavedConnectionOpensAsItShouldAndNothingElseDoes() => RuntimeComponentProcess.Run(nameof(RemoteTabsScenario), 120000);

    /// <summary>The whole window with the list and with a server's tab, and the System Tools card, for a look such as "Dark EnUS 100 1100".</summary>
    [EvidenceFact]
    public Task PicturesOfTheWindow() => RuntimeComponentProcess.Run(nameof(RemoteWindowPictureScenario), 120000);
}

public static class RemoteWindowPictureScenario
{
    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string[] look = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS 100 1100").Split(' ');
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            string? saved = null;
            ThemeManager.GetSetting = key => key switch
            {
                RemoteConnections.Setting => saved,
                "Theme" => look[0],
                "HomeFolder" => Path.GetTempPath(),
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                _ => null,
            };
            ThemeManager.SetSetting = (key, value) => { if (key == RemoteConnections.Setting) saved = value; };
            MainWindow.DemoMode = true;
            RemoteConnections.Installed = _ => true;
            ThemeManager.Initialize();
            var theme = (Theme)Enum.Parse(typeof(Theme), look[0]);
            LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), look[1]));
            ThemeManager.LoadDict(theme, Accent.Blue);
            window = new MainWindow();
            window.OpenConnections();
            var content = (FrameworkElement)window.Content;
            // The window fades in and gets its reading direction as it opens, which this one never does.
            window.RootGrid.Opacity = 1;
            window.FlowDirection = LayoutDirection.Current;
            var size = new Size(double.Parse(look[3]), look.Length > 4 ? double.Parse(look[4]) : 700);
            Take("window");

            // The demo connects to nothing, so a saved entry and a stand-in for ssh make the tab.
            MainWindow.DemoMode = false;
            var server = new RemoteTabsScenario.Server();
            TerminalControl.Open = (_, _, _, _) => server;
            var web = new RemoteConnection { Name = "Web server", Kind = RemoteKind.Ssh, Address = "10.20.4.10", User = "deploy" };
            Assert.Equal(RemoteField.None, RemoteConnections.Shared.Put(web));
            Assert.Null(window.OpenConnection(web.Id));
            server.Says("Welcome to web01\r\n\r\ndeploy@web01:~$ uptime\r\n 14:02:11 up 41 days,  3:17,  1 user,  load average: 0.08, 0.03, 0.01\r\ndeploy@web01:~$ ");
            Take("ssh");
            server.Says("exit\r\nlogout\r\nConnection to 10.20.4.10 closed.\r\n");
            Views.Pump(200);
            server.Ends();
            Take("ssh-ended");
            MainWindow.DemoMode = true;

            void Take(string name)
            {
                for (int i = 0; i < 3; i++)
                {
                    Views.Pump(150);
                    content.Measure(size);
                    content.Arrange(new Rect(size));
                    content.UpdateLayout();
                }
                Views.Save(content, name + "-" + string.Join("-", look).ToLowerInvariant());
            }

            var card = (ContextMenu)window.SystemToolsRailBtn.Resources["SystemToolsMenu"];
            window.FillSystemToolsCard(card, admin: false);
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            foreach (var root in MenuBarTabBlendScenario.Descendants<Grid>(card).Where(part => part.Name == "MenuRoot")) { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; }
            Views.Save(card, "card-" + string.Join("-", look).ToLowerInvariant());
        }
        finally
        {
            MainWindow.DemoMode = false;
            window?.Close();
            app.Shutdown();
        }
    }
}

public static class RemoteTabsScenario
{
    private const string Esc = "\u001b", Bell = "\u0007";
    private static readonly string Ssh = Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe");
    private static readonly string Desktop = Path.Combine(Environment.SystemDirectory, "mstsc.exe");

    private static string? _saved, _recent;
    private static readonly List<(string Command, string Folder, Server Server)> Shells = [];
    private static readonly List<RemoteStart> Programs = [];
    private static MainWindow _window = null!;
    private static FilePane Pane => _window.Pane;

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        var app = RuntimeComponentProcess.StartApplication();
        var failures = new List<string>();
        try
        {
            ThemeManager.GetSetting = key => key switch
            {
                RemoteConnections.Setting => _saved,
                RemoteConnections.RecentSetting => _recent,
                "HomeFolder" => Path.GetTempPath(),
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                _ => null,
            };
            ThemeManager.SetSetting = (key, value) =>
            {
                if (key == RemoteConnections.Setting) _saved = value;
                else if (key == RemoteConnections.RecentSetting) _recent = value;
            };
            ThemeManager.Initialize();
            TerminalControl.Open = (command, folder, _, _) =>
            {
                var server = new Server();
                Shells.Add((command, folder, server));
                return server;
            };
            MainWindow.StartProgram = Programs.Add;
            RemoteConnections.Installed = _ => true;
            _window = new MainWindow();

            Action[] cases =
            [
                SshOpensInATabWithExactlyItsCommand, TheTabHasTheConnectionsNameUntilTheServerSetsATitle, TheServersFolderIsNotTakenForOneOfThisPc,
                TheBarNamesTheServerAndLeavesFoldersAlone, EnterConnectsToWhatTheEntrySaysNow, ARemovedEntryIsNotConnectedAgain,
                ARestoredTabWaitsAndAMovedOneConnects, OnlySavedSshEntriesOpenFromOutside, RemoteDesktopIsStartedOnItsOwn,
                WhatCannotStartSaysWhy, ThePicturesStartNothing, TheListIsOneTabThatComesBack, TheListConnects, WhatWasConnectedToIsRemembered,
            ];
            foreach (var one in cases)
            {
                _saved = _recent = null;
                Shells.Clear();
                Programs.Clear();
                try { one(); }
                catch (Exception error) { failures.Add(one.Method.Name + ": " + error); }
            }
            // Where somebody connects to is nobody's business but theirs, also when it went wrong.
            if (File.Exists(App.CrashLogPath)) failures.Add("Something went into the log: " + File.ReadAllText(App.CrashLogPath));
        }
        finally
        {
            MainWindow.DemoMode = false;
            _window?.Close();
            app.Shutdown();
        }
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    private static string Save(RemoteConnection entry)
    {
        Assert.Equal(RemoteField.None, RemoteConnections.Shared.Put(entry));
        return entry.Id;
    }

    private static RemoteConnection Web => new() { Name = "Web server", Kind = RemoteKind.Ssh, Address = "10.20.4.10", Port = 2222, User = "deploy" };

    private static SearchTab Open(RemoteConnection entry)
    {
        int tabs = Pane.Tabs.Count;
        Assert.Null(_window.OpenConnection(Save(entry)));
        Assert.Equal(tabs + 1, Pane.Tabs.Count);
        return Pane.Active!;
    }

    private static void SshOpensInATabWithExactlyItsCommand()
    {
        var tab = Open(Web);
        Assert.Equal(("\"" + Ssh + "\" -p 2222 -l deploy -- 10.20.4.10", Path.GetTempPath().TrimEnd('\\')), (Shells.Single().Command, Shells[0].Folder.TrimEnd('\\')));
        Assert.True(tab.IsTerminal);
        Assert.Equal(("Web server", "SSH"), (tab.Title, MainWindow.TabKindTitle(tab)));
        Assert.Empty(Programs);
    }

    private static void TheTabHasTheConnectionsNameUntilTheServerSetsATitle()
    {
        var tab = Open(Web);
        var server = Shells.Single().Server;
        server.Says(Esc + "]0;" + Ssh + Bell + "one");      // what Windows calls a new console
        Until(() => Text(tab).Contains("one"));
        Assert.Equal("Web server", tab.Title);
        server.Says(Esc + "]0;deploy@web01:   ~/site" + Bell);
        Until(() => tab.Title == "deploy@web01: ~/site");
        server.Says(Esc + "]0;" + new string('x', 500) + Bell);
        Until(() => tab.Title.StartsWith("xxx"));
        Assert.True(tab.Title.Length <= 100);
        server.Says(Esc + "]0;" + Bell);
        Until(() => tab.Title == "Web server");
    }

    private static void TheServersFolderIsNotTakenForOneOfThisPc()
    {
        var tab = Open(Web);
        Shells.Single().Server.Says(Esc + "]7;file:///C:/Windows" + Bell + Esc + "]9;9;\"C:\\Windows\"" + Bell + "done");
        Until(() => Text(tab).Contains("done"));
        Pump(200);
        Assert.Equal(("", "", "Web server"), (tab.CurrentFolder, tab.RootPath, tab.Title));
    }

    private static void TheBarNamesTheServerAndLeavesFoldersAlone()
    {
        var tab = Open(Web);
        Assert.Equal("deploy@10.20.4.10:2222", Pane.TermCwdText.Text);
        Assert.False(Pane.TermFolderBtn.IsEnabled);
        Assert.False(tab.Term!.LocalFolder);
        Click(Pane.TermCwdText);
        Assert.Equal(Visibility.Collapsed, Pane.TermCwdBox.Visibility);
        int tabs = Pane.Tabs.Count;
        _window.TermFolder_Click(Pane, new RoutedEventArgs());
        Assert.Equal(tabs, Pane.Tabs.Count);

        _window.OpenShell(TerminalProfile.Cmd(), Path.GetTempPath());
        Assert.True(Pane.TermFolderBtn.IsEnabled);
        Assert.Contains("Temp", Pane.TermCwdText.Text, StringComparison.OrdinalIgnoreCase);
        Click(Pane.TermCwdText);
        Assert.Equal(Visibility.Visible, Pane.TermCwdBox.Visibility);
    }

    private static void EnterConnectsToWhatTheEntrySaysNow()
    {
        var tab = Open(Web);
        var entry = RemoteConnections.Shared.Load().Single();
        Save(entry with { Name = "New name", Address = "web02", Port = 0, User = "" });
        End(tab);
        Assert.True(tab.TabGlyph == "\uE711", "The tab of an ended connection has no cross.");
        Enter(tab);
        Assert.Equal("\"" + Ssh + "\" -- web02", Shells[1].Command);
        Assert.Equal(("New name", "web02"), (tab.Title, Pane.TermCwdText.Text));
        Assert.NotEqual("\uE711", tab.TabGlyph);
    }

    private static void ARemovedEntryIsNotConnectedAgain()
    {
        var tab = Open(Web);
        RemoteConnections.Shared.Remove(RemoteConnections.Shared.Load().Single().Id);
        End(tab);
        Enter(tab);
        Assert.Single(Shells);
        Assert.Contains(Words("Str_Remote_Gone"), Text(tab));
        Enter(tab);   // it can be tried again, for an entry that comes back
        Assert.Single(Shells);
    }

    private static void ARestoredTabWaitsAndAMovedOneConnects()
    {
        var tab = Open(Web);
        string flags = Flags(tab)!;
        Assert.Equal("--connection " + RemoteConnections.Shared.Load().Single().Id, flags);

        int tabs = Pane.Tabs.Count;
        Handoff(flags, restoring: true);
        Assert.Equal((tabs + 1, 1), (Pane.Tabs.Count, Shells.Count));
        var restored = Pane.Active!;
        Assert.Contains(string.Format(Words("Str_Remote_Enter"), "Web server"), Text(restored));
        Assert.Equal(("Web server", flags), (restored.Title, Flags(restored)));
        Enter(restored);
        Assert.Equal(2, Shells.Count);

        Handoff(flags, restoring: false);
        Assert.Equal((tabs + 2, 3), (Pane.Tabs.Count, Shells.Count));
    }

    private static void OnlySavedSshEntriesOpenFromOutside()
    {
        string desktop = Save(new() { Address = "fairview-dc01" }), hostile = Guid.NewGuid().ToString("N");
        _saved = _saved!.Replace("</connections>", "<connection id=\"" + hostile + "\" kind=\"Ssh\" address=\"-oProxyCommand=calc\"/></connections>");
        int tabs = Pane.Tabs.Count;
        foreach (string id in new[] { Guid.NewGuid().ToString("N"), desktop, hostile, "10.20.4.10", "\"-oProxyCommand=calc\"", "" })
            foreach (bool restoring in new[] { true, false })
                Handoff("--connection " + id, restoring);
        Handoff("--connection", restoring: false);
        Assert.Equal((tabs, 0, 0), (Pane.Tabs.Count, Shells.Count, Programs.Count));
    }

    private static void RemoteDesktopIsStartedOnItsOwn()
    {
        int tabs = Pane.Tabs.Count;
        Assert.Null(_window.OpenConnection(Save(new() { Address = "fairview-dc01", Port = 3390, View = RemoteView.AllMonitors })));
        Assert.Equal(new RemoteStart(Desktop, "/v:fairview-dc01:3390 /f /multimon"), Programs.Single());
        Assert.Equal((tabs, 0), (Pane.Tabs.Count, Shells.Count));
    }

    private static void WhatCannotStartSaysWhy()
    {
        int tabs = Pane.Tabs.Count;
        string ssh = Save(Web), desktop = Save(new() { Address = "fairview-dc01" });
        Assert.Equal("Str_Remote_Gone", _window.OpenConnection(Guid.NewGuid().ToString("N")));
        RemoteConnections.Installed = _ => false;
        try
        {
            Assert.Equal("Str_Remote_NoSsh", _window.OpenConnection(ssh));
            Assert.Equal("Str_Remote_NoDesktop", _window.OpenConnection(desktop));
        }
        finally { RemoteConnections.Installed = _ => true; }
        _saved = _saved!.Replace("fairview-dc01", "fairview-dc01 /admin").Replace("10.20.4.10", "-oProxyCommand=calc");
        Assert.Equal("Str_Remote_Unusable", _window.OpenConnection(ssh));
        Assert.Equal("Str_Remote_Unusable", _window.OpenConnection(desktop));
        Assert.Equal((tabs, 0, 0), (Pane.Tabs.Count, Shells.Count, Programs.Count));

        _saved = _saved.Replace("fairview-dc01 /admin", "fairview-dc01");
        MainWindow.StartProgram = _ => throw new System.ComponentModel.Win32Exception(5);
        try { Assert.Equal("Str_Remote_Failed", _window.OpenConnection(desktop)); }
        finally { MainWindow.StartProgram = Programs.Add; }
    }

    // For the KillerShell menu. A tab that came back with its window counts once Enter connects it.
    private static void WhatWasConnectedToIsRemembered()
    {
        string ssh = Save(Web), desktop = Save(new() { Address = "fairview-dc01" }), other = Save(new() { Address = "fairview-dc02" });
        Handoff("--connection " + ssh, restoring: true);
        Assert.Null(_recent);
        Enter(Pane.Active!);
        Assert.Null(_window.OpenConnection(desktop));
        Assert.Equal([desktop, ssh], KillerShell.Desktop.LauncherList.Recent(_recent));

        MainWindow.StartProgram = _ => throw new System.ComponentModel.Win32Exception(5);
        try { Assert.Equal("Str_Remote_Failed", _window.OpenConnection(other)); }
        finally { MainWindow.StartProgram = Programs.Add; }
        Assert.Equal([desktop, ssh], KillerShell.Desktop.LauncherList.Recent(_recent));
        Assert.Null(_window.OpenConnection(ssh));
        Assert.Equal([ssh, desktop], KillerShell.Desktop.LauncherList.Recent(_recent));
    }

    private static void ThePicturesStartNothing()
    {
        int tabs = Pane.Tabs.Count;
        MainWindow.DemoMode = true;
        try
        {
            foreach (var entry in RemoteConnections.Shared.Load()) Assert.Null(_window.OpenConnection(entry.Id));
            Assert.Equal((tabs, 0, 0), (Pane.Tabs.Count, Shells.Count, Programs.Count));
            Assert.Null(_recent);
        }
        finally { MainWindow.DemoMode = false; }
    }

    private static void TheListIsOneTabThatComesBack()
    {
        int tabs = Pane.Tabs.Count;
        _window.BuildToolSearchEntries().Single(entry => entry.Id == "connections").Run!();
        var list = Pane.Active!;
        Assert.Equal((tabs + 1, true, "Remote connections", "Remote connections"), (Pane.Tabs.Count, list.IsConnections, list.Title, MainWindow.TabKindTitle(list)));
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (Pane.ConnectionsHost.Visibility, Pane.ResultsList.Visibility));
        Assert.Equal("--connections", Flags(list));

        _window.OpenShell(TerminalProfile.Cmd(), Path.GetTempPath());
        Assert.Equal(Visibility.Collapsed, Pane.ConnectionsHost.Visibility);
        Handoff("--connections", restoring: true);
        Assert.Same(list, Pane.Active);
        Assert.Equal(tabs + 2, Pane.Tabs.Count);
    }

    private static void TheListConnects()
    {
        string ssh = Save(Web), desktop = Save(new() { Address = "fairview-dc01" });
        _window.OpenConnections();
        var list = Pane.Active!;
        int tabs = Pane.Tabs.Count;
        Press("Connect:" + desktop);
        Assert.Equal((list, 1), (Pane.Active!, Programs.Count));
        Press("Connect:" + ssh);
        Assert.Equal((tabs + 1, 1, "Web server"), (Pane.Tabs.Count, Shells.Count, Pane.Active!.Title));

        void Press(string id)
        {
            list.Connections!.Measure(new Size(900, 700));
            list.Connections.Arrange(new Rect(0, 0, 900, 700));
            list.Connections.UpdateLayout();
            Views.Click(MenuBarTabBlendScenario.Descendants<Button>(list.Connections).Single(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) == id));
        }
    }

    // ───────────────────────────── Helpers ─────────────────────────────

    private static string Words(string key) => MainWindow.LocStatic(key);

    private static string? Flags(SearchTab tab) => (string?)Call("BuildRelaunchArgs", tab, null);

    private static void Handoff(string args, bool restoring) => Call("ApplyHandoff", args, restoring);

    private static object? Call(string name, params object?[] arguments)
        => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_window, arguments);

    private static void Click(UIElement element)
        => element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

    private static void End(SearchTab tab)
    {
        Shells[Shells.Count - 1].Server.Ends();
        Until(() => Text(tab).Contains(Words("Str_Term_Again")));
        Pump(100);
    }

    private static void Enter(SearchTab tab) => Assert.True(tab.Term!.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));

    private static string Text(SearchTab tab) => string.Join("\n", Enumerable.Range(0, tab.Term!.Buffer.TotalLines)
        .Select(line => string.Concat(tab.Term.Buffer.LineAt(line).Select(cell => cell.Text)).TrimEnd()));

    private static void Until(Func<bool> done)
    {
        for (int i = 0; i < 250 && !done(); i++) Pump(20);
        Assert.True(done(), "It never came. The tab is \"" + Pane.Active!.Title + "\" and shows:\n" + Text(Pane.Active));
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    internal sealed class Server : ITerminalConnection
    {
        private readonly AnonymousPipeServerStream _said = new(PipeDirection.Out);
        private readonly AnonymousPipeClientStream _shown;

        internal Server() => _shown = new AnonymousPipeClientStream(PipeDirection.In, _said.ClientSafePipeHandle);

        public Stream Output => _shown;
        public Stream Input => Stream.Null;
        public bool HasExited { get; private set; }
        public event Action<int>? Exited;
        public void Resize(short cols, short rows) { }
        public void Dispose() => _said.Dispose();

        internal void Says(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            _said.Write(bytes, 0, bytes.Length);
        }

        internal void Ends(int code = 255)
        {
            HasExited = true;
            Exited?.Invoke(code);
        }
    }
}
