using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KillerShell.Models;

namespace KillerShell.Controls
{
    /// <summary>Where a scrolled file list stands, so that filling it again leaves the same file at the top. The files in
    /// view say that, and the pixels only when none of them is left: WPF guesses how high the rows and headings are that
    /// it hasn't drawn, so after a refill the same number of pixels is another file.</summary>
    internal sealed class ListPlace
    {
        private readonly double _x, _y;
        private readonly bool _sideways;
        private readonly List<(string Path, double At)> _files;

        private ListPlace(double x, double y, bool sideways, List<(string, double)> files) => (_x, _y, _sideways, _files) = (x, y, sideways, files);

        // List view scrolls sideways and the others down, and none does both (ResultsView.cs).
        private static bool Sideways(ListBox list) => ScrollViewer.GetHorizontalScrollBarVisibility(list) != ScrollBarVisibility.Disabled;

        /// <summary>The list's place, or null at its top, where new files are meant to show.</summary>
        internal static ListPlace? Of(ListBox list)
        {
            if (Below<ScrollViewer>(list) is not { } view || (view.HorizontalOffset <= 0 && view.VerticalOffset <= 0)) return null;
            bool sideways = Sideways(list);
            var files = Rows(list)
                .Select(row => (File: (SearchResult)row.DataContext, Box: Box(row, view)))
                .Where(r => sideways ? r.Box.Right > 0.5 && r.Box.Left < view.ViewportWidth - 0.5
                                     : r.Box.Bottom > 0.5 && r.Box.Top < view.ViewportHeight - 0.5)
                .OrderBy(r => sideways ? r.Box.Left : r.Box.Top).ThenBy(r => sideways ? r.Box.Top : r.Box.Left)
                .Select(r => (r.File.FilePath, sideways ? r.Box.Left : r.Box.Top));
            return new ListPlace(view.HorizontalOffset, view.VerticalOffset, sideways, [.. files]);
        }

        /// <summary>Remembers where a tab's list stands, as another tab takes the list over.</summary>
        internal static void Leave(ListBox list, SearchTab tab)
        {
            if (ReferenceEquals(list.ItemsSource, tab.Results)) tab.Place = Of(list);
        }

        /// <summary>Takes a tab that has its rows back in the list to where it was left. One that is new there starts at the
        /// top: the list itself would stay as far down as the tab before it.</summary>
        internal static void Return(ListBox list, SearchTab tab)
        {
            if (tab.Place is { } place) place.PutBack(list);
            else ToTop(list);
        }

        internal static void ToTop(ListBox list)
        {
            if (Below<ScrollViewer>(list) is not { } view) return;
            list.UpdateLayout();
            view.ScrollToHorizontalOffset(0);
            view.ScrollToVerticalOffset(0);
            list.UpdateLayout();
        }

        /// <summary>Scrolls the first of those files that is still in the list to where it was.</summary>
        internal void PutBack(ListBox list)
        {
            if (Below<ScrollViewer>(list) is not { } view) return;
            list.UpdateLayout();
            // Close already, and in the icon view and the compact list exact as long as no file came or went. In a view
            // that scrolls the other way it means nothing, and the file goes to the edge.
            bool sameWay = Sideways(list) == _sideways;
            view.ScrollToHorizontalOffset(sameWay ? _x : 0);
            view.ScrollToVerticalOffset(sameWay ? _y : 0);
            list.UpdateLayout();

            var wanted = new HashSet<string>(_files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            var there = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Items.Count && there.Count < wanted.Count; i++)
                if (list.Items[i] is SearchResult r && wanted.Contains(r.FilePath) && !there.ContainsKey(r.FilePath)) there.Add(r.FilePath, i);
            foreach (var (path, at) in _files)
                if (there.TryGetValue(path, out int index)) { Bring(list, view, index, sameWay ? at : 0); return; }
        }

        private static void Bring(ListBox list, ScrollViewer view, int index, double at)
        {
            bool sideways = Sideways(list);
            object file = list.Items[index];
            // Each round draws the rows it lands on, so WPF's guess gets better. A list that can't go further stops it.
            for (int round = 0; round < 30; round++)
            {
                double from = sideways ? view.HorizontalOffset : view.VerticalOffset, by;
                var rows = Rows(list).ToList();
                if (rows.Find(row => ReferenceEquals(row.DataContext, file)) is { } own)
                {
                    var box = Box(own, view);
                    by = (sideways ? box.Left : box.Top) - at;
                    if (Math.Abs(by) < 0.5) return;
                }
                else if (list.IsGrouping)
                {
                    // WPF can't scroll to a file inside a group that isn't drawn, so this counts the rows up to it.
                    if (rows.Count == 0) return;
                    int here = list.Items.IndexOf(rows[0].DataContext);
                    by = (index - here) * rows[0].ActualHeight;
                }
                else
                {
                    // Before the rows are drawn WPF would put this off and scroll at some later time.
                    if (list.ItemContainerGenerator.Status != GeneratorStatus.ContainersGenerated) return;
                    list.ScrollIntoView(file);
                    list.UpdateLayout();
                    if ((sideways ? view.HorizontalOffset : view.VerticalOffset) == from) return;
                    continue;
                }
                if (sideways) view.ScrollToHorizontalOffset(from + by);
                else view.ScrollToVerticalOffset(from + by);
                list.UpdateLayout();
                if (Math.Abs((sideways ? view.HorizontalOffset : view.VerticalOffset) - from) < 0.01) return;
            }
        }

        private static Rect Box(ListBoxItem row, ScrollViewer view) => row.TransformToAncestor(view).TransformBounds(new Rect(row.RenderSize));

        // The rows that are drawn and have a file. A row handed back for reuse has none, or no place.
        private static IEnumerable<ListBoxItem> Rows(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is UIElement { Visibility: not Visibility.Visible }) continue;
                if (child is ListBoxItem row) { if (row.DataContext is SearchResult && row.ActualHeight > 0) yield return row; }
                else foreach (var deeper in Rows(child)) yield return deeper;
            }
        }

        internal static T? Below<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if ((child as T ?? Below<T>(child)) is { } hit) return hit;
            }
            return null;
        }
    }
}
