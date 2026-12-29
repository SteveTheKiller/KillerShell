using System;
using System.Linq;
using System.Windows;

namespace KillerShell.Desktop
{
    /// <summary>How large the pictures of a taskbar button's windows are (TaskPreviews.cs), and whether there are any.</summary>
    internal static class PreviewSize
    {
        internal const string Setting = "TaskbarPreviews", Off = "Off";

        /// <summary>The choices, with the widest picture of each. Empty is the usual one.</summary>
        internal static readonly (string Value, double Widest)[] Choices = [("Small", 160), ("", 240), ("Large", 360), (Off, 0)];

        /// <summary>From the widest to the narrowest, for when there isn't room for all of the windows.</summary>
        private static readonly double[] Widths = [360, 240, 200, 160, 120, 90];

        private const double Usual = 240, NameRoom = 120;

        /// <summary>0 without pictures.</summary>
        internal static double Widest(string? saved) => Choices.FirstOrDefault(c => c.Value == saved) is { Value: not null } choice ? choice.Widest : Usual;

        /// <summary>Resting on a button is asking for the pictures. A click on one with several windows asks which one, by name if need be.</summary>
        internal static bool OpensOnRest(string? saved) => Widest(saved) > 0;

        /// <summary>The widths to try, one after the other.</summary>
        internal static double[] ToTry(double widest) => [.. Widths.Where(width => width <= (widest > 0 ? widest : Usual))];

        /// <summary>A window's picture, whole and in proportion, and never larger than life.</summary>
        internal static Size Picture(Size window, double width)
        {
            if (window.Width <= 0 || window.Height <= 0) return new Size(0, 0);
            double fit = Math.Min(1, Math.Min(width / window.Width, width * 5 / 8 / window.Height));
            return new Size(window.Width * fit, window.Height * fit);
        }

        /// <summary>The same on whole pixels of the screen, so nothing shows between the picture and what is around it.</summary>
        internal static Size OnPixels(Size picture, double scale) => new(Math.Round(picture.Width * scale) / scale, Math.Round(picture.Height * scale) / scale);

        /// <summary>As wide as the picture, but with room for some of the name over it.</summary>
        internal static double Box(Size picture, double width) => Math.Max(picture.Width, Math.Min(NameRoom, width));
    }

    /// <summary>What is around the pictures. Neither, unless it is turned on.</summary>
    internal sealed record PreviewLook(bool Frame, bool Title)
    {
        internal const string FrameSetting = "TaskbarPreviewFrame", TitleSetting = "TaskbarPreviewTitle";

        internal static PreviewLook Of(Func<string, string?> saved) => new(saved(FrameSetting) == "1", saved(TitleSetting) == "1");
    }
}
