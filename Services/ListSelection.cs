using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace KillerShell.Services
{
    /// <summary>Changes to a whole selection at once.</summary>
    internal static class ListSelection
    {
        /// <summary>Picks every row that wasn't picked and drops every row that was.</summary>
        internal static void Invert(ListBox list)
        {
            var picked = new HashSet<object>(list.SelectedItems.Cast<object>());
            var rest = list.Items.Cast<object>().Where(row => !picked.Contains(row)).ToList();

            // Rows go in and out one at a time, so it starts from whichever end leaves fewer of them to do.
            if (rest.Count <= picked.Count)
            {
                list.UnselectAll();
                foreach (object row in rest) list.SelectedItems.Add(row);
            }
            else
            {
                list.SelectAll();
                foreach (object row in picked) list.SelectedItems.Remove(row);
            }
        }
    }
}
