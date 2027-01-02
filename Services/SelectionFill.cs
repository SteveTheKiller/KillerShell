using System;
using System.Windows.Media;

namespace KillerShell.Services
{
    /// <summary>What is behind selected words in the editor, an event's XML and the terminal.</summary>
    internal static class SelectionFill
    {
        /// <summary>A third of the accent, or less where the words couldn't be read on that.</summary>
        internal static Color For(Color accent, Color words, Color ground)
        {
            byte strength = 0x55;
            while (strength > 0x18 && ColorContrast.Contrast(words, Over(accent, strength, ground)) < 4.6) strength--;
            return Color.FromArgb(strength, accent.R, accent.G, accent.B);
        }

        private static Color Over(Color top, byte strength, Color ground)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round((a * strength + b * (255 - strength)) / 255.0);
            return Color.FromRgb(Mix(top.R, ground.R), Mix(top.G, ground.G), Mix(top.B, ground.B));
        }
    }
}
