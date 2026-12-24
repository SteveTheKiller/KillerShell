using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Desktop;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The Recycle Bin's picture, everywhere it is drawn. Opens no window, and the PC's own bin is never asked.</summary>
public sealed class BinPictureTests
{
    [Fact]
    public Task TheBinNeverHasTheCrashPicture() => RuntimeComponentProcess.Run(nameof(BinPictureScenario), 60000);

    [Fact]
    public Task TheBinIsLookedAtOnlyWhenThereIsNews() => RuntimeComponentProcess.Run(nameof(BinStateScenario), 60000);

    [Fact]
    public Task AWindowDrawsTheBinAgainWhenItIsFilledOrEmptied() => RuntimeComponentProcess.Run(nameof(BinRedrawScenario), 120000);

    /// <summary>The window with the bin empty and full, and a tree with open folders, for a look such as "Dark 150".</summary>
    [EvidenceFact]
    public Task PicturesOfTheWindow() => RuntimeComponentProcess.Run(nameof(BinWindowPictureScenario), 120000);

    [Fact]
    public Task WindowsAgreesToSendTheBinsNews() => RuntimeComponentProcess.Run(nameof(BinRegistrationScenario), 60000);

    /// <summary>Windows' own bin, with a file this test makes. Never on the development machine.</summary>
    [Fact]
    [Trait("Category", "Window")]
    public Task WindowsTellsWhenTheBinIsFilledAndEmptied()
    {
        Assert.NotEqual("SHREDDER", Environment.MachineName.ToUpperInvariant());
        return RuntimeComponentProcess.Run(nameof(BinNewsScenario), 120000);
    }
}

public static class BinWindowPictureScenario
{
    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string[] look = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark 100").Split(' ');
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            ThemeManager.GetSetting = key => key switch
            {
                "Theme" => look[0],
                "TreePanelOpen" or "BookmarksOpen" or "BookmarksRecycleBinAdded" => "1",
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                _ => null,
            };
            FolderColors.Saved = _ => null;
            MainWindow.DemoMode = true;
            ThemeManager.Initialize();
            ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), look[0]), Accent.Blue);
            window = new MainWindow();
            var content = (FrameworkElement)window.Content;
            // The window fades in as it opens, which this one never does.
            window.RootGrid.Opacity = 1;
            Settle();
            window.GoToFolder(MainWindow.RecycleBin);
            Settle();
            window.Dispatcher.BeginInvoke(new Action(() => _ = window.RevealInTree(@"C:\Users\Demo\code\homelab\traefik")));
            var bin = new MadeUpBin { Full = false };
            BinState.Follow(() => bin, TimeSpan.FromMilliseconds(30));
            Take("empty");
            bin.Full = true;
            bin.Tell();
            Take("full");

            void Take(string name)
            {
                Settle();
                Views.Save(content, "bin-" + name + "-" + string.Join("-", look).ToLowerInvariant(), double.Parse(look[1]) / 100);
            }

            void Settle()
            {
                for (int i = 0; i < 4; i++)
                {
                    Views.Pump(150);
                    content.Measure(new Size(1000, 640));
                    content.Arrange(new Rect(0, 0, 1000, 640));
                    content.UpdateLayout();
                }
            }
        }
        finally
        {
            BinState.Stop();
            MainWindow.DemoMode = false;
            window?.Close();
            app.Shutdown();
        }
    }
}

/// <summary>Only asks Windows for the news and takes it back. The bin itself isn't looked at.</summary>
public static class BinRegistrationScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var bin = new WindowsBin();
            Assert.True(bin.IsRegistered);
            bin.Dispose();
            Assert.False(bin.IsRegistered);
        }
        finally { app.Shutdown(); }
    }
}

