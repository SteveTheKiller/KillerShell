using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Shell;

namespace KillerShell.Tools
{
    /// <summary>A row of colors to choose from. The one in use is marked, and is added to the end when it isn't one of them.</summary>
    internal sealed class SwatchRow(IReadOnlyList<(string Key, uint Rgb)> colors, Action<Color> chosen) : WrapPanel
    {
        internal void Show(Color current)
        {
            var all = colors.Select(color => (Name: MainWindow.LocStatic(color.Key), Color: Of(color.Rgb))).ToList();
            if (all.All(color => color.Color != current)) all.Add((CodeOf(current), current));
            while (Children.Count > all.Count) Children.RemoveAt(Children.Count - 1);
            for (int i = 0; i < all.Count; i++)
            {
                if (i == Children.Count) Children.Add(Swatch());
                var dot = (MainWindow.AccentDot)Children[i];
                dot.Background = new SolidColorBrush(all[i].Color);
                dot.Tag = all[i].Color == current ? "on" : null;
                dot.ToolTip = all[i].Name;
                AutomationProperties.SetName(dot, all[i].Name);
            }
        }

        internal static string CodeOf(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        private static Color Of(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        private MainWindow.AccentDot Swatch()
        {
            var dot = new MainWindow.AccentDot { Style = (Style)Application.Current.FindResource("CardSwatch") };
            dot.Click += (_, _) => chosen(((SolidColorBrush)dot.Background).Color);
            return dot;
        }
    }
}
