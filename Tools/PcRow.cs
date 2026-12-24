using System.Windows;
using System.Windows.Controls;

namespace KillerShell.Tools
{
    /// <summary>One line of a card: what it is as a glyph and in words, a smaller line under those for what else there is to know,
    /// and at the far end how it stands and what to press.</summary>
    internal sealed class PcRow : Grid
    {
        /// <summary>A row's height with one line and with two, and the room of the glyph or tick box before the words.</summary>
        internal const double Low = 32, High = 44, GlyphRoom = 24;

        private readonly TextBlock _read = Small(13, "MutedTextBrush"), _under = Small(12, "MutedTextBrush");

        internal BusyGlyph Glyph { get; }
        internal TextBlock Title { get; } = Small(13, "TextBrush");

        internal PcRow(int glyph, string brush = "TextBrush", params UIElement[] end)
        {
            MinHeight = Low;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(GlyphRoom) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Glyph = new BusyGlyph(glyph, 16, brush) { HorizontalAlignment = HorizontalAlignment.Left };
            Children.Add(Glyph);

            Title.Visibility = Visibility.Visible;
            _read.Margin = new Thickness(12, 0, 0, 0);
            // Beside its name while there is room, and under it otherwise.
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 3) };
            words.Children.Add(new WrapPanel { Children = { Title, _read } });
            words.Children.Add(_under);
            SetColumn(words, 1);
            Children.Add(words);

            if (end.Length == 0) return;
            var last = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            foreach (var one in end) last.Children.Add(one);
            SetColumn(last, 2);
            Children.Add(last);
        }

        /// <summary>The smaller line under the name, or nothing.</summary>
        internal string Under
        {
            get => _under.Text;
            set
            {
                Put(_under, value);
                MinHeight = value.Length > 0 ? High : Low;
            }
        }

        /// <summary>Something only to read, right after the name.</summary>
        internal string Read { set => Put(_read, value); }

        private static void Put(TextBlock line, string text)
        {
            line.Text = text;
            line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static TextBlock Small(double size, string brush)
        {
            var line = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            line.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return line;
        }
    }
}
