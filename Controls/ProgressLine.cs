#nullable enable
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
#if NET48 || WINDOWS
using BorderBase = System.Windows.Controls.Border;
#else
using BorderBase = KillerFamily.Compat.DrawnBorder;   // Avalonia seals its own Border's drawing
#endif

namespace KillerShell.Controls
{
    /// <summary>
    /// The family's progress bar. <see cref="Filled"/> is how much is done, from 0 to 1. <see cref="IsBusy"/> is for work
    /// nobody can measure: a piece runs along the line, and with animations off it stands still in the middle. Never fill a
    /// bar with a made-up number instead. <see cref="HasStopped"/> leaves the bar where it was, in a delete button's red.
    /// It takes the theme's colors and its own height, 6, so a host sets only its width. 98SE draws a sunken Windows 98
    /// bar of blocks, 14 high. Say in words beside it what is going on: a screen reader reads those and not the bar.
    /// </summary>
    public sealed class ProgressLine : BorderBase
    {
        private const double Thin = 6, Retro98 = 14, Piece = 0.3, Lap = 1500;

        public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(
            nameof(Filled), typeof(double), typeof(ProgressLine), new PropertyMetadata(0.0, OnChanged));
        public double Filled { get => GetValue(FilledProperty) is double filled ? filled : 0; set => SetValue(FilledProperty, value); }

        public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
            nameof(IsBusy), typeof(bool), typeof(ProgressLine), new PropertyMetadata(false, OnChanged));
        public bool IsBusy { get => GetValue(IsBusyProperty) is true; set => SetValue(IsBusyProperty, value); }

        public static readonly DependencyProperty HasStoppedProperty = DependencyProperty.Register(
            nameof(HasStopped), typeof(bool), typeof(ProgressLine), new PropertyMetadata(false, OnChanged));
        public bool HasStopped { get => GetValue(HasStoppedProperty) is true; set => SetValue(HasStoppedProperty, value); }

        // Followed, so a new theme or accent draws the bar again.
        private static readonly DependencyProperty ClassicProperty = DependencyProperty.Register(
            "Classic", typeof(object), typeof(ProgressLine), new PropertyMetadata(null, OnChanged));
        private static readonly DependencyProperty InkProperty = DependencyProperty.Register(
            "Ink", typeof(object), typeof(ProgressLine), new PropertyMetadata(null, OnChanged));

        private readonly DispatcherTimer _frames = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        private bool _loaded;

        public ProgressLine()
        {
            IsHitTestVisible = false;
            Height = Thin;
            _frames.Tick += (_, _) => { if (IsVisible) InvalidateVisual(); if (!Anim.Enabled) _frames.Stop(); };
            Loaded += (_, _) => { _loaded = true; Follow(); };
            Unloaded += (_, _) => { _loaded = false; _frames.Stop(); };
            this.SetResourceReference(ClassicProperty, "UseDialogCaption");
            this.SetResourceReference(InkProperty, "PrimaryBrush");
        }

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => (d as ProgressLine)?.Follow();

        private bool Classic => GetValue(ClassicProperty) is true;

        private void Follow()
        {
            double height = Classic ? Retro98 : Thin;
            if (Height != height) Height = height;
            if (_loaded && IsBusy && Anim.Enabled) _frames.Start(); else _frames.Stop();
            InvalidateVisual();
        }

        /// <summary>Where the running piece is, from 0 to 1. One clock for all, so bars that are busy together move together.</summary>
        private static double Phase => Anim.Enabled ? (Environment.TickCount & int.MaxValue) % Lap / Lap : 0.5;

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (!(RenderSize.Width > 0)) return;
            double filled = Math.Max(0, Math.Min(1, Filled));
            Brush? ink = Named(HasStopped ? "DangerFillBrush" :"AccentFillBrush") ?? Named("PrimaryBrush");
            if (Classic) Blocks(drawingContext, ink, filled);
            else Line(drawingContext, ink, filled);
        }

        private Brush? Named(string key) => TryFindResource(key) as Brush;

        private void Line(DrawingContext dc, Brush? ink, double filled)
        {
            double width = RenderSize.Width, height = RenderSize.Height, round = height / 2;
            // The part still to come is a tint of the text's color, so it shows on a card and on the window alike.
            dc.PushOpacity(0.3);
            dc.DrawRoundedRectangle(Named("DimTextBrush"), null, new Rect(0, 0, width, height), round, round);
            dc.Pop();
            double from = 0, to = filled;
            if (IsBusy)
            {
                from = Phase * (1 + Piece) - Piece;
                to = Math.Min(1, from + Piece);
                from = Math.Max(0, from);
            }
            // A start that can be seen is at least round.
            if (to > from) dc.DrawRoundedRectangle(ink, null, new Rect(from * width, 0, Math.Max(height, (to - from) * width), height), round, round);
        }

        private void Blocks(DrawingContext dc, Brush? ink, double filled)
        {
            // Everything on whole pixels, so the blocks and the gaps are as wide as each other at any size.
            Visual root = this;
            while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            GeneralTransform toRoot = TransformToVisual(root);
            Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
            double way = across.X < corner.X ? -1 : 1, unit = (across.X - corner.X) * way * dpi;
            if (!(unit > 0)) return;
            double x = corner.X * dpi * way, y = corner.Y * dpi, left = Math.Round(x), top = Math.Round(y);
            int width = (int)(Math.Round(x + RenderSize.Width * unit) - left), height = (int)(Math.Round(y + RenderSize.Height * unit) - top);
            int line = Math.Max(1, (int)Math.Floor(unit + 0.501));
            void Px(Brush? brush, int l, int t, int r, int b)
            {
                if (brush != null && r > l && b > t) dc.DrawRectangle(brush, null, new Rect((left + l - x) / unit, (top + t - y) / unit, (r - l) / unit, (b - t) / unit));
            }
            Px(Named("SurfaceBrush"), 0, 0, width, height);
            Px(Named("PaneBevelDarkBrush"), 0, 0, width, line);
            Px(Named("PaneBevelDarkBrush"), 0, 0, line, height);
            Px(Named("PaneBevelLightBrush"), width - line, 0, width, height);
            Px(Named("PaneBevelLightBrush"), 0, height - line, width, height);
            int inset = 2 * line, room = width - 2 * inset, block = Math.Max(2, (height - 2 * inset) * 2 / 3), step = block + 2 * line;
            int all = (room + step - 1) / step, first = 0, count = (int)Math.Round(filled * all);
            if (filled > 0 && count == 0) count = 1;
            if (IsBusy) (first, count) = ((int)(Phase * (all + 5)) - 4, 4);
            for (int i = Math.Max(0, first); i < Math.Min(all, first + count); i++)
                Px(ink, inset + i * step, inset, Math.Min(inset + i * step + block, width - inset), height - inset);
        }
    }
}
