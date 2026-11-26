#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerFamily.Theming
{
    /// <summary>
    /// The title bar text beside the wordmark, drawn the way KillerPDF draws its file name: the
    /// FileNameFont, FileNameFontSize, FilenameBrush, FileNameTransform and FileNameMargin theme
    /// resources, Ideal formatting and ClearType. The window's Display formatting hints Killer Sans
    /// at 18 into a thinner face that reads as a different font, so this text sets Ideal itself.
    /// Set TitleBarText.Enabled on a TextBlock in XAML, or call Apply from code. Never put an
    /// Effect (Bevel, a blur) on this text or its parents: WPF then draws it grayscale.
    /// </summary>
    public static class TitleBarText
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(TitleBarText), new PropertyMetadata(false, OnEnabledChanged));

        public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

        private static void OnEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            if (element is TextBlock text && (bool)args.NewValue) Apply(text);
        }

        /// <summary>The main title bar's text: face, size, color, baseline shift, margin and rendering.</summary>
        public static void Apply(TextBlock text)
        {
            text.SetResourceReference(FrameworkElement.MarginProperty, "FileNameMargin");
            text.SetResourceReference(UIElement.RenderTransformProperty, "FileNameTransform");
            ApplyFace(text);
        }

        /// <summary>
        /// The face, size, color and rendering without the main bar's margin and shift: a dialog
        /// caption's words after its wordmark, which sit on the wordmark's own baseline.
        /// </summary>
        public static void ApplyFace(TextBlock text)
        {
            text.SetResourceReference(TextBlock.FontFamilyProperty, "FileNameFont");
            text.SetResourceReference(TextBlock.FontSizeProperty, "FileNameFontSize");
            text.SetResourceReference(TextBlock.ForegroundProperty, "FilenameBrush");
            ApplyRendering(text);
        }

        /// <summary>
        /// Ideal formatting and ClearType. A dialog is a layered window, where WPF falls back to
        /// grayscale; ClearTypeHint keeps ClearType on this opaque text.
        /// </summary>
        public static void ApplyRendering(DependencyObject text)
        {
            TextOptions.SetTextFormattingMode(text, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(text, TextRenderingMode.ClearType);
            RenderOptions.SetClearTypeHint(text, ClearTypeHint.Enabled);
        }
    }
}
