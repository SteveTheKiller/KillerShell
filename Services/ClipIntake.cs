using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace KillerShell.Services
{
    /// <summary>What the formats on the clipboard are called here. The ones Windows only has a number for get a name.</summary>
    internal static class ClipFormats
    {
        internal const string Text = "UnicodeText", Files = "FileDrop", Rich = "Rich Text Format", Html = "HTML Format", Png = "PNG";

        /// <summary>A plain bitmap. Windows makes one itself from the other kinds of bitmap that a program can put there.</summary>
        internal const string Dib = "DeviceIndependentBitmap";

        /// <summary>The number of the entry that KillerShell put there itself.</summary>
        internal const string Own = "KillerShell Clipboard History";
    }

    /// <summary>The clipboard while it is held open. Nobody can change it between the look at its marks and the reading.</summary>
    internal interface IClipboardHeld
    {
        /// <summary>The program that filled or emptied it, such as "notepad", or nothing when Windows doesn't say.</summary>
        string Owner { get; }
        IReadOnlyList<string> Formats { get; }

        /// <summary>Null when there is none, or more of it than <paramref name="most"/> bytes.</summary>
        byte[]? Read(string format, long most);
    }

    /// <summary>
    /// Decides what gets into the clipboard history. The marks a program puts on a private copy are looked at before anything
    /// is read. A password that a program copies as ordinary text without a mark looks like any other text, and gets in.
    /// </summary>
    internal sealed class ClipIntake(ClipboardHistory history, ClipSettings settings, Func<DateTime> now)
    {
        // The first two are Windows' own. The third is older, and password programs set it for other clipboard histories.
        private const string Exclude = "ExcludeClipboardContentFromMonitorProcessing", MayInclude = "CanIncludeInClipboardHistory", Ignore = "Clipboard Viewer Ignore";

        /// <summary>The programs that deliver what was copied on the other end of a Remote Desktop, here and on the PC that
        /// is worked on from afar. It isn't known whether a private mark survives the way.</summary>
        private static readonly string[] Remote = ["mstsc", "rdpclip", "msrdc", "msrdcw", "vmconnect"];

        /// <summary>How long after its copy a program that empties the clipboard is cleaning up after itself.</summary>
        private static readonly TimeSpan CleanUp = TimeSpan.FromMinutes(2);

        private (string Id, string Owner, DateTime Time)? _last;

        /// <summary>Reads what there is to keep.</summary>
        /// <returns>What to do with it once the clipboard is closed again, because the disk can take a while and no other program can
        /// copy or paste until then. Null when there is nothing to do.</returns>
        internal Action? Look(IClipboardHeld clip)
        {
            var last = _last;
            _last = null;
            if (!settings.On) return null;
            var formats = clip.Formats;
            if (formats.Contains(ClipFormats.Own))
            {
                if (clip.Read(ClipFormats.Own, 256) is not { Length: >= 32 } number) return null;
                string own = Encoding.ASCII.GetString(number, 0, 32);
                return () => history.Touch(own);
            }
            if (IsPrivate(clip, formats)) return null;
            if (!settings.Remote && Remote.Contains(clip.Owner, StringComparer.OrdinalIgnoreCase)) return null;

            string owner = clip.Owner;
            Action Keep(Func<ClipContent?> content) => () => { if (content() is { } copy && history.Add(copy) is { } id) _last = (id, owner, now()); };

            var files = formats.Contains(ClipFormats.Files) && clip.Read(ClipFormats.Files, history.MostOne) is { } drop ? ClipDrop.Paths(drop) : [];
            if (files.Count > 0)
            {
                string paths = string.Join("\n", files);
                // One picture in several forms, of which its file is one.
                return files.Count == 1 && PictureIn(clip, formats) is { } picture ? Keep(() => OfPicture(picture, paths) ?? OfFiles(paths)) : Keep(() => OfFiles(paths));
            }

            string text = "";
            if (formats.Contains(ClipFormats.Text))
            {
                if (clip.Read(ClipFormats.Text, history.MostOne + 2) is not { } letters) return null;
                text = TextOf(letters);
            }
            byte[]? Format(string name) => formats.Contains(name) ? Trimmed(clip.Read(name, history.MostOne)) : null;
            ClipContent OfText() => new(text, Format(ClipFormats.Rich), Format(ClipFormats.Html));

            // Words win over a picture, because Excel and Word give a picture of the words too.
            bool hasPicture = formats.Contains(ClipFormats.Png) || formats.Contains(ClipFormats.Dib);
            if (hasPicture && string.IsNullOrWhiteSpace(text))
            {
                var spaces = text.Length > 0 ? OfText() : null;
                return PictureIn(clip, formats) is { } picture ? Keep(() => OfPicture(picture, "") ?? spaces) : spaces != null ? Keep(() => spaces) : null;
            }
            if (text.Length > 0)
            {
                var content = OfText();
                return Keep(() => content);
            }
            if (formats.Count > 0 && !formats.Contains(ClipFormats.Text)) return null;
            if (last is not { } copied || now() - copied.Time > CleanUp) return null;
            if (copied.Owner.Length > 0 && owner.Length > 0 && !copied.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase)) return null;
            return () => history.Remove(copied.Id, unlessPinned: true);
        }

        private static ClipContent OfFiles(string paths) => new(paths, Kind: ClipKind.Files);

        /// <summary>The picture in the first form that can be read. A program can take a while to make each of them.</summary>
        private (byte[]? Png, byte[]? Dib)? PictureIn(IClipboardHeld clip, IReadOnlyList<string> formats)
        {
            if (formats.Contains(ClipFormats.Png) && clip.Read(ClipFormats.Png, history.MostOne) is { } png && ClipPicture.Whole(png) is { } whole) return (whole, null);
            // Its size says nothing about the entry's: a whole screen is ten times smaller as PNG.
            return formats.Contains(ClipFormats.Dib) && clip.Read(ClipFormats.Dib, ClipPicture.MostRaw) is { } dib ? (null, dib) : null;
        }

        private static ClipContent? OfPicture((byte[]? Png, byte[]? Dib) picture, string file)
            => (picture.Png ?? (picture.Dib is { } dib ? ClipPicture.FromDib(dib) : null)) is { } png ? new ClipContent(file, Kind: ClipKind.Picture, Picture: png) : null;

        private static bool IsPrivate(IClipboardHeld clip, IReadOnlyList<string> formats)
        {
            if (formats.Contains(Exclude, StringComparer.OrdinalIgnoreCase) || formats.Contains(Ignore, StringComparer.OrdinalIgnoreCase)) return true;
            if (formats.FirstOrDefault(name => name.Equals(MayInclude, StringComparison.OrdinalIgnoreCase)) is not { } mark) return false;
            // A number, and anything but a readable one other than 0 is a no.
            return clip.Read(mark, 64) is not { Length: >= 4 } value || BitConverter.ToInt32(value, 0) == 0;
        }

        /// <summary>What goes on the clipboard for an entry, with a note that it came from here. Making it out of a big picture takes a while.</summary>
        /// <param name="plain">Only as text, which for files is their paths.</param>
        /// <param name="isGone">Whether a file is known to be gone. One of those would keep Windows from pasting the others.</param>
        internal static IReadOnlyList<(string Format, byte[] Data)> ToWrite(string id, ClipContent content, bool plain, Func<string, bool>? isGone = null)
        {
            var parts = new List<(string, byte[])>();
            string[] files = plain ? [] : [.. content.Files.Where(file => isGone?.Invoke(file) != true)];
            if (!plain && content.Picture is { } picture)
            {
                parts.Add((ClipFormats.Png, picture));
                if (ClipPicture.ToDib(picture) is { } dib) parts.Add((ClipFormats.Dib, dib));
            }
            if (plain || content.Kind == ClipKind.Text || content.Kind == ClipKind.Picture && files.Length > 0)
                parts.Add((ClipFormats.Text, ClipFiles.Raw((content.Kind == ClipKind.Text ? content.Text : string.Join("\r\n", content.Files)) + "\0")));
            if (files.Length > 0)
            {
                parts.Add((ClipFormats.Files, ClipDrop.Of(files)));
                parts.Add((FileClipboard.Effect, BitConverter.GetBytes((int)System.Windows.DragDropEffects.Copy)));   // also when they were cut, or they would move days later
            }
            if (!plain && content.Rich != null) parts.Add((ClipFormats.Rich, [.. content.Rich, 0]));
            if (!plain && content.Html != null) parts.Add((ClipFormats.Html, [.. content.Html, 0]));
            parts.Add((ClipFormats.Own, Encoding.ASCII.GetBytes(id)));
            return parts;
        }

        /// <summary>The letters up to the first zero. Windows hands out more memory than was asked for, and what is behind the text is anything.</summary>
        private static string TextOf(byte[] letters)
        {
            int end = 0;
            while (end + 1 < letters.Length && (letters[end] != 0 || letters[end + 1] != 0)) end += 2;
            return ClipFiles.Text(letters, end);
        }

        private static byte[]? Trimmed(byte[]? data)
        {
            if (data == null) return null;
            int end = data.Length;
            while (end > 0 && data[end - 1] == 0) end--;
            if (end == 0) return null;
            Array.Resize(ref data, end);
            return data;
        }
    }
}
