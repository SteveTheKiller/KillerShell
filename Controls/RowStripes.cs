using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace KillerShell.Controls
{
    /// <summary>
    /// Says which rows of a list have the tint of every second one. It goes by the row's own place, and each group starts over. WPF's
    /// AlternationIndex counts from whatever row was made first, so after a jump down the list every tint would be on the row beside it.
    /// </summary>
    internal static class RowStripes
    {
        public static readonly DependencyProperty OddProperty = DependencyProperty.RegisterAttached("Odd", typeof(bool), typeof(RowStripes), new PropertyMetadata(false));
        public static bool GetOdd(DependencyObject row) => (bool)row.GetValue(OddProperty);
        public static void SetOdd(DependencyObject row, bool value) => row.SetValue(OddProperty, value);

        /// <summary>On the strip in a row's template: it is counted again whenever the row is used for another item.</summary>
        public static readonly DependencyProperty CountedProperty = DependencyProperty.RegisterAttached("Counted", typeof(bool), typeof(RowStripes), new PropertyMetadata(false, (d, _) =>
        {
            if (d is not FrameworkElement strip) return;
            strip.SizeChanged += (_, _) => Count(strip);   // a new row gets its item before it stands in the list
            strip.DataContextChanged += (_, _) => Count(strip);
        }));
        public static bool GetCounted(DependencyObject strip) => (bool)strip.GetValue(CountedProperty);
        public static void SetCounted(DependencyObject strip, bool value) => strip.SetValue(CountedProperty, value);

        /// <summary>Counts the rows on show again when one is added or goes, or the list has another order.</summary>
        internal static void Watch(ListBox list)
        {
            bool waits = false;
            ((INotifyCollectionChanged)list.Items).CollectionChanged += (_, _) =>
            {
                if (waits) return;   // a search adds them by the hundred
                waits = true;
                list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { waits = false; Under(list); }));
            };
        }

        private static void Under(DependencyObject at)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(at, i);
                if (child is FrameworkElement strip && GetCounted(strip)) Count(strip);
                else Under(child);
            }
        }

        private static void Count(FrameworkElement strip)
        {
            for (DependencyObject? at = strip; at is not null; at = VisualTreeHelper.GetParent(at))
                if (at is ListBoxItem row)
                {
                    if (ItemsControl.ItemsControlFromItemContainer(row) is not { } list) return;
                    int place = list.ItemContainerGenerator.IndexFromContainer(row);
                    if (place < 0) return;
                    if (list.Items.Groups is { } groups)
                        foreach (CollectionViewGroup group in groups)
                        {
                            if (place < group.ItemCount) break;
                            place -= group.ItemCount;
                        }
                    SetOdd(strip, place % 2 == 1);
                    return;
                }
        }
    }
}
