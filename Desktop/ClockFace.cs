using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The faces the bar's clock can wear (BarClock.cs), chosen in App Settings (Shell/TaskbarSettings.cs):
    /// text in a font of its own, an analog dial, LED segments that glow, or flip cards. Each draws itself, so the
    /// clock needs no font the PC may not have, apart from the text face's own choice.</summary>
    internal static class ClockFace
    {
        internal const string Text = "", Analog = "Analog", Led = "LED", Flip = "Flip";
        internal static readonly string[] Styles = [Text, Analog, Led, Flip];

        /// <summary>Font choices by setting value, then the family each one is. Empty is the bar's own.</summary>
        internal static readonly (string Value, string Name, string Family)[] Fonts =
        [
            ("", "", ""),
            ("KillerSans", "Killer Sans", "/KillerShell;component/Fonts/#Killer Sans"),
            ("Punktype", "Punktype", "/KillerShell;component/Fonts/#Punktype"),
            ("Lacquer", "Lacquer", "/KillerShell;component/Fonts/#Lacquer"),
            ("Consolas", "Consolas", "Consolas"),
            ("Bahnschrift", "Bahnschrift", "Bahnschrift"),
            ("Impact", "Impact", "Impact"),
            ("SegoeScript", "Segoe Script", "Segoe Script"),
        ];

        /// <summary>Color choices by setting value. Empty is the theme's text, Accent is the bar's accent.</summary>
        internal static readonly (string Value, string Hex)[] Colors =
        [
            ("", ""), ("Accent", ""), ("Red", "#E8303C"), ("Orange", "#F58A1F"), ("Yellow", "#FFE000"), ("Green", "#33CC55"),
            ("Teal", "#1FB8B0"), ("Blue", "#3D8BFF"), ("Purple", "#9B5CE0"), ("Magenta", "#E83CC8"), ("White", "#FFFFFF"), ("Gray", "#A0A0A0"),
        ];

        /// <summary>Size choices by setting value, and how much each scales the text beside the clock. Empty is medium.</summary>
        internal static readonly (string Value, double Scale)[] Sizes = [("Small", 0.8), ("", 1), (Large, 1.4)];

        private const string Large = "Large";

        /// <summary>What stays free on either side of the bar, the same as around its buttons.</summary>
        private const double Edge = 2;

        /// <summary>The room a clock has across the bar.</summary>
        private static double Room(BarShape shape) => shape.Size - 2 * Edge;

        /// <summary>How much of that room a dial, LED digits and flip cards take. A large one takes it all.</summary>
        private static double Filled(BarShape shape) => Room(shape) * (shape.ClockSize == Large ? 1 : shape.ClockSize.Length == 0 ? 0.78 : 0.62);

        private static double Scale(BarShape shape) => Sizes.First(s => s.Value == shape.ClockSize).Scale;

        internal static FontFamily? FamilyOf(string font)
            => Fonts.FirstOrDefault(f => f.Value == font) is { Family.Length: > 0 } found
                ? new FontFamily(new Uri("pack://application:,,,/"), found.Family.StartsWith("/", StringComparison.Ordinal) ? "." + found.Family.Substring("/KillerShell;component".Length) : found.Family)
                : null;

        /// <summary>Points a brush property at the chosen color: a fixed one, or the theme's that follows it.</summary>
        internal static void Paint(FrameworkElement on, DependencyProperty property, string color)
        {
            string hex = Colors.FirstOrDefault(c => c.Value == color).Hex ?? "";
            if (hex.Length > 0) on.SetValue(property, Frozen((Color)ColorConverter.ConvertFromString(hex)));
            else on.SetResourceReference(property, color == "Accent" ? "PrimaryBrush" : "TextBrush");
        }

        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>The time alone in the clock's time format, with the seconds when they are wanted.</summary>
        internal static string TimeOnly(DateTime now, BarShape shape)
        {
            var culture = CultureInfo.CurrentCulture;
            string time = shape.ClockTime.Length > 0 ? shape.ClockTime : culture.DateTimeFormat.ShortTimePattern;
            if (shape.ClockSeconds) time = ClockFormats.WithSeconds(time);
            return now.ToString(time, culture);
        }

        /// <summary>The face for this shape, showing <paramref name="now"/>.</summary>
        internal static FrameworkElement Build(BarShape shape, DateTime now)
        {
            switch (shape.ClockStyle)
            {
                case Analog:
                    double across = Filled(shape);
                    var dial = new AnalogDial { Time = now, Seconds = shape.ClockSeconds, Width = across, Height = across };
                    Paint(dial, AnalogDial.InkProperty, shape.ClockColor);
                    if (shape.Upright) return dial;
                    // Beside a level bar's dial there is room for the date.
                    var date = new TextBlock { Text = BidiText.Date(now.ToString(shape.ClockDate.Length > 0 ? shape.ClockDate : CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern, CultureInfo.CurrentCulture)), FontSize = shape.TextSize * Scale(shape), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                    Paint(date, TextBlock.ForegroundProperty, shape.ClockColor);
                    var both = new StackPanel { Orientation = Orientation.Horizontal };
                    both.Children.Add(dial);
                    both.Children.Add(date);
                    return both;
                case Led:
                    var led = new LedDigits { Text = Lines(TimeOnly(now, shape), shape.Upright), DigitHeight = shape.Upright ? Filled(shape) / LedDigits.TwoWide : Filled(shape) };
                    Paint(led, LedDigits.InkProperty, shape.ClockColor);
                    return led;
                case Flip:
                    return FlipCards(Lines(TimeOnly(now, shape), shape.Upright), shape);
                default:
                    if (shape.ClockSize == Large && !shape.Upright)
                    {
                        var culture = CultureInfo.CurrentCulture;
                        var tall = new TallText
                        {
                            Time = BidiText.Date(TimeOnly(now, shape)) ?? "",
                            Date = BidiText.Date(now.ToString(shape.ClockDate.Length > 0 ? shape.ClockDate : culture.DateTimeFormat.ShortDatePattern, culture)) ?? "",
                            Height = Room(shape),
                        };
                        if (FamilyOf(shape.ClockFont) is { } own) TextBlock.SetFontFamily(tall, own);
                        Paint(tall, TallText.InkProperty, shape.ClockColor);
                        return tall;
                    }
                    string whole = shape.ClockSeconds && !shape.Upright
                        ? ClockFormats.Minutes(now, shape.ClockDate, ClockFormats.WithSeconds(shape.ClockTime.Length > 0 ? shape.ClockTime : CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern))
                        : ClockFormats.Minutes(now, shape.ClockDate, shape.ClockTime);
                    var text = new TextBlock
                    {
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontSize = Math.Max(9, (shape.Upright && shape.Size < 40 ? 11 : shape.TextSize) * Scale(shape)),
                        Text = shape.Upright ? ClockFormats.Narrow(now, shape.ClockDate, shape.ClockTime) : BidiText.Date(whole),
                    };
                    if (FamilyOf(shape.ClockFont) is { } family) text.FontFamily = family;
                    Paint(text, TextBlock.ForegroundProperty, shape.ClockColor);
                    if (!shape.Upright) return text;
                    // A thin upright bar is narrower than the date: the text shrinks to fit across it. A large one grows to.
                    return shape.ClockSize == Large ? new Viewbox { Child = text, Width = Room(shape) }
                        : new Viewbox { Child = text, StretchDirection = StretchDirection.DownOnly, MaxWidth = Room(shape) };
            }
        }

        /// <summary>An upright bar is narrow: the hours, the minutes and AM or PM each go on a line of their own.</summary>
        private static string Lines(string time, bool upright)
            => !upright ? time : string.Join("\n", time.Split([':', ' ', ' ', ' '], StringSplitOptions.RemoveEmptyEntries));

        /// <summary>What LED digits and flip cards draw one after the other: each character, but a word that reads from right
        /// to left, such as the Persian AM, in one piece, because its letters go the other way.</summary>
        internal static IEnumerable<string> Pieces(string line)
            => Regex.Matches(line, "[\u0590-\u08FF](?:.*[\u0590-\u08FF])?|.").Cast<Match>().Select(piece => piece.Value);

        private static FrameworkElement FlipCards(string time, BarShape shape)
        {
            // The digits read from left to right in every language.
            var rows = new StackPanel { VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            const double between = 1, wide = 0.62;   // around each card, and its width against its height
            double tall = shape.Upright ? (Filled(shape) - 4 * between) / (2 * wide) : Filled(shape), size = tall * 0.86;
            foreach (string line in time.Split('\n'))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, shape.Upright ? between : 0, 0, shape.Upright ? between : 0) };
                if (line.Any(char.IsDigit)) row.Height = tall;   // the colon's font would make it taller
                foreach (string piece in Pieces(line))
                {
                    char c = piece[0];
                    if (char.IsDigit(c))
                    {
                        var digit = new TextBlock { Text = c.ToString(), FontSize = size, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                        digit.FontFamily = FamilyOf(shape.ClockFont) ?? new FontFamily("Bahnschrift, Segoe UI");
                        Paint(digit, TextBlock.ForegroundProperty, shape.ClockColor.Length == 0 ? "White" : shape.ClockColor);
                        var card = new Grid { Width = tall * wide, Height = tall, Margin = new Thickness(between, 0, between, 0) };
                        card.Children.Add(new Border
                        {
                            CornerRadius = new CornerRadius(3),
                            Background = new LinearGradientBrush(Color.FromRgb(0x30, 0x30, 0x30), Color.FromRgb(0x14, 0x14, 0x14), 90),
                            BorderBrush = Frozen(Color.FromRgb(0x05, 0x05, 0x05)),
                            BorderThickness = new Thickness(1),
                        });
                        card.Children.Add(digit);
                        // The split the top card folds down at.
                        card.Children.Add(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Background = Frozen(Color.FromArgb(0xC0, 0, 0, 0)) });
                        row.Children.Add(card);
                    }
                    else
                    {
                        var mark = new TextBlock { Text = c == ' ' || c == ' ' || c == ' ' ? " " : piece, FontSize = c == ':' ? size : size * 0.6, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0, 1, 0) };
                        Paint(mark, TextBlock.ForegroundProperty, shape.ClockColor);
                        row.Children.Add(mark);
                    }
                }
                rows.Children.Add(row);
            }
            return rows;
        }
    }

    /// <summary>The time over the date, as tall as it is told to be. A font keeps room above and below its digits, which
    /// would leave a third of the bar empty, so this goes by what is drawn.</summary>
    internal sealed class TallText : FrameworkElement
    {
        internal static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(TallText),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        internal Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
        internal string Time { get; set; } = "";
        internal string Date { get; set; } = "";

        // The time's share of the height, and the date's. What is left is between them.
        private const double TimeShare = 0.56, DateShare = 0.31;

        /// <summary>The lines turn around by themselves in a right-to-left language, so WPF must not turn them once more.</summary>
        internal TallText() => FlowDirection = FlowDirection.LeftToRight;

        /// <summary>With the digits and the reading direction the text clock's other sizes have.</summary>
        private FormattedText Line(string text, double size) => new(text, CultureInfo.CurrentCulture, LayoutDirection.For(CultureInfo.CurrentCulture),
            new Typeface(TextBlock.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Ink,
            new NumberSubstitution(NumberCultureSource.User, null, NumberSubstitutionMethod.AsCulture), VisualTreeHelper.GetDpi(this).PixelsPerDip);

        /// <summary>A line in the middle. One that reads from right to left is drawn from its right end.</summary>
        private void Draw(DrawingContext dc, FormattedText line, double top)
            => dc.DrawText(line, new Point((ActualWidth + (line.FlowDirection == FlowDirection.RightToLeft ? line.Width : -line.Width)) / 2, top));

        /// <summary>A line whose drawn part is <paramref name="tall"/>, and how far that part is below its top. Every digit
        /// counts, so the text keeps its size from one minute to the next.</summary>
        private (FormattedText Text, double Above) Fit(string text, double tall)
        {
            const double sample = 100;
            var drawn = Line(text + "0123456789", sample).BuildGeometry(new Point()).Bounds;
            if (drawn.IsEmpty || tall <= 0) return (Line(text, 1), 0);
            double size = sample * tall / drawn.Height;
            return (Line(text, size), drawn.Top * size / sample);
        }

        protected override Size MeasureOverride(Size available)
            => new(Math.Max(Fit(Time, Height * TimeShare).Text.Width, Fit(Date, Height * DateShare).Text.Width), Height);

        protected override void OnRender(DrawingContext dc)
        {
            var (time, aboveTime) = Fit(Time, ActualHeight * TimeShare);
            var (date, aboveDate) = Fit(Date, ActualHeight * DateShare);
            Draw(dc, time, -aboveTime);
            Draw(dc, date, ActualHeight * (1 - DateShare) - aboveDate);
        }
    }

    /// <summary>A round dial with hour marks and hands.</summary>
    internal sealed class AnalogDial : FrameworkElement
    {
        internal static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(AnalogDial),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        internal Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
        internal DateTime Time { get; set; }
        internal bool Seconds { get; set; }

        /// <summary>It turns the same way in every language.</summary>
        internal AnalogDial() => FlowDirection = FlowDirection.LeftToRight;

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight), r = size / 2 - 1;
            if (r < 4) return;
            var middle = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(null, new Pen(Ink, Math.Max(1, size / 22)), middle, r, r);
            var thin = new Pen(Ink, Math.Max(1, size / 30));
            for (int hour = 0; hour < 12; hour++)
            {
                double a = hour * Math.PI / 6, inner = hour % 3 == 0 ? r * 0.72 : r * 0.84;
                dc.DrawLine(thin, At(middle, a, inner), At(middle, a, r * 0.94));
            }
            double minutes = Time.Minute + Time.Second / 60.0, hours = Time.Hour % 12 + minutes / 60;
            dc.DrawLine(new Pen(Ink, Math.Max(1.5, size / 11)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, middle, At(middle, hours * Math.PI / 6, r * 0.5));
            dc.DrawLine(new Pen(Ink, Math.Max(1, size / 16)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, middle, At(middle, minutes * Math.PI / 30, r * 0.78));
            if (Seconds)
            {
                var accent = TryFindResource("PrimaryBrush") as Brush ?? Brushes.Red;
                dc.DrawLine(new Pen(accent, Math.Max(1, size / 34)), middle, At(middle, Time.Second * Math.PI / 30, r * 0.86));
            }
            dc.DrawEllipse(Ink, null, middle, size / 18, size / 18);
        }

        private static Point At(Point middle, double angle, double length)
            => new(middle.X + Math.Sin(angle) * length, middle.Y - Math.Cos(angle) * length);
    }

    /// <summary>Seven-segment digits that glow in their color, with the unlit segments faintly there, as on a real
    /// LED clock. A line break starts a new line; letters (AM, PM) are drawn small beside the digits.</summary>
    internal sealed class LedDigits : FrameworkElement
    {
        internal static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(LedDigits),
            new FrameworkPropertyMetadata(Brushes.Red, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((LedDigits)d).Glow()));

        internal Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
        internal string Text { get; set; } = "";
        internal double DigitHeight { get; set; } = 16;

        // Segments a to g, clockwise from the top, then the middle.
        private static readonly int[] Lit = [0b0111111, 0b0000110, 0b1011011, 0b1001111, 0b1100110, 0b1101101, 0b1111101, 0b0000111, 0b1111111, 0b1101111];

        private const double DigitShare = 0.56, GapShare = 0.16, LeanShare = 0.06;

        /// <summary>How wide two digits are for each unit of their height.</summary>
        internal const double TwoWide = 2 * DigitShare + GapShare + LeanShare;

        private double DigitWidth => DigitHeight * DigitShare;
        private double Gap => DigitHeight * GapShare;

        /// <summary>The digits read from left to right in every language.</summary>
        internal LedDigits() => FlowDirection = FlowDirection.LeftToRight;

        private void Glow()
        {
            var color = Ink is SolidColorBrush solid ? solid.Color : Colors.Red;
            Effect = new DropShadowEffect { Color = color, ShadowDepth = 0, BlurRadius = Math.Max(4, DigitHeight * 0.45), Opacity = 0.85 };
        }

        /// <summary>Nothing is free after the last digit, but the digits lean out over their feet.</summary>
        private double WidthOf(string line)
            => DigitHeight * LeanShare - (line.Length > 0 && char.IsDigit(line[line.Length - 1]) ? Gap : 0) + ClockFace.Pieces(line).Sum(WidthOfPiece);

        private double WidthOfPiece(string piece)
            => piece[0] is var c && char.IsDigit(c) ? DigitWidth + Gap : c == ':' ? DigitHeight * 0.4 : c == ' ' || c == ' ' || c == ' ' ? Gap * 2 : WidthOf(Letters(piece));

        private FormattedText Letters(string piece)
            => new(piece, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), DigitHeight * 0.5, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        /// <summary>The same for each letter of AM and PM, and for a word or a wider letter what it needs.</summary>
        private double WidthOf(FormattedText letters) => Math.Max(DigitHeight * 0.42, letters.Width + DigitHeight * 0.06);

        protected override Size MeasureOverride(Size available)
        {
            if (Effect == null) Glow();
            var lines = Text.Split('\n');
            return new Size(lines.Max(WidthOf), lines.Length * (DigitHeight + Gap) - Gap);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var lines = Text.Split('\n');
            double y = (ActualHeight - (lines.Length * (DigitHeight + Gap) - Gap)) / 2;
            var faint = Ink.Clone();
            faint.Opacity = 0.06;
            foreach (string line in lines)
            {
                double x = (ActualWidth - WidthOf(line)) / 2;
                foreach (string piece in ClockFace.Pieces(line))
                {
                    char c = piece[0];
                    if (char.IsDigit(c) && c - '0' is var n and >= 0 and <= 9)
                    {
                        for (int s = 0; s < 7; s++) dc.DrawGeometry((Lit[n] >> s & 1) == 1 ? Ink : faint, null, Segment(s, x, y));
                        x += DigitWidth + Gap;
                    }
                    else if (c == ':')
                    {
                        double dot = DigitHeight * 0.08, mid = x + DigitHeight * 0.2;
                        dc.DrawEllipse(Ink, null, new Point(mid, y + DigitHeight * 0.3), dot, dot);
                        dc.DrawEllipse(Ink, null, new Point(mid, y + DigitHeight * 0.7), dot, dot);
                        x += DigitHeight * 0.4;
                    }
                    else if (c == ' ' || c == ' ' || c == ' ') x += Gap * 2;
                    else
                    {
                        var letters = Letters(piece);
                        dc.DrawText(letters, new Point(x, y + DigitHeight - letters.Height));
                        x += WidthOf(letters);
                    }
                }
                y += DigitHeight + Gap;
            }
        }

        /// <summary>One segment as a slanted bar with pointed ends.</summary>
        private Geometry Segment(int s, double x, double y)
        {
            double w = DigitWidth, h = DigitHeight, t = h * 0.13, half = h / 2, lean = h * LeanShare;
            // Horizontal: a at the top, g in the middle, d at the bottom. Vertical: f and b on top, e and c below.
            (double x1, double y1, double x2, double y2) = s switch
            {
                0 => (x + t / 2, y + t / 2, x + w - t / 2, y + t / 2),
                1 => (x + w - t / 2, y + t / 2, x + w - t / 2, y + half),
                2 => (x + w - t / 2, y + half, x + w - t / 2, y + h - t / 2),
                3 => (x + t / 2, y + h - t / 2, x + w - t / 2, y + h - t / 2),
                4 => (x + t / 2, y + half, x + t / 2, y + h - t / 2),
                5 => (x + t / 2, y + t / 2, x + t / 2, y + half),
                _ => (x + t / 2, y + half, x + w - t / 2, y + half),
            };
            // Leaning like a real display: the higher a point, the further right.
            double Lean(double py) => (y + h - py) / h * lean;
            x1 += Lean(y1);
            x2 += Lean(y2);
            double gap = t * 0.35, k = t / 2;
            var figure = new PathFigure { IsClosed = true };
            if (y1 == y2)
            {
                x1 += gap; x2 -= gap;
                figure.StartPoint = new Point(x1, y1);
                figure.Segments.Add(new PolyLineSegment(new[] { new Point(x1 + k, y1 - k), new Point(x2 - k, y1 - k), new Point(x2, y1), new Point(x2 - k, y1 + k), new Point(x1 + k, y1 + k) }, true));
            }
            else
            {
                y1 += gap; y2 -= gap;
                figure.StartPoint = new Point(x1, y1);
                figure.Segments.Add(new PolyLineSegment(new[] { new Point(x1 + k, y1 + k), new Point(x2 + k, y2 - k), new Point(x2, y2), new Point(x2 - k, y2 - k), new Point(x1 - k, y1 + k) }, true));
            }
            var geometry = new PathGeometry([figure]);
            geometry.Freeze();
            return geometry;
        }
    }
}
