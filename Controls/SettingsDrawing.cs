using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerFamily.Controls;

namespace KillerShell.Controls
{
    /// <summary>One of the kit's drawn icons in front of a setting, for an icon the icon font may not have. It takes the place
    /// and the color of the SettingsIcon glyphs above and below it (AppSettingsDialog.xaml).</summary>
    public sealed class SettingsDrawing : Decorator
    {
        public static readonly DependencyProperty DrawingProperty = DependencyProperty.Register(
            nameof(Drawing), typeof(IconDrawing), typeof(SettingsDrawing), new PropertyMetadata(IconDrawing.None, (holder, change) =>
                ((SettingsDrawing)holder).Child = (IconDrawing)change.NewValue is var drawing and not IconDrawing.None ? new DrawnIcon(drawing) : null));

        public IconDrawing Drawing
        {
            get => (IconDrawing)GetValue(DrawingProperty);
            set => SetValue(DrawingProperty, value);
        }

        public SettingsDrawing()
        {
            Margin = new Thickness(0, 0, 10, 0);   // a glyph has 18 px and 8 px beside it, and a drawing is 16 px wide
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Center;
            SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        }
    }
}
