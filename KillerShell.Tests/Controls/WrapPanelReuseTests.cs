using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace KillerShell.Tests.Controls;

/// <summary>Building a tile from its template is the expensive part of scrolling the icon view and the compact list, so
/// a tile that scrolls away has to come back for a file that scrolls in. Nothing here opens a window: the list is laid
/// out in memory, five tiles across and four down.</summary>
public sealed class WrapPanelReuseTests
{
    private const double Tile = 100;

    [Theory]
    [InlineData(Orientation.Horizontal)]
    [InlineData(Orientation.Vertical)]
    public void ScrollingAWholeList_BuildsOnlyTheTilesThatFit(Orientation orientation) => OnUiThread(() =>
    {
        var list = new CountingList(orientation, 1000);
        int atRest = list.Made;
        Assert.InRange(atRest, 20, 40);

        for (int step = 0; step < 150; step++) { list.ScrollBy(120); AssertEveryTileIsInItsPlace(list); }

        Assert.InRange(list.Made, atRest, atRest + 10);
    });

    [Fact]
    public void JumpingToTheEndAndBack_ShowsTheRightFiles() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000);
        foreach (double offset in new double[] { 1e6, 0, 7350, 7300, 250, 1e6, 7350 })
        {
            list.ScrollTo(offset);
            AssertEveryTileIsInItsPlace(list);
        }
    });

    [Fact]
    public void FilesComingAndGoingWhileScrolled_LeaveEveryTileInItsPlace() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000);
        list.ScrollTo(5000);
        int shown = list.Tiles().Select(t => list.Items.IndexOf(t.Content)).Min();

        list.Files.RemoveAt(shown + 7); list.UpdateLayout(); AssertEveryTileIsInItsPlace(list);
        list.Files.RemoveAt(3); list.UpdateLayout(); AssertEveryTileIsInItsPlace(list);
        list.Files.Insert(shown + 4, "new"); list.UpdateLayout(); AssertEveryTileIsInItsPlace(list);
        list.Files[shown + 9] = "other"; list.UpdateLayout(); AssertEveryTileIsInItsPlace(list);
        list.Files.Move(shown + 2, shown + 11); list.UpdateLayout(); AssertEveryTileIsInItsPlace(list);
        list.ScrollBy(130); AssertEveryTileIsInItsPlace(list);
        list.Files.Clear(); list.UpdateLayout();
        Assert.Empty(list.Tiles());
        for (int i = 0; i < 300; i++) list.Files.Add("later " + i);
        list.UpdateLayout(); AssertEveryTileIsInItsPlace(list);
    });

    [Fact]
    public void AReusedTile_IsSelectedOnlyForASelectedFile() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000);
        list.SelectedIndex = 2;
        list.UpdateLayout();
        for (int step = 0; step < 30; step++)
        {
            list.ScrollBy(120);
            foreach (var tile in list.Tiles()) Assert.Equal(list.SelectedItems.Contains(tile.Content), tile.IsSelected);
        }
        list.ScrollTo(0);
        Assert.Equal("file 2", Assert.Single(list.Tiles(), t => t.IsSelected).Content);
    });

    // Each tile sits where its file belongs, no file is there twice, and the view is full.
    private static void AssertEveryTileIsInItsPlace(CountingList list)
    {
        var tiles = list.Tiles();
        Assert.Equal(tiles.Count, tiles.Select(t => t.Content).Distinct().Count());
        var seen = new HashSet<int>();
        foreach (var tile in tiles)
        {
            var at = tile.TransformToAncestor(list.Panel).Transform(new Point());
            double x = at.X + list.Panel.HorizontalOffset, y = at.Y + list.Panel.VerticalOffset;
            int column = (int)Math.Round(x / Tile), row = (int)Math.Round(y / Tile);
            int place = list.Panel.Orientation == Orientation.Vertical ? column * 4 + row : row * 5 + column;
            Assert.Equal(list.Items[place], tile.Content);
            seen.Add(place);
        }
        bool upright = list.Panel.Orientation == Orientation.Horizontal;
        double from = upright ? list.Panel.VerticalOffset : list.Panel.HorizontalOffset;
        double room = upright ? list.Panel.ViewportHeight : list.Panel.ViewportWidth;
        int across = upright ? 5 : 4;
        int first = (int)(from / Tile) * across, last = Math.Min(list.Items.Count, (int)Math.Ceiling((from + room) / Tile) * across) - 1;
        for (int i = first; i <= last; i++) Assert.Contains(i, seen);
    }

    private sealed class CountingList : ListBox
    {
        internal int Made;
        internal ObservableCollection<string> Files { get; }

        internal CountingList(Orientation orientation, int count)
        {
            Files = new(Enumerable.Range(0, count).Select(i => "file " + i));
            ItemsSource = Files;
            var panel = new FrameworkElementFactory(typeof(VirtualizingWrapPanel));
            panel.SetValue(VirtualizingWrapPanel.OrientationProperty, orientation);
            panel.SetValue(VirtualizingWrapPanel.ItemWidthProperty, Tile);
            panel.SetValue(VirtualizingWrapPanel.ItemHeightProperty, Tile);
            ItemsPanel = new ItemsPanelTemplate(panel);
            Template = new System.Windows.Controls.ControlTemplate(typeof(ListBox)) { VisualTree = Scroller() };
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(this, true);
            Width = 500; Height = 400;
            Measure(new Size(500, 400));
            Arrange(new Rect(0, 0, 500, 400));
            UpdateLayout();
        }

        private static FrameworkElementFactory Scroller()
        {
            var scroller = new FrameworkElementFactory(typeof(ScrollViewer));
            scroller.SetValue(ScrollViewer.CanContentScrollProperty, true);
            scroller.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            scroller.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            scroller.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            return scroller;
        }

        protected override DependencyObject GetContainerForItemOverride() { Made++; return base.GetContainerForItemOverride(); }

        internal VirtualizingWrapPanel Panel => Below<VirtualizingWrapPanel>(this).First();
        internal List<ListBoxItem> Tiles() => [.. Below<ListBoxItem>(this)];

        internal void ScrollBy(double pixels) => ScrollTo(pixels + (Panel.Orientation == Orientation.Vertical ? Panel.HorizontalOffset : Panel.VerticalOffset));

        internal void ScrollTo(double offset)
        {
            if (Panel.Orientation == Orientation.Vertical) Panel.SetHorizontalOffset(offset);
            else Panel.SetVerticalOffset(offset);
            UpdateLayout();
        }

        private static IEnumerable<T> Below<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T hit) yield return hit;
                foreach (var deeper in Below<T>(child)) yield return deeper;
            }
        }
    }

    private static void OnUiThread(Action test)
    {
        ExceptionDispatchInfo? failed = null;
        var thread = new Thread(() =>
        {
            try { test(); }
            catch (Exception ex) { failed = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failed?.Throw();
    }
}
