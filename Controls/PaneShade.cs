#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace KillerShell.Controls
{
    /// <summary>
    /// The shadow of a pane that stands beside a sidebar. PaneShadowEffect falls downward, so down a pane's side it starts
    /// thin and reaches its full strength 16 units below the top corner. Here the upper half falls evenly and the lower
    /// half as the theme has it: the sides are the same from corner to corner, and the shadow onto the footer stays.
    /// Put it behind the pane, over the same area and with the pane's corners, and give the pane itself no effect.
    /// A theme without soft shadows (98SE) shows nothing.
    /// </summary>
    public sealed class PaneShade : Grid
    {
        // Further out than any shadow reaches.
        private const double Beyond = 64;

        /// <summary>The pane's corners.</summary>
        public static readonly DependencyProperty CornersProperty = DependencyProperty.Register(
            nameof(Corners), typeof(CornerRadius), typeof(PaneShade), new PropertyMetadata(new CornerRadius(0), OnChanged));
        public CornerRadius Corners { get => GetValue(CornersProperty) is CornerRadius corners ? corners : default; set => SetValue(CornersProperty, value); }

        private static readonly DependencyProperty ShadowProperty = DependencyProperty.Register(
            "Shadow", typeof(object), typeof(PaneShade), new PropertyMetadata(null, OnChanged));

        // The window's own surface, which the shadow falls onto.
        private static readonly DependencyProperty StripProperty = DependencyProperty.Register(
            "Strip", typeof(Brush), typeof(PaneShade), new PropertyMetadata(null, OnChanged));

        // A Windows contrast theme sets this to 0 and leaves the effect in place.
        private static readonly DependencyProperty StrengthProperty = DependencyProperty.Register(
            "Strength", typeof(double), typeof(PaneShade), new PropertyMetadata(0.0, OnChanged));

        // Trash Polka. Its window is black, so a shadow shows only on the red ink, and it stays as the theme has it, on the whole pane.
        private static readonly DependencyProperty MotifProperty = DependencyProperty.Register(
            "Motif", typeof(object), typeof(PaneShade), new PropertyMetadata(null, OnChanged));

        private readonly Grid _upper = new(), _lower = new();
        private readonly Border _even = Caster(), _falling = Caster();

        public PaneShade()
        {
            IsHitTestVisible = false;
            _upper.Children.Add(_even);
            _lower.Children.Add(_falling);
            Children.Add(_upper);
            Children.Add(_lower);
            SizeChanged += (_, e) => { _size = e.NewSize; Divide(); };
            SetResourceReference(ShadowProperty, "PaneShadowEffect");
            SetResourceReference(StripProperty, "BackgroundBrush");
            SetResourceReference(StrengthProperty, "PaneShadowOpacity");
            SetResourceReference(MotifProperty, "ThemeMotif");
            Refresh();
        }

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => (d as PaneShade)?.Refresh();

        private bool Motif => GetValue(MotifProperty) is true;

        private Size _size;

        private void Divide()
        {
            double width = _size.Width + 2 * Beyond, middle = System.Math.Round(_size.Height / 2);
            _upper.Clip = new RectangleGeometry(new Rect(-Beyond, -Beyond, width, middle + Beyond));
            _lower.Clip = Motif ? null : new RectangleGeometry(new Rect(-Beyond, middle, width, _size.Height - middle + Beyond));
        }

        private void Refresh()
        {
            if (_falling is null) return;   // a value arrived while the parts were still being built
            _even.CornerRadius = _falling.CornerRadius = Corners;
            var shadow = GetValue(StrengthProperty) is double strength && strength > 0 ? GetValue(ShadowProperty) as DropShadowEffect : null;
            // On a nearly black window it is stronger, as the open tab's is, or it couldn't be seen.
            double more = Motif ? 1 : TabShade.OnStrip(GetValue(StripProperty) as Brush);
            double opacity = shadow is null ? 0 : System.Math.Min(1, shadow.Opacity * more);
            _falling.Effect = shadow is null ? null : new DropShadowEffect { Color = shadow.Color, BlurRadius = shadow.BlurRadius, ShadowDepth = shadow.ShadowDepth, Direction = shadow.Direction, Opacity = opacity };
            _even.Effect = shadow is null ? null : new DropShadowEffect { Color = shadow.Color, BlurRadius = shadow.BlurRadius, ShadowDepth = 0, Opacity = opacity };
            _lower.Visibility = shadow is null ? Visibility.Collapsed : Visibility.Visible;
            _upper.Visibility = shadow is null || Motif ? Visibility.Collapsed : Visibility.Visible;
            Divide();
        }

        private static Border Caster()
        {
            var caster = new Border();
            caster.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
            return caster;
        }
    }
}
