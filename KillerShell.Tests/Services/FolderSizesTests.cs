using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Data;
using System.Windows.Threading;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The sizes of the folders in a listing: read in the background, put on the rows, and dropped once the
/// listing has moved on. Not beside other tests: the ones that move files pause every scan, as the app does.</summary>
[CollectionDefinition("Folder sizes", DisableParallelization = true)]
public sealed class FolderSizesCollection { }

[Collection("Folder sizes")]
public sealed class FolderSizesTests
{
    [Fact]
    public void FoldersGetTheSizeOfEverythingInThem() => OnUiThread(() =>
    {
        using var fixture = new ReparseFixture();
        string music = Directory.CreateDirectory(Path.Combine(fixture.Scan, "Music")).FullName;
        Directory.CreateDirectory(Path.Combine(music, "Live"));
        Directory.CreateDirectory(Path.Combine(fixture.Scan, "Empty"));
        File.WriteAllBytes(Path.Combine(music, "one.wav"), new byte[1024]);
        File.WriteAllBytes(Path.Combine(music, "Live", "two.wav"), new byte[2048]);
        fixture.AddJunction("Elsewhere");
        var rows = Rows(fixture.Scan, "Music", "Empty", "Elsewhere");
        var file = new SearchResult { FilePath = Path.Combine(fixture.Scan, "real.bin"), FileName = "real.bin", SizeBytes = 100 };
        var told = new List<string?>();
        rows[0].PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Assert.Equal("", rows[0].SizeLabel);

        bool settled = false;
        new FolderSizes(fixture.Scan, FolderSizes.Measure, () => settled = true).Ask(rows.Append(file));
        Until(() => settled);

        Assert.Equal("3 KB", rows[0].SizeLabel);
        Assert.Contains(nameof(SearchResult.SizeLabel), told);
        Assert.Equal((2, 1), (rows[0].FolderSize!.Files, rows[0].FolderSize!.Folders));
        Assert.Equal("0 B", rows[1].SizeLabel);
        Assert.Equal("", rows[2].SizeLabel);   // a link to a folder somewhere else holds nothing here
        Assert.Null(file.FolderSize);
        Assert.Equal(0, rows[0].SizeBytes);    // what the exports and the details strip read stays as it was
    });

    [Fact]
    public void AScanEndsWhenTheListingMovesOn() => OnUiThread(() =>
    {
        var rows = Rows(@"C:\Left", "One", "Two", "Three");
        using var started = new CountdownEvent(2);
        int ended = 0, asked = 0;
        var sizes = new FolderSizes(@"C:\Left", (_, token) =>
        {
            Interlocked.Increment(ref asked);
            started.Signal();
            token.WaitHandle.WaitOne();
            Interlocked.Increment(ref ended);
            return new FolderSize(5, 1, 0);
        }, () => Assert.Fail("A scan that was stopped has nothing to report."));
        sizes.Ask(rows);
        Assert.True(started.Wait(5000));
        sizes.Stop(5000);

        Assert.Equal(2, ended);   // so nothing is left holding the drive
        Pump(200);
        Assert.Equal(2, asked);
        Assert.All(rows, row => Assert.Null(row.FolderSize));
    });

    [Fact]
    public void AFolderThatTakesLongDoesNotHoldUpTheOthers() => OnUiThread(() =>
    {
        var rows = Rows(@"C:\Slow", "Huge", "A", "B", "C");
        using var release = new ManualResetEventSlim();
        bool settled = false;
        new FolderSizes(@"C:\Slow", (path, _) =>
        {
            if (path.EndsWith("Huge")) release.Wait();
            return new FolderSize(7, 1, 0);
        }, () => settled = true).Ask(rows);

        Until(() => rows.Skip(1).All(row => row.FolderSize != null));
        Assert.Null(rows[0].FolderSize);
        Assert.False(settled);
        release.Set();
        Until(() => settled);
        Assert.Equal(7, rows[0].FolderSize!.Bytes);
    });

