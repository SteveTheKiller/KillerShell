using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Models;
using Xunit;

namespace KillerShell.Tests.Controls;

/// <summary>A folder is listed again when it changes on disk, when you come back to its tab and when a view option changes.
/// The file at the top of the view has to stay there. WPF only guesses how high the rows are that it hasn't drawn, so the
/// same number of pixels was another file each time. Nothing here opens a window: the lists are laid out in memory, with
/// the panels, the headings and the settings of the real one.</summary>
public sealed class ListPlaceTests
{
    private const int Details = 2, Icons = 1, List = 0;

    [Theory]
    [InlineData(700)]
    [InlineData(3480)]
    [InlineData(20032)]
    [InlineData(48211)]
    public void ListingTheSameFolderAgain_KeepsTheTopFile(double offset) => OnUiThread(() =>
    {
        foreach (int view in new[] { Details, Icons, List })
        {
            var folder = new FolderList(view, Files(4800));
            folder.ScrollTo(offset);
            var before = folder.Top();
            folder.ListAgain(Files(4800));
            Same(before, folder.Top(), view);
            folder.ListAgain(Files(4800));
            Same(before, folder.Top(), view);
        }
    });

    [Fact]
    public void NewFilesAbove_LeaveTheTopFileWhereItWas() => OnUiThread(() =>
    {
        foreach (int view in new[] { Details, Icons, List })
        {
            var folder = new FolderList(view, Files(4800));
            folder.ScrollTo(12000);
            var before = folder.Top();
            // 285 files are whole lines in every view here, 5 across and 19 down, so the file keeps its place in its line too.
            folder.ListAgain([.. Files(285, "new"), .. Files(4800)]);
            Same(before, folder.Top(), view);
        }
    });

    [Fact]
    public void WhenTheTopFilesAreGone_TheNextOneStaysWhereItWas() => OnUiThread(() =>
    {
        var folder = new FolderList(Details, Files(4800));
        folder.ScrollTo(12000);
        var shown = folder.Shown();
        var gone = new HashSet<string>(shown.Take(3).Select(f => f.Name));
        folder.ListAgain([.. Files(4800).Where(f => !gone.Contains(f.FileName))]);
        var now = folder.Shown().Single(f => f.Name == shown[3].Name);
        Assert.InRange(now.At - shown[3].At, -0.6, 0.6);
    });

    [Fact]
    public void AFolderThatEndsSooner_ShowsItsEnd() => OnUiThread(() =>
    {
        foreach (int view in new[] { Details, Icons, List })
        {
            var folder = new FolderList(view, Files(4800));
            folder.ScrollTo(1e6);
            folder.ListAgain(Files(900));
            Assert.Equal("file 0899", folder.Shown().Last().Name);
        }
    });

    [Fact]
    public void AtTheTop_NewFilesShow() => OnUiThread(() =>
    {
        var folder = new FolderList(Details, Files(4800));
        folder.ListAgain([.. Files(240, "new"), .. Files(4800)]);
        Assert.Equal("new 0000", folder.Top().Name);
    });

    [Fact]
    public void AnotherFolder_StartsAtItsTop() => OnUiThread(() =>
    {
        foreach (int view in new[] { Details, Icons, List })
        {
            var folder = new FolderList(view, Files(4800));
            folder.ScrollTo(12000);
            folder.Open(Files(4800, "new"));
            Assert.Equal("new 0000", folder.Top().Name);
        }
    });

    // Every tab of a pane shows its files in the same list.
    [Fact]
    public void EachTab_KeepsItsOwnPlace() => OnUiThread(() =>
    {
        foreach (int view in new[] { Details, Icons, List })
        {
            var folder = new FolderList(view, Files(4800));
            var first = folder.Tab;
            folder.ScrollTo(12000);
            var left = folder.Top();

            var second = folder.OpenTab(Files(4800, "new"));
            Assert.Equal((view, "new 0000"), (view, folder.Top().Name));
            folder.ScrollTo(3000);
            var leftSecond = folder.Top();

            folder.Switch(first);
            Same(left, folder.Top(), view);
            folder.Switch(second);
            Same(leftSecond, folder.Top(), view);
        }
    });

