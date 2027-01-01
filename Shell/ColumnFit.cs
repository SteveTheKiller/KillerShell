using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Shell
{
    /// <summary>
    /// Shares a pane that is too narrow among the columns of the details view (ResultsViewState). The columns give up what
    /// they don't need first: the location and the name, then the type, the size and the dates. When that isn't enough, the
    /// location and the type are made too narrow for what is in them, then the dates show only the day, and then the name gets
    /// shorter, but not too short to be read. A width set by hand is kept for as long as the other columns have any room to give.
    /// </summary>
    internal static class ColumnFit
    {
        // By their Grid.Column: 1 name, 2 location, 3 size, 4 modified, 5 type, 6 created, 7 dimensions, 8 duration, 9 artist, 10 date taken.
        private static readonly int[] Dates = [4, 6, 10];

        internal static bool IsDate(int column) => Array.IndexOf(Dates, column) >= 0;

        /// <param name="set">How wide each column is meant to be, and 0 for one that is hidden.</param>
        /// <param name="need">How wide what is in it is.</param>
        /// <param name="byHand">Whether its width was set by hand.</param>
        /// <param name="day">How wide a date is without its time.</param>
        /// <param name="sorted">The column the list is sorted by. A date keeps its time the longest there.</param>
        internal static double[] Share(double[] set, double[] need, bool[] byHand, double room, double day, int sorted)
        {
            var widths = (double[])set.Clone();
            for (int i = 1; i < widths.Length; i++)
                if (IsDate(i) && !byHand[i] && set[i] > 0) widths[i] = Math.Max(set[i], need[i]);
            if (room <= 0) return widths;   // not measured yet

            const double least = ResultsViewState.ColMinWidth, tiny = 24, readable = 140;
            Take(false, i => need[i], 1, 2);
            Take(false, i => need[i], 5);
            Take(false, i => need[i], 3);
            Take(false, i => need[i], Dates);
            Take(false, _ => least, 2, 5, 9);
            foreach (int i in Dates.Reverse().OrderBy(i => i == sorted))
            {
                if (widths.Sum() <= room) break;
                if (!byHand[i]) widths[i] = Math.Min(widths[i], day);
            }
            GiveBack(2, 5);
            Take(false, i => Math.Min(readable, Math.Max(least, need[i])), 1);
            Take(false, _ => tiny, 2, 5, 9);
            Take(false, _ => least, Dates);
            Take(false, _ => least, 3, 7, 8);
            Take(false, _ => tiny, [.. Dates, 3, 7, 8]);
            Take(false, _ => least, 1);
            // Something to read is left of every column, even if the last one is then cut off.
            Take(true, _ => tiny, [.. Enumerable.Range(1, widths.Length - 1)]);
            return widths;

            // A date's time leaves more room than was missing. These have use for it.
            void GiveBack(params int[] columns)
            {
                double left = room - widths.Sum();
                double Wish(int i) => widths[i] <= 0 || byHand[i] ? 0 : Math.Max(0, Math.Min(set[i], need[i]) - widths[i]);
                double wishes = columns.Sum(Wish);
                if (left <= 0 || wishes <= 0) return;
                double part = Math.Min(1, left / wishes);
                foreach (int i in columns) widths[i] += Wish(i) * part;
            }

            // Each gives the same part of what it can spare.
            void Take(bool all, Func<int, double> floor, params int[] columns)
            {
                double over = widths.Sum() - room;
                if (over <= 0) return;
                double Spare(int i) => widths[i] <= 0 || byHand[i] && !all ? 0 : Math.Max(0, widths[i] - floor(i));
                double spare = columns.Sum(Spare);
                if (spare <= 0) return;
                double part = Math.Min(1, over / spare);
                foreach (int i in columns) widths[i] -= Spare(i) * part;
            }
        }
    }

    /// <summary>A date in a row of the details view: whole, or only the day in a column that has no room for the time.
    /// With a parameter it is the tooltip instead, which has the whole date when the row doesn't.</summary>
    // Public so XAML's x:Static resolves it from BAML.
    public sealed class DateCell : IMultiValueConverter
    {
        public static readonly DateCell Instance = new();

        public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        {
            bool dayOnly = values[1] is true;
            if (values[0] is not DateTime date || date == default || parameter != null && !dayOnly) return null;
            return BidiText.Date(dayOnly && parameter == null ? SearchResult.DayLabel(date) : SearchResult.DateLabel(date));
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>Measures what the columns of one pane need, in the pane's own type.</summary>
    internal sealed class ColumnNeeds(FilePane pane)
    {
        private const double Gap = 10;          // between a cell and the next one (FilePane.xaml)
        private const double CloudMark = 26;    // beside a name in a synced folder

        private readonly TextBlock _text = new() { UseLayoutRounding = false };
        private string _look = "";
        private readonly double[] _headings = new double[ResultsViewState.LastColumn + 1];
        private double _date, _day;
        private ResultRows? _rows;
        private bool _known;
        private readonly double[] _need = new double[ResultsViewState.LastColumn + 1];

        /// <summary>The rows of a listing are there, or others are.</summary>
        internal void Forget() => _known = false;

        /// <summary>How wide a date can get. It only changes with the type and Windows' format, never with the rows.</summary>
        internal double Date { get { Look(); return _date; } }

        /// <summary>The same without the time.</summary>
        internal double Day { get { Look(); return _day; } }

        /// <summary>How wide each column has to be for what is in it. The rows are only looked at when somebody asks, which is
        /// when the pane is too narrow for all of them.</summary>
        internal double[] All()
        {
            Look();
            var rows = pane.Active?.Results;
            if (_known && ReferenceEquals(rows, _rows)) return _need;
            _rows = rows;
            _known = true;
            for (int i = 1; i < _need.Length; i++) _need[i] = ColumnFit.IsDate(i) ? _date : _headings[i];
            if (rows == null || rows.Count == 0) return _need;

            bool synced = false;
            Longest names = new(), places = new();
            string? place = null;
            foreach (var row in rows)
            {
                names.Offer(row.NameLabel);
                synced |= row.Cloud != default;
                if (ReferenceEquals(row.Directory, place)) continue;
                places.Offer(place = row.Directory);
            }
            // A folder's first few hundred files have nearly all of its types, and each one is asked of Windows.
            var types = rows.Take(500).Select(row => row.TypeName).Distinct();
            _need[1] = Math.Max(_need[1], names.Texts.Select(text => Wide(text, 11)).Max() + Gap + (synced ? CloudMark : 0));
            _need[2] = Math.Max(_need[2], places.Texts.Select(text => Wide(text, 10.5)).Max() + Gap);
            _need[5] = Math.Max(_need[5], types.Select(text => Wide(text, 10.5)).Max() + Gap);
            return _need;
        }

        private void Look()
        {
            var font = (FontFamily)pane.FindResource("MonoFont");
            var mode = TextOptions.GetTextFormattingMode(pane);
            var dpi = VisualTreeHelper.GetDpi(pane);
            var format = CultureInfo.CurrentCulture.DateTimeFormat;
            string look = string.Join("|", font.Source, mode, dpi.DpiScaleX, format.ShortDatePattern, format.ShortTimePattern, LocaleManager.Current);
            if (look == _look) return;
            _look = look;
            _known = false;
            _text.FontFamily = font;
            TextOptions.SetTextFormattingMode(_text, mode);
            VisualTreeHelper.SetRootDpi(_text, dpi);
            _date = LongestDate(SearchResult.DateLabel) + Gap;
            _day = LongestDate(SearchResult.DayLabel) + Gap;
            foreach (var (column, key) in new[] { (1, "Str_Col_Name"), (2, "Str_Col_Folder"), (3, "Str_Col_Size"), (5, "Str_Col_Type") })
            {
                Controls.HeadFace.SetWords(_text, (string)pane.FindResource(key));   // with their capital, as the heading has them
                _headings[column] = Wide(_text.Text, 11.5, FontWeights.SemiBold) + 24;   // its button's edges and the arrow
            }
            _headings[3] = Math.Max(_headings[3], Wide("1023.9 MB", 10.5) + Gap);   // no size is longer
        }

        // Every day of a year, before and after noon: not every calendar has our months. With the widest digit everywhere
        // only a few different ones are left to measure.
        private double LongestDate(Func<DateTime, string> label)
        {
            char digit = Enumerable.Range(0, 10).Select(i => (char)('0' + i)).OrderByDescending(one => Wide(new string(one, 8), 10.5)).First();
            var first = new DateTime(2028, 1, 1, 10, 48, 0);
            return Enumerable.Range(0, 366 * 2).Select(half => label(first.AddHours(12 * half)))
                .Select(text => new string([.. text.Select(c => c is >= '0' and <= '9' ? digit : c)])).Distinct().Max(text => Wide(text, 10.5));
        }

        private double Wide(string text, double size, FontWeight weight = default)
        {
            if (text.Length == 0) return 0;
            _text.Text = text;
            _text.FontSize = size;
            _text.FontWeight = weight == default ? FontWeights.Normal : weight;
            _text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Math.Ceiling(_text.DesiredSize.Width) + 2;   // the columns and their cells are rounded down to whole pixels
        }

        /// <summary>Keeps the few texts with the most letters in them, so a hundred thousand rows cost a dozen measurements.</summary>
        private sealed class Longest
        {
            private readonly (int Length, string Text)[] _top = new (int, string)[12];
            private int _least;   // where the shortest of them is

            internal IEnumerable<string> Texts => _top.Select(one => one.Text ?? "");

            internal void Offer(string? text)
            {
                if (text == null) return;
                int length = text.Length;
                foreach (char c in text) if (c >= '\u1100') length++;   // Chinese, Japanese and Korean letters are twice as wide
                if (length <= _top[_least].Length) return;
                _top[_least] = (length, text);
                for (int i = 0; i < _top.Length; i++) if (_top[i].Length < _top[_least].Length) _least = i;
            }
        }
    }
}