/// <summary>Whether the news comes, how often, and that none comes while nothing happens.</summary>
public static class BinNewsScenario
{
    public static void Run()
    {
        if (Environment.MachineName.Equals("SHREDDER", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Not on this PC.");
        var app = RuntimeComponentProcess.StartApplication();
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KillerShell-bin-news-" + Guid.NewGuid().ToString("N") + ".txt");
        var began = DateTime.UtcNow;
        try
        {
            CountedBin counted = null!;
            BinState.Follow(() => counted = new CountedBin(new WindowsBin()));
            Views.Pump(3000);

            // Asking Windows must not be news itself, or KillerShell would go on asking forever.
            int before = counted.Asked;
            Views.Pump(6000);
            int atRest = counted.Asked - before;

            System.IO.File.WriteAllText(file, "made up");
            before = counted.Asked;
            Assert.Empty(FileOps.Recycle([file], silent: true).Failed);
            Views.Pump(3000);
            int filled = counted.Asked - before;
            bool full = BinState.IsFull;

            var bin = new RecycleBin();
            before = counted.Asked;
            Assert.Empty(bin.Delete([Assert.IsType<BinItem>(RecycleBin.Find(bin.List(), file, began))]).Failed);
            Views.Pump(3000);
            int emptied = counted.Asked - before;
            Assert.True(atRest == 0 && filled > 0 && full && emptied > 0,
                $"Looks at rest {atRest}, after a file went in {filled} (full: {full}), after it was deleted for good {emptied}. Notices: {counted.Told}.");
            Assert.Equal(bin.List().Count > 0, BinState.IsFull);
        }
        finally
        {
            BinState.Stop();
            System.IO.File.Delete(file);
            app.Shutdown();
        }
    }

    /// <summary>Windows' own bin, with a count of the notices and of the looks.</summary>
    private sealed class CountedBin : IBinNews
    {
        private readonly IBinNews _bin;
        private int _asked;

        internal CountedBin(IBinNews bin)
        {
            _bin = bin;
            bin.Heard += () => { Told++; Heard?.Invoke(); };
        }

        internal int Asked => _asked;
        internal int Told { get; private set; }
        public event Action? Heard;
        public bool? IsFull() { System.Threading.Interlocked.Increment(ref _asked); return _bin.IsFull(); }
        public void Dispose() => _bin.Dispose();
    }
}

/// <summary>Stands in for Windows' bin, and counts how often it was asked.</summary>
internal sealed class MadeUpBin : IBinNews
{
    private int _asked;

    internal int Asked => _asked;
    internal bool? Full { get; set; }
    internal bool Gone { get; private set; }

    /// <summary>What happens while Windows is still counting.</summary>
    internal Action? Meanwhile { get; set; }

    public event Action? Heard;
    internal void Tell() => Heard?.Invoke();

    public bool? IsFull()
    {
        System.Threading.Interlocked.Increment(ref _asked);
        bool? answer = Full;
        Meanwhile?.Invoke();
        return answer;
    }

    public void Dispose() => Gone = true;
}

public static class BinStateScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            int changes = 0;
            BinState.Changed += () => changes++;
            Assert.False(BinState.IsFull);   // nothing is followed yet, as in a test or the demo mode

            var bin = new MadeUpBin { Full = true };
            BinState.Follow(() => bin, TimeSpan.FromMilliseconds(60));
            Assert.Equal(0, bin.Asked);
            Views.Pump(250);
            Assert.Equal((1, true, 1), (bin.Asked, BinState.IsFull, changes));

            // At rest nothing is asked.
            Views.Pump(400);
            Assert.Equal(1, bin.Asked);

            // Deleting many files is one look, also when the news goes on for longer than the pause.
            bin.Full = false;
            for (int i = 0; i < 50; i++) bin.Tell();
            Views.Pump(250);
            Assert.Equal((2, false, 2), (bin.Asked, BinState.IsFull, changes));

            // News without a difference is nothing to draw.
            bin.Tell();
            Views.Pump(250);
            Assert.Equal((3, false, 2), (bin.Asked, BinState.IsFull, changes));

            // Windows doesn't always answer. What was known stays.
            bin.Full = true;
            bin.Tell();
            Views.Pump(250);
            bin.Full = null;
            bin.Tell();
            Views.Pump(250);
            Assert.Equal((5, true, 3), (bin.Asked, BinState.IsFull, changes));

            // Emptied while Windows was still counting: that answer is old, so there is one more look.
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            bin.Full = true;
            bin.Meanwhile = () =>
            {
                bin.Meanwhile = null;
                bin.Full = false;
                dispatcher.Invoke(bin.Tell);
                System.Threading.Thread.Sleep(100);
            };
            bin.Tell();
            Views.Pump(500);
            Assert.Equal((7, false, 4), (bin.Asked, BinState.IsFull, changes));

            // An answer that arrives after the end changes nothing, and nobody listens any more.
            bin.Full = true;
            bin.Meanwhile = () => System.Threading.Thread.Sleep(150);
            bin.Tell();
            Views.Pump(100);
            BinState.Stop();
            Assert.True(bin.Gone);
            bin.Tell();
            Views.Pump(300);
            Assert.Equal((8, false, 4), (bin.Asked, BinState.IsFull, changes));
        }
        finally { app.Shutdown(); }
    }
}

