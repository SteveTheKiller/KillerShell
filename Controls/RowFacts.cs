using System.Windows;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Controls
{
    /// <summary>
    /// Reads the file behind a details row when the row comes into view with a dimensions, duration, artist or
    /// date taken column showing. Rows are recycled as the list scrolls, so a row handed another file first
    /// takes back a request that hasn't been answered.
    /// </summary>
    public static class RowFacts
    {
        public static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached(
            "Row", typeof(SearchResult), typeof(RowFacts), new PropertyMetadata(null, OnChanged));

        public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached(
            "Shown", typeof(bool), typeof(RowFacts), new PropertyMetadata(false, OnChanged));

        // Comes back on when a synced file is downloaded or a download gets its real name, so the same row asks again.
        public static readonly DependencyProperty UnreadProperty = DependencyProperty.RegisterAttached(
            "Unread", typeof(bool), typeof(RowFacts), new PropertyMetadata(false, OnChanged));

        private static readonly DependencyProperty WaitingProperty = DependencyProperty.RegisterAttached(
            "Waiting", typeof(HelperTicket<FileFacts>), typeof(RowFacts));

        public static SearchResult? GetRow(DependencyObject d) => (SearchResult?)d.GetValue(RowProperty);
        public static void SetRow(DependencyObject d, SearchResult? value) => d.SetValue(RowProperty, value);
        public static bool GetShown(DependencyObject d) => (bool)d.GetValue(ShownProperty);
        public static void SetShown(DependencyObject d, bool value) => d.SetValue(ShownProperty, value);
        public static bool GetUnread(DependencyObject d) => (bool)d.GetValue(UnreadProperty);
        public static void SetUnread(DependencyObject d, bool value) => d.SetValue(UnreadProperty, value);

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            (d.GetValue(WaitingProperty) as HelperTicket<FileFacts>)?.Cancel();
            d.ClearValue(WaitingProperty);
            if (GetShown(d) && GetRow(d) is { Facts: null } row) d.SetValue(WaitingProperty, FileFacts.Fill(row, d.Dispatcher));
        }
    }
}
