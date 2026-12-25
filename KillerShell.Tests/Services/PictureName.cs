using System.Windows.Media;
using KillerShell.Controls;

namespace KillerShell.Tests.Terminal;

internal static class PictureName
{
    /// <summary>The Killer icon a picture shows, such as red_folder_icon or 98/folder_icon, or nothing for one from Windows.</summary>
    internal static string Of(ImageSource? picture) => PixelArt.NameOf(picture) ?? "";
}