    // The other pane can show the same tab in another view.
    [Fact]
    public void ATabThatMovesToAnotherView_StillShowsItsFile() => OnUiThread(() =>
    {
        foreach (var (from, to) in new[] { (Details, List), (List, Details), (List, Icons), (Icons, List) })
        {
            var folder = new FolderList(from, Files(4800));
            folder.ScrollTo(12000);
            string file = folder.Top().Name;
            var other = new FolderList(to, Files(300, "new"));
            folder.Leave();
            other.Switch(folder.Tab);
            Assert.Contains(file, other.Shown().Select(f => f.Name));
        }
    });

    private static void Same((string Name, double At) before, (string Name, double At) after, int view)
    {
        Assert.Equal((view, before.Name), (view, after.Name));
        Assert.InRange(after.At - before.At, -0.6, 0.6);
    }

    // The newest first, as a folder opens. They fall into all eight date groups.
    private static List<SearchResult> Files(int count, string name = "file")
    {
        var newest = DateTime.Today.AddHours(name == "new" ? 12 : 6);
        return [.. Enumerable.Range(0, count).Select(i => new SearchResult
        {
            FileName = $"{name} {i:0000}",
            FilePath = $@"C:\Made up\{name} {i:0000}",
            Modified = newest.AddMinutes(-(name == "new" ? i : i * (double)i / 12)),
        })];
    }

    private sealed class FolderList
    {
        internal SearchTab Tab { get; private set; } = new("made up");
        private ResultRows _rows => Tab.Results;
        private readonly ListBox _list;
        private readonly int _view;

        internal FolderList(int view, List<SearchResult> files)
        {
            _view = view;
            string panel = view switch
            {
                Details => "<VirtualizingStackPanel/>",
                Icons => "<k:VirtualizingWrapPanel ItemWidth='100' ItemHeight='110'/>",
                _ => "<k:VirtualizingWrapPanel Orientation='Vertical' ItemWidth='220' ItemHeight='24'/>",
            };
            string across = view == List ? "Auto" : "Disabled", down = view == List ? "Disabled" : "Auto";
            // The headings are the app's (FilePane.xaml): higher than a row, and an unknown number of them above the view.
            string headings = view != Details ? "" : """
                <ListBox.GroupStyle><GroupStyle>
                    <GroupStyle.ContainerStyle><Style TargetType='GroupItem'><Setter Property='Template'><Setter.Value>
                        <ControlTemplate TargetType='GroupItem'><StackPanel><ContentPresenter x:Name='PART_Header'/><ItemsPresenter x:Name='ItemsPresenter'/></StackPanel></ControlTemplate>
                    </Setter.Value></Setter></Style></GroupStyle.ContainerStyle>
                    <GroupStyle.HeaderTemplate><DataTemplate><Border Height='31'/></DataTemplate></GroupStyle.HeaderTemplate>
                </GroupStyle></ListBox.GroupStyle>
                """;
            _list = (ListBox)XamlReader.Parse($"""
                <ListBox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                         xmlns:k='clr-namespace:KillerShell;assembly=KillerShell' Width='600' Height='480' Padding='0' BorderThickness='0'
                         VirtualizingPanel.IsVirtualizing='True' VirtualizingPanel.VirtualizationMode='Recycling' VirtualizingPanel.ScrollUnit='Pixel'
                         VirtualizingPanel.CacheLength='0' VirtualizingPanel.IsVirtualizingWhenGrouping='True' ScrollViewer.CanContentScroll='True'
                         ScrollViewer.HorizontalScrollBarVisibility='{across}' ScrollViewer.VerticalScrollBarVisibility='{down}'>
                    <ListBox.Template><ControlTemplate TargetType='ListBox'><ScrollViewer CanContentScroll='True'
                        HorizontalScrollBarVisibility='{across}' VerticalScrollBarVisibility='{down}'><ItemsPresenter/></ScrollViewer></ControlTemplate></ListBox.Template>
                    {headings}
                    <ListBox.ItemsPanel><ItemsPanelTemplate>{panel}</ItemsPanelTemplate></ListBox.ItemsPanel>
                    <ListBox.ItemContainerStyle><Style TargetType='ListBoxItem'><Setter Property='Template'><Setter.Value>
                        <ControlTemplate TargetType='ListBoxItem'><ContentPresenter/></ControlTemplate></Setter.Value></Setter></Style></ListBox.ItemContainerStyle>
                    <ListBox.ItemTemplate><DataTemplate><Border Height='24'/></DataTemplate></ListBox.ItemTemplate>
                </ListBox>
                """);
            _list.ItemsSource = _rows;
            Fill(files);
            _list.Measure(new Size(600, 480));
            _list.Arrange(new Rect(0, 0, 600, 480));
            Settle();
        }

