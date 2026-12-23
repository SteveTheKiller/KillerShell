using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Data;

namespace KillerShell.Models
{
    /// <summary>A tab's rows, as the list shows them.</summary>
    public sealed class ResultRows : ObservableCollection<SearchResult>
    {
        /// <summary>Puts a whole listing in place of the last one. <paramref name="arrange"/> sets its sort, groups and
        /// filter. The view hears of it once, when all of that is known. Told of every row, it would put each one in
        /// order and into its group against all the rows before it, which takes seconds for a few thousand files.</summary>
        internal void Refill(IEnumerable<SearchResult> rows, Action arrange)
        {
            CheckReentrancy();
            using (CollectionViewSource.GetDefaultView(this).DeferRefresh())
            {
                Items.Clear();
                foreach (var row in rows) Items.Add(row);
                OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
                OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                arrange();
            }
        }
    }
}
