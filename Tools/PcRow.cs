using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace KillerShell.Tools
{
    /// <summary>One line of a card: what it is as a glyph and in words, a smaller line under those for what else there is to know,
    /// and at the far end how it stands and what to press or change.</summary>
    internal sealed class PcRow : Grid
    {
        /// <summary>A row's height with one line and with two, and the room of the glyph or tick box before the words.</summary>
        internal const double Low = 26, High = 38, GlyphRoom = 24;

        /// <summary>The size of a page's text, and of the smaller line under a name.</summary>
        internal const double Text = 12, SmallText = 11;

        // A dropdown or a button is as high as a row, so it keeps this much from the ones over and under it.
        private const double Apart = 3;

        /// <summary>The widest a control in a row gets (a dropdown holding "1:05 PM" ran 460 wide before), unless a
        /// dropdown's longest choice needs more, and the narrowest.</summary>
        internal const double ControlMost = 300, ControlLeast = 200;

        // The names beside values to read share a column down the page. One longer than this goes on a second line.
        private const double FactMost = 200;

        private readonly TextBlock _read = Small(Text, "MutedTextBrush"), _under = Small(SmallText, "MutedTextBrush");
        private readonly Controls.IconCode _glyph;
        private readonly string _brush;

        internal BusyGlyph Glyph { get; }
        internal TextBlock Title { get; } = Small(Text, "TextBrush");

        /// <param name="glyph">0 for a line that belongs to the one over it, such as an address under its connection's name.</param>
        /// <param name="end">How it stands and what to press, at the far end.</param>
        internal PcRow(Controls.IconCode glyph, string brush = "TextBrush", params UIElement[] end)
        {
            (_glyph, _brush) = (glyph, brush);
            MinHeight = Low;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(GlyphRoom) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Glyph = new BusyGlyph(glyph, 16, brush) { HorizontalAlignment = HorizontalAlignment.Left, Visibility = glyph.Code == 0 ? Visibility.Collapsed : Visibility.Visible };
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
            var last = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, Apart, 0, Apart) };
            foreach (var one in end)
            {
                if (one is Button next && last.Children.Count > 0) next.Margin = new Thickness(last.Children[last.Children.Count - 1] is Button ? 8 : 12, 0, 0, 0);
                last.Children.Add(one);
            }
            SetColumn(last, 2);
            Children.Add(last);
        }

        /// <summary>A setting's name with what changes it at the far end, the controls lined up down the page.</summary>
        internal static PcRow For(Controls.IconCode glyph, FrameworkElement control)
        {
            var row = new PcRow(glyph);
            row.ColumnDefinitions[2] = new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star), MinWidth = ControlLeast, MaxWidth = ControlMost };
            row.Title.Margin = new Thickness(0, 0, 12, 0);
            if (control is Panel) control.VerticalAlignment = VerticalAlignment.Center;
            if (control.Margin == default) control.Margin = new Thickness(0, Apart, 0, Apart);
            SetColumn(control, 2);
            row.Children.Add(control);
            row.Names(control);
            return row;
        }

        /// <summary>Something to read and copy, right after the names of its kind.</summary>
        internal static PcRow Fact(Controls.IconCode glyph, FrameworkElement value)
        {
            var row = new PcRow(glyph);
            row.ColumnDefinitions[1] = new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "Facts" };
            row.ColumnDefinitions[2] = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            row.Title.MaxWidth = FactMost;
            row.Title.Margin = new Thickness(0, 0, 16, 0);
            SetColumn(value, 2);
            row.Children.Add(value);
            row.Names(value);
            return row;
        }

        /// <summary>Puts something under the name that is too wide to stand beside it, such as a row of colors.</summary>
        internal PcRow Below(FrameworkElement what)
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = Low });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var room = new Grid { Margin = new Thickness(0, 0, 0, 4), Children = { what } };
            SetColumn(room, 1);
            SetColumnSpan(room, ColumnDefinitions.Count - 1);
            SetRow(room, 1);
            Children.Add(room);
            Names(what);
            return this;
        }

        // LabeledBy gives no name until something has asked about the label, so a control reached first would have none.
        private void Names(FrameworkElement control) => control.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(TextBlock.Text)) { Source = Title });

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

        /// <summary>Says under the name what is wrong here, with a warning in the glyph's place, or takes both away.</summary>
        internal void Warn(string words)
        {
            Under = words;
            bool wrong = words.Length > 0;
            Glyph.Show(wrong ? 0xE7BA : _glyph, wrong ? "WarnBrush" : _brush);
            _under.SetResourceReference(TextBlock.ForegroundProperty, wrong ? "TextBrush" : "MutedTextBrush");
        }

        /// <summary>Something only to read, right after the name.</summary>
        internal string Read { set => Put(_read, value); }

        /// <summary>Shows a lock for a setting that isn't this account's to change, in place of its glyph.</summary>
        internal void Lock(bool locked) => Glyph.Show(locked ? 0xE72E : _glyph, locked ? "MutedTextBrush" : _brush);

        /// <summary>Puts a picture where the glyph is, such as 98SE's drive, or the glyph again when there is none.</summary>
        internal void Picture(ImageSource? picture)
        {
            if (_picture == null && picture == null) return;
            if (_picture == null)
            {
                _picture = new Controls.PixelImage { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(_picture, BitmapScalingMode.HighQuality);
                Children.Add(_picture);
            }
            _picture.Source = picture;
            Glyph.Visibility = picture == null ? Visibility.Visible : Visibility.Collapsed;
        }

        private Image? _picture;

        /// <summary>The whole of what the smaller line has only the end of, such as a file's folder.</summary>
        internal string? Tip { set => _under.ToolTip = value; }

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
