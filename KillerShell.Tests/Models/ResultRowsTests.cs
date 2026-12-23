using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KillerShell.Models;
using Xunit;

// Not KillerShell.Tests.Models: that name would hide KillerShell.Models from every other test.
namespace KillerShell.Tests;

/// <summary>A folder's rows used to go into a list that was still sorted and grouped from the last folder, one at a
/// time, so each of them was put in order against all the rows before it. A folder of 4,800 files froze the window for
/// seconds when it was opened, and again whenever it was listed anew. Nothing here opens a window.</summary>
public sealed class ResultRowsTests
{
    [Fact]
    public void AFolderGoesInAsOneChange_SortedAndGrouped() => OnUiThread(() =>
    {
        var rows = new ResultRows();
        var view = (ListCollectionView)CollectionViewSource.GetDefaultView(rows);
        rows.Refill(Folder("first", 300), () => NewestFirst(view));

        var changes = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)view).CollectionChanged += (_, e) => changes.Add(e.Action);
        rows.Refill(Folder("second", 400), () => NewestFirst(view));

        Assert.Equal([NotifyCollectionChangedAction.Reset], changes);
        Assert.Equal(400, view.Count);
        var shown = view.Cast<SearchResult>().ToList();
        Assert.All(shown, r => Assert.StartsWith("second", r.FileName));
        Assert.Equal(shown.OrderByDescending(r => r.Modified).Select(r => r.FileName), shown.Select(r => r.FileName));
        var groups = view.Groups!.Cast<CollectionViewGroup>().ToList();
        Assert.True(groups.Count > 2);
        Assert.Equal(groups.Count, groups.Select(g => g.Name).Distinct().Count());
        Assert.All(groups, g => Assert.All(g.Items.Cast<SearchResult>(), r => Assert.Equal(g.Name, r.ModifiedGroup)));
    });

    [Fact]
    public void TheFilterIsOnFromTheStart() => OnUiThread(() =>
    {
        var rows = new ResultRows();
        var view = CollectionViewSource.GetDefaultView(rows);
        rows.Refill(Folder("note", 50), () => view.Filter = o => ((SearchResult)o).FileName.EndsWith("7"));
        Assert.Equal(["note 17", "note 27", "note 37", "note 47", "note 7"], view.Cast<SearchResult>().Select(r => r.FileName).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(50, rows.Count);
    });

    [Fact]
    public void AnotherFolder_LeavesNoOldRowSelectedOrOnScreen() => OnUiThread(() =>
    {
        var rows = new ResultRows();
        var view = CollectionViewSource.GetDefaultView(rows);
        rows.Refill(Folder("first", 500), () => NewestFirst(view, grouped: false));
        var scroller = new FrameworkElementFactory(typeof(ScrollViewer));
        scroller.SetValue(ScrollViewer.CanContentScrollProperty, true);
        scroller.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        var list = new ListBox { ItemsSource = rows, Width = 300, Height = 400, Template = new ControlTemplate(typeof(ListBox)) { VisualTree = scroller } };
        list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        list.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(Border)) };
        list.ItemTemplate.VisualTree.SetValue(FrameworkElement.HeightProperty, 20.0);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        list.Measure(new Size(300, 400)); list.Arrange(new Rect(0, 0, 300, 400)); list.UpdateLayout();
        list.SelectedItem = view.Cast<SearchResult>().First();
        int told = 0;
        list.SelectionChanged += (_, _) => told++;

        rows.Refill(Folder("second", 500), () => NewestFirst(view, grouped: false));
        list.UpdateLayout();

        Assert.Null(list.SelectedItem);
        Assert.Equal(1, told);
        var onScreen = Below<ListBoxItem>(list).Select(i => i.Content).OfType<SearchResult>().ToList();
        Assert.NotEmpty(onScreen);
        Assert.All(onScreen, r => Assert.StartsWith("second", r.FileName));
    });

    // As ApplySort does it for a folder sorted by its Modified column.
    private static void NewestFirst(ICollectionView view, bool grouped = true)
    {
        view.SortDescriptions.Clear();
        if (view.GroupDescriptions.Count > 0) view.GroupDescriptions.Clear();
        view.SortDescriptions.Add(new SortDescription(nameof(SearchResult.Modified), ListSortDirection.Descending));
        if (grouped) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SearchResult.ModifiedGroup)));
    }

    private static List<SearchResult> Folder(string name, int count) => [.. Enumerable.Range(0, count).Select(i => new SearchResult
    {
        FilePath = @"C:\folder\" + name + " " + i, FileName = name + " " + i, Directory = @"C:\folder",
        Modified = DateTime.Now.AddHours(-(i * 7919 % count) * 5), Seq = i,
    })];

    private static IEnumerable<T> Below<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in Below<T>(child)) yield return deeper;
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
