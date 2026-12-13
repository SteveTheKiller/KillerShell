using System;
using System.Collections.Generic;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Hiding Windows' own desktop and, above all, getting it back.</summary>
public sealed class WindowsDesktopTests
{
    private static readonly IntPtr Icons = new(1), Picture = new(2);

    /// <summary>Explorer's desktop windows. A mark goes with its window, so a new Explorer has none.</summary>
    private sealed class Explorer : IDesktopWindows
    {
        internal readonly Dictionary<IntPtr, bool> Shown = new() { [Icons] = true, [Picture] = true };
        internal readonly HashSet<IntPtr> Marks = [];
        internal Action? BeforeHiding;

        public IReadOnlyList<IntPtr> All => [.. Shown.Keys];
        public bool IsShown(IntPtr window) => Shown[window];
        public bool IsMarked(IntPtr window) => Marks.Contains(window);
        public bool Mark(IntPtr window) => Marks.Add(window);
        public void Unmark(IntPtr window) => Marks.Remove(window);
        public void Hide(IntPtr window) { BeforeHiding?.Invoke(); Shown[window] = false; }
        public void Show(IntPtr window) => Shown[window] = true;

        internal void Restart()
        {
            Shown.Clear();
            Marks.Clear();
            Shown[new IntPtr(11)] = true;
        }
    }

    [Fact]
    public void HiddenAndPutBackByAnotherProcess()
    {
        var explorer = new Explorer();
        new WindowsDesktop(explorer).Hide();
        Assert.All(explorer.Shown.Values, Assert.False);

        Assert.True(new WindowsDesktop(explorer).IsHidden);
        Assert.True(new WindowsDesktop(explorer).Restore());
        Assert.All(explorer.Shown.Values, Assert.True);
        Assert.False(new WindowsDesktop(explorer).IsHidden);
    }

    [Fact]
    public void TheMarkIsThereBeforeAnythingDisappears()
    {
        var explorer = new Explorer { };
        explorer.BeforeHiding = () => throw new InvalidOperationException("crashed here");
        Assert.Throws<InvalidOperationException>(new WindowsDesktop(explorer).Hide);
        Assert.True(new WindowsDesktop(explorer).Restore());
        Assert.All(explorer.Shown.Values, Assert.True);
    }

    [Fact]
    public void AWindowThatCannotBeMarkedIsLeftAlone()
    {
        var explorer = new Explorer();
        var desktop = new WindowsDesktop(new Unmarkable(explorer));
        desktop.Hide();
        Assert.All(explorer.Shown.Values, Assert.True);
    }

    [Fact]
    public void WhatWindowsItselfHidStaysHidden()
    {
        var explorer = new Explorer();
        explorer.Shown[Picture] = false;
        new WindowsDesktop(explorer).Hide();
        new WindowsDesktop(explorer).Restore();
        Assert.True(explorer.Shown[Icons]);
        Assert.False(explorer.Shown[Picture]);
    }

    [Fact]
    public void ANewExplorerIsHiddenAgainAndCanComeBack()
    {
        var explorer = new Explorer();
        var desktop = new WindowsDesktop(explorer);
        desktop.Hide();
        explorer.Restart();
        Assert.False(desktop.IsHidden);
        desktop.Hide();
        Assert.False(explorer.Shown.Single().Value);
        desktop.Restore();
        Assert.True(explorer.Shown.Single().Value);
    }

    [Fact]
    public void HidingTwiceStillPutsItBack()
    {
        var explorer = new Explorer();
        var desktop = new WindowsDesktop(explorer);
        desktop.Hide();
        desktop.Hide();
        desktop.Restore();
        Assert.All(explorer.Shown.Values, Assert.True);
    }

    [Fact]
    public void WithoutExplorerThereIsNothingToDo()
    {
        var explorer = new Explorer();
        explorer.Shown.Clear();
        var desktop = new WindowsDesktop(explorer);
        desktop.Hide();
        Assert.False(desktop.IsHidden);
        Assert.True(desktop.Restore());
    }

    /// <summary>Windows refusing to mark a window, as it does for one of a higher integrity level.</summary>
    private sealed class Unmarkable(Explorer explorer) : IDesktopWindows
    {
        public IReadOnlyList<IntPtr> All => explorer.All;
        public bool IsShown(IntPtr window) => explorer.IsShown(window);
        public bool IsMarked(IntPtr window) => false;
        public bool Mark(IntPtr window) => false;
        public void Unmark(IntPtr window) { }
        public void Hide(IntPtr window) => explorer.Hide(window);
        public void Show(IntPtr window) => explorer.Show(window);
    }
}
