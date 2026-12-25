using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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

    // The icon view's tiles take their size and their padding from the list, and WPF looks that list up once, after a
    // layout. A tile that was out of the tree by then never found it, and showed a name without an icon from then on.
    [Fact]
    public void ATileThatComesBack_StillReadsItsSettingsFromTheList() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000, fromList: true);
        AssertEveryTileKnowsItsList(list);
        var view = new Size(500, 400);
        // Two wheel movements before the layout is finished: the first needs a line of tiles more than the second.
        list.Panel.SetVerticalOffset(1050); list.Panel.Measure(view);
        list.Panel.SetVerticalOffset(1000); list.Panel.Measure(view);
        list.UpdateLayout();
        // WPF's last try at finding the list for a new tile, after which it gives up on it.
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        AssertEveryTileKnowsItsList(list);
        for (int step = 0; step < 20; step++) { list.ScrollBy(130); AssertEveryTileKnowsItsList(list); }
    });

    [Fact]
    public void AViewThatChangesSize_KeepsEveryTileInItsPlace() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000, fromList: true);
        list.ScrollTo(7350);
        foreach (double height in new double[] { 250, 400, 120, 400, 330, 400 })
        {
            list.Height = height;
            list.Measure(new Size(500, height)); list.Arrange(new Rect(0, 0, 500, height)); list.UpdateLayout();
            AssertEveryTileIsInItsPlace(list);
            AssertEveryTileKnowsItsList(list);
            list.ScrollBy(130);
            AssertEveryTileIsInItsPlace(list);
            AssertEveryTileKnowsItsList(list);
        }
    });

    // A view first tries to do without its scroll bar. That fits one more file across, so the list looks shorter for a
    // moment. The place in the list may not be cut to that length: End never got to the last file, and kept trying.
    [Fact]
    public void AViewWithAScrollBar_CanBeScrolledToTheLastFile() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000, bar: ScrollBarVisibility.Auto);
        list.ScrollTo(1e6);
        for (int again = 0; again < 3; again++)
        {
            list.Scroller.InvalidateMeasure();
            list.UpdateLayout();
            Assert.Equal(list.Scroller.ScrollableHeight, list.Scroller.VerticalOffset);
            Assert.Equal("file 999", list.Tiles().Last().Content);
        }
        Assert.Equal(250 * Tile - 400, list.Scroller.ScrollableHeight);   // four across, not five
    });

    [Fact]
    public void AListThatGetsShorter_StaysAtItsNewEnd() => OnUiThread(() =>
    {
        var list = new CountingList(Orientation.Horizontal, 1000);
        list.ScrollTo(1e6);
        while (list.Files.Count > 500) list.Files.RemoveAt(list.Files.Count - 1);
        list.UpdateLayout();
        Assert.Equal(100 * Tile - 400, list.Panel.VerticalOffset);
        for (int i = 0; i < 500; i++) list.Files.Add("later " + i);
        list.UpdateLayout();
        Assert.Equal(100 * Tile - 400, list.Panel.VerticalOffset);
    });

    // The compact list moves sideways and the icon view up and down. WPF asks the panel which of the two it is before it
    // scrolls for these keys, and without an answer it takes every list for one that moves up and down.
    [Theory]
    // 200 rows of 5 with 4 in view, and 250 columns of 4 with 5 in view. The first Page Down goes to the last row or column in view.
    [InlineData(Orientation.Horizontal, "End 999 at 19600, Home 0 at 0, PageDown 15 at 0, PageDown 35 at 400, PageUp 20 at 400, PageUp 0 at 0, Down 5 at 0, Right 6 at 0, Up 1 at 0, Left 0 at 0")]
    [InlineData(Orientation.Vertical, "End 999 at 24500, Home 0 at 0, PageDown 16 at 0, PageDown 36 at 500, PageUp 20 at 500, PageUp 0 at 0, Down 1 at 0, Right 5 at 0, Up 4 at 0, Left 0 at 0")]
    public void HomeEndAndPageKeys_MoveThroughTheWholeList(Orientation orientation, string way) => OnUiThread(() =>
    {
        var list = new CountingList(orientation, 1000);
        using var keyboard = list.TakeKeyboard();
        foreach (string step in way.Split([", "], StringSplitOptions.None))
        {
            string[] said = step.Split(' ');
            list.Press((Key)Enum.Parse(typeof(Key), said[0]));
            Assert.Equal(step, $"{said[0]} {list.At} at {list.Offset}".Replace("file ", ""));
            AssertEveryTileIsInItsPlace(list);
        }
    });

    private static void AssertEveryTileKnowsItsList(CountingList list)
    {
        Assert.Equal(list.Tiles().Count, list.Pictures().Count);
        Assert.All(list.Pictures(), picture => Assert.Equal(48, picture.Width));
    }

    // Each tile sits where its file belongs, no file is there twice, and the view is full.
    private static void AssertEveryTileIsInItsPlace(CountingList list)
    {
        var tiles = list.Tiles();
        Assert.Equal(tiles.Count, tiles.Select(t => t.Content).Distinct().Count());
        // Home, End and Tab take the first, the last and the next tile in the tree.
        var order = tiles.Select(t => list.Items.IndexOf(t.Content)).ToList();
        Assert.Equal(order.OrderBy(i => i), order);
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

        internal CountingList(Orientation orientation, int count, bool fromList = false, ScrollBarVisibility bar = ScrollBarVisibility.Hidden)
        {
            if (fromList)
            {
                Tag = 48.0;
                // From XAML like the app's own tiles, because WPF looks the list up later for those than for a template made in code.
                ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(
                    "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Grid>" +
                    "<Border Width='{Binding Tag, RelativeSource={RelativeSource AncestorType=ListBox}}'/></Grid></DataTemplate>");
            }
            Files = new(Enumerable.Range(0, count).Select(i => "file " + i));
            ItemsSource = Files;
            var panel = new FrameworkElementFactory(typeof(VirtualizingWrapPanel));
            panel.SetValue(VirtualizingWrapPanel.OrientationProperty, orientation);
            panel.SetValue(VirtualizingWrapPanel.ItemWidthProperty, Tile);
            panel.SetValue(VirtualizingWrapPanel.ItemHeightProperty, Tile);
            ItemsPanel = new ItemsPanelTemplate(panel);
            Template = new System.Windows.Controls.ControlTemplate(typeof(ListBox)) { VisualTree = MakeScroller(bar) };
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);   // as the app's list says too
            ScrollViewer.SetCanContentScroll(this, true);
            Width = 500; Height = 400;
            Measure(new Size(500, 400));
            Arrange(new Rect(0, 0, 500, 400));
            UpdateLayout();
        }

        private static FrameworkElementFactory MakeScroller(ScrollBarVisibility bar)
        {
            var scroller = new FrameworkElementFactory(typeof(ScrollViewer));
            scroller.SetValue(ScrollViewer.CanContentScrollProperty, true);
            scroller.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            scroller.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, bar);
            scroller.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            return scroller;
        }

        protected override DependencyObject GetContainerForItemOverride() { Made++; return base.GetContainerForItemOverride(); }

        internal VirtualizingWrapPanel Panel => Below<VirtualizingWrapPanel>(this).First();
        internal ScrollViewer Scroller => Below<ScrollViewer>(this).First();
        internal List<ListBoxItem> Tiles() => [.. Below<ListBoxItem>(this)];

        /// <summary>What the item template puts in each tile: the only border whose size comes from the list.</summary>
        internal List<Border> Pictures() => [.. Below<ListBoxItem>(this).SelectMany(Below<ContentPresenter>).SelectMany(Below<Border>)];

        internal double Offset => Panel.Orientation == Orientation.Vertical ? Panel.HorizontalOffset : Panel.VerticalOffset;

        /// <summary>Gives the list the keyboard, through a window that only takes messages: Windows never shows one.</summary>
        internal HwndSource TakeKeyboard()
        {
            var source = new HwndSource(new HwndSourceParameters("WrapPanelReuseTests") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 500, Height = 400 }) { RootVisual = this };
            UpdateLayout();
            Assert.True(Tiles()[0].Focus());
            return source;
        }

        /// <summary>The file that has the keyboard.</summary>
        internal object? At => (Keyboard.FocusedElement as ListBoxItem)?.Content;

        internal void Press(Key key)
        {
            var on = (UIElement)Keyboard.FocusedElement;
            on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
            UpdateLayout();
        }

        internal void ScrollBy(double pixels) => ScrollTo(pixels + Offset);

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