/// <summary>A window that is never shown, with the bin in a tab and among its bookmarks.</summary>
public static class BinRedrawScenario
{
    private sealed class NothingInIt : IRecycleBin
    {
        public IReadOnlyList<BinItem> List() => [];
        public FileOpResult Restore(IReadOnlyList<BinItem> items) => new();
        public FileOpResult Delete(IReadOnlyList<BinItem> items) => new();
        public bool Empty() => true;
    }

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            ThemeManager.GetSetting = key => key switch
            {
                "HomeFolder" => System.IO.Path.GetTempPath(),
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                "EscQuit" => "1",   // closing doesn't ask
                _ => null,
            };
            FolderColors.Saved = _ => null;
            MainWindow.Bin = new NothingInIt();
            ThemeManager.Initialize();
            window = new MainWindow();
            window.GoToFolder(MainWindow.RecycleBin);
            Views.Pump(500);
            var tab = window.Pane.Active;
            Assert.Equal(MainWindow.RecycleBin, tab.CurrentFolder);

            var bin = new MadeUpBin { Full = false };
            BinState.Follow(() => bin, TimeSpan.FromMilliseconds(30));
            Views.Pump(200);
            var bookmarks = window.BookmarksList.Items.OfType<Bookmark>().ToList();
            var heard = new List<string>();
            foreach (var bookmark in bookmarks) bookmark.PropertyChanged += (_, e) => heard.Add((MainWindow.IsRecycleBin(bookmark.Path) ? "bin " : "other ") + e.PropertyName);
            tab.PropertyChanged += (_, e) => heard.Add("tab " + e.PropertyName);
            var (icon, saved) = (window.Icon, Of(bookmarks));
            Assert.NotNull(saved);

            bin.Full = true;
            bin.Tell();
            Views.Pump(300);
            Assert.True(BinState.IsFull);
            Assert.Equal(["bin Icon", "tab TabGlyph"], heard.OrderBy(what => what, StringComparer.Ordinal));
            Assert.NotSame(icon, window.Icon);
            Assert.NotSame(saved, Of(bookmarks));

            // Emptied again: the pictures from before, not new ones.
            bin.Full = false;
            bin.Tell();
            Views.Pump(300);
            Assert.Same(icon, window.Icon);
            Assert.Same(saved, Of(bookmarks));

            // Opening the bin asks again too, whatever Windows said or didn't.
            int asked = bin.Asked;
            window.GoToFolder(MainWindow.RecycleBin);
            Views.Pump(500);
            Assert.Equal(asked + 1, bin.Asked);

            // A closed window isn't told any more. It fades before it is really closed.
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            for (int i = 0; i < 20 && !closed; i++) Views.Pump(100);
            Assert.True(closed);
            heard.Clear();
            bin.Full = true;
            bin.Tell();
            Views.Pump(300);
            Assert.True(BinState.IsFull);
            Assert.Empty(heard);
        }
        finally
        {
            BinState.Stop();
            window?.Close();
            app.Shutdown();
        }
    }

    private static ImageSource? Of(IEnumerable<Bookmark> bookmarks) => bookmarks.Single(bookmark => MainWindow.IsRecycleBin(bookmark.Path)).Icon;
}

public static class BinPictureScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            FolderColors.Saved = _ => null;
            var tab = new SearchTab(MainWindow.RecycleBin) { IsBrowsing = true, CurrentFolder = MainWindow.RecycleBin };
            var bookmark = new Bookmark { Path = MainWindow.RecycleBin };
            var icon = new DeskIcon(new DeskItem(":bin", "", "", false, DeskPlace.RecycleBin));
            foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
            {
                ThemeManager.LoadDict(theme, Accent.Blue);
                foreach (var picture in new[] { TabFolderIconConverter.PictureOf(tab, 16, onDisk: false), TabFolderIconConverter.PictureOf(tab, 20, onDisk: false), bookmark.Icon, icon.PlaceArt })
                {
                    Assert.NotNull(picture);
                    Assert.DoesNotContain("dead_shell", FileOf(picture));
                }
                // A shell that ended is what the crash picture is for.
                var ended = new SearchTab("pwsh") { Term = new TerminalControl(TerminalSkin.Default), TabGlyph = "\uE711" };
                Assert.Contains("dead_shell", FileOf(TabFolderIconConverter.PictureOf(ended, 16, onDisk: false)));
            }
        }
        finally { app.Shutdown(); }
    }

    /// <summary>The file a picture came from, or nothing for one from Windows.</summary>
    internal static string FileOf(ImageSource? picture) => (picture as BitmapImage)?.UriSource?.OriginalString ?? "";
}
