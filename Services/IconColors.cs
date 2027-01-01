using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;

namespace KillerShell.Services
{
    /// <summary>
    /// Puts a color on the Killer icons. The app holds the black ones, and for each in every size one picture of layers that
    /// says what a color does to it (Resources\icons\color, where LAYERS.md describes them). A copy of every icon in every color
    /// takes four times the room. PixelArt asks once for each name and keeps what it gets.
    /// </summary>
    internal static class IconColors
    {
        private const string Small = "small/";

        // How the layers are written: nothing of a part is 43 and all of it 213, because along an edge a part runs a little past
        // both. A loss of nothing is 160.
        private const int Nothing = 43, Range = 170, NoLoss = 160;

        // What red and pink do to the blood and yellow to a symbol, so both can be seen on it: one less the other, blue first.
        private static readonly double[] BloodOnRed = [8 - 28, 0 - 28, 92 - 215];
        private const double SymbolOnYellow = 20 - 223;

        /// <summary>The picture by that name, such as blue_folder_icon or small/blue_folder_icon_16, or null when it names no color
        /// or an icon that takes none.</summary>
        internal static BitmapSource? Make(string file)
        {
            string folder = file.StartsWith(Small, StringComparison.Ordinal) ? Small : "", name = file.Substring(folder.Length);
            var (color, top, bottom) = FolderColors.All.FirstOrDefault(each => each.Name != FolderColors.Black && name.StartsWith(each.Name + "_", StringComparison.OrdinalIgnoreCase));
            if (color == null) return null;
            name = name.Substring(color.Length + 1);
            return PixelArt.Read("color/" + name) is { } layers && PixelArt.Read(folder + name) is { } black
                ? Paint(black, layers, (Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), color is "Red" or "Magenta", color == "Yellow")
                : null;
        }

        private static BitmapSource Paint(BitmapSource black, BitmapSource layers, Color top, Color bottom, bool bloodTurns, bool symbolTurns)
        {
            int size = black.PixelWidth, wide = size + 1;
            byte[] picture = Pixels(black, size), parts = Pixels(layers, wide);
            double[] begins = [top.B, top.G, top.R], ends = [bottom.B, bottom.G, bottom.R], here = new double[3];
            // The column beside the icon: how far down the gradient each row is, and whether the symbol turns dark on every color.
            symbolTurns |= parts[size * 4 + 1] == 255;
            for (int y = 0; y < size; y++)
            {
                double down = parts[(y * wide + size) * 4 + 2] / 255.0;
                for (int i = 0; i < 3; i++) here[i] = begins[i] * (1 - down) + ends[i] * down;
                for (int x = 0; x < size; x++)
                {
                    int at = (y * size + x) * 4, from = (y * wide + x) * 4, alpha = picture[at + 3], lost = parts[from + 3] - NoLoss;
                    int body = parts[from + 2] - Nothing, blood = bloodTurns ? parts[from + 1] - Nothing : 0, symbol = symbolTurns ? parts[from] - Nothing : 0;
                    if (alpha == 0 || (body | blood | symbol | lost) == 0) continue;          // the outline, the shadow and the rest stay
                    for (int i = 0; i < 3; i++)
                    {
                        // Each color counts as much as the pixel is solid, and is only taken back to the full one at the end.
                        double value = picture[at + i] * alpha / 255.0;
                        if (value <= .5 || value >= alpha - .5) value += lost;
                        value += (body * here[i] + blood * BloodOnRed[i] + symbol * SymbolOnYellow) / Range;
                        if (alpha < 255) value = value * 255 / alpha;
                        picture[at + i] = value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)(value + .5);
                    }
                }
            }
            var made = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, picture, size * 4);
            made.Freeze();
            return made;
        }

        private static byte[] Pixels(BitmapSource picture, int wide)
        {
            var bytes = new byte[wide * picture.PixelHeight * 4];
            new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(bytes, wide * 4, 0);
            return bytes;
        }
    }
}
