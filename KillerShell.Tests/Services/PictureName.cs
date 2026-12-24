using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;

namespace KillerShell.Tests.Terminal;

internal static class PictureName
{
    /// <summary>The Killer icon a picture shows, such as red_folder_icon or 98/folder_icon, or nothing for one from Windows.</summary>
    internal static string Of(ImageSource? picture)
    {
        if (PixelArt.NameOf(picture) is { } drawn) return "98/" + drawn;
        string from = (picture as BitmapImage)?.UriSource?.OriginalString ?? "";
        const string Folder = "Resources/icons/";
        int at = from.IndexOf(Folder, StringComparison.Ordinal);
        return at < 0 ? "" : from.Substring(at + Folder.Length).Replace(".png", "");
    }
}
