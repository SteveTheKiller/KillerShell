using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What the taskbar shows for pictures, which must have nothing of this account's own in it.</summary>
public sealed class DemoBarTests
{
    private static readonly Dictionary<string, string> Real = new()
    {
        [RemoteConnections.Setting] = "the real list",
        [RemoteConnections.RecentSetting] = "real-number",
        [LauncherList.PinsSetting] = "connection:real-number|C:\\Windows\\System32\\mstsc.exe|Real server\nnotepad|C:\\Windows\\notepad.exe|Notepad",
        ["Theme"] = "Dark",
    };

    private static string? Shown(string name) => DemoBar.Saved(name, key => Real.TryGetValue(key, out string value) ? value : null);

    [Fact]
    public void TheMenuHasMadeUpConnectionsAndNoneOfTheRealOnes()
    {
        var all = BarConnections.All(Shown);
        Assert.Contains("Front desk", all.Select(app => app.Name));
        Assert.All(all, app => Assert.Equal(RemoteField.None, RemoteConnections.Problem(app.Connection!)));
        var recent = BarConnections.Recent(Shown).ToArray();
        Assert.NotEmpty(recent);
        Assert.All(recent, id => Assert.Contains(all, app => app.Id == id));
        Assert.Equal(["Notepad"], TaskPins.Load(Shown(LauncherList.PinsSetting)).Select(pin => pin.Name));
        Assert.Equal("Dark", Shown("Theme"));
        Assert.Null(Shown("NotSaved"));
    }

    // The names of pinned servers are on their buttons' tooltips and cards.
    [Fact]
    public void NoRealConnectionIsOnTheBar()
    {
        TaskApp notes = new("notepad", "Notepad", "notepad.exe"), server = new("connection:real-number", "Real server", "mstsc.exe");
        Assert.Equal([notes], DemoBar.Pins([notes, server], isOn: true));
        Assert.Equal([notes, server], DemoBar.Pins([notes, server], isOn: false));
    }

    // Windows keeps an ordinary program out of what an administrator's window made. That it is there says enough.
    [Fact]
    public void AnAdministratorsDemoWindowCountsToo()
    {
        string name = @"Local\KillerShell.Tests.Demo." + Guid.NewGuid().ToString("N");
        Assert.False(DesktopSession.IsThere(name));
        var closed = new EventWaitHandleSecurity();
        closed.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), EventWaitHandleRights.FullControl, AccessControlType.Deny));
        using (new EventWaitHandle(false, EventResetMode.ManualReset, name, out _, closed)) Assert.True(DesktopSession.IsThere(name));
        Assert.False(DesktopSession.IsThere(name));
    }

    [Fact]
    public void TheClipboardHistoryIsMadeUpAndNeverOnTheDisk()
    {
        var history = DemoBar.Clipboard();
        var entries = history.Entries;
        Assert.True(entries.Count >= 6, $"{entries.Count} entries");
        Assert.Contains(entries, entry => entry.Pinned);
        Assert.Contains(entries, entry => entry.Formatted);
        Assert.Contains(entries, entry => entry.Start.Contains("\n"));
        Assert.Contains(entries, entry => entry.Kind == ClipKind.Files);
        Assert.Contains(entries, entry => entry.Look is { Width: > 300, Preview.Length: > 500 });
        Assert.Equal(entries.OrderByDescending(entry => entry.Time), entries);
        Assert.All(entries, entry => Assert.Equal(entry.Start, history.Read(entry.Id)!.Text));

        // What can be done with it stays in memory too.
        history.Remove(entries[0].Id);
        history.Pin(entries[1].Id, !entries[1].Pinned);
        Assert.NotNull(history.Add(new ClipContent("one more")));
        history.Clear(pins: true);
        Assert.Empty(history.Entries);
        Assert.False(Directory.Exists(DemoBar.Nowhere));
        Assert.NotEqual(ClipboardHistory.AccountFolder, DemoBar.Nowhere);
    }
}
