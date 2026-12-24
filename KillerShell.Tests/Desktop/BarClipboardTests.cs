using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The clipboard history as the taskbar runs it, with a folder, settings, keys and a clipboard of its own.</summary>
public sealed class BarClipboardTests : IDisposable
{
    private sealed class Keys : IHotKeys
    {
        internal readonly List<string> Calls = [];
        public bool Take(int id, char key) { Calls.Add("take"); return true; }
        public void Give(int id) => Calls.Add("give");
        public string? Read(string setting) => null;
        public void Save(string setting, string value) { }
    }

    private sealed class Listening(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }

    private sealed class Copied(string text) : IClipboardHeld
    {
        public string Owner => "notepad";
        public IReadOnlyList<string> Formats => [ClipFormats.Text];
        public byte[]? Read(string format, long most) => ClipFiles.Raw(text + "\0");
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "bar-clip-" + Guid.NewGuid().ToString("N"));
    private readonly ConcurrentDictionary<string, string> _settings = new();
    private EventWaitHandle? _drop;   // the running one's, which it closes
    private readonly Keys _keys = new();
    private readonly ConcurrentQueue<Exception> _failures = new();
    private Func<IClipboardHeld, Action?>? _look;   // while it is listened to
    private int _listened;
    private DateTime _now = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
    private bool _allowed = true;

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private ClipSettings Settings => new(name => _settings.TryGetValue(name, out var value) ? value : null, () => _allowed);

    private BarClipboard Start()
    {
        var clipboard = new BarClipboard(_folder, Settings, () => _now, new BarShortcut('V', 3, "ClipboardShortcut", _keys), _drop = new(false, EventResetMode.AutoReset),
            look => { _listened++; _look = look; return new Listening(() => _look = null); }, _failures.Enqueue);
        clipboard.Follow();
        return clipboard;
    }

    private void Copy(string text)
    {
        _now += TimeSpan.FromSeconds(1);
        _look?.Invoke(new Copied(text))?.Invoke();
    }

    private string[] Files => Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*.clip") : [];
    private static string[] Texts(BarClipboard clipboard) => [.. clipboard.History.Entries.Select(entry => entry.Start)];

    private static void Until(Func<bool> done, string what)
    {
        Assert.True(SpinWait.SpinUntil(done, 10000), what);
    }

    [Fact]
    public void WhatIsCopiedIsKeptAndIsOnTheDiskWhenTheTaskbarHasLeft()
    {
        using (var clipboard = Start())
        {
            Copy("one");
            Copy("two");
            Assert.Equal(["two", "one"], Texts(clipboard));
        }
        Assert.Equal(2, Files.Length);
        Assert.Null(_look);
        Assert.Equal(["take", "give"], _keys.Calls);
        using var again = Start();
        Until(() => Texts(again).Length == 2, "It didn't read what it had.");
        Assert.Empty(_failures);
    }

    [Fact]
    public void AnOldEntryIsDeletedAtTheStart()
    {
        using (Start()) Copy("one");
        _now += TimeSpan.FromDays(8);
        using var clipboard = Start();
        Until(() => Files.Length == 0, "It is still there.");
    }

    // The bar looks at its settings again whenever any of KillerShell's changes.
    [Fact]
    public void FollowingAgainChangesNothing()
    {
        using var clipboard = Start();
        clipboard.Follow();
        clipboard.Follow();
        Assert.Equal((1, "take"), (_listened, string.Join(" ", _keys.Calls)));
    }

    [Fact]
    public void AShorterTimeDeletesAsSoonAsItIsSaved()
    {
        using var clipboard = Start();
        Copy("one");
        _now += TimeSpan.FromDays(2);
        Copy("two");
        Until(() => Files.Length == 2, "They weren't written.");
        _settings[ClipSettings.KeepSetting] = "1";
        clipboard.Follow();
        Until(() => Files.Length == 1, "The old one is still there.");
        Assert.Equal(["two"], Texts(clipboard));
    }

    [Fact]
    public void WhileItIsOffNothingLooksAtTheClipboard()
    {
        using var clipboard = Start();
        Copy("one");
        Assert.NotNull(clipboard.Opener);
        _settings[ClipSettings.Setting] = "0";
        clipboard.Follow();
        Assert.Null(clipboard.Opener);
        Until(() => _look == null && Files.Length == 0, "It still listens, or kept what it had.");
        Assert.Equal(["take", "give"], _keys.Calls);

        _settings[ClipSettings.Setting] = "1";
        clipboard.Follow();
        Assert.NotNull(clipboard.Opener);
        Copy("two");
        Assert.Equal(["two"], Texts(clipboard));
    }

    [Theory]
    [InlineData(null, null, true, false)]   // as it comes: Win+V is Windows'
    [InlineData("0", null, true, false)]
    [InlineData("1", null, true, true)]
    [InlineData("1", "0", true, false)]   // nothing here would open, so Windows' own does
    [InlineData("1", null, false, false)]
    public void WinAndVAreTakenOnlyForAHistoryThatOpens(string? winV, string? history, bool allowed, bool taken)
    {
        if (winV != null) _settings[ClipSettings.WinVSetting] = winV;
        if (history != null) _settings[ClipSettings.Setting] = history;
        _allowed = allowed;
        using var clipboard = Start();
        Assert.Equal(taken, clipboard.TakesWinV);
    }

    // Turned off and on again within a moment, or cleared in Settings: no setting says so.
    [Fact]
    public void ItLetsGoOfEverythingWhenItIsTold()
    {
        _settings[ClipSettings.KeepSetting] = "restart";
        using var clipboard = Start();
        Copy("one");
        Copy("two");
        Assert.True(clipboard.History.Pin(clipboard.History.Entries[0].Id, true));
        Until(() => Files.Length == 1, "The pin wasn't written.");
        _drop?.Set();
        Until(() => Texts(clipboard).Length == 0 && Files.Length == 0, "It kept something.");
        Copy("three");
        Assert.Equal(["three"], Texts(clipboard));
    }

    [Fact]
    public void ThingsAreDoneInTurnAndOneThatFailsStopsNothing()
    {
        var done = new ConcurrentQueue<int>();
        var failures = new ConcurrentQueue<Exception>();
        using (var work = new SerialWork(failures.Enqueue))
        {
            work.Do(() => { Thread.Sleep(50); done.Enqueue(1); });
            work.Do(() => throw new IOException("full"));
            work.Do(() => { work.Do(() => done.Enqueue(3)); done.Enqueue(2); });
            Assert.True(SpinWait.SpinUntil(() => done.Count == 3, 10000));
            work.Do(() => { Thread.Sleep(100); done.Enqueue(4); });
        }
        Assert.Equal([1, 2, 3, 4], done);
        Assert.IsType<IOException>(Assert.Single(failures));

        var closed = new SerialWork(failures.Enqueue);
        closed.Dispose();
        closed.Do(() => done.Enqueue(5));
        Thread.Sleep(50);
        Assert.Equal(4, done.Count);
    }
}
