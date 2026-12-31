using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KillerShell.Controls;

namespace KillerShell.Tools
{
    /// <summary>A glyph whose place a turning ring takes while its work goes on. With animations off the glyph stays, so
    /// there is always a line of words that says what is going on.</summary>
    internal sealed class BusyGlyph : Grid
    {
        private readonly Sign _glyph;
        private readonly RotateTransform _turn = new();
        private readonly Ellipse _ring;

        /// <param name="brush">Null for the color of the text it stands in, as in a button.</param>
        /// <param name="takesRoom">A Killer icon is larger than the glyph, and moves the word beside it. Otherwise it is centered on the glyph's place.</param>
        internal BusyGlyph(IconCode glyph, double size, string? brush, bool takesRoom = false)
        {
            if (takesRoom) MinWidth = MinHeight = size; else Width = Height = size;
            VerticalAlignment = VerticalAlignment.Center;
            _glyph = new Sign(glyph, size, brush) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            double line = Math.Max(1.5, size / 8), around = Math.PI * (size - line) / line;   // dashes count in widths of the line
            _ring = new Ellipse
            {
                Width = size, Height = size, StrokeThickness = line, StrokeDashArray = [around * 0.7, around], StrokeDashCap = PenLineCap.Round,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _turn, Visibility = Visibility.Collapsed,
            };
            _ring.SetBinding(Shape.StrokeProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), Source = _glyph });
            Children.Add(_glyph);
            Children.Add(_ring);
            // Out of sight it costs nothing.
            IsVisibleChanged += (_, _) => Turn();
        }

        /// <summary>The ring is there instead of the glyph.</summary>
        internal bool Turns => _ring.Visibility == Visibility.Visible;

        internal void Show(IconCode glyph, string brush) => _glyph.Show(glyph, brush);

        internal void Busy(bool busy)
        {
            busy &= Anim.Enabled;
            if (busy == Turns) return;
            _ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _glyph.Visibility = busy ? Visibility.Hidden : Visibility.Visible;
            Turn();
        }

        private void Turn()
        {
            if (!Turns || !IsVisible) { _turn.BeginAnimation(RotateTransform.AngleProperty, null); return; }
            var turn = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(900))) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(turn, 30);
            _turn.BeginAnimation(RotateTransform.AngleProperty, turn);
        }
    }
}