    [Fact]
    public void ListingTheSameFolderAgainKeepsItsSizesAndItsScans() => OnUiThread(() =>
    {
        var asked = new ConcurrentQueue<string>();
        using var release = new ManualResetEventSlim();
        long size = 7;
        int settled = 0;
        var sizes = new FolderSizes(@"C:\Again", (path, _) =>
        {
            asked.Enqueue(Path.GetFileName(path));
            if (path.EndsWith("Slow")) release.Wait();
            return new FolderSize(Interlocked.Read(ref size), 1, 0);
        }, () => settled++);
        sizes.Ask(Rows(@"C:\Again", "Quick", "Slow"));
        Until(() => asked.Count == 2);
        Pump(200);

        // The rows are new ones. A known size is there at once, and the scan still running fills in the new row.
        var second = Rows(@"C:\Again", "Quick", "Slow");
        sizes.Ask(second);
        Assert.Equal(7, second[0].FolderSize!.Bytes);
        release.Set();
        Until(() => second[1].FolderSize != null);
        Assert.Equal(["Quick", "Slow"], asked.OrderBy(name => name));

        // Something was put into one of them since, which its date tells.
        size = 9;
        var third = Rows(@"C:\Again", "Quick", "Slow");
        third[0].Modified = new DateTime(2026, 12, 29);
        sizes.Ask(third);
        Assert.Equal(7, third[0].FolderSize!.Bytes);
        Until(() => third[0].FolderSize!.Bytes == 9);
        Assert.Equal(7, third[1].FolderSize!.Bytes);
        Assert.Equal(3, asked.Count);

        // Asked for all of them again, the old sizes stay until the new ones are there.
        sizes.Ask(third, again: true);
        Until(() => third[1].FolderSize!.Bytes == 9);
        Assert.Equal(5, asked.Count);
    });

    [Fact]
    public void AFolderThatChangedIsReadAgain() => OnUiThread(() =>
    {
        long size = 1;
        var row = Rows(@"C:\Changing", "Inbox");
        var sizes = new FolderSizes(@"C:\Changing", (_, _) => new FolderSize(Interlocked.Read(ref size), 1, 0), () => { });
        sizes.Ask(row);
        Until(() => row[0].FolderSize?.Bytes == 1);
        size = 2;
        sizes.Touched(row[0]);
        sizes.Touched(row[0]);
        Until(() => row[0].FolderSize!.Bytes == 2);
    });

