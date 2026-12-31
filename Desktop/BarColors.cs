using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using KillerFamily.Accessibility;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The colors of the taskbar's buttons (BarStyles.xaml), by one rule in every theme. An open window lies on a quiet
    /// piece of paper, the pointer lights up a clearer one, the window in front has the selection's color, one that wants
    /// attention is amber and an administrator's is red. 98SE keeps its own look, so there these are the colors it had.</summary>
    internal static class BarColors
    {
        // Steps of lightness: hardly more than nothing for an open window, at a glance for the pointer, and what two that lie
        // side by side need to be told apart. Two colors this far apart in CIE Lab are told by their hue.
        private const double Quiet = 6, Glance = 14, Told = 7, OtherColor = 24;

        private static readonly Color Red = Color.FromRgb(0xE0, 0x44, 0x44), Ink = Color.FromRgb(0x11, 0x11, 0x11);

        /// <summary>What these become with a Windows contrast theme on. The fills aren't used there.</summary>
        internal static void RegisterContrast()
        {
            HighContrastResources.Add(ContrastColor.WindowText, "BarFrontTextBrush", "BarAdminTextBrush", "BarAdminFrontTextBrush");
            HighContrastResources.Add(ContrastColor.HighlightText, "BarAttentionTextBrush", "LauncherHoverTextBrush");
        }

        internal static void Complete(ResourceDictionary theme)
        {
            if (theme["CutPaper"] is not true || theme["TextBrush"] is not SolidColorBrush { Color: var text }
                || ColorContrast.ColorsOf(theme["FooterBackgroundBrush"]) is not { Length: > 0 } bar)
            {
                theme["BarFrontTextBrush"] = theme["BarAdminTextBrush"] = theme["BarAdminFrontTextBrush"] = theme["TextBrush"];
                theme["BarAttentionTextBrush"] = theme["SelectionFg"];
                theme["LauncherHoverTextBrush"] = theme["MenuHoverTextBrush"];
                theme["DeskWashOpacity"] = 0.22;
                theme["PopupPaneCornerRadius"] = new CornerRadius(6);
                return;
            }
            theme["LauncherHoverTextBrush"] = theme["TextBrush"];
            theme["DeskWashOpacity"] = 0.4;   // it has no edge
            theme["PopupPaneCornerRadius"] = theme["PanelCornerRadius"];
            theme["BarFrontTextBrush"] = theme["SelectionFg"];
            Color[] on = Along(theme["SelectionBg"]);

            // Paper is lighter than the bar in a dark theme and darker in a light one. On a bar of a middling color the words
            // leave less room, and the two steps share what there is.
            double way = ColorContrast.Lightness(text) > 50 ? 1 : -1, from = way * bar.Max(color => way * ColorContrast.Lightness(color));
            double Room(Color color, double contrast = 4.5)
            {
                double room = 0;
                while (room < 2 * Quiet + Glance + 4 && ColorContrast.Contrast(text, ColorContrast.At(color, from + way * (room + 0.5))) >= contrast) room += 0.5;
                return room;
            }
            Color gray = ColorContrast.Middle(theme["ToolHoverFaceBrush"]);
            double all = Room(gray), quiet = Math.Min(Quiet, all * 0.4), over = Math.Min(all, quiet + Glance);
            // The pointer may be on a button beside the one in front, whose color can be as light a gray.
            bool Close() => on.Any(color => !Differ(ColorContrast.At(gray, from + way * over), color));
            while (over < all && Close()) over += 0.5;
            // Decay's selection is so close that the words get a little less contrast, as on the kit's rows.
            for (double more = Room(gray, 4.2); over < more && Close();) over += 0.5;
            Color paper = ColorContrast.At(gray, from + way * quiet), hover = ColorContrast.At(gray, from + way * over);
            theme["BarPaperBrush"] = Frozen(paper);
            theme["BarHoverBrush"] = Frozen(hover);
            theme["BarPressedBrush"] = Frozen(ColorContrast.Clear(gray, from + way * (quiet + over) / 2, text, [.. bar.Select(color => (color, 3.0)), (paper, Told - 2), (hover, Told - 1)]));

            double red = Room(Red), rest = Math.Min(2 * Quiet, red * 0.5);
            theme["BarAdminBrush"] = Frozen(ColorContrast.At(Red, from + way * rest));
            theme["BarAdminHoverBrush"] = Frozen(ColorContrast.At(Red, from + way * Math.Min(red, rest + Glance)));
            theme["BarAdminTextBrush"] = theme["TextBrush"];
            // In front it is as bright a red as carries white words, and a deeper one where the selection is red.
            theme["BarAdminFrontBrush"] = Frozen(ColorContrast.Clear(Red, ColorContrast.Lightness(Red), Colors.White, [.. on.Select(color => (color, Glance))]));
            theme["BarAdminFrontTextBrush"] = Brushes.White;
            theme["BarAdminFrontHoverTintBrush"] = ColorContrast.AccentHoverTint(theme, "BarAdminFrontBrush", "BarAdminFrontTextBrush", Told);

            // The theme's own amber, or with an amber or a golden selection the next one that can't be taken for the window in front.
            Color warn = ColorContrast.Middle(theme["WarnBrush"]);
            if (ColorContrast.Lightness(warn) < 70) warn = ColorContrast.At(warn, 70);   // Light's is a brown, made for words
            Color amber = new[] { warn, Color.FromRgb(0xD9, 0xA2, 0x18), Color.FromRgb(0xFF, 0xC8, 0x1E), Color.FromRgb(0xF0, 0x7C, 0x0A) }
                .OrderByDescending(color => Math.Min(OtherColor, on.Min(other => ColorContrast.Apart(color, other)))).First();
            theme["BarAttentionBrush"] = Frozen(amber);
            theme["BarAttentionTextBrush"] = Frozen(Ink);
            theme["BarAttentionHoverTintBrush"] = ColorContrast.AccentHoverTint(theme, "BarAttentionBrush", "BarAttentionTextBrush", Told);
        }

        /// <summary>Told apart by their hue or by their lightness.</summary>
        internal static bool Differ(Color one, Color other)
            => ColorContrast.Apart(one, other) >= OtherColor || Math.Abs(ColorContrast.Lightness(one) - ColorContrast.Lightness(other)) >= Told;

        /// <summary>The colors of a fill, with those between its stops.</summary>
        internal static Color[] Along(object? brush)
        {
            Color[] stops = ColorContrast.ColorsOf(brush);
            return stops.Length < 2 ? stops : [.. stops, .. stops.Zip(stops.Skip(1), (one, next) => new[] { 0.25, 0.5, 0.75 }.Select(part => Color.FromRgb(
                (byte)(one.R + (next.R - one.R) * part), (byte)(one.G + (next.G - one.G) * part), (byte)(one.B + (next.B - one.B) * part)))).SelectMany(between => between)];
        }

        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>What a bar button's own card or menu says about it while that is open: <see cref="On"/> gives it the color of what is
    /// on, and <see cref="Held"/> keeps the paper it had under the pointer, for a button whose words have colors of their own.
    /// 98SE shows neither.</summary>
    public static class OpenSign
    {
        internal const string On = "on", Held = "held";

        public static readonly DependencyProperty LookProperty = DependencyProperty.RegisterAttached(
            "Look", typeof(string), typeof(OpenSign), new PropertyMetadata(null));

        public static string? GetLook(DependencyObject element) => (string?)element.GetValue(LookProperty);
        public static void SetLook(DependencyObject element, string? value) => element.SetValue(LookProperty, value);
    }
}