        private ScrollViewer View => ListPlace.Below<ScrollViewer>(_list)!;

        private void Fill(List<SearchResult> files)
        {
            var view = CollectionViewSource.GetDefaultView(_rows);
            _rows.Refill(files, () =>
            {
                view.SortDescriptions.Clear();
                view.GroupDescriptions.Clear();
                view.SortDescriptions.Add(new SortDescription(nameof(SearchResult.Modified), ListSortDirection.Descending));
                if (_view == Details) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SearchResult.ModifiedGroup)));
            });
        }

        internal void ListAgain(List<SearchResult> files)
        {
            var place = ListPlace.Of(_list);
            Fill(files);
            place?.PutBack(_list);
            Settle();
        }

        internal void Leave() => ListPlace.Leave(_list, Tab);

        internal SearchTab OpenTab(List<SearchResult> files)
        {
            var tab = new SearchTab("another");
            var before = Tab;
            Tab = tab;
            Fill(files);
            Tab = before;
            Switch(tab);
            return tab;
        }

        internal void Switch(SearchTab to)
        {
            Leave();
            Tab = to;
            _list.ItemsSource = _rows;
            ListPlace.Return(_list, to);
            Settle();
        }

        internal void Open(List<SearchResult> files)
        {
            Fill(files);
            ListPlace.ToTop(_list);
            Settle();
        }

        // Down the way a wheel goes, so the rows on the way have been drawn once and WPF knows their height.
        internal void ScrollTo(double offset)
        {
            for (int step = 1; step <= 20; step++)
            {
                if (_view == List) View.ScrollToHorizontalOffset(offset * step / 20);
                else View.ScrollToVerticalOffset(offset * step / 20);
                Settle();
            }
        }

        // The layout, and what WPF puts off until there is nothing else to do.
        private void Settle()
        {
            _list.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            _list.UpdateLayout();
        }

        /// <summary>The first file that is in view, and how far its edge is from the view's.</summary>
        internal (string Name, double At) Top() => Shown()[0];

        internal List<(string Name, double At)> Shown()
        {
            var view = View;
            return [.. Rows(_list).Where(r => r.IsVisible || r.ActualHeight > 0)
                .Select(r => (File: (SearchResult)r.DataContext, Box: r.TransformToAncestor(view).TransformBounds(new Rect(r.RenderSize))))
                .Where(r => r.Box.Bottom > 0.5 && r.Box.Right > 0.5 && r.Box.Top < view.ViewportHeight - 0.5 && r.Box.Left < view.ViewportWidth - 0.5)
                .OrderBy(r => _list.Items.IndexOf(r.File))
                .Select(r => (r.File.FileName, _view == List ? r.Box.Left : r.Box.Top))];
        }

        private static IEnumerable<ListBoxItem> Rows(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ListBoxItem { DataContext: SearchResult } row) yield return row;
                else foreach (var deeper in Rows(child)) yield return deeper;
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
