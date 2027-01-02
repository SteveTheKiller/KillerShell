using System;
using System.Windows.Media;

namespace KillerShell.Services
{
    /// <summary>What is behind selected words in the editor, an event's XML and the terminal.</summary>
    internal static class SelectionFill
    {
        /// <summary>Whether the theme's selection on a pane is a solid color of its own, with every word on it in one color, as in a
        /// text box. 98SE's is that there, but not in these places.</summary>
        internal static bool IsSolid => ThemeManager.Current != Theme.SE98 && KillerFamily.Theming.PaneColors.Find("TextSelectionOpacity") is 1.0;

        /// <summary>The theme's own solid selection.</summary>
        internal static Color Solid => ((SolidColorBrush)KillerFamily.Theming.PaneColors.Find("TextSelectionBrush")!).Color;

        /// <summary>A third of the accent, or less where the words couldn't be read on that.</summary>
        internal static Color For(Color accent, Color words, Color ground)
        {
            byte strength = 0x55;
            while (strength > 0x18 && ColorContrast.Contrast(words, Over(accent, strength, ground)) < 4.6) strength--;
            return Color.FromArgb(strength, accent.R, accent.G, accent.B);
        }

        /// <summary>The selection in an AvalonEdit editor. Left alone, it writes selected words in the system's white, on every theme.
        /// The line with the caret has a faint wash of the accent too, so the words have to be readable on both together.</summary>
        internal static void Apply(ICSharpCode.AvalonEdit.Editing.TextArea area, Color accent, Color words, Color ground, byte wash = 0)
        {
            area.SelectionBrush = new SolidColorBrush(IsSolid ? Solid : For(accent, words, Over(accent, wash, ground)));
            if (ThemeManager.Current == Theme.SE98) area.ClearValue(ICSharpCode.AvalonEdit.Editing.TextArea.SelectionForegroundProperty);
            else area.SelectionForeground = new SolidColorBrush(words);
        }

        private static Color Over(Color top, byte strength, Color ground)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round((a * strength + b * (255 - strength)) / 255.0);
            return Color.FromRgb(Mix(top.R, ground.R), Mix(top.G, ground.G), Mix(top.B, ground.B));
        }
    }
}
