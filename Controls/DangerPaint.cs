using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShell.Controls
{
    /// <summary>
    /// The danger red for a destructive dialog button that Enter does not press, the same paint ConfirmDialog gives
    /// its destructive answer: hollow with a red outline and red words at rest, filled red on hover and press with
    /// whichever of white or near-black reads on it, and the red words alone on 98SE's beveled button. The button
    /// keeps the OutlineButton style; only its own resources change. They are copies, so a window that stays open through
    /// a theme change clears them and applies this again.
    /// </summary>
    internal static class DangerPaint
    {
        public static void Apply(Button button)
        {
            if (button.TryFindResource("DangerRed") is not SolidColorBrush red) return;
            if (button.TryFindResource("UseDialogCaption") is true)
            {
                button.Resources["OutlineTextBrush"] = red;
                button.Resources["OutlineHoverTextBrush"] = red;
                return;
            }
            Color c = red.Color;
            var pressed = new SolidColorBrush(Color.FromArgb(c.A, (byte)(c.R * 0.72), (byte)(c.G * 0.72), (byte)(c.B * 0.72)));
            pressed.Freeze();
            if (button.TryFindResource("ButtonFaceBrush") is Brush face)
                button.Resources["OutlineFaceBrush"] = face;
            button.Resources["OutlineRestBrush"] = red;
            button.Resources["OutlineTextBrush"] = red;
            button.Resources["OutlineHoverBrush"] = red;
            button.Resources["OutlinePressedFillBrush"] = pressed;
            button.Resources["OutlineHoverTextBrush"] = OnRed(c);
        }

        // White or near-black, whichever has the higher contrast on the danger red.
        private static Brush OnRed(Color c)
        {
            static double Channel(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : System.Math.Pow((s + 0.055) / 1.055, 2.4); }
            double l = 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
            var dark = Color.FromRgb(0x14, 0x14, 0x14);
            double darkL = 0.2126 * Channel(dark.R) + 0.7152 * Channel(dark.G) + 0.0722 * Channel(dark.B);
            if (1.05 / (l + 0.05) >= (l + 0.05) / (darkL + 0.05)) return Brushes.White;
            var onRed = new SolidColorBrush(dark);
            onRed.Freeze();
            return onRed;
        }
    }
}