    /// <summary>Windows can keep another program's change in a folder to itself until something looks at that folder.</summary>
    [Fact]
    public void WhatAnotherProgramPutInIsFoundByALook() => OnUiThread(() =>
    {
        using var fixture = new ReparseFixture();
        foreach (string name in new[] { "Inbox", "Quiet" }) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(fixture.Scan, name)).FullName, "a.bin"), new byte[10]);
        var asked = new ConcurrentQueue<string>();
        FolderSize? Read(string path, CancellationToken token) { asked.Enqueue(Path.GetFileName(path)); return FolderSizes.Measure(path, token); }
        var rows = Rows(fixture.Scan, "Inbox", "Quiet");
        var sizes = new FolderSizes(fixture.Scan, Read, () => { });
        FolderSize? shown = null;
        var alone = new SelectedFolder(Rows(fixture.Scan, "Inbox")[0], FolderSizes.Measure, (now, _) => shown = now ?? shown);
        sizes.Ask(rows);
        alone.Use(null);
        Until(() => rows.All(row => row.FolderSize?.Bytes == 10) && shown?.Bytes == 10);

        sizes.Look();
        Pump(1500);
        Assert.Equal(2, asked.Count);   // nothing changed, so nothing is read

        File.WriteAllBytes(Path.Combine(fixture.Scan, "Inbox", "b.bin"), new byte[5]);
        sizes.Look();
        alone.Look();
        Until(() => rows[0].FolderSize!.Bytes == 15 && shown!.Bytes == 15);
        sizes.Look();
        Pump(1500);
        Assert.Equal(["Inbox", "Inbox", "Quiet"], asked.OrderBy(name => name));
        sizes.Stop(1000);
        alone.Stop(1000);
    });

    /// <summary>The date of a folder says nothing about a change further down, so what the app did itself has to be told.</summary>
    [Fact]
    public void AChangeFurtherDownIsReadAgain() => OnUiThread(() =>
    {
        long size = 1;
        var asked = new ConcurrentQueue<string>();
        FolderSize Measure(string path, CancellationToken token) { asked.Enqueue(Path.GetFileName(path)); return new FolderSize(Interlocked.Read(ref size), 1, 0); }
        var rows = Rows(@"C:\Deep", "Videos", "Music");
        var sizes = new FolderSizes(@"C:\Deep", Measure, () => { });
        sizes.Ask(rows);
        Until(() => rows.All(row => row.FolderSize?.Bytes == 1));

        size = 2;
        sizes.Touched(FolderSizes.Outdate([@"C:\Deep\Videos\Old\clip.mp4"]));
        Until(() => rows[0].FolderSize!.Bytes == 2);

        // In a tab that isn't on screen just now, the folder is read again once it is.
        size = 3;
        FolderSizes.Outdate([@"C:\Deep\Videos\Old"]);
        var later = Rows(@"C:\Deep", "Videos", "Music");
        new FolderSizes(@"C:\Deep", Measure, () => { }).Ask(later);
        Until(() => later[0].FolderSize?.Bytes == 3);

        Assert.Equal(1, later[1].FolderSize!.Bytes);
        Assert.Single(asked, "Music");
    });

    /// <summary>Windows moves no folder while anything has a folder below it open, which a scan nearly always does.</summary>
    [Fact]
    public void AFolderBeingReadCanStillBeRenamedMovedAndDeleted() => OnUiThread(() =>
    {
        using var fixture = new ReparseFixture();
        string path = Path.Combine(fixture.Scan, "Big0");
        for (int i = 0; i < 40; i++)
            for (int j = 0; j < 40; j++) Directory.CreateDirectory(Path.Combine(path, i.ToString(), j.ToString()));

        int begun = 0;
        var sizes = new FolderSizes(fixture.Scan, (folder, token) =>
        {
            Interlocked.Increment(ref begun);
            return FolderSizes.Measure(folder, token);
        }, () => { });
        void ReadIt()
        {
            int before = begun;
            sizes.Ask(Rows(Path.GetDirectoryName(path)!, Path.GetFileName(path)), again: true);
            Until(() => begun > before);
        }

        for (int i = 1; i <= 25; i++)
        {
            ReadIt();
            string? refused = FileOps.Rename(path, "Big" + i);
            Assert.True(refused == null, "rename " + i + ": " + refused);
            path = Path.Combine(fixture.Scan, "Big" + i);
        }

        ReadIt();
        var moved = FileOps.CopyOrMove([path], fixture.Outside, move: true, _ => throw new InvalidOperationException(), _ => { }, CancellationToken.None);
        Assert.Empty(moved.Failed);
        path = Path.Combine(fixture.Outside, Path.GetFileName(path));

        // What was being read is read after all, once the folder has its new place.
        var row = Rows(fixture.Outside, Path.GetFileName(path));
        using (FolderSizes.Hold())
        {
            sizes.Ask(row, again: true);
            Pump(200);
            Assert.Null(row[0].FolderSize);
        }
        Until(() => row[0].FolderSize?.Folders == 1640);

        ReadIt();
        Assert.Empty(FileOps.Delete([path], _ => { }, CancellationToken.None).Failed);
        Assert.False(Directory.Exists(path));
        sizes.Stop(1000);
    });

    [Fact]
    public void NoFolderIsReadWhileTheStorageMapRecyclesOne() => OnUiThread(() =>
    {
        int inside = 0;
        var row = Rows(@"C:\Map", "Old");
        var sizes = new FolderSizes(@"C:\Map", (_, token) =>
        {
            Interlocked.Increment(ref inside);
            try { return token.WaitHandle.WaitOne(3000) ? null : new FolderSize(7, 1, 0); }
            finally { Interlocked.Decrement(ref inside); }
        }, () => { });
        sizes.Ask(row);
        Until(() => Volatile.Read(ref inside) == 1);

        int reading = -1;
        Assert.True(KillerShell.Tools.StorageAnalyzerControl.Recycle(@"C:\Map\Old", _ => { reading = Volatile.Read(ref inside); return true; }));

        Assert.Equal(0, reading);
        sizes.Stop(1000);
    });

    [Fact]
    public void AFolderThatCannotBeReadStaysWithoutASize() => OnUiThread(() =>
    {
        var rows = Rows(@"C:\Gone", "Missing", "Refused");
        int tried = 0;
        new FolderSizes(@"C:\Gone", (path, token) =>
        {
            Interlocked.Increment(ref tried);
            if (path.EndsWith("Refused")) throw new IOException();
            return FolderSizes.Measure(Path.Combine(Path.GetTempPath(), "ks-not-here-" + Guid.NewGuid().ToString("N")), token);
        }, () => { }).Ask(rows);
        Until(() => tried == 2);
        Pump(300);
        Assert.All(rows, row => Assert.Equal("", row.SizeLabel));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Null(FolderSizes.Measure(Path.GetTempPath(), cancelled.Token));   // part of a total would pass for all of it
    });

    [Fact]
    public void ASelectedFolderWaitsForTheSizeTheColumnIsReading() => OnUiThread(() =>
    {
        var asked = new ConcurrentQueue<string>();
        using var release = new ManualResetEventSlim();
        FolderSize? Read(string path, CancellationToken token)
        {
            asked.Enqueue(Path.GetFileName(path));
            release.Wait();
            return path.EndsWith("Locked") ? null : new FolderSize(70, 3, 2);
        }
        var rows = Rows(@"C:\Picked", "Mixes", "Locked");
        var column = new FolderSizes(@"C:\Picked", Read, () => { });
        column.Ask(rows);

        var shown = new List<string>();
        void Show(FolderSize? size, bool reading) => shown.Add(size?.Bytes + (reading ? "..." : ""));
        var mixes = new SelectedFolder(rows[0], Read, Show);
        mixes.Use(column);
        Assert.Equal(["..."], shown);
        release.Set();
        Until(() => shown.Count == 2);
        Assert.Equal("70", shown[1]);

        // One that can't be read says so instead of waiting forever.
        shown.Clear();
        new SelectedFolder(rows[1], Read, Show).Use(column);
        Until(() => shown.LastOrDefault() == "");
        Assert.Equal(["Locked", "Mixes"], asked.OrderBy(name => name));   // each read once, by the column

        // The one selected before says nothing more.
        shown.Clear();
        mixes.Stop();
        column.Ask([rows[0]], again: true);
        Until(() => asked.Count == 3);
        Pump(200);
        Assert.Empty(shown);
    });

    [Fact]
    public void ASelectedFolderIsReadByItselfWhenTheColumnIsOff() => OnUiThread(() =>
    {
        int asked = 0;
        long size = 5;
        var row = Rows(@"C:\Alone", "Mixes")[0];
        FolderSize? Read(string path, CancellationToken token) { Interlocked.Increment(ref asked); return new FolderSize(Interlocked.Read(ref size), 1, 1); }
        FolderSize? shown = null;
        var picked = new SelectedFolder(row, Read, (now, _) => shown = now ?? shown);
        picked.Use(null);
        Until(() => shown?.Bytes == 5);
        Assert.Null(row.FolderSize);   // the column is off, so its cell stays empty
        picked.Use(null);
        Pump(200);
        Assert.Equal(1, asked);

        size = 6;
        picked.Changed(row);
        Until(() => shown!.Bytes == 6);
        size = 7;
        picked.Again();
        Until(() => shown!.Bytes == 7);

        // Turned on now, the column takes over with what is known already.
        var column = new FolderSizes(@"C:\Alone", Read, () => { });
        column.Ask([row]);
        int before = asked;
        picked.Use(column);
        Pump(200);
        Assert.Equal(before, asked);
        Assert.Equal(7, row.FolderSize!.Bytes);
        picked.Stop(1000);
    });

    [Fact]
    public void SortingBySizeMixesFoldersAndFiles()
    {
        var rows = new List<SearchResult>
        {
            new() { FileName = "small.txt", SizeBytes = 10 },
            new() { FileName = "Big", IsDirectory = true, FolderSize = new FolderSize(1L << 41, 1, 0) },
            new() { FileName = "large.iso", SizeBytes = 4000 },
            new() { FileName = "Middle", IsDirectory = true, FolderSize = new FolderSize(500, 1, 0) },
            new() { FileName = "Unknown", IsDirectory = true },
        };
        var view = new ListCollectionView(rows);
        view.SortDescriptions.Add(new SortDescription(nameof(SearchResult.SizeOrder), ListSortDirection.Descending));
        Assert.Equal(["Big", "large.iso", "Middle", "small.txt", "Unknown"], view.Cast<SearchResult>().Select(row => row.FileName));
        Assert.Equal(2.0.ToString("0.00") + " TB", rows[1].SizeLabel);
    }

    private static List<SearchResult> Rows(string folder, params string[] names) =>
        [.. names.Select(name => new SearchResult { FilePath = Path.Combine(folder, name), FileName = name, Directory = folder, IsDirectory = true })];

    private static void Until(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(watch.ElapsedMilliseconds < 8000, "It never happened.");
            Pump(15);
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void OnUiThread(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try { test(); }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
